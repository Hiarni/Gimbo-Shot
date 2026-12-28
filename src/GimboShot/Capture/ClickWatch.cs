using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace GimboShot.Capture;

/// <summary>Ein Klick samt Bild von unmittelbar davor. Name und Art beschreiben, was getroffen wurde.</summary>
public sealed record Click(BitmapSource Image, Point At, bool Right, string Name, string Kind);

/// <summary>
/// Meldet Mausklicks in anderen Programmen und nimmt das Fenster auf, bevor der Klick dort ankommt: sonst wäre das Menü oder der Dialog schon zu.
/// Tastatureingaben werden nie mitgelesen.
/// </summary>
public sealed class ClickWatch : IDisposable
{
    private delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInfo { public Native.POINT At; public uint Data, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message { public IntPtr Window; public uint Id; public IntPtr W, L; public uint Time; public Native.POINT At; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern int GetMessage(out Message m, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint id, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint which);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();

    private readonly Action<Click> _click;
    private readonly Action _twice;
    private readonly bool _screen;
    private readonly HookProc _proc; // muss leben, solange Windows ihn aufruft
    private readonly ManualResetEventSlim _ready = new();
    private uint _thread;
    private bool _slow;
    private IntPtr _hook;
    private (int X, int Y, uint Time, bool Right) _last;

    public volatile bool Paused;

    /// <param name="screen">Ganzen Bildschirm statt nur das Fenster aufnehmen.</param>
    /// <param name="twice">Der letzte Klick war der erste eines Doppelklicks.</param>
    public ClickWatch(bool screen, Action<Click> click, Action twice)
    {
        (_screen, _click, _twice) = (screen, click, twice);
        _proc = Hook;
        var error = 0;
        // Eigener Thread mit eigener Nachrichtenschleife: hängt die Oberfläche kurz, ruckelt die Maus nicht
        new Thread(() =>
        {
            _thread = GetCurrentThreadId();
            _hook = SetWindowsHookEx(14 /* WH_MOUSE_LL */, _proc, 0, 0);
            if (_hook == 0) error = Marshal.GetLastWin32Error();
            _ready.Set();
            if (_hook == 0) return;
            while (GetMessage(out _, 0, 0, 0) > 0)
            {
                if (!_slow) continue;
                // Zu langsame Beobachter wirft Windows ohne Meldung hinaus: vorsorglich neu anmelden
                _slow = false;
                UnhookWindowsHookEx(_hook);
                _hook = SetWindowsHookEx(14, _proc, 0, 0);
                if (_hook == 0) App.Log(new System.ComponentModel.Win32Exception());
            }
            UnhookWindowsHookEx(_hook);
        }) { IsBackground = true, Name = "Klicks", Priority = ThreadPriority.AboveNormal }.Start();
        _ready.Wait();
        if (_hook == 0) throw new System.ComponentModel.Win32Exception(error);
    }

    private IntPtr Hook(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && !Paused && w is 0x201 or 0x204 /* linke oder rechte Taste gedrückt */)
            try
            {
                var m = Marshal.PtrToStructure<MouseInfo>(l);
                Seen(m.At, m.Time, w == 0x204);
            }
            catch (Exception e)
            {
                _last = default; // ohne Bild kein erster Klick eines Doppelklicks
                App.Log(e); // nie eine Ausnahme bis zu Windows durchlassen
            }
        return CallNextHookEx(_hook, code, w, l);
    }

    private void Seen(Native.POINT p, uint time, bool right)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var window = GetAncestor(WindowFromPoint(p), 2);
        GetWindowThreadProcessId(window, out var process);
        if (window == 0 || process == Environment.ProcessId) return;
        var twice = !right && !_last.Right && _last.Time != 0 && time - _last.Time <= GetDoubleClickTime() && Math.Abs(p.X - _last.X) <= 4 && Math.Abs(p.Y - _last.Y) <= 4;
        _last = twice ? default : (p.X, p.Y, time, right);
        if (twice)
        {
            _twice();
            return;
        }
        // Während der Klick hier wartet, antwortet das andere Programm noch. Windows gibt dafür höchstens 300 ms
        var asked = Task.Run(() => Describe(p));
        var area = _screen ? Grab.MonitorAt(p.X, p.Y) : Area(window, p);
        var image = Grab.Pixels(area, false);
        var (name, kind) = asked.Wait((int)Math.Clamp(220 - clock.ElapsedMilliseconds, 0, 120)) ? asked.Result : ("", "");
        _click(new(image, new(p.X - area.X, p.Y - area.Y), right, name, kind));
        if (clock.ElapsedMilliseconds < 280) return;
        _slow = true;
        PostThreadMessage(_thread, 0x400, 0, 0);
    }

    private static string TypeOf(IntPtr window)
    {
        var s = new System.Text.StringBuilder(64);
        Native.GetClassName(window, s, s.Capacity);
        return s.ToString();
    }

    /// <summary>Taskleiste und Desktop laufen im selben Prozess wie die Ordnerfenster, gehören aber nicht dazu.</summary>
    private static bool Shell(string type) => type is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW";

    internal static bool IsMenu(int style, string type) => (style & int.MinValue) != 0 && (style & 0xC00000) != 0xC00000 && !Shell(type); // WS_POPUP ohne WS_CAPTION

    /// <summary>Bei einem aufgeklappten Menü gehört das Fenster dahinter mit aufs Bild.</summary>
    private static Int32Rect Area(IntPtr window, Native.POINT p)
    {
        var all = Grab.Everything;
        var own = Grab.Describe(window)?.Rect ?? Grab.MonitorAt(p.X, p.Y);
        var front = Native.GetForegroundWindow();
        GetWindowThreadProcessId(front, out var a);
        GetWindowThreadProcessId(window, out var b);
        if (front != window && a == b && IsMenu(Native.GetWindowLong(window, -16), TypeOf(window)) && !Shell(TypeOf(front)) && Grab.Describe(front) is { } f)
        {
            int x = Math.Min(own.X, f.Rect.X), y = Math.Min(own.Y, f.Rect.Y);
            own = new(x, y, Math.Max(own.X + own.Width, f.Rect.X + f.Rect.Width) - x, Math.Max(own.Y + own.Height, f.Rect.Y + f.Rect.Height) - y);
        }
        own = Grab.Intersect(own, all);
        return own.Width > 0 ? own : Grab.MonitorAt(p.X, p.Y);
    }

    private static (string, string) Describe(Native.POINT p)
    {
        try
        {
            var e = AutomationElement.FromPoint(new(p.X, p.Y));
            for (var i = 0; i < 3 && e != null; i++)
            {
                var type = e.Current.ControlType;
                var kind = type == ControlType.Button || type == ControlType.SplitButton ? "button" : type == ControlType.MenuItem ? "menu" : type == ControlType.Edit || type == ControlType.ComboBox ? "field"
                    : type == ControlType.Hyperlink ? "link" : type == ControlType.TabItem ? "tab" : type == ControlType.CheckBox || type == ControlType.RadioButton ? "check" : type == ControlType.ListItem || type == ControlType.TreeItem ? "item" : "";
                // Die Aufschrift liegt oft als eigener Text im Knopf
                if (kind.Length > 0) return (e.Current.Name ?? "", kind);
                e = TreeWalker.ControlViewWalker.GetParent(e);
            }
        }
        catch (Exception x) when (x is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException or ArgumentException or UnauthorizedAccessException)
        {
        }
        return ("", "");
    }

    public void Dispose()
    {
        Paused = true;
        PostThreadMessage(_thread, 0x12 /* WM_QUIT */, 0, 0);
    }
}
