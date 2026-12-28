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
        _view = new OverlayView(image, all, windows) { Mode = mode, Hint = hint, Magnifier = App.Settings.Magnifier, Width = all.Width, Height = all.Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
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
            Activate();
            Focus();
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
                _view.Begin();
                CaptureMouse();
            }
        };
        MouseLeftButtonUp += (_, _) =>
        {
            Track();
            ReleaseMouseCapture();
            if (_view.Mode != Pick.Region || !_view.Dragging) return;
            if (_view.Selection is { Width: > 2, Height: > 2 }) Finish();
            else _view.Cancel(); // nur ein Klick: weiter aussuchen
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
        _elements ??= new(c => Dispatcher.BeginInvoke(() => _view.Show(c)));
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
                if (_view.Mode != Pick.Region || _view.Dragging) Finish();
                else _view.Begin();
                break;
            default: e.Handled = false; break;
        }
    }

    private void Nudge(int dx, int dy)
    {
        var p = Native.Mouse;
        Native.SetCursorPos(p.X + dx, p.Y + dy);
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
    public bool Dragging { get; private set; }
    public WindowInfo? Target { get; private set; }

    public bool Magnifier { get => _magnifier; set { _magnifier = value; _layer.InvalidateVisual(); } }

    public Pick Mode { get => _mode; set { _mode = value; _level = 0; _chain = null; Marked.Clear(); _layer.InvalidateVisual(); } }

    // ---- Elemente

    /// <summary>Mit Strg gesammelte Elemente.</summary>
    public List<Outline> Marked { get; } = [];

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
            int x = _x + _all.X, y = _y + _all.Y;
            Int32Rect r;
            if (_chain is { Rects.Length: > 0 } c && Inside(c.Rects[Math.Clamp(c.Start + _level, 0, c.Rects.Length - 1)], x, y)) r = c.Rects[Math.Clamp(c.Start + _level, 0, c.Rects.Length - 1)];
            else if (Target is not null) r = Parts() is { Length: > 0 } p ? p[^1] : Target.Rect;
            else return null;
            if (!_outlines.TryGetValue(r, out var o)) _outlines[r] = o = Outline.Of(_image, new(r.X - _all.X, r.Y - _all.Y, r.Width, r.Height));
            return o.Rect.Width > 0 ? o : null;
        }
    }

    /// <summary>Element dazunehmen oder wieder weglassen; „only“ lässt nie etwas weg.</summary>
    public void Mark(bool only = false)
    {
        if (Element is not { } e) return;
        if (!Marked.Contains(e)) Marked.Add(e);
        else if (!only) Marked.Remove(e);
        _layer.InvalidateVisual();
    }

    public void Unmark()
    {
        Marked.Clear();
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
        if (Dragging && shift) // Leertaste beim Ziehen: den ganzen Bereich verschieben
        {
            _sx += x - _x;
            _sy += y - _y;
        }
        else if (Dragging && square)
        {
            var d = Math.Max(Math.Abs(x - _sx), Math.Abs(y - _sy));
            x = _sx + (x < _sx ? -d : d);
            y = _sy + (y < _sy ? -d : d);
        }
        _x = x;
        _y = y;
        Target = _windows.FirstOrDefault(w => Inside(w.Rect, x + _all.X, y + _all.Y));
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
            if (v._mode == Pick.Element) Parts(dc, w, h, s);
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
                Label(dc, $"{sel.Width} × {sel.Height}", l, t, b, s);
            }
            if (v._mode == Pick.Region)
            {
                dc.DrawRectangle(CrossDark, null, new(0, v._y + 1, w, 1));
                dc.DrawRectangle(CrossDark, null, new(v._x + 1, 0, 1, h));
                dc.DrawRectangle(Cross, null, new(0, v._y, w, 1));
                dc.DrawRectangle(Cross, null, new(v._x, 0, 1, h));
                if (v._magnifier) Lens(dc, s);
            }
            if (!v.Dragging) Help(dc, s);
        }

        private static readonly Brush Chosen = Frozen(Color.FromArgb(0x30, 0xF0, 0xA0, 0x70));

        /// <summary>Alles abdunkeln außer den gesammelten Elementen und dem unter der Maus, mit ihrer echten Rundung.</summary>
        private void Parts(DrawingContext dc, double w, double h, double s)
        {
            var hover = v.Element;
            Geometry rest = new RectangleGeometry(new(0, 0, w, h));
            foreach (var p in hover == null ? v.Marked : v.Marked.Append(hover)) rest = new CombinedGeometry(GeometryCombineMode.Exclude, rest, p.Shape());
            dc.DrawGeometry(Dim, null, rest);
            var pen = new Pen(Accent, Math.Max(1, Math.Round(1.5 * s)));
            foreach (var p in v.Marked) dc.DrawGeometry(Chosen, pen, p.Shape());
            if (hover == null) return;
            if (!v.Marked.Contains(hover)) dc.DrawGeometry(null, new Pen(Accent, pen.Thickness) { DashStyle = v.Marked.Count > 0 ? DashStyles.Dash : DashStyles.Solid }, hover.Shape());
            Label(dc, $"{hover.Rect.Width} × {hover.Rect.Height}", hover.Rect.X, hover.Rect.Y, hover.Rect.Y + hover.Rect.Height, s);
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
            var m = Grab.MonitorAt(v._x + v._all.X, v._y + v._all.Y);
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
            var px = new byte[4];
            new CroppedBitmap(v._image, new(v._x, v._y, 1, 1)).CopyPixels(px, 4, 0);
            var color = Color.FromRgb(px[2], px[1], px[0]);
            dc.DrawRoundedRectangle(new SolidColorBrush(color), new Pen(Cross, 1), new(x + 9 * s, y + size + 7 * s, 12 * s, 12 * s), 3 * s, 3 * s);
            dc.DrawText(Text($"#{color.R:X2}{color.G:X2}{color.B:X2}", 11 * s, Brushes.White), new(x + 27 * s, y + size + 5 * s));
            var pos = Text($"{v._x + v._all.X}, {v._y + v._all.Y}", 11 * s, Cross, FontWeights.Normal);
            dc.DrawText(pos, new(x + size - pos.Width - 9 * s, y + size + 5 * s));
            dc.Pop();
            dc.DrawRoundedRectangle(null, new Pen(Cross, 1), box, 10 * s, 10 * s);
        }

        /// <summary>Kurze Tastenhilfe oben auf dem Bildschirm mit der Maus; weicht aus, wenn die Maus dort ist.</summary>
        private void Help(DrawingContext dc, double s)
        {
            var m = Grab.MonitorAt(v._x + v._all.X, v._y + v._all.Y);
            var t = v._mode == Pick.Element
                ? v.Marked.Count > 0
                    ? L.T($"{v.Marked.Count} gewählt  ·  Strg+Klick: mehr oder weniger  ·  Enter: fertig  ·  Rechtsklick: neu", $"{v.Marked.Count} selected  ·  Ctrl+click: add or remove  ·  Enter: done  ·  Right-click: clear")
                    : L.T("Element anklicken  ·  Strg+Klick: mehrere  ·  Bild auf/ab: größer, kleiner  ·  Leertaste: Bereich  ·  Esc", "Click an element  ·  Ctrl+click: several  ·  Page up/down: larger, smaller  ·  Space: region  ·  Esc")
                : v._mode == Pick.Window
                ? L.T("Fenster anklicken  ·  Bild ab/auf: Teile davon  ·  Leertaste: Elemente  ·  F: Bildschirm  ·  Esc", "Click a window  ·  Page down/up: parts of it  ·  Space: elements  ·  F: screen  ·  Esc")
                : L.T("Bereich aufziehen  ·  Leertaste: Fenster  ·  E: Elemente  ·  F: Bildschirm  ·  M: Lupe  ·  Esc", "Drag a region  ·  Space: window  ·  E: elements  ·  F: screen  ·  M: magnifier  ·  Esc");
            var f = Text(v.Hint is null ? t : v.Hint + "  ·  " + t, 12.5 * s, Brushes.White);
            f.MaxTextWidth = Math.Max(200, m.Width - 80 * s);
            double bw = f.Width + 28 * s, bh = f.Height + 14 * s, x = m.X - v._all.X + (m.Width - bw) / 2, y = m.Y - v._all.Y + 24 * s;
            if (v._y < y + bh + 40 * s) y = m.Y - v._all.Y + m.Height - bh - 72 * s;
            dc.DrawRoundedRectangle(Panel, null, new(x, y, bw, bh), bh / 2, bh / 2);
            dc.DrawText(f, new(x + 14 * s, y + 7 * s));
        }
    }
}
