using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Capture;

/// <summary>Was ausgewählt wurde, in Pixeln des aufgenommenen Bildes.</summary>
public sealed record Picked(Int32Rect Rect, WindowInfo? Window, Outline[]? Parts = null);

public enum Pick { Region, Window, Element }

/// <summary>Eingefrorenes Bild über allen Bildschirmen: Bereich aufziehen oder Fenster anklicken.</summary>
public sealed class Overlay : Window
{
    private readonly OverlayView _view;
    private readonly Int32Rect _all;
    private Picked? _result;
    private bool _closing;
    private Elements? _elements;

    private Overlay(BitmapSource image, Int32Rect all, List<WindowInfo> windows, Pick mode, string? hint)
    {
        _all = all;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Brushes.Black;
        Title = "Gimbo Shot";
        Cursor = Cursors.Cross;
        _view = new OverlayView(image, all, windows) { Mode = mode, Hint = hint, Magnifier = App.Settings.Magnifier, Formats = Format.Read(App.Settings.Formats), Width = all.Width, Height = all.Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        Content = _view;
        SourceInitialized += (_, _) =>
        {
            var src = (HwndSource)PresentationSource.FromVisual(this)!;
            src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == 0x02E0 /* WM_DPICHANGED: das Fenster liegt über Bildschirmen mit verschiedener Skalierung */) handled = true;
                return 0;
            });
            Fit();
        };
        Loaded += (_, _) =>
        {
            Fit();
            Front();
            Track();
        };
        MouseMove += (_, _) => Track();
        MouseLeftButtonDown += (_, _) =>
        {
            Track();
            if (_view.Mode == Pick.Element)
            {
                // Mit Strg sammeln; ein Klick ohne Strg nimmt das Element dazu und ist fertig
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) _view.Mark();
                else Finish(click: true);
            }
            else if (_view.Mode == Pick.Window) Finish();
            else
            {
                _view.Press();
                CaptureMouse();
            }
        };
        MouseLeftButtonUp += (_, _) =>
        {
            Track();
            var here = IsMouseCaptured; // sonst kam der Druck noch vor der Auswahl
            ReleaseMouseCapture();
            if (_view.Mode != Pick.Region || !here) return;
            if (_view.Release()) Finish();
        };
        MouseRightButtonUp += (_, _) =>
        {
            if (_view.Dragging)
            {
                ReleaseMouseCapture();
                _view.Cancel();
            }
            else if (_view.Marked.Count > 0) _view.Unmark();
            else Stop();
        };
        KeyDown += OnKey;
        Closed += (_, _) => _elements?.Dispose();
        Deactivated += (_, _) =>
        {
            if (IsLoaded) Stop(); // Alt+Tab, Anmeldebildschirm: nicht unsichtbar im Weg liegen bleiben
        };
    }

    /// <summary>Windows verweigert den Vordergrund manchmal beim ersten Mal; ohne ihn kämen weder Esc noch die anderen Tasten an.</summary>
    private async void Front()
    {
        var h = new WindowInteropHelper(this).Handle;
        for (var i = 0; i < 10 && !_closing; i++)
        {
            if (i > 0)
            {
                await Task.Delay(40);
                if (_closing) return;
                Native.Nudge();
            }
            Activate();
            Focus();
            if (Native.GetForegroundWindow() == h) return;
        }
    }

    private void Fit()
    {
        var h = new WindowInteropHelper(this).Handle;
        Native.SetWindowPos(h, -1, _all.X, _all.Y, _all.Width, _all.Height, 0x0010 | 0x0040);
        var scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        _view.LayoutTransform = new ScaleTransform(1 / scale, 1 / scale);
    }

    private void Track()
    {
        var p = Native.Mouse;
        _view.MoveTo(p.X - _all.X, p.Y - _all.Y, Keyboard.IsKeyDown(Key.Space), (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        if (_view.Mode != Pick.Element) return;
        _elements ??= new(c => Dispatcher.BeginInvoke(() => _view.Show(c)), (win, r) => Dispatcher.BeginInvoke(() => _view.MarkAll(win, r)));
        _elements.Ask(_view.Target?.Handle ?? 0, p.X, p.Y);
    }

    private void Switch(Pick mode)
    {
        _view.Mode = mode;
        Track();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var step = (Keyboard.Modifiers & ModifierKeys.Control) != 0 ? 10 : 1;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: Stop(); break;
            case Key.Left: Nudge(-step, 0); break;
            case Key.Right: Nudge(step, 0); break;
            case Key.Up: Nudge(0, -step); break;
            case Key.Down: Nudge(0, step); break;
            case Key.Space when !e.IsRepeat && !_view.Dragging:
                Switch(_view.Mode == Pick.Region ? Pick.Window : _view.Mode == Pick.Window ? Pick.Element : Pick.Region);
                break;
            case Key.E when !_view.Dragging: Switch(Pick.Element); break;
            case Key.G when !_view.Dragging && _view.Mode == Pick.Region: _view.NextFormat((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1); break;
            case Key.A when _view.Raw is { } raw && _view.Target is { } win:
                var at = Native.Mouse;
                _view.Mark(only: true);
                _elements?.AskAlike(win.Handle, at.X, at.Y, raw);
                break;
            case Key.C when !_view.Dragging:
                var color = _view.ColorAt;
                Stop();
                CopyColor(color);
                break;
            case Key.PageDown: _view.Level++; break;
            case Key.PageUp: _view.Level--; break;
            case Key.M or Key.Z:
                App.Settings.Magnifier = _view.Magnifier = !_view.Magnifier;
                App.Settings.Save();
                break;
            case Key.F:
                var p = Native.Mouse;
                var m = Grab.MonitorAt(p.X, p.Y);
                Stop(new(new(m.X - _all.X, m.Y - _all.Y, m.Width, m.Height), null));
                break;
            case Key.Enter:
                if (_view.Mode != Pick.Region || _view.Dragging || _view.Format is { Exact: true }) Finish();
                else _view.Begin();
                break;
            default: e.Handled = false; break;
        }
    }

    /// <summary>Wartet, bis keine Auswahl mehr offen ist: ein Fenster, das sich davorlegt, bräche sie ab.</summary>
    public static async Task Gone()
    {
        while (Application.Current.Windows.OfType<Overlay>().Any()) await Task.Delay(150);
    }

    private static async void CopyColor(Color c)
    {
        var text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        try
        {
            await Output.Targets.SetClipboard(new DataObject(DataFormats.UnicodeText, text));
            var px = new[] { c.B, c.G, c.R, (byte)255 };
            Toast.Show(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, px, 4), text, L.T($"Farbe kopiert  ·  RGB {c.R}, {c.G}, {c.B}", $"Colour copied  ·  RGB {c.R}, {c.G}, {c.B}"), null);
        }
        catch (System.Runtime.InteropServices.ExternalException e)
        {
            App.Log(e);
            Toast.Show(null, L.T("Farbe nicht kopiert", "Colour not copied"), e.Message, null, error: true);
        }
    }

    private void Nudge(int dx, int dy)
    {
        var p = Native.Mouse;
        // Mit fester Größe läge die Maus oft weit neben dem Rahmen, und lange rührte sich nichts
        if (!Keyboard.IsKeyDown(Key.Space) && _view.Step(dx, dy) is var (x, y)) Native.SetCursorPos(x + _all.X, y + _all.Y);
        else Native.SetCursorPos(p.X + dx, p.Y + dy);
        Track();
    }

    private void Finish(bool click = false)
    {
        if (_view.Mode == Pick.Element)
        {
            if (click || _view.Marked.Count == 0) _view.Mark(only: true);
            if (_view.Marked.Count == 0) return;
            var parts = _view.Marked.ToArray();
            int l = parts.Min(p => p.Rect.X), t = parts.Min(p => p.Rect.Y);
            Stop(new(new(l, t, parts.Max(p => p.Rect.X + p.Rect.Width) - l, parts.Max(p => p.Rect.Y + p.Rect.Height) - t), _view.Target, parts));
            return;
        }
        var r = _view.Selection;
        if (r is { Width: > 0, Height: > 0 }) Stop(new(r, _view.Mode == Pick.Window && _view.Level == 0 ? _view.Target : null));
    }

    private void Stop(Picked? result = null)
    {
        if (_closing) return;
        _closing = true;
        _result = result;
        Close();
    }

    public static Task<Picked?> Ask(BitmapSource image, Int32Rect all, List<WindowInfo> windows, Pick mode = Pick.Region, string? hint = null)
    {
        var done = new TaskCompletionSource<Picked?>();
        var o = new Overlay(image, all, windows, mode, hint);
        o.Closed += (_, _) => done.TrySetResult(o._result);
        o.Show();
        return done.Task;
    }
}

/// <summary>Zeichnet Bild, Abdunklung, Auswahl, Fadenkreuz und Lupe. Eine Einheit = ein Pixel.</summary>
public sealed class OverlayView : Grid
{
    private readonly BitmapSource _image;
    private readonly Int32Rect _all;
    private readonly List<WindowInfo> _windows;
    private readonly Layer _layer;
    private int _x, _y, _sx, _sy, _level;
    private int _mx, _my; // die Maus selbst; _x und _y folgen dem Seitenverhältnis
    private int _held = -1;
    private bool _magnifier;
    private Pick _mode;
    private Chain? _chain;
    private readonly Dictionary<Int32Rect, Outline> _outlines = [];

    public OverlayView(BitmapSource image, Int32Rect all, List<WindowInfo> windows)
    {
        _image = image;
        _all = all;
        _windows = windows;
        var img = new Image { Source = image, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        Children.Add(img);
        Children.Add(_layer = new Layer(this));
    }

    public string? Hint { get; init; }

    // ---- Feste Größe

    public IReadOnlyList<Format> Formats { get; init; } = [];

    /// <summary>Für Bilder: so groß soll der Bildschirm sein.</summary>
    internal Int32Rect? Screen { get; init; }
    private Int32Rect Here => Screen ?? Grab.MonitorAt(_x + _all.X, _y + _all.Y);

    /// <summary>null heißt frei.</summary>
    public Format? Format { get; private set; }
    /// <summary>Feld unter der Maus: 0 ist „Frei“, sonst die Größe davor; -1 daneben.</summary>
    public int Chip { get; private set; } = -1;
    /// <summary>Seit dem Drücken wurde wirklich gezogen.</summary>
    public bool Drawn => Dragging && (Math.Abs(_x - _sx) > 2 || Math.Abs(_y - _sy) > 2);

    /// <summary>Maus gedrückt: ein Feld merken oder den Bereich beginnen.</summary>
    public void Press()
    {
        _held = Chip;
        if (Format is not { Exact: true }) Begin();
    }

    /// <summary>Maus losgelassen.</summary>
    /// <returns>Die Auswahl gilt und wird aufgenommen.</returns>
    public bool Release()
    {
        var held = _held;
        _held = -1;
        if (held >= 0 && !Drawn)
        {
            Cancel();
            if (Chip == held) Choose(held); // sonst daneben losgelassen: wie bei jedem Knopf nichts
            return false;
        }
        if (Format is { Exact: true }) return Chip < 0;
        if (!Dragging) return false;
        if (Selection is { Width: > 2, Height: > 2 }) return true;
        Cancel(); // nur ein Klick: weiter aussuchen
        return false;
    }

    /// <summary>Wohin die Maus muss, damit der Rahmen einen Schritt weiterrückt.</summary>
    public (int X, int Y) Step(int dx, int dy)
    {
        if (_mode == Pick.Region && Format is { Exact: true } f && Fixed(f) is var r && r.Width == f.W && r.Height == f.H) return (r.X + f.W / 2 + dx, r.Y + f.H / 2 + dy);
        if (!Dragging || Format is not { Exact: false } k) return (_mx + dx, _my + dy);
        var q = (double)k.W / k.H;
        int left = _x < _sx ? -1 : 1, up = _y < _sy ? -1 : 1, w = Math.Abs(_x - _sx) + 1, h = Math.Abs(_y - _sy) + 1;
        // Über den Anfang hinaus geht es auf der anderen Seite weiter
        static void Grow(ref int size, ref int side, int by, int least)
        {
            if (size < least) least = 1; // steht noch auf dem Anfang
            size += by * side;
            if (size < least) (size, side) = (2 * least - size, -side);
        }
        var (leastW, leastH) = k.Fit(1, 1, int.MaxValue, int.MaxValue); // kleiner wird 16:9 nicht als 2 × 1
        if (dx != 0)
        {
            Grow(ref w, ref left, dx, leastW);
            h = Math.Max(1, (int)(w / q));
        }
        else
        {
            Grow(ref h, ref up, dy, leastH);
            w = Math.Max(1, (int)(h * q));
        }
        return (_sx + left * (w - 1), _sy + up * (h - 1));
    }

    public void Choose(int chip)
    {
        Format = chip > 0 && chip <= Formats.Count ? Formats[chip - 1] : null;
        _layer.InvalidateVisual();
    }

    public void NextFormat(int by)
    {
        var now = Format == null ? 0 : Formats.ToList().IndexOf(Format) + 1;
        Choose((now + by + Formats.Count + 1) % (Formats.Count + 1));
    }

    private readonly List<Rect> _chips = [];

    /// <summary>Der feste Rahmen hängt mittig an der Maus und bleibt auf ihrem Bildschirm, wenn er dort hineinpasst.</summary>
    private Int32Rect Fixed(Format f)
    {
        var m = Here;
        var room = m.Width >= f.W && m.Height >= f.H ? new Int32Rect(m.X - _all.X, m.Y - _all.Y, m.Width, m.Height) : new(0, 0, _all.Width, _all.Height);
        int x = Math.Max(room.X, Math.Min(_x - f.W / 2, room.X + room.Width - f.W)), y = Math.Max(room.Y, Math.Min(_y - f.H / 2, room.Y + room.Height - f.H));
        return Grab.Intersect(new(x, y, f.W, f.H), new(0, 0, _all.Width, _all.Height));
    }
    public bool Dragging { get; private set; }
    public WindowInfo? Target { get; private set; }

    public bool Magnifier { get => _magnifier; set { _magnifier = value; _layer.InvalidateVisual(); } }

    public Pick Mode { get => _mode; set { _mode = value; _level = 0; _chain = null; Marked.Clear(); _marks = null; _layer.InvalidateVisual(); } }

    // ---- Elemente

    /// <summary>Mit Strg gesammelte Elemente.</summary>
    public List<Outline> Marked { get; } = [];

    // Umrisse der gesammelten Elemente und die Fläche ringsum: bei hunderten zu teuer, um sie bei jeder Mausbewegung neu zu rechnen
    private (Geometry All, Geometry Around)? _marks;

    private (Geometry All, Geometry Around) Marks()
    {
        if (_marks is { } known) return known;
        var all = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var p in Marked) all.Children.Add(p.Shape());
        Geometry rest = new RectangleGeometry(new(0, 0, _all.Width, _all.Height));
        if (Marked.Count > 0) rest = Geometry.Combine(rest, all, GeometryCombineMode.Exclude, null);
        all.Freeze();
        rest.Freeze();
        _marks = (all, rest);
        return (all, rest);
    }

    /// <summary>Was Windows unter der Maus gefunden hat. Kommt etwas später als die Maus, darum gilt es nur, solange sie noch darauf steht.</summary>
    public void Show(Chain c)
    {
        if (_mode != Pick.Element) return;
        if (_chain is { } old && old.Rects.SequenceEqual(c.Rects)) return;
        _level = 0;
        _chain = c;
        _layer.InvalidateVisual();
    }

    /// <summary>Element unter der Maus; ohne Auskunft des Programms das Fenster oder ein Teil davon.</summary>
    public Outline? Element
    {
        get
        {
            if (_mode != Pick.Element) return null;
            if (Raw is { } raw) return OutlineOf(raw);
            if (Target is null) return null;
            return OutlineOf(Parts() is { Length: > 0 } p ? p[^1] : Target.Rect);
        }
    }

    /// <summary>Das Element unter der Maus so, wie Windows es meldet, in Bildschirmpixeln.</summary>
    public Int32Rect? Raw =>
        _mode == Pick.Element && _chain is { Rects.Length: > 0 } c && c.Rects[Math.Clamp(c.Start + _level, 0, c.Rects.Length - 1)] is var r && Inside(r, _x + _all.X, _y + _all.Y) ? r : null;

    private Outline? OutlineOf(Int32Rect r)
    {
        if (!_outlines.TryGetValue(r, out var o)) _outlines[r] = o = Outline.Of(_image, new(r.X - _all.X, r.Y - _all.Y, r.Width, r.Height));
        return o.Rect.Width > 0 ? o : null;
    }

    /// <summary>Gleichartige dazunehmen; was ein anderes Fenster verdeckt, bleibt weg.</summary>
    /// <param name="window">Fenster, in dem gesucht wurde; die Maus kann inzwischen über einem anderen stehen.</param>
    public void MarkAll(IntPtr window, Int32Rect[] rects)
    {
        if (_mode != Pick.Element) return;
        foreach (var r in rects)
        {
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            if (_windows.FirstOrDefault(w => Inside(w.Rect, cx, cy)) is { } top && top.Handle != window) continue;
            if (OutlineOf(r) is { } o && !Marked.Contains(o)) Marked.Add(o);
        }
        _marks = null;
        _layer.InvalidateVisual();
    }

    public Color ColorAt
    {
        get
        {
            var px = new byte[4];
            new CroppedBitmap(_image, new(_x, _y, 1, 1)).CopyPixels(px, 4, 0);
            return Color.FromRgb(px[2], px[1], px[0]);
        }
    }

    /// <summary>Abstände in Pixeln zwischen zwei Elementen; liegt eines im anderen, zu allen vier Kanten.</summary>
    public static List<(Point From, Point To, int Px)> Gaps(Int32Rect a, Int32Rect b)
    {
        var list = new List<(Point, Point, int)>();
        int ar = a.X + a.Width, ab = a.Y + a.Height, br = b.X + b.Width, bb = b.Y + b.Height;
        // Auf Höhe der gemeinsamen Strecke messen, sonst in der Mitte zwischen beiden
        double midY = (Math.Max(a.Y, b.Y) + Math.Min(ab, bb)) / 2.0, midX = (Math.Max(a.X, b.X) + Math.Min(ar, br)) / 2.0;
        void H(int from, int to) => list.Add((new(from, midY), new(to, midY), to - from));
        void V(int from, int to) => list.Add((new(midX, from), new(midX, to), to - from));
        if (ar <= b.X) H(ar, b.X);
        else if (br <= a.X) H(br, a.X);
        if (ab <= b.Y) V(ab, b.Y);
        else if (bb <= a.Y) V(bb, a.Y);
        if (list.Count > 0) return list;
        var (o, i) = (long)a.Width * a.Height >= (long)b.Width * b.Height ? (a, b) : (b, a);
        int or = o.X + o.Width, ob = o.Y + o.Height, ir = i.X + i.Width, ib = i.Y + i.Height;
        if (i.X < o.X || i.Y < o.Y || ir > or || ib > ob || o.Equals(i)) return list; // überlappen nur teilweise
        H(o.X, i.X);
        H(ir, or);
        V(o.Y, i.Y);
        V(ib, ob);
        return list;
    }

    /// <summary>Element dazunehmen oder wieder weglassen; „only“ lässt nie etwas weg.</summary>
    public void Mark(bool only = false)
    {
        if (Element is not { } e) return;
        if (!Marked.Contains(e)) Marked.Add(e);
        else if (!only) Marked.Remove(e);
        _marks = null;
        _layer.InvalidateVisual();
    }

    public void Unmark()
    {
        Marked.Clear();
        _marks = null;
        _layer.InvalidateVisual();
    }

    /// <summary>0 = ganzes Fenster, höher = Teile davon unter der Maus, vom größten zum kleinsten.</summary>
    public int Level { get => _level; set
    {
        // Elemente: vom vorgeschlagenen aus nach außen (kleiner als 0) und innen
        _level = _mode != Pick.Element ? Math.Clamp(value, 0, Parts().Length) : _chain is { Rects.Length: > 0 } c ? Math.Clamp(value, -c.Start, c.Rects.Length - 1 - c.Start) : 0;
        _layer.InvalidateVisual(); } }

    private Int32Rect[] Parts() => Target is null ? [] :
        [.. Target.Parts.Where(r => Inside(r, _x + _all.X, _y + _all.Y)).OrderByDescending(r => (long)r.Width * r.Height)];

    private static bool Inside(Int32Rect r, int x, int y) => x >= r.X && y >= r.Y && x < r.X + r.Width && y < r.Y + r.Height;

    public Int32Rect Selection
    {
        get
        {
            var full = new Int32Rect(0, 0, _all.Width, _all.Height);
            if (_mode == Pick.Element) return Element?.Rect ?? default;
            if (_mode == Pick.Region && Format is { Exact: true } f) return Chip >= 0 ? default : Fixed(f);
            if (_mode == Pick.Region)
                return Dragging ? Grab.Intersect(new(Math.Min(_sx, _x), Math.Min(_sy, _y), Math.Abs(_x - _sx) + 1, Math.Abs(_y - _sy) + 1), full) : default;
            var parts = Parts();
            var r = Target is null ? default : _level == 0 || parts.Length == 0 ? Target.Rect : parts[Math.Min(_level, parts.Length) - 1];
            return Grab.Intersect(new(r.X - _all.X, r.Y - _all.Y, r.Width, r.Height), full);
        }
    }

    public void Begin()
    {
        _sx = _x;
        _sy = _y;
        Dragging = true;
        _layer.InvalidateVisual();
    }

    public void Cancel()
    {
        Dragging = false;
        _layer.InvalidateVisual();
    }

    public void MoveTo(int x, int y, bool shift, bool square)
    {
        x = Math.Clamp(x, 0, _all.Width - 1);
        y = Math.Clamp(y, 0, _all.Height - 1);
        int byX = x - _mx, byY = y - _my;
        (_mx, _my) = (x, y);
        if (Dragging && shift) // Leertaste beim Ziehen: den ganzen Bereich verschieben
        {
            if (Format != null || square || _x != x - byX || _y != y - byY)
            {
                // Mit Seitenverhältnis bleibt er ganz im Bild, abgeschnitten stimmte es nicht mehr
                byX = Math.Clamp(byX, Math.Min(0, -Math.Min(_sx, _x)), Math.Max(0, _all.Width - 1 - Math.Max(_sx, _x)));
                byY = Math.Clamp(byY, Math.Min(0, -Math.Min(_sy, _y)), Math.Max(0, _all.Height - 1 - Math.Max(_sy, _y)));
            }
            // Sonst darf der Anfang über den Rand hinaus: so kommt beim Zurückschieben die ganze Größe wieder
            _sx += byX;
            _sy += byY;
            x = Math.Clamp(_x + byX, 0, _all.Width - 1);
            y = Math.Clamp(_y + byY, 0, _all.Height - 1);
        }
        else if (Dragging && Format is { Exact: false } f)
        {
            var (w, h) = f.Fit(Math.Abs(x - _sx) + 1, Math.Abs(y - _sy) + 1, x < _sx ? _sx + 1 : _all.Width - _sx, y < _sy ? _sy + 1 : _all.Height - _sy);
            x = Math.Clamp(_sx + (x < _sx ? 1 - w : w - 1), 0, _all.Width - 1);
            y = Math.Clamp(_sy + (y < _sy ? 1 - h : h - 1), 0, _all.Height - 1);
        }
        else if (Dragging && square)
        {
            // Nur so weit, wie auf beiden Seiten Platz ist: sonst läge die Ecke außerhalb des Bildes
            var d = Math.Min(Math.Max(Math.Abs(x - _sx), Math.Abs(y - _sy)), Math.Max(0, Math.Min(x < _sx ? _sx : _all.Width - 1 - _sx, y < _sy ? _sy : _all.Height - 1 - _sy)));
            x = Math.Clamp(_sx + (x < _sx ? -d : d), 0, _all.Width - 1);
            y = Math.Clamp(_sy + (y < _sy ? -d : d), 0, _all.Height - 1);
        }
        _x = x;
        _y = y;
        Target = _windows.FirstOrDefault(w => Inside(w.Rect, x + _all.X, y + _all.Y));
        if (!Dragging) Chip = _mode == Pick.Region ? _chips.FindIndex(c => c.Contains(x, y)) : -1;
        _layer.InvalidateVisual();
    }

    private sealed class Layer(OverlayView v) : FrameworkElement
    {
        private static readonly Brush Dim = Frozen(Color.FromArgb(0x73, 0, 0, 0)), Panel = Frozen(Color.FromArgb(0xE6, 0x1C, 0x1C, 0x20)),
            Accent = Frozen(Color.FromRgb(0xF0, 0xA0, 0x70)), Cross = Frozen(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), CrossDark = Frozen(Color.FromArgb(0x70, 0, 0, 0));

        private static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = v._all.Width, h = v._all.Height, s = Grab.ScaleAt(v._x + v._all.X, v._y + v._all.Y);
            var sel = v.Selection;
            if (v._mode == Pick.Element) Parts(dc, s);
            else if (sel.Width == 0) dc.DrawRectangle(Dim, null, new(0, 0, w, h));
            else
            {
                double l = sel.X, t = sel.Y, r = l + sel.Width, b = t + sel.Height;
                dc.DrawRectangle(Dim, null, new(0, 0, w, t));
                dc.DrawRectangle(Dim, null, new(0, b, w, h - b));
                dc.DrawRectangle(Dim, null, new(0, t, l, b - t));
                dc.DrawRectangle(Dim, null, new(r, t, w - r, b - t));
                var line = Math.Max(1, Math.Round(1.5 * s));
                dc.DrawRectangle(null, new Pen(Accent, line), new(l - line / 2, t - line / 2, sel.Width + line, sel.Height + line));
                Label(dc, $"{sel.Width} × {sel.Height}" + (v._mode == Pick.Region && v.Format is { Exact: false } f ? "  ·  " + f.Name : ""), l, t, b, s);
            }
            if (v._mode == Pick.Region && (v.Chip < 0 || v.Drawn))
            {
                dc.DrawRectangle(CrossDark, null, new(0, v._y + 1, w, 1));
                dc.DrawRectangle(CrossDark, null, new(v._x + 1, 0, 1, h));
                dc.DrawRectangle(Cross, null, new(0, v._y, w, 1));
                dc.DrawRectangle(Cross, null, new(v._x, 0, 1, h));
                if (v._magnifier) Lens(dc, s);
            }
            var below = 0.0;
            if (v._mode != Pick.Region || v.Dragging || v.Formats.Count == 0) v._chips.Clear();
            else below = Chips(dc, s);
            if (!v.Dragging) Help(dc, s, below);
        }

        private static readonly Brush Chosen = Frozen(Color.FromArgb(0x30, 0xF0, 0xA0, 0x70));

        /// <summary>Alles abdunkeln außer den gesammelten Elementen und dem unter der Maus, mit ihrer echten Rundung.</summary>
        private void Parts(DrawingContext dc, double s)
        {
            var hover = v.Element;
            var (marks, rest) = v.Marks();
            dc.DrawGeometry(Dim, null, hover == null || v.Marked.Contains(hover) ? rest : new CombinedGeometry(GeometryCombineMode.Exclude, rest, hover.Shape()));
            var pen = new Pen(Accent, Math.Max(1, Math.Round(1.5 * s)));
            if (v.Marked.Count > 0) dc.DrawGeometry(Chosen, pen, marks);
            if (hover == null) return;
            if (!v.Marked.Contains(hover)) dc.DrawGeometry(null, new Pen(Accent, pen.Thickness) { DashStyle = v.Marked.Count > 0 ? DashStyles.Dash : DashStyles.Solid }, hover.Shape());
            Label(dc, $"{hover.Rect.Width} × {hover.Rect.Height}", hover.Rect.X, hover.Rect.Y, hover.Rect.Y + hover.Rect.Height, s);
            if (v.Marked.Count == 0 || v.Marked[^1].Equals(hover)) return;
            foreach (var (from, to, px) in Gaps(v.Marked[^1].Rect, hover.Rect))
            {
                if (px == 0) continue;
                dc.DrawLine(new Pen(Brushes.White, Math.Max(1, Math.Round(s))), from, to);
                var f = Text($"{px}", 12 * s, Brushes.Black);
                var c = from + (to - from) / 2;
                dc.DrawRoundedRectangle(Accent, null, new(c.X - f.Width / 2 - 5 * s, c.Y - f.Height / 2 - 1 * s, f.Width + 10 * s, f.Height + 2 * s), 5 * s, 5 * s);
                dc.DrawText(f, new(c.X - f.Width / 2, c.Y - f.Height / 2));
            }
        }

        private FormattedText Text(string t, double size, Brush b, FontWeight? weight = null) =>
            new(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight ?? FontWeights.SemiBold, FontStretches.Normal), size, b, 1);

        private void Label(DrawingContext dc, string t, double l, double top, double bottom, double s)
        {
            var f = Text(t, 13 * s, Brushes.White);
            double bw = f.Width + 16 * s, bh = f.Height + 6 * s, y = top - bh - 6 * s;
            if (y < 0) y = Math.Min(bottom + 6 * s, v._all.Height - bh);
            var x = Math.Min(l, v._all.Width - bw);
            dc.DrawRoundedRectangle(Panel, null, new(x, y, bw, bh), 6 * s, 6 * s);
            dc.DrawText(f, new(x + 8 * s, y + 3 * s));
        }

        private void Lens(DrawingContext dc, double s)
        {
            const int n = 21; // gezeigte Pixel je Richtung, ungerade: der mittlere ist der unter der Maus
            double cell = Math.Round(7 * s), size = cell * n, gap = 24 * s;
            var m = v.Here;
            double x = v._x + gap, y = v._y + gap, foot = 26 * s;
            if (x + size > m.X - v._all.X + m.Width) x = v._x - gap - size;
            if (y + size + foot > m.Y - v._all.Y + m.Height) y = v._y - gap - size - foot;
            var box = new Rect(x, y, size, size + foot);
            dc.DrawRoundedRectangle(Panel, null, box, 10 * s, 10 * s);
            dc.PushClip(new RectangleGeometry(box, 10 * s, 10 * s));
            var src = Grab.Intersect(new(v._x - n / 2, v._y - n / 2, n, n), new(0, 0, v._all.Width, v._all.Height));
            var part = new CroppedBitmap(v._image, src);
            var g = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.NearestNeighbor);
            g.Children.Add(new ImageDrawing(part, new(x + (src.X - v._x + n / 2) * cell, y + (src.Y - v._y + n / 2) * cell, src.Width * cell, src.Height * cell)));
            dc.DrawDrawing(g);
            double cx = x + n / 2 * cell, cy = y + n / 2 * cell;
            dc.DrawRectangle(CrossDark, null, new(x, cy + cell / 2 - 1, size, 2));
            dc.DrawRectangle(CrossDark, null, new(cx + cell / 2 - 1, y, 2, size));
            dc.DrawRectangle(null, new Pen(Accent, 2), new(cx, cy, cell, cell));
            var color = v.ColorAt;
            dc.DrawRoundedRectangle(new SolidColorBrush(color), new Pen(Cross, 1), new(x + 9 * s, y + size + 7 * s, 12 * s, 12 * s), 3 * s, 3 * s);
            dc.DrawText(Text($"#{color.R:X2}{color.G:X2}{color.B:X2}", 11 * s, Brushes.White), new(x + 27 * s, y + size + 5 * s));
            var pos = Text($"{v._x + v._all.X}, {v._y + v._all.Y}", 11 * s, Cross, FontWeights.Normal);
            dc.DrawText(pos, new(x + size - pos.Width - 9 * s, y + size + 5 * s));
            dc.Pop();
            dc.DrawRoundedRectangle(null, new Pen(Cross, 1), box, 10 * s, 10 * s);
        }

        /// <summary>Feste Größen zum Anklicken. Sie weichen nicht aus; zieht man über ihnen auf, verschwinden sie.</summary>
        /// <returns>So viel tiefer beginnt die Tastenhilfe.</returns>
        private double Chips(DrawingContext dc, double s)
        {
            v._chips.Clear();
            var m = v.Here;
            var names = v.Formats.Select(f => f.Name).Prepend(L.T("Frei", "Free")).ToList();
            var now = v.Format == null ? 0 : v.Formats.ToList().IndexOf(v.Format) + 1;
            var text = names.Select((n, i) => Text(n, 12.5 * s, i == now ? Brushes.Black : Brushes.White)).ToList();
            double gap = 4 * s, h = text[0].Height + 9 * s, y = m.Y - v._all.Y + 14 * s, below = 40 * s;
            for (int from = 0, to; from < text.Count; from = to)
            {
                // So viele, wie nebeneinander auf den Bildschirm passen
                var w = gap;
                for (to = from; to < text.Count && (to == from || w + text[to].Width + 20 * s + gap <= m.Width - 16 * s); to++) w += text[to].Width + 20 * s + gap;
                var x = m.X - v._all.X + (m.Width - w) / 2;
                dc.DrawRoundedRectangle(Panel, null, new(x, y, w, h + 2 * gap), 9 * s, 9 * s);
                x += gap;
                for (var i = from; i < to; i++)
                {
                    var r = new Rect(x, y + gap, text[i].Width + 20 * s, h);
                    if (i == now) dc.DrawRoundedRectangle(Accent, null, r, 6 * s, 6 * s);
                    else if (i == v.Chip) dc.DrawRoundedRectangle(Chosen, null, r, 6 * s, 6 * s);
                    dc.DrawText(text[i], new(r.X + 10 * s, r.Y + 4 * s));
                    v._chips.Add(r);
                    x = r.Right + gap;
                }
                if (from > 0) below += h + 2 * gap + 6 * s;
                y += h + 2 * gap + 6 * s;
            }
            return below;
        }

        /// <summary>Kurze Tastenhilfe oben auf dem Bildschirm mit der Maus; weicht aus, wenn die Maus dort ist.</summary>
        private void Help(DrawingContext dc, double s, double below)
        {
            var m = v.Here;
            var t = v._mode == Pick.Element
                ? v.Marked.Count > 0
                    ? L.T($"{v.Marked.Count} gewählt  ·  Strg+Klick: mehr oder weniger  ·  A: alle gleichartigen  ·  Enter: fertig  ·  Rechtsklick: neu", $"{v.Marked.Count} selected  ·  Ctrl+click: add or remove  ·  A: all alike  ·  Enter: done  ·  Right-click: clear")
                    : L.T("Element anklicken  ·  Strg+Klick: mehrere  ·  A: alle gleichartigen  ·  Bild auf/ab: größer, kleiner  ·  Leertaste: Bereich  ·  Esc", "Click an element  ·  Ctrl+click: several  ·  A: all alike  ·  Page up/down: larger, smaller  ·  Space: region  ·  Esc")
                : v._mode == Pick.Window
                ? L.T("Fenster anklicken  ·  Bild ab/auf: Teile davon  ·  Leertaste: Elemente  ·  F: Bildschirm  ·  Esc", "Click a window  ·  Page down/up: parts of it  ·  Space: elements  ·  F: screen  ·  Esc")
                : (v.Format is { Exact: true } ? L.T("Rahmen anklicken", "Click to take the frame") : L.T("Bereich aufziehen", "Drag a region"))
                    + (v.Formats.Count > 0 ? L.T("  ·  G: feste Größe", "  ·  G: fixed size") : "")
                    + L.T("  ·  Leertaste: Fenster  ·  E: Elemente  ·  F: Bildschirm  ·  M: Lupe  ·  C: Farbe  ·  Esc", "  ·  Space: window  ·  E: elements  ·  F: screen  ·  M: magnifier  ·  C: colour  ·  Esc");
            var f = Text(v.Hint is null ? t : v.Hint + "  ·  " + t, 12.5 * s, Brushes.White);
            f.MaxTextWidth = Math.Max(200, m.Width - 80 * s);
            double bw = f.Width + 28 * s, bh = f.Height + 14 * s, x = m.X - v._all.X + (m.Width - bw) / 2, y = m.Y - v._all.Y + 24 * s + below;
            if (v._y < y + bh + 40 * s) y = m.Y - v._all.Y + m.Height - bh - 72 * s;
            dc.DrawRoundedRectangle(Panel, null, new(x, y, bw, bh), bh / 2, bh / 2);
            dc.DrawText(f, new(x + 14 * s, y + 7 * s));
        }
    }
}
