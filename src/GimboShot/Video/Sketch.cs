using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GimboShot.Capture;
using GimboShot.Editor;

namespace GimboShot.Video;

/// <summary>Zeichenfläche über dem Bereich, solange ein Video läuft. Was darauf steht, kommt mit aufs Video. Eingeschaltet fängt sie die Maus ab, sonst gehen Klicks hindurch.</summary>
internal sealed class Sketch : Window
{
    private readonly Sheet _sheet;
    private readonly double _thick;
    private Shape? _new;
    private Point _start;
    private List<Point> _path = [];
    private bool _on, _taken;

    public Sketch(Int32Rect area)
    {
        Title = "Gimbo Shot";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Cursor = Cursors.Pen;
        _thick = Math.Clamp(Math.Min(area.Width, area.Height) * 0.005, 3, 9);
        _sheet = new() { Width = area.Width, Height = area.Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true };
        Content = _sheet;
        void Fit(uint order)
        {
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, area.X, area.Y, area.Width, area.Height, 0x0010 | 0x0040 | order);
            var k = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            _sheet.LayoutTransform = new ScaleTransform(1 / k, 1 / k); // eine Einheit = ein Pixel
        }
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000 | 0x80 /* NOACTIVATE, TOOLWINDOW: das Programm darunter behält die Tastatur */);
            Through();
            Fit(0);
        };
        Loaded += (_, _) => Fit(0x0004 /* NOZORDER */); // kommt erst nach Show(): da liegt die Leiste schon darüber, und nur über sie geht der Stift wieder aus
        MouseLeftButtonDown += (_, e) =>
        {
            Press(e.GetPosition(_sheet));
            _taken = CaptureMouse();
        };
        MouseMove += (_, e) =>
        {
            if (_new != null) Drag(e.GetPosition(_sheet));
        };
        MouseLeftButtonUp += (_, _) => Release();
        LostMouseCapture += (_, _) => Release();
    }

    public Kind Tool { get; set; } = Kind.Free;
    public string Color { get; set; } = "#FFE5383B";
    public int Count => _sheet.Count;

    /// <summary>Ein Strich ist dazugekommen oder weg.</summary>
    public event Action? Changed;

    public bool On
    {
        get => _on;
        set
        {
            _on = value;
            Release();
            Through();
        }
    }

    /// <summary>Windows lässt Klicks nur dort hindurch, wo wirklich nichts ist: ein Hauch Farbe fängt sie ab.</summary>
    private void Through()
    {
        _sheet.Back = _on;
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0) return;
        var style = Native.GetWindowLong(h, -20);
        Native.SetWindowLong(h, -20, _on ? style & ~0x20 : style | 0x20 /* TRANSPARENT */);
    }

    internal void Press(Point p)
    {
        if (!_on) return;
        Release();
        _start = p;
        _path = [p];
        _new = Shape.Default(Tool);
        (_new.Stroke, _new.Thick, _new.X, _new.Y) = (Color, _thick, p.X, p.Y);
        if (Tool == Kind.Free) Trace();
        _sheet.Add(_new);
    }

    internal void Drag(Point p)
    {
        if (_new == null) return;
        if (Tool == Kind.Free)
        {
            if ((p - _path[^1]).Length < 2) return;
            _path.Add(p);
            Trace();
        }
        else (_new.W, _new.H) = (p.X - _start.X, p.Y - _start.Y);
        _sheet.Redraw(_new);
    }

    private void Trace()
    {
        var r = new Rect(_path[0], _path[0]);
        foreach (var p in _path) r.Union(p);
        (_new!.X, _new.Y, _new.W, _new.H) = (r.X, r.Y, Math.Max(r.Width, 0.01), Math.Max(r.Height, 0.01));
        _new.Points = [.. _path.Select(p => new Point((p.X - _new.X) / _new.W, (p.Y - _new.Y) / _new.H))];
    }

    internal void Release()
    {
        if (_taken)
        {
            _taken = false; // zuerst: das Loslassen meldet sich selbst noch einmal
            ReleaseMouseCapture();
        }
        if (_new is not { } s) return;
        _new = null;
        if (s.Kind != Kind.Free && Math.Abs(s.W) + Math.Abs(s.H) < 4) _sheet.Undo(); // nur getippt
        Changed?.Invoke();
    }

    public void Undo()
    {
        Release();
        _sheet.Undo();
        Changed?.Invoke();
    }

    public void Clear()
    {
        Release();
        _sheet.Clear();
        Changed?.Invoke();
    }

    /// <summary>Jeder Strich für sich: beim Ziehen wird nur der neue neu gezeichnet, nicht der ganze Bildschirm.</summary>
    private sealed class Sheet : FrameworkElement
    {
        private readonly VisualCollection _all;
        private bool _back;

        public Sheet() => _all = new(this);

        public int Count => _all.Count;
        public bool Back { set { _back = value; InvalidateVisual(); } }

        public void Add(Shape s)
        {
            _all.Add(new DrawingVisual());
            Redraw(s);
        }

        public void Redraw(Shape s)
        {
            using var dc = ((DrawingVisual)_all[^1]).RenderOpen();
            Painter.Alone(dc, s);
        }

        public void Undo()
        {
            if (_all.Count > 0) _all.RemoveAt(_all.Count - 1);
        }

        public void Clear() => _all.Clear();

        protected override int VisualChildrenCount => _all.Count;
        protected override Visual GetVisualChild(int index) => _all[index];
        protected override void OnRender(DrawingContext dc)
        {
            if (_back) dc.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0)), null, new(RenderSize));
        }
    }
}
