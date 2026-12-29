using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace GimboShot.Editor;

public enum Tool { Select, Rect, Ellipse, Line, Arrow, Free, Text, Bubble, Counter, Highlight, Obscure, Words, Crop }

/// <summary>Zeichenfläche: zeigt das Bild und nimmt die Maus entgegen. Eine Einheit = ein Bildpixel.</summary>
public sealed class Surface : FrameworkElement
{
    private enum Drag { None, Create, Move, Handle, Marquee, Crop, Words }

    private Drag _drag;
    private int _handle;
    private Point _start, _last;
    private Rect _box;
    private Shape? _active;
    private bool _marked;
    private Rect _marquee;
    private Tool _tool = Tool.Select;
    private double _zoom = 1;
    private Vector _moved;
    private readonly List<(bool Upright, double At)> _guides = [];

    public Doc Doc { get; private set; } = null!;
    public List<Shape> Selected { get; } = [];
    public Shape? Editing { get; set; }
    public Rect? CropRect { get; private set; }
    /// <summary>0 frei, 1 senkrechter Streifen über die ganze Höhe, 2 waagrechter über die ganze Breite.</summary>
    public int CropMode { get; set; }
    /// <summary>Erkannte Zeilen beim Werkzeug „Text“; null, solange gelesen wird.</summary>
    public IReadOnlyList<Output.Word[]>? Lines
    {
        get => _lines;
        set
        {
            _lines = value;
            _words = value == null ? [] : [.. value.SelectMany((l, i) => l.Select(w => (w, i)))];
            _from = _to = -1;
            SelectionChanged?.Invoke();
            InvalidateVisual();
        }
    }

    private IReadOnlyList<Output.Word[]>? _lines;
    private (Output.Word Word, int Line)[] _words = [];
    private int _from = -1, _to = -1;

    /// <summary>Markierter Text, Zeilen getrennt.</summary>
    public string MarkedText
    {
        get
        {
            if (_from < 0) return "";
            int a = Math.Min(_from, _to), b = Math.Max(_from, _to);
            return string.Join(Environment.NewLine, _words[a..(b + 1)].GroupBy(w => w.Line).Select(g => string.Join(' ', g.Select(w => w.Word.Text))));
        }
    }

    public void MarkAllText()
    {
        if (_words.Length == 0) return;
        (_from, _to) = (0, _words.Length - 1);
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Das Wort an der Stelle, sonst das nächste derselben Zeile; -1 weitab von allem Text.</summary>
    private int WordAt(Point p, bool near)
    {
        var best = -1;
        var least = near ? double.MaxValue : 6 / _zoom + 4;
        for (var i = 0; i < _words.Length; i++)
        {
            var b = _words[i].Word.Box;
            double dx = Math.Max(0, Math.Max(b.Left - p.X, p.X - b.Right)), dy = Math.Max(0, Math.Max(b.Top - p.Y, p.Y - b.Bottom)), d = dx + dy * 6;
            if (d >= least) continue;
            (best, least) = (i, d);
        }
        return best;
    }

    public Func<Kind, Shape> StyleOf { get; set; } = Shape.Default;

    public event Action? SelectionChanged, Changed;
    public event Action<Shape>? EditText;

    public Surface()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
    }

    public void Set(Doc doc)
    {
        Doc = doc;
        Refresh();
    }

    public Tool Tool
    {
        get => _tool;
        set
        {
            _tool = value;
            CropRect = null;
            if (value is not Tool.Select) Selected.Clear();
            Cursor = value == Tool.Select ? Cursors.Arrow : value == Tool.Words ? Cursors.IBeam : Cursors.Cross;
            _lines = null;
            _words = [];
            _from = _to = -1;
            SelectionChanged?.Invoke();
            InvalidateVisual();
        }
    }

    /// <summary>Vergrößerung samt Bildschirmskalierung, damit Griffe immer gleich groß bleiben.</summary>
    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = value;
            LayoutTransform = new ScaleTransform(value, value);
            InvalidateVisual();
        }
    }

    public void Refresh()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void Pick(params Shape[] shapes)
    {
        Selected.Clear();
        Selected.AddRange(shapes);
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void ClearCrop()
    {
        CropRect = null;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size available) => Doc == null ? default : new(Doc.Width, Doc.Height);

    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    // ---- Griffe

    private static Point[] Handles(Shape s)
    {
        if (s.IsLine) return [new(s.X, s.Y), new(s.X + s.W, s.Y + s.H)];
        var r = s.Box;
        double mx = r.X + r.Width / 2, my = r.Y + r.Height / 2;
        List<Point> p = [r.TopLeft, new(mx, r.Top), r.TopRight, new(r.Right, my), r.BottomRight, new(mx, r.Bottom), r.BottomLeft, new(r.Left, my)];
        if (s.Kind == Kind.Bubble) p.Add(new(s.X + s.TailX, s.Y + s.TailY));
        return [.. p];
    }

    private int HandleAt(Point p)
    {
        if (Selected.Count != 1) return -1;
        var h = Handles(Selected[0]);
        for (var i = h.Length - 1; i >= 0; i--)
            if (Math.Abs(p.X - h[i].X) <= 7 / _zoom && Math.Abs(p.Y - h[i].Y) <= 7 / _zoom) return i;
        return -1;
    }

    internal bool Dragging => _drag != Drag.None;

    private Shape? ShapeAt(Point p) => Doc.Shapes.AsEnumerable().Reverse().FirstOrDefault(s => s.Hit(p, 4 / _zoom));

    // ---- Maus

    private void Touch()
    {
        if (_marked) return;
        Doc.Mark();
        _marked = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        e.Handled = true;
        Press(e.GetPosition(this), e.ClickCount);
        if (_drag != Drag.None) CaptureMouse();
    }

    internal void Press(Point p, int clicks = 1)
    {
        _start = _last = p;
        _marked = false;
        if (_tool == Tool.Crop)
        {
            _box = CropRect is { } c && c.Contains(p) ? c : Rect.Empty; // im Ausschnitt anfassen verschiebt ihn
            _drag = Drag.Crop;
            return;
        }
        if (_tool == Tool.Words)
        {
            _from = _to = WordAt(p, false);
            if (clicks == 3 && _from >= 0) // ganze Zeile
            {
                var line = _words[_from].Line;
                (_from, _to) = (Array.FindIndex(_words, w => w.Line == line), Array.FindLastIndex(_words, w => w.Line == line));
            }
            else if (_from >= 0) _drag = Drag.Words;
            SelectionChanged?.Invoke();
            InvalidateVisual();
            return;
        }
        if (clicks == 2 && ShapeAt(p) is { HasText: true } t)
        {
            Pick(t);
            EditText?.Invoke(t);
            return;
        }
        _handle = HandleAt(p);
        if (_handle >= 0)
        {
            _active = Selected[0];
            _box = _active.IsLine ? new() : _active.Box;
            _drag = Drag.Handle;
        }
        else if (_tool == Tool.Select || Selected.Any(s => s.Hit(p, 4 / _zoom)))
        {
            var hit = ShapeAt(p);
            var add = (Held() & (ModifierKeys.Shift | ModifierKeys.Control)) != 0;
            if (hit == null)
            {
                if (!add) Pick();
                _marquee = new(p, p);
                _drag = Drag.Marquee;
            }
            else
            {
                if (add && Selected.Contains(hit)) Pick([.. Selected.Where(s => s != hit)]);
                else if (add) Pick([.. Selected, hit]);
                else if (!Selected.Contains(hit)) Pick(hit);
                _drag = Drag.Move;
                _moved = default;
                _box = Selected.Count > 0 ? Selected.Select(s => s.Box).Aggregate(Rect.Union) : Rect.Empty;
            }
        }
        else
        {
            Touch();
            _active = StyleOf(Enum.Parse<Kind>(_tool.ToString()));
            (_active.X, _active.Y) = (p.X, p.Y);
            if (_active.Kind == Kind.Free) _active.Points = [p];
            Doc.Shapes.Add(_active);
            Selected.Clear();
            _drag = Drag.Create;
        }
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e) => MoveTo(e.GetPosition(this));

    internal void MoveTo(Point p)
    {
        var shift = (Held() & ModifierKeys.Shift) != 0;
        switch (_drag)
        {
            case Drag.None when _tool == Tool.Words:
                Cursor = WordAt(p, false) >= 0 ? Cursors.IBeam : Cursors.Arrow;
                return;
            case Drag.Words:
                _to = WordAt(p, true);
                break;
            case Drag.None:
                Cursor = HandleAt(p) is >= 0 and var i ? HandleCursor(i) : Selected.Any(s => s.Hit(p, 4 / _zoom)) || _tool == Tool.Select && ShapeAt(p) != null ? Cursors.SizeAll
                    : _tool == Tool.Select ? Cursors.Arrow : Cursors.Cross;
                return;
            case Drag.Create when _active!.Kind == Kind.Free:
                if ((p - _last).Length >= 1.5 / _zoom) _active.Points!.Add(p);
                else return;
                FitFree(_active);
                break;
            case Drag.Create:
                _guides.Clear();
                Stretch(_active!, shift || _active!.IsLine || _active.Kind == Kind.Counter ? p : Snap(p, Clear(p.X, _start.X), Clear(p.Y, _start.Y)), shift);
                break;
            case Drag.Move:
                if ((p - _start).Length < 3 / _zoom && !_marked) return;
                Touch();
                var to = p - _start;
                if (!_box.IsEmpty) to += Snap(Rect.Offset(_box, to));
                foreach (var s in Selected) s.Move(to.X - _moved.X, to.Y - _moved.Y);
                _moved = to;
                break;
            case Drag.Handle:
                if ((p - _start).Length < 2 / _zoom && !_marked) return;
                Touch();
                _guides.Clear();
                // Wo das Verhältnis fest ist, zöge das Einrasten einer Seite die andere mit
                var fix = _active!.IsLine || _handle == 8 || _handle % 2 == 0 && (_active.Kind is Kind.Counter or Kind.Image) != shift;
                MoveHandle(_active, fix ? p : Snap(p, _handle is not (1 or 5) && Clear(p.X, _handle is 2 or 3 or 4 ? _box.Left : _box.Right), _handle is not (3 or 7) && Clear(p.Y, _handle is 4 or 5 or 6 ? _box.Top : _box.Bottom)), shift);
                break;
            case Drag.Marquee:
                _marquee = new(_start, p);
                break;
            case Drag.Crop:
                CropRect = CropTo(p, shift);
                break;
        }
        _last = p;
        InvalidateVisual();
    }

    /// <summary>Freihandpunkte sind beim Zeichnen absolut, danach Anteile des Rahmens.</summary>
    private List<Point>? _raw;

    private void FitFree(Shape s)
    {
        _raw ??= [_start];
        _raw.Add(s.Points![^1]);
        double l = _raw.Min(q => q.X), t = _raw.Min(q => q.Y), w = Math.Max(1, _raw.Max(q => q.X) - l), h = Math.Max(1, _raw.Max(q => q.Y) - t);
        (s.X, s.Y, s.W, s.H) = (l, t, w, h);
        s.Points = [.. _raw.Select(q => new Point((q.X - l) / w, (q.Y - t) / h))];
    }

    private void Stretch(Shape s, Point p, bool shift)
    {
        double w = p.X - _start.X, h = p.Y - _start.Y;
        if (shift) (w, h) = s.IsLine ? Snap(w, h) : Square(w, h);
        (s.W, s.H) = (w, h);
    }

    private static (double, double) Square(double w, double h)
    {
        var d = Math.Max(Math.Abs(w), Math.Abs(h));
        return (w < 0 ? -d : d, h < 0 ? -d : d);
    }

    /// <summary>Linien mit Umschalt auf Schritte von 15 Grad.</summary>
    private static (double, double) Snap(double w, double h)
    {
        var len = Math.Sqrt(w * w + h * h);
        var a = Math.Round(Math.Atan2(h, w) / (Math.PI / 12)) * (Math.PI / 12);
        return (Math.Cos(a) * len, Math.Sin(a) * len);
    }

    private void MoveHandle(Shape s, Point p, bool shift)
    {
        if (s.IsLine)
        {
            Point a = new(s.X, s.Y), b = new(s.X + s.W, s.Y + s.H), anchor = _handle == 0 ? b : a;
            double w = p.X - anchor.X, h = p.Y - anchor.Y;
            if (shift) (w, h) = Snap(w, h);
            if (_handle == 0) (s.X, s.Y, s.W, s.H) = (b.X + w, b.Y + h, -w, -h);
            else (s.W, s.H) = (w, h);
            return;
        }
        if (_handle == 8)
        {
            (s.TailX, s.TailY) = (p.X - s.X, p.Y - s.Y);
            return;
        }
        double l = _box.Left, t = _box.Top, r = _box.Right, m = _box.Bottom;
        if (_handle is 0 or 6 or 7) l = p.X;
        if (_handle is 2 or 3 or 4) r = p.X;
        if (_handle is 0 or 1 or 2) t = p.Y;
        if (_handle is 4 or 5 or 6) m = p.Y;
        // Ecken von Zählern und Bildern halten das Verhältnis, mit Umschalt genau umgekehrt
        if (_handle % 2 == 0 && (s.Kind is Kind.Counter or Kind.Image) != shift && _box is { Width: > 0, Height: > 0 })
        {
            var k = Math.Max(Math.Abs(r - l) / _box.Width, Math.Abs(m - t) / _box.Height);
            double w = _box.Width * k, h = _box.Height * k;
            if (_handle is 0 or 6) l = r - w; else r = l + w;
            if (_handle is 0 or 2) t = m - h; else m = t + h;
        }
        double tx = s.X + s.TailX, ty = s.Y + s.TailY;
        (s.X, s.Y, s.W, s.H) = (Math.Min(l, r), Math.Min(t, m), Math.Max(1, Math.Abs(r - l)), Math.Max(1, Math.Abs(m - t)));
        (s.TailX, s.TailY) = (tx - s.X, ty - s.Y); // die Spitze zeigt weiter auf dieselbe Stelle
    }

    // ---- Hilfslinien

    /// <summary>Kanten und Mitten, an denen etwas einrasten kann: die des Bildes und aller Elemente, die gerade nicht bewegt werden.</summary>
    private (List<double> X, List<double> Y) Edges()
    {
        List<double> x = [0, Doc.Width / 2.0, Doc.Width], y = [0, Doc.Height / 2.0, Doc.Height];
        foreach (var s in Doc.Shapes.Where(s => !Selected.Contains(s) && (_drag == Drag.Move || s != _active)))
        {
            var b = s.Box;
            x.AddRange([b.Left, b.Left + b.Width / 2, b.Right]);
            y.AddRange([b.Top, b.Top + b.Height / 2, b.Bottom]);
        }
        return (x, y);
    }

    /// <summary>Gedrückte Zusatztasten; Tests hängen so nicht daran, was gerade jemand auf der echten Tastatur drückt.</summary>
    internal static Func<ModifierKeys> Held { get; set; } = () => Keyboard.Modifiers;

    /// <summary>Weit genug von der Gegenseite: sonst rastete ein schmales Element auf Breite 0 ein.</summary>
    private bool Clear(double at, double other) => Math.Abs(at - other) >= 10 / _zoom;

    private bool Snaps => App.Settings.SnapLines && (Held() & ModifierKeys.Alt) == 0;

    /// <summary>Wie weit bis zur nächsten Linie; die Linien, die danach berührt werden, sind zu sehen.</summary>
    private double Nearest(List<double> lines, bool upright, params double[] mine)
    {
        double best = 0, least = 6 / _zoom;
        foreach (var l in lines)
            foreach (var m in mine)
                if (Math.Abs(l - m) < least) (best, least) = (l - m, Math.Abs(l - m));
        if (least < 6 / _zoom)
            foreach (var l in lines.Distinct())
                if (mine.Any(m => Math.Abs(l - m - best) < 0.01)) _guides.Add((upright, l));
        return best;
    }

    private Vector Snap(Rect r)
    {
        _guides.Clear();
        if (!Snaps) return default;
        var (x, y) = Edges();
        return new(Nearest(x, true, r.Left, r.Left + r.Width / 2, r.Right), Nearest(y, false, r.Top, r.Top + r.Height / 2, r.Bottom));
    }

    private Point Snap(Point p, bool sideways, bool upDown)
    {
        _guides.Clear();
        if (!Snaps) return p;
        var (x, y) = Edges();
        return new(p.X + (sideways ? Nearest(x, true, p.X) : 0), p.Y + (upDown ? Nearest(y, false, p.Y) : 0));
    }

    /// <summary>Für Tests.</summary>
    internal IReadOnlyList<(bool Upright, double At)> Guides => _guides;

    private Rect? CropTo(Point p, bool shift)
    {
        var full = new Rect(0, 0, Doc.Width, Doc.Height);
        if (!_box.IsEmpty)
        {
            var moved = _box;
            moved.X = Math.Clamp(Math.Round(_box.X + p.X - _start.X), 0, full.Width - _box.Width);
            moved.Y = Math.Clamp(Math.Round(_box.Y + p.Y - _start.Y), 0, full.Height - _box.Height);
            return moved;
        }
        double w = p.X - _start.X, h = p.Y - _start.Y;
        if (shift) (w, h) = Square(w, h);
        var r = new Rect(new Point(Math.Round(_start.X), Math.Round(_start.Y)), new Point(Math.Round(_start.X + w), Math.Round(_start.Y + h)));
        if (CropMode == 1) r = new(r.X, 0, r.Width, full.Height);
        if (CropMode == 2) r = new(0, r.Y, full.Width, r.Height);
        r.Intersect(full);
        return r.IsEmpty || r.Width < 2 || r.Height < 2 ? null : r;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Release();

    /// <summary>Maus beim Ziehen verloren (Strg+Alt+Entf, anderes Fenster drängt sich vor): wie Loslassen.</summary>
    protected override void OnLostMouseCapture(MouseEventArgs e) => Release();

    internal void Release()
    {
        var drag = _drag;
        _drag = Drag.None;
        _guides.Clear();
        if (IsMouseCaptured) ReleaseMouseCapture();
        _raw = null;
        switch (drag)
        {
            case Drag.Create:
                Finish(_active!);
                break;
            case Drag.Marquee:
                if (_marquee is { Width: > 2, Height: > 2 }) Pick([.. Doc.Shapes.Where(s => _marquee.Contains(s.Box))]);
                break;
            case Drag.Crop or Drag.Words:
                SelectionChanged?.Invoke();
                break;
            case Drag.Move or Drag.Handle when _marked:
                // Wieder genau da, wo es war: kein Schritt zum Rückgängigmachen, nichts zu speichern
                if (drag == Drag.Move ? _moved.Length < 1e-6 : _handle < 8 && !_active!.IsLine && _active.Box == _box) Doc.Unmark();
                Changed?.Invoke();
                break;
        }
        InvalidateVisual();
    }

    private void Finish(Shape s)
    {
        var tiny = Math.Abs(s.W) < 3 && Math.Abs(s.H) < 3;
        if (tiny)
            switch (s.Kind)
            {
                case Kind.Counter:
                    var d = s.Size * 1.8;
                    (s.X, s.Y, s.W, s.H) = (s.X - d / 2, s.Y - d / 2, d, d);
                    break;
                case Kind.Text:
                    (s.W, s.H) = (Math.Min(260, Math.Max(60, Doc.Width - s.X)), Painter.Measure(s).Height);
                    break;
                case Kind.Bubble:
                    (s.W, s.H) = (180, 70);
                    break;
                default: // nur geklickt
                    Doc.Shapes.Remove(s);
                    Doc.Unmark();
                    Changed?.Invoke();
                    return;
            }
        if (!s.IsLine)
        {
            var b = s.Box;
            (s.X, s.Y, s.W, s.H) = (b.X, b.Y, b.Width, b.Height);
        }
        if (s.Kind == Kind.Counter)
        {
            var d = Math.Max(s.W, s.H);
            (s.W, s.H) = (d, d);
        }
        if (s.Kind == Kind.Bubble) (s.TailX, s.TailY) = (s.W * 0.2, s.H + 36);
        Pick(s);
        Changed?.Invoke();
        if (s.HasText) EditText?.Invoke(s);
    }

    private static Cursor HandleCursor(int i) => i switch
    {
        0 or 4 => Cursors.SizeNWSE,
        2 or 6 => Cursors.SizeNESW,
        1 or 5 => Cursors.SizeNS,
        3 or 7 => Cursors.SizeWE,
        _ => Cursors.Hand,
    };

    // ---- Zeichnen

    protected override void OnRender(DrawingContext dc)
    {
        if (Doc == null) return;
        var full = new Rect(0, 0, Doc.Width, Doc.Height);
        dc.DrawRectangle(Checker, null, full);
        Painter.Draw(dc, Doc, Editing);
        double u = 1 / _zoom;
        var accent = new SolidColorBrush(Color.FromRgb(0xE8, 0x8A, 0x4A));
        var dashed = new Pen(accent, u) { DashStyle = new([4, 3], 0) };
        foreach (var s in Selected)
        {
            if (!s.IsLine) dc.DrawRectangle(null, dashed, s.Box);
            if (Selected.Count > 1 || s == Editing) continue;
            foreach (var h in Handles(s)) dc.DrawEllipse(Brushes.White, new Pen(accent, 1.6 * u), h, 4.5 * u, 4.5 * u);
        }
        foreach (var (upright, at) in _guides)
        {
            Point a = upright ? new(at, 0) : new(0, at), b = upright ? new(at, full.Height) : new(full.Width, at);
            dc.DrawLine(new Pen(Halo, 3 * u), a, b);
            dc.DrawLine(dashed, a, b);
        }
        if (_drag == Drag.Marquee) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x22, 0xE8, 0x8A, 0x4A)), dashed, _marquee);
        for (var i = 0; i < _words.Length; i++)
        {
            var b = _words[i].Word.Box;
            var on = _from >= 0 && i >= Math.Min(_from, _to) && i <= Math.Max(_from, _to);
            if (on)
            {
                // Lücke zum nächsten markierten Wort derselben Zeile mitfärben
                if (i < Math.Max(_from, _to) && _words[i + 1].Line == _words[i].Line) b.Union(new Point(_words[i + 1].Word.Box.Left, b.Top));
                b.Inflate(0, 2);
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x66, 0x2F, 0x80, 0xED)), null, b);
            }
            else dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x1C, 0x2F, 0x80, 0xED)), null, b);
        }
        if (_tool != Tool.Crop) return;
        var dim = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0));
        if (CropRect is not { } c) return;
        dc.DrawGeometry(dim, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(c)));
        dc.DrawRectangle(null, new Pen(accent, 1.5 * u), c);
    }

    /// <summary>Heller Saum, damit die Linie auch auf Kupfer zu sehen ist.</summary>
    private static readonly Brush Halo = new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF));

    /// <summary>Schachbrett hinter durchsichtigen Stellen.</summary>
    private static readonly DrawingBrush Checker = MakeChecker();

    private static DrawingBrush MakeChecker()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new(0, 0, 16, 16))));
        var dark = new GeometryGroup { Children = { new RectangleGeometry(new(0, 0, 8, 8)), new RectangleGeometry(new(8, 8, 8, 8)) } };
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)), null, dark));
        var b = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }
}
