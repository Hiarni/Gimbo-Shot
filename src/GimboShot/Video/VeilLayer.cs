using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GimboShot.Video;

/// <summary>Liegt über dem Bild im Videofenster: verpixelte Stellen aufziehen, verschieben, an den Ecken ändern. Das Verpixeln selbst zeigt das Bild darunter.</summary>
public sealed class VeilLayer : FrameworkElement
{
    private readonly Image _picture;
    private readonly Func<double> _now, _length;
    private readonly List<Veil> _all = [];
    private Veil? _chosen;
    private bool _drawing, _moved, _pressed;
    private Point _start;
    private Rect _box;
    private int _corner = -2; // -2 nichts, -1 verschieben, 0 bis 3 Ecke, 4 neu
    private Rect? _new;

    public VeilLayer(Image picture, Func<double> now, Func<double> length)
    {
        (_picture, _now, _length) = (picture, now, length);
        picture.SizeChanged += (_, _) => InvalidateVisual();
        SizeChanged += (_, _) => InvalidateVisual();
        System.Windows.Automation.AutomationProperties.SetName(this, L.T("Bild", "Picture"));
    }

    public IReadOnlyList<Veil> All => _all;
    public Veil? Chosen => _chosen;

    /// <summary>Die Stellen oder ihre Zeiten sind anders.</summary>
    public event Action? Changed;
    /// <summary>Nur Auswahl oder Werkzeug sind anders.</summary>
    public event Action? Picked;
    /// <summary>Ins Bild geklickt, ohne etwas zu treffen.</summary>
    public event Action? Tapped;

    public bool Drawing
    {
        get => _drawing;
        set
        {
            Abort();
            _drawing = value;
            if (value) _chosen = null;
            Cursor = value ? Cursors.Cross : null;
            InvalidateVisual();
            Picked?.Invoke();
        }
    }

    /// <summary>Ein laufendes Ziehen ohne Ergebnis beenden.</summary>
    private void Abort()
    {
        if (!_pressed) return;
        if (_moved && _corner is >= -1 and < 4 && _chosen is { } v) Put(v with { Area = _box });
        (_corner, _moved, _new, _pressed) = (-2, false, null, false);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    public void Leave()
    {
        Abort();
        _chosen = null;
        Drawing = false;
    }

    public void Add(Rect area)
    {
        _all.Add(_chosen = new(area, 0, _length()));
        _drawing = false;
        Cursor = null;
        InvalidateVisual();
        Changed?.Invoke();
    }

    public void Remove()
    {
        Abort();
        if (_chosen is not { } v) return;
        _all.Remove(v);
        _chosen = null;
        InvalidateVisual();
        Changed?.Invoke();
    }

    /// <summary>Beginn oder Ende auf jetzt; läge es verkehrt herum, geht die andere Seite mit bis zum Rand.</summary>
    public void Time(double? from = null, double? to = null)
    {
        if (_chosen is not { } v) return;
        if (from is { } f) Put(v with { From = f, To = v.To > f ? v.To : _length() });
        if (to is { } t) Put(v with { To = t, From = v.From < t ? v.From : 0 });
        Changed?.Invoke();
    }

    private void Put(Veil v)
    {
        _all[_all.IndexOf(_chosen!)] = v;
        _chosen = v;
        InvalidateVisual();
    }

    // ---- Maus

    internal Rect Shown => _picture.ActualWidth > 0 ? new(_picture.TranslatePoint(default, this), _picture.TranslatePoint(new(_picture.ActualWidth, _picture.ActualHeight), this)) : Rect.Empty;

    private static Rect On(Rect shown, Rect part) => new(shown.X + part.X * shown.Width, shown.Y + part.Y * shown.Height, part.Width * shown.Width, part.Height * shown.Height);

    private Point Part(Point p) => Shown is { IsEmpty: false } s ? new(Math.Clamp((p.X - s.X) / s.Width, 0, 1), Math.Clamp((p.Y - s.Y) / s.Height, 0, 1)) : default;

    private static Point[] Corners(Rect r) => [r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft];

    private int CornerAt(Point p) => _chosen is { } v && Shown is { IsEmpty: false } s ? Array.FindIndex(Corners(On(s, v.Area)), c => (c - p).Length <= 9) : -1;

    private Veil? Under(Point p) => Shown is { IsEmpty: false } s ? _all.LastOrDefault(v => (v == _chosen || v.At(_now())) && On(s, v.Area).Contains(p)) : null;

    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Press(e.GetPosition(this));
        CaptureMouse();
        e.Handled = true;
    }

    internal void Press(Point p)
    {
        _start = p;
        _moved = false;
        _pressed = true;
        _corner = CornerAt(p);
        if (_corner < 0)
            if (_drawing) _corner = 4;
            else if (Under(p) is { } hit)
            {
                if (hit != _chosen)
                {
                    _chosen = hit;
                    Picked?.Invoke();
                }
                _corner = -1;
            }
            else _corner = -2;
        _box = _chosen?.Area ?? default;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (IsMouseCaptured) Drag(p);
        else if (!_drawing) Cursor = CornerAt(p) switch { 0 or 2 => Cursors.SizeNWSE, 1 or 3 => Cursors.SizeNESW, _ => Under(p) != null ? Cursors.SizeAll : null };
    }

    internal void Drag(Point p)
    {
        if (_corner == -2 || !_moved && (p - _start).Length < 3) return;
        _moved = true;
        Point a = Part(_start), b = Part(p);
        if (_corner == 4) _new = new(a, b);
        else if (_corner == -1)
        {
            var r = _box;
            r.X = Math.Clamp(_box.X + b.X - a.X, 0, 1 - _box.Width);
            r.Y = Math.Clamp(_box.Y + b.Y - a.Y, 0, 1 - _box.Height);
            Put(_chosen! with { Area = r });
        }
        else Put(_chosen! with { Area = new(Corners(_box)[(_corner + 2) % 4], b) });
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        Release();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => Release();

    internal void Release()
    {
        if (!_pressed) return; // das Loslassen der Maus meldet sich ein zweites Mal
        var (what, moved, made) = (_corner, _moved, _new);
        (_corner, _moved, _new, _pressed) = (-2, false, null, false);
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
        if (what == 4)
        {
            if (made is { Width: > 0.004, Height: > 0.004 } r) Add(r);
        }
        else if (what >= -1)
        {
            if (moved) Changed?.Invoke();
        }
        else if (_chosen != null)
        {
            _chosen = null; // daneben geklickt: erst die Auswahl aufheben
            Picked?.Invoke();
        }
        else Tapped?.Invoke();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Shown is not { IsEmpty: false } s) return;
        var accent = new SolidColorBrush(Color.FromRgb(0xE8, 0x8A, 0x4A));
        var dark = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), 3);
        foreach (var v in _all)
        {
            var here = v.At(_now());
            if (!here && v != _chosen) continue;
            var r = On(s, v.Area);
            var pen = new Pen(v == _chosen ? accent : new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), 1.5) { DashStyle = here ? DashStyles.Solid : DashStyles.Dash };
            dc.DrawRectangle(null, dark, r);
            dc.DrawRectangle(null, pen, r);
            if (v != _chosen) continue;
            foreach (var c in Corners(r)) dc.DrawEllipse(Brushes.White, new Pen(accent, 1.6), c, 5, 5);
        }
        if (_new is { } n) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x40, 0xE8, 0x8A, 0x4A)), new Pen(accent, 1.5), On(s, n));
    }
}
