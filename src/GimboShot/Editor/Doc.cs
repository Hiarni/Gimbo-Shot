using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;

namespace GimboShot.Editor;

/// <summary>Bild mit Elementen, samt Rückgängig.</summary>
public sealed class Doc(BitmapSource image)
{
    private sealed record State(BitmapSource Image, string Shapes);

    private const int Steps = 100;
    /// <summary>So viel dürfen die alten Bilder in der Rückgängig-Liste zusammen belegen.</summary>
    internal static long Budget { get; set; } = 1L << 30;
    private readonly List<State> _undo = [], _redo = [];
    private State[] _undone = [];

    // shortcut: eingefügte Bilder bleiben bis zum Programmende im Speicher, damit Rückgängig und Kopieren zwischen Fenstern gehen
    public static Dictionary<string, BitmapSource> Pictures { get; } = [];

    public BitmapSource Image { get; private set; } = image;
    public List<Shape> Shapes { get; private set; } = [];
    public int Width => Image.PixelWidth;
    public int Height => Image.PixelHeight;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    /// <summary>Zählt jede Änderung, für „ungespeichert“.</summary>
    public int Revision { get; private set; }

    public static string AddPicture(BitmapSource b)
    {
        var id = Guid.NewGuid().ToString("N");
        Pictures[id] = b;
        return id;
    }

    private State Now() => new(Image, JsonSerializer.Serialize(Shapes));

    /// <summary>Vor jeder Änderung aufrufen.</summary>
    public void Mark()
    {
        _undo.Add(Now());
        while (_undo.Count > Steps || _undo.Count > 1 && _undo.Select(s => s.Image).Distinct().Sum(b => 4L * b.PixelWidth * b.PixelHeight) > Budget) _undo.RemoveAt(0);
        _undone = [.. _redo];
        _redo.Clear();
        Revision++;
    }

    /// <summary>Die letzte Markierung war umsonst (nur geklickt, nichts geändert).</summary>
    public void Unmark()
    {
        if (_undo.Count == 0) return;
        _undo.RemoveAt(_undo.Count - 1);
        _redo.AddRange(_undone);
        _undone = [];
        Revision--;
    }

    public bool Undo() => Step(_undo, _redo);
    public bool Redo() => Step(_redo, _undo);

    private bool Step(List<State> from, List<State> to)
    {
        if (from.Count == 0) return false;
        to.Add(Now());
        var s = from[^1];
        from.RemoveAt(from.Count - 1);
        _undone = [];
        Image = s.Image;
        Shapes = JsonSerializer.Deserialize<List<Shape>>(s.Shapes)!;
        Revision++;
        return true;
    }

    public void Load(List<Shape> shapes) => Shapes = shapes;

    /// <summary>Neues Grundbild; die Elemente wandern um (dx, dy) mit.</summary>
    public void Replace(BitmapSource image, double dx = 0, double dy = 0)
    {
        Image = image;
        foreach (var s in Shapes) s.Move(dx, dy);
    }

    public void Crop(Int32Rect r)
    {
        r = Grab.Intersect(r, new(0, 0, Width, Height));
        if (r.Width < 1) return;
        Mark();
        Replace(Grab.Crop(Image, r), -r.X, -r.Y);
    }

    /// <summary>Deckt eine Fläche ein Element ab, das beim Umbau nicht genau mitgeht? Dann käme das Verdeckte zum Vorschein.</summary>
    private bool Covered(int i) => Shapes.Skip(i + 1).Any(c => Covers(c, Shapes[i]) && c.Bounds.IntersectsWith(Shapes[i].Bounds));

    // Ein dünner Rahmen oder Pfeil verdeckt nichts, ein Strich ab halber Schrifthöhe schon
    private static bool Covers(Shape c, Shape text) => c.IsFilter || c.Kind == Kind.Image || Filled(c) // auch ein schwarzer Textmarker verdeckt
        || Painter.Color(c.Stroke).A > 0 && c.Thick >= text.Size / 2;

    private static bool Filled(Shape s) => s.Kind is Kind.Rect or Kind.Ellipse or Kind.Text or Kind.Bubble or Kind.Counter && Painter.Color(s.Fill).A > 0;

    // Aufrecht bleibendes, das selbst etwas im Bild verdeckt: gefüllt, mit breitem Rand oder aus Blockzeichen
    private static bool Hides(Shape s) => s.HasText && (Filled(s) || s.Thick >= 6 && Painter.Color(s.Stroke).A > 0 || s.Text?.Any(c => c is >= '\u2580' and <= '\u25FF') == true)
        || s.Kind == Kind.Counter && Filled(s) && Math.Abs(Math.Abs(s.W) - Math.Abs(s.H)) > 1;

    /// <summary>Alles bis zum letzten Element, das nicht genau mitgehen kann, fest ins Bild rechnen; was darüber liegt, bleibt beweglich.</summary>
    private bool Bake(Func<int, bool> stuck)
    {
        var count = Enumerable.Range(0, Shapes.Count).LastOrDefault(stuck, -1) + 1;
        if (count == 0) return false;
        // Zähler nummerieren sich nach ihrer Reihenfolge und würden sonst neu beginnen
        if (Shapes.Take(count).Any(s => s.Kind == Kind.Counter) && Shapes.Skip(count).Any(s => s.Kind == Kind.Counter)) count = Shapes.Count;
        var rest = Shapes[count..];
        Shapes = Shapes[..count];
        Image = Flatten();
        Shapes = rest;
        return true;
    }

    // Jede Drehung nur einmal je Bild aufheben: nach vier Vierteln ist es wieder das erste
    private static readonly Dictionary<string, (string First, int Quarter)> Origin = [];
    private static readonly Dictionary<(string First, int Quarter), string> Turns = [];

    private static string TurnedPicture(string id, bool right)
    {
        var (first, quarter) = Origin.TryGetValue(id, out var o) ? o : (id, 0);
        Turns[(first, quarter)] = id;
        var want = (first, (quarter + (right ? 1 : 3)) % 4);
        if (!Turns.TryGetValue(want, out var to))
        {
            Turns[want] = to = AddPicture(Turned(Pictures[id], right));
            Origin[to] = want;
        }
        return to;
    }

    private static BitmapSource Turned(BitmapSource b, bool right)
    {
        var t = new TransformedBitmap(b, new RotateTransform(right ? 90 : -90));
        return Grab.Crop(t, new(0, 0, t.PixelWidth, t.PixelHeight));
    }

    /// <returns>Ob dafür Elemente fest ins Bild übernommen wurden.</returns>
    public bool Rotate(bool right)
    {
        Mark();
        // Aufrecht Bleibendes gibt frei, was darunter liegt, und steht unter seiner Abdeckung hervor
        var baked = Bake(i => Hides(Shapes[i]) || (Shapes[i].HasText || Shapes[i].Kind == Kind.Counter) && Covered(i));
        double w = Width, h = Height;
        Image = Turned(Image, right);
        foreach (var s in Shapes)
        {
            Point Turn(double x, double y) => right ? new(h - y, x) : new(y, w - x);
            if (s.IsLine)
            {
                Point a = Turn(s.X, s.Y), b = Turn(s.X + s.W, s.Y + s.H);
                (s.X, s.Y, s.W, s.H) = (a.X, a.Y, b.X - a.X, b.Y - a.Y);
                continue;
            }
            var box = s.Box;
            var c = Turn(box.X + box.Width / 2, box.Y + box.Height / 2);
            var tail = Turn(s.X + s.TailX, s.Y + s.TailY);
            // Text bleibt lesbar aufrecht, alles andere dreht sich mit
            var keep = s.HasText || s.Kind is Kind.Counter;
            if (s.Picture is { } id && Pictures.ContainsKey(id)) s.Picture = TurnedPicture(id, right);
            var (nw, nh) = keep ? (box.Width, box.Height) : (box.Height, box.Width);
            (s.X, s.Y, s.W, s.H) = (c.X - nw / 2, c.Y - nh / 2, nw, nh);
            (s.TailX, s.TailY) = (tail.X - s.X, tail.Y - s.Y);
            if (s.Points is { } p) s.Points = [.. p.Select(q => right ? new Point(1 - q.Y, q.X) : new Point(q.Y, 1 - q.X))];
        }
        return baked;
    }

    /// <returns>Ob dafür Elemente fest ins Bild übernommen wurden.</returns>
    public bool Resize(int w, int h)
    {
        Mark();
        double kx = (double)w / Width, ky = (double)h / Height, k = Math.Min(kx, ky), most = Math.Max(kx, ky);
        // Text bricht in anderer Größe anders um als seine Abdeckung; sehr grob Verpixeltes lässt sich nicht noch gröber rechnen
        var baked = Bake(i => Shapes[i].HasText && Covered(i) || Shapes[i].Kind == Kind.Obscure && Shapes[i].Amount * most > 200);
        Image = Effects.Scale(Image, w, h);
        foreach (var s in Shapes)
        {
            (s.X, s.Y, s.W, s.H) = (s.X * kx, s.Y * ky, s.W * kx, s.H * ky);
            (s.TailX, s.TailY) = (s.TailX * kx, s.TailY * ky);
            s.Size = Math.Max(4, s.Size * k);
            if (s.Thick > 0) s.Thick = Math.Max(1, s.Thick * most); // ein Strich über einer Zeile deckt sie sonst nicht mehr
            if (s.Kind == Kind.Obscure) s.Amount *= Math.Max(1, most); // sonst wäre das Vergrößerte wieder lesbar
            if (s.Kind == Kind.Bubble && k < 1)
            {
                // Die runden Ecken bleiben gleich groß und gäben beim Verkleinern sonst einen Rand frei
                var more = 4 * (1 - k);
                (s.X, s.Y, s.W, s.H, s.TailX, s.TailY) = (s.X - more, s.Y - more, s.W + 2 * more, s.H + 2 * more, s.TailX + more, s.TailY + more);
            }
        }
        return baked;
    }

    /// <summary>Nummer eines Zählers: seine Stelle unter allen Zählern.</summary>
    public int NumberOf(Shape s) => Shapes.Where(x => x.Kind == Kind.Counter).TakeWhile(x => x != s).Count() + 1;

    /// <summary>Fertiges Bild mit allen Elementen; Verpixeltes ist darin unwiederbringlich verpixelt.</summary>
    public BitmapSource Flatten()
    {
        if (Shapes.Count == 0) return Image;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) Painter.Draw(dc, this);
        var b = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        b.Freeze();
        return b;
    }
}
