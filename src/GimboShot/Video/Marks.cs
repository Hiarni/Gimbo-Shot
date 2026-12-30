using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using GimboShot.Capture;
using GimboShot.Services;

namespace GimboShot.Video;

/// <summary>Zeigt während der Aufnahme Klicks als Kreis und Tastenkürzel als Schild. Liegt über dem Bereich und kommt so mit aufs Video; Klicks gehen hindurch.</summary>
internal sealed class Marks : Window
{
    private readonly Int32Rect _area;
    private readonly bool _clicks, _keys;
    private readonly Canvas _canvas = new();
    private readonly TextBlock _text = new() { FontFamily = new("Segoe UI"), FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
    private readonly Border _sign;
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private InputWatch? _watch;

    public Marks(Int32Rect area, bool clicks, bool keys)
    {
        (_area, _clicks, _keys) = (area, clicks, keys);
        Title = "Gimbo Shot";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        IsHitTestVisible = false;
        var size = Math.Clamp(area.Height * 0.034, 15, 36);
        _text.FontSize = size;
        _sign = new() { Child = _text, Padding = new(size * 0.9, size * 0.42, size * 0.9, size * 0.5), CornerRadius = new(size * 0.55), Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1C, 0x1C, 0x20)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, size * 1.6), Opacity = 0 };
        var all = new Grid { Width = area.Width, Height = area.Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true, Children = { _canvas, _sign } };
        Content = all;
        void Fit()
        {
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, area.X, area.Y, area.Width, area.Height, 0x0010 | 0x0040);
            var k = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            all.LayoutTransform = new ScaleTransform(1 / k, 1 / k); // eine Einheit = ein Pixel
        }
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000 | 0x80 | 0x20 /* NOACTIVATE, TOOLWINDOW, TRANSPARENT */);
            Fit();
        };
        Loaded += (_, _) => Fit();
        _hide.Tick += (_, _) =>
        {
            _hide.Stop();
            _sign.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
        };
        Closed += (_, _) =>
        {
            _closed = true;
            Watch(false);
        };
    }

    private bool _closed;
    /// <summary>Solange gezeichnet wird, sind Klicks keine Klicks.</summary>
    internal bool Quiet { get; set; }
    internal bool Watching => _watch != null;

    /// <summary>In der Pause wird nichts beobachtet.</summary>
    public void Watch(bool on)
    {
        if (!on || _closed)
        {
            _watch?.Dispose();
            _watch = null;
            return;
        }
        try
        {
            _watch ??= new InputWatch(_clicks ? (x, y, right) => Dispatcher.BeginInvoke(() =>
            {
                if (!Quiet) Click(x, y, right);
            }) : null, _keys ? t => Dispatcher.BeginInvoke(() => Key(t)) : null);
        }
        catch (Win32Exception e)
        {
            App.Log(e); // das Video selbst läuft trotzdem
        }
    }

    internal void Click(int x, int y, bool right)
    {
        if (x < _area.X || y < _area.Y || x >= _area.X + _area.Width || y >= _area.Y + _area.Height) return;
        var s = 46 * Grab.ScaleAt(x, y);
        var c = right ? Color.FromRgb(0x4F, 0xA3, 0xD8) : Color.FromRgb(0xE8, 0x8A, 0x4A);
        var e = new Ellipse { Width = s, Height = s, Stroke = new SolidColorBrush(c), StrokeThickness = s / 14, Fill = new SolidColorBrush(Color.FromArgb(0x4D, c.R, c.G, c.B)), RenderTransformOrigin = new(0.5, 0.5) };
        Canvas.SetLeft(e, x - _area.X - s / 2);
        Canvas.SetTop(e, y - _area.Y - s / 2);
        var scale = new ScaleTransform(0.55, 0.55);
        e.RenderTransform = scale;
        _canvas.Children.Add(e);
        var grow = new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)) { EasingFunction = new QuadraticEase() };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { BeginTime = TimeSpan.FromMilliseconds(340) };
        fade.Completed += (_, _) => _canvas.Children.Remove(e);
        e.BeginAnimation(OpacityProperty, fade);
    }

    internal void Key(string text)
    {
        _text.Text = text;
        _sign.BeginAnimation(OpacityProperty, null);
        _sign.Opacity = 1;
        _hide.Stop();
        _hide.Start();
    }

    /// <summary>Für Tests und Bilder.</summary>
    internal (int Circles, string Sign, double Seen) State => (_canvas.Children.Count, _text.Text, _sign.Opacity);
}

/// <summary>
/// Beobachtet Klicks und Tastenkürzel, solange ein Video läuft. Nur was <see cref="Name"/> freigibt, verlässt den Beobachter:
/// getippter Text wird weder gezeigt noch gemerkt.
/// </summary>
internal sealed class InputWatch : IDisposable
{
    private delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential)]
    private struct Message { public IntPtr Window; public uint Id; public IntPtr W, L; public uint Time; public Native.POINT At; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern int GetMessage(out Message m, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint id, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr window, IntPtr id, uint every, IntPtr proc);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint which);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint how);

    private readonly Action<int, int, bool>? _click;
    private readonly Action<string>? _key;
    private readonly HookProc _mouse, _board; // müssen leben, solange Windows sie aufruft
    private readonly string _own = App.Settings.KeyVideo;
    private uint _thread;
    private volatile bool _over;

    public InputWatch(Action<int, int, bool>? click, Action<string>? key)
    {
        (_click, _key) = (click, key);
        _mouse = Mouse;
        _board = Board;
        var error = 0;
        using var ready = new ManualResetEventSlim();
        new Thread(() =>
        {
            _thread = GetCurrentThreadId();
            IntPtr m = 0, k = 0;
            void On()
            {
                // Antwortet der PC einmal zu langsam, wirft Windows den Beobachter ohne Meldung hinaus: regelmäßig neu anmelden
                IntPtr oldM = m, oldK = k;
                if (_click != null && (m = SetWindowsHookEx(14, _mouse, 0, 0)) == 0) error = Marshal.GetLastWin32Error();
                if (_key != null && (k = SetWindowsHookEx(13, _board, 0, 0)) == 0) error = Marshal.GetLastWin32Error();
                if (oldM != 0) UnhookWindowsHookEx(oldM);
                if (oldK != 0) UnhookWindowsHookEx(oldK);
            }
            On();
            SetTimer(0, 0, 30_000, 0);
            var works = error == 0;
            ready.Set();
            while (works && GetMessage(out var msg, 0, 0, 0) > 0)
                if (msg.Id == 0x113 /* WM_TIMER */) On();
            if (m != 0) UnhookWindowsHookEx(m);
            if (k != 0) UnhookWindowsHookEx(k);
        }) { IsBackground = true, Name = "Klicks und Kürzel", Priority = ThreadPriority.AboveNormal }.Start();
        ready.Wait();
        if (error != 0) throw new Win32Exception(error);
    }

    private IntPtr Mouse(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && !_over && w is 0x201 or 0x204)
            try
            {
                var p = Marshal.PtrToStructure<Native.POINT>(l);
                // Die eigene Leiste ist auf dem Video nicht zu sehen, ein Kreis im Leeren verwirrte nur
                if (!Native.GetWindowDisplayAffinity(GetAncestor(WindowFromPoint(p), 2), out var hidden) || hidden != 0x11) _click!(p.X, p.Y, w == 0x204);
            }
            catch (Exception e)
            {
                App.Log(e); // nie eine Ausnahme bis zu Windows durchlassen
            }
        return CallNextHookEx(0, code, w, l);
    }

    private IntPtr Board(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && !_over && w is 0x100 or 0x104)
            try
            {
                static bool Down(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;
                var mods = (Down(0x11) ? ModifierKeys.Control : 0) | (Down(0x10) ? ModifierKeys.Shift : 0) | (Down(0x12) ? ModifierKeys.Alt : 0) | (Down(0x5B) || Down(0x5C) ? ModifierKeys.Windows : 0);
                var key = KeyInterop.KeyFromVirtualKey(Marshal.ReadInt32(l));
                if (Name(mods, key, Down(0xA5), Pad(key, Marshal.ReadInt32(l, 8))) is { } name && Hotkeys.Format(mods, key) != _own) _key!(name);
            }
            catch (Exception e)
            {
                App.Log(e);
            }
        return CallNextHookEx(0, code, w, l);
    }

    /// <summary>Ziffer auf dem Ziffernblock? Ohne Num-Lock meldet er dieselben Tasten wie Pfeile, Pos1 und Ende, nur ohne „erweitert“ (Bit 0).</summary>
    internal static bool Pad(Key key, int flags) => key is (>= Key.NumPad0 and <= Key.NumPad9) or Key.Clear
        || (flags & 1) == 0 && key is Key.Insert or Key.End or Key.Down or Key.Next or Key.Left or Key.Right or Key.Home or Key.Up or Key.Prior;

    /// <summary>Aufschrift für ein Kürzel; null für alles, was Text sein könnte.</summary>
    /// <param name="altGr">Rechte Alt-Taste: mit ihr schreibt man @, € und Klammern.</param>
    /// <param name="pad">Ziffer auf dem Ziffernblock, auch ohne Num-Lock.</param>
    internal static string? Name(ModifierKeys mods, Key key, bool altGr, bool pad)
    {
        if (key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.CapsLock or Key.NumLock or Key.Scroll or Key.ImeProcessed or Key.DeadCharProcessed) return null;
        var alone = key is Key.Escape or (>= Key.F1 and <= Key.F24);
        if (!alone)
        {
            if ((mods & ~ModifierKeys.Shift) == 0) return null;
            if (altGr && (mods & ModifierKeys.Windows) == 0) return null;
            if ((mods & ~ModifierKeys.Shift) == (ModifierKeys.Control | ModifierKeys.Alt) && Letter(key)) return null; // Strg+Alt schreibt dasselbe wie AltGr
            if ((mods & ~ModifierKeys.Shift) == ModifierKeys.Alt && pad) return null; // Zeichen über ihre Nummer
        }
        var name = key switch
        {
            Key.Left => "←", Key.Right => "→", Key.Up => "↑", Key.Down => "↓",
            Key.Space => L.T("Leertaste", "Space"), Key.Return => L.T("Eingabe", "Enter"), Key.Back => L.T("Rücktaste", "Backspace"), Key.Delete => L.T("Entf", "Del"), Key.Tab => "Tab", Key.Escape => "Esc",
            Key.Home => L.T("Pos1", "Home"), Key.End => L.T("Ende", "End"), Key.Apps => L.T("Menü", "Menu"),
            >= Key.NumPad0 and <= Key.NumPad9 => $"Num {(int)(key - Key.NumPad0)}",
            Key.Clear => "Num 5", Key.Decimal => L.T("Num ,", "Num ."), Key.Add => "Num +", Key.Subtract => "Num −", Key.Multiply => "Num ×", Key.Divide => "Num ÷",
            _ when Sign(key) is { } c => c,
            _ => null,
        };
        var all = Hotkeys.Show(Hotkeys.Format(mods, name == null ? key : Key.A));
        return name == null ? all : all[..^1] + name;
    }

    private static bool Letter(Key k) => k is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9) || Sign(k) != null;

    /// <summary>Taste mit einem Zeichen, so wie es auf dieser Tastatur steht: „+“ statt „OemPlus“.</summary>
    private static string? Sign(Key k)
    {
        if (!k.ToString().StartsWith("Oem")) return null;
        var c = (char)(MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(k), 2) & 0x7FFF);
        return c > ' ' ? char.ToUpper(c).ToString() : null;
    }

    public void Dispose()
    {
        _over = true;
        PostThreadMessage(_thread, 0x12 /* WM_QUIT */, 0, 0);
    }
}
