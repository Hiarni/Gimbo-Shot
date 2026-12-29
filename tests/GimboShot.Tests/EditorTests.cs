using System.Windows;
using System.Windows.Media;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot.Tests;

public class EditorTests
{
    private static Doc White(int w = 100, int h = 80) => new(Wpf.Plain(w, h, Colors.White));

    internal static Surface On(Doc doc, Tool tool)
    {
        var s = new Surface();
        s.Set(doc);
        s.Tool = tool;
        return s;
    }

    private static void Pull(Surface s, double x0, double y0, double x1, double y1)
    {
        s.Press(new(x0, y0));
        s.MoveTo(new((x0 + x1) / 2, (y0 + y1) / 2));
        s.MoveTo(new(x1, y1));
        s.Release();
    }

    [Theory]
    [InlineData(Tool.Rect), InlineData(Tool.Ellipse), InlineData(Tool.Line), InlineData(Tool.Arrow), InlineData(Tool.Free), InlineData(Tool.Text)]
    [InlineData(Tool.Bubble), InlineData(Tool.Counter), InlineData(Tool.Highlight), InlineData(Tool.Obscure)]
    public void JedesWerkzeugZeichnet(Tool tool) => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Grid(100, 80));
        var before = Filters.Pixels(doc.Image);
        var s = On(doc, tool);
        Pull(s, 20, 20, 70, 60);
        var shape = Assert.Single(doc.Shapes);
        Assert.Equal(new Rect(20, 20, 50, tool == Tool.Counter ? 50 : 40), shape.Box);
        if (shape.HasText) shape.Text = "Text";
        Assert.NotEqual(before, Filters.Pixels(doc.Flatten()));
        Assert.True(doc.Undo());
        Assert.Empty(doc.Shapes);
        Assert.False(doc.CanUndo);
    });

    [Fact]
    public void NurGeklicktLaesstNichtsZurueck() => Wpf.Do(() =>
    {
        var doc = White();
        var s = On(doc, Tool.Rect);
        s.Press(new(10, 10));
        s.Release();
        Assert.Empty(doc.Shapes);
        Assert.False(doc.CanUndo);
        Assert.Equal(0, doc.Revision);
    });

    [Fact]
    public void ZaehlerPerKlickUndFortlaufend() => Wpf.Do(() =>
    {
        var doc = White();
        var s = On(doc, Tool.Counter);
        foreach (var x in new[] { 15, 70 })
        {
            s.Press(new(x, 20));
            s.Release();
        }
        Assert.Equal([1, 2], doc.Shapes.Select(doc.NumberOf));
        doc.Shapes.RemoveAt(0);
        Assert.Equal(1, doc.NumberOf(doc.Shapes[0]));
    });

    [Fact]
    public void VerschiebenUndZiehen() => Wpf.Do(() =>
    {
        var doc = White();
        doc.Shapes.Add(new Shape { Kind = Kind.Rect, X = 20, Y = 20, W = 30, H = 20 });
        App.Settings = new() { SnapLines = false }; // hier zählt jeder Pixel, das Einrasten prüft FormatTests
        var s = On(doc, Tool.Select);
        Pull(s, 20, 30, 30, 35); // am Rand anfassen
        Assert.Equal(new Rect(30, 25, 30, 20), doc.Shapes[0].Box);
        Pull(s, 60, 45, 80, 60); // rechte untere Ecke
        Assert.Equal(new Rect(30, 25, 50, 35), doc.Shapes[0].Box);
        doc.Undo();
        doc.Undo();
        Assert.Equal(new Rect(20, 20, 30, 20), doc.Shapes[0].Box);
        App.Settings = new();
    });

    [Fact]
    public void ZuschneidenNimmtElementeMit() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Grid(100, 80));
        doc.Shapes.Add(new Shape { X = 40, Y = 30, W = 10, H = 10 });
        var s = On(doc, Tool.Crop);
        Pull(s, 10, 20, 60, 70);
        Assert.Equal(new Rect(10, 20, 50, 50), s.CropRect);
        doc.Crop(new(10, 20, 50, 50));
        Assert.Equal((50, 50, 30.0, 10.0), (doc.Width, doc.Height, doc.Shapes[0].X, doc.Shapes[0].Y));
        Assert.Equal(Color.FromRgb(100, 20, 10), Wpf.At(doc.Image, 0, 0));
        s.CropMode = 1;
        Pull(s, 5, 20, 25, 22);
        Assert.Equal(new Rect(5, 0, 20, 50), s.CropRect);
        doc.Undo();
        Assert.Equal(100, doc.Width);
    });

    [Fact]
    public void VierMalDrehenIstWieVorher() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Grid(60, 40));
        doc.Shapes.Add(new Shape { Kind = Kind.Arrow, X = 5, Y = 6, W = 20, H = -4 });
        doc.Shapes.Add(new Shape { Kind = Kind.Rect, X = 10, Y = 12, W = 20, H = 8 });
        doc.Rotate(true);
        Assert.Equal((40, 60), (doc.Width, doc.Height));
        Assert.Equal(Color.FromRgb(100, 39, 0), Wpf.At(doc.Image, 0, 0)); // linke untere Ecke steht jetzt oben links
        Assert.Equal(new Rect(20, 10, 8, 20), doc.Shapes[1].Box);
        for (var i = 0; i < 3; i++) doc.Rotate(true);
        Assert.Equal(Filters.Pixels(Wpf.Grid(60, 40)), Filters.Pixels(doc.Image));
        Assert.Equal((5.0, 6.0, 20.0, -4.0), (doc.Shapes[0].X, doc.Shapes[0].Y, doc.Shapes[0].W, doc.Shapes[0].H));
        doc.Rotate(false);
        doc.Rotate(true);
        Assert.Equal(new Rect(10, 12, 20, 8), doc.Shapes[1].Box);
    });

    [Fact]
    public void VerpixeltesIstWeg() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Grid(100, 80));
        doc.Shapes.Add(new Shape { Kind = Kind.Obscure, Filter = Filter.Pixelate, Amount = 10, X = 20, Y = 20, W = 40, H = 40, Shadow = false });
        var flat = doc.Flatten();
        Assert.Equal(Wpf.At(flat, 21, 21), Wpf.At(flat, 28, 28));
        Assert.Equal(Wpf.At(doc.Image, 10, 10), Wpf.At(flat, 10, 10));
        Assert.True(new HashSet<Color>(Enumerable.Range(20, 40).Select(x => Wpf.At(flat, x, 30))).Count <= 5);
    });

    [Fact]
    public void GroesseAendern() => Wpf.Do(() =>
    {
        var doc = White();
        doc.Shapes.Add(new Shape { X = 10, Y = 10, W = 20, H = 20 });
        doc.Resize(50, 40);
        Assert.Equal((50, 40), (doc.Image.PixelWidth, doc.Image.PixelHeight));
        Assert.Equal(new Rect(5, 5, 10, 10), doc.Shapes[0].Box);
    });

    [Fact]
    public void HintergrundRuecktElementeMit() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Plain(200, 120, Colors.Lime));
        foreach (var l in Backdrop.Looks)
        {
            var b = Backdrop.Apply(doc.Image, l.Id, 40, 20);
            Assert.Equal((280, 200), (b.PixelWidth, b.PixelHeight));
            Assert.Equal(255, Wpf.At(b, 0, 0).A);
            Assert.Equal(Colors.Lime, Wpf.At(b, 140, 100));
            Assert.Equal(Colors.Lime, Wpf.At(b, 40, 100)); // Rand genau auf dem Pixel
            Assert.NotEqual(Colors.Lime, Wpf.At(b, 41, 41)); // runde Ecke
        }
        var s = new Settings { BackMargin = 0, BackRadius = 0 };
        Backdrop.Panel(doc.Image, s).Measure(new(420, 600));
        Assert.Equal(Colors.Lime, Wpf.At(Backdrop.Apply(doc.Image, "gibt es nicht", 0, 0), 0, 0));
    });

    [Fact]
    public void EinfarbigerRand() => Wpf.Do(() =>
    {
        var doc = White();
        Assert.Null(Effects.AutoCrop(doc.Image));
        doc.Shapes.Add(new Shape { X = 30, Y = 20, W = 20, H = 10, Thick = 0, Fill = "#FF000000", Shadow = false });
        Assert.Equal(new Int32Rect(30, 20, 20, 10), Effects.AutoCrop(doc.Flatten()));
    });

    [Fact]
    public void EffekteHabenDieRichtigeGroesse() => Wpf.Do(() =>
    {
        var b = Wpf.Plain(60, 40, Colors.Red);
        var shadow = Effects.Shadow(b);
        Assert.Equal((60 + 2 * Effects.ShadowMargin, 40 + 2 * Effects.ShadowMargin), (shadow.PixelWidth, shadow.PixelHeight));
        Assert.Equal(Colors.Red, Wpf.At(shadow, Effects.ShadowMargin + 5, Effects.ShadowMargin + 5));
        var frame = Effects.Border(b, Colors.Black, 2);
        Assert.Equal((64, 44), (frame.PixelWidth, frame.PixelHeight));
        Assert.Equal(Colors.Black, Wpf.At(frame, 0, 20));
        Assert.Equal(Colors.Cyan, Wpf.At(Effects.Invert(b), 5, 5));
        var g = Wpf.At(Effects.Gray(b), 5, 5);
        Assert.True(g.R == g.G && g.G == g.B);
        Assert.NotNull(Effects.Torn(b));
    });

    [Fact]
    public void FensterOeffnenInAllenFarben() => Wpf.Do(() =>
    {
        foreach (var mode in Design.Modes)
        {
            Design.Apply(mode);
            new EditorWindow(new Shot(Wpf.Plain(50, 50, Colors.White), "x")).Measure(new(900, 600));
            foreach (var page in new[] { "capture", "after", "save", "keys", "editor", "look", "info" }) new SettingsWindow(page).Measure(new(900, 600));
        }
    });

    [Fact]
    public void AuswahlImBild() => Wpf.Do(() =>
    {
        var v = new OverlayView(Wpf.Grid(200, 100), new(0, 0, 200, 100), [new(1, new(50, 20, 60, 40), "F", false, [])]);
        v.MoveTo(150, 80, false, false);
        v.Begin();
        v.MoveTo(100, 60, false, false); // rückwärts gezogen
        Assert.Equal(new Int32Rect(100, 60, 51, 21), v.Selection);
        v.Cancel();
        v.Mode = Pick.Window;
        v.MoveTo(60, 30, false, false);
        Assert.Equal(new Int32Rect(50, 20, 60, 40), v.Selection);
    });

    [Theory]
    [InlineData(150, 80, 10, 90), InlineData(20, 80, 5, 5), InlineData(190, 10, 0, 99), InlineData(10, 95, 199, 0)]
    public void QuadratBleibtImBild(int x, int y, int toX, int toY) => Wpf.Do(() =>
    {
        var v = new OverlayView(Wpf.Grid(200, 100), new(0, 0, 200, 100), []);
        v.MoveTo(x, y, false, false);
        v.Begin();
        v.MoveTo(toX, toY, false, true);
        Assert.Equal(v.Selection.Width, v.Selection.Height);
        _ = v.ColorAt; // las sonst außerhalb des Bildes
        v.Measure(new(200, 100));
        v.Arrange(new(0, 0, 200, 100));
        v.UpdateLayout();
    });

    [Fact]
    public void AnkerBleibtBeimVerschiebenImBild() => Wpf.Do(() =>
    {
        var v = new OverlayView(Wpf.Grid(200, 100), new(0, 0, 200, 100), []);
        v.MoveTo(150, 5, false, false);
        v.Begin();
        v.MoveTo(10, 50, false, false);
        v.MoveTo(160, 50, true, false);
        v.MoveTo(160, 0, false, true);
        _ = v.ColorAt;
        Assert.True(v.Selection is { Width: > 0, Height: > 0 });
        // An den Rand geschoben und zurück: die Größe kommt wieder
        v.Cancel();
        v.MoveTo(150, 50, false, false);
        v.Begin();
        v.MoveTo(50, 20, false, false);
        v.MoveTo(140, 20, true, false);
        Assert.Equal(60, v.Selection.Width);
        v.MoveTo(50, 20, true, false);
        Assert.Equal(101, v.Selection.Width);
    });

    [Fact]
    public void GleichartigeGehoerenZumGefragtenFenster() => Wpf.Do(() =>
    {
        WindowInfo a = new(1, new(0, 0, 100, 100), "A", false, []), b = new(2, new(100, 0, 100, 100), "B", false, []);
        var v = new OverlayView(Wpf.Plain(200, 100, Colors.White), new(0, 0, 200, 100), [a, b]) { Mode = Pick.Element };
        v.MoveTo(150, 50, false, false); // Maus steht inzwischen über B
        v.MarkAll(1, [new(10, 10, 20, 10), new(50, 10, 20, 10), new(120, 10, 20, 10)]);
        Assert.Equal([10, 50], v.Marked.Select(m => m.Rect.X));
    });

    // Nimmt wirklich auf, sieht sich aber nur Größe und Deckkraft an und hebt nichts auf
    [Fact]
    public void EchteAufnahme() => Wpf.Do(() =>
    {
        var all = Grab.Everything;
        if (all.Width == 0) return; // Bau ohne Bildschirm
        var b = Grab.Pixels(new(all.X, all.Y, 64, 48), cursor: true);
        Assert.Equal((64, 48), (b.PixelWidth, b.PixelHeight));
        Assert.Equal(255, Wpf.At(b, 10, 10).A);
        Assert.All(Grab.Windows(), w => Assert.True(w.Rect is { Width: > 0, Height: > 0 }));
    });
}
