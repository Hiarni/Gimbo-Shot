using System.Windows;
using System.Windows.Media;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot.Tests;

/// <summary>Feste Größen beim Auswählen, Hilfslinien im Editor, Hinausziehen.</summary>
public sealed class FormatTests
{
    [Theory]
    [InlineData("16:9, 1920 × 1080", "16:9|1920 × 1080")]
    [InlineData("1920x1080;800*600\n4:3", "1920 × 1080|800 × 600|4:3")]
    [InlineData("quatsch, 0:4, 5x, 16:9, 16:9, 2x2, 999999x4, 1:101", "16:9")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Lesen(string? text, string want) => Assert.Equal(want, string.Join("|", Format.Read(text).Select(f => f.Name)));

    [Fact]
    public void VorgabeUndHinUndZurueck()
    {
        var f = Format.Read(Format.Usual);
        Assert.Equal(5, f.Count);
        Assert.Equal(f, Format.Read(string.Join(", ", f.Select(x => x.Name))));
    }

    private static OverlayView View(int w = 1000, int h = 600) => new(Wpf.Plain(w, h, Colors.Gray), new(0, 0, w, h), []) { Width = w, Height = h, Formats = Format.Read("16:9, 1:1, 300x200, 5000x5000") };

    [Theory]
    [InlineData(100, 100, 420, 150)] // breit gezogen
    [InlineData(100, 100, 150, 400)] // hoch
    [InlineData(900, 500, 100, 450)] // nach links oben
    [InlineData(950, 550, 999, 599)] // in die Ecke: nur so weit Platz ist
    [InlineData(5, 595, 999, 0)]
    public void VerhaeltnisHaelt(int x, int y, int x2, int y2) => Wpf.Do(() =>
    {
        var v = View();
        v.Choose(1);
        v.MoveTo(x, y, false, false);
        v.Begin();
        v.MoveTo(x2, y2, false, false);
        var s = v.Selection;
        Assert.InRange(s.Width / 16.0 * 9, s.Height - 1, s.Height + 1);
        Assert.True(s.X >= 0 && s.Y >= 0 && s.X + s.Width <= 1000 && s.Y + s.Height <= 600);
        Assert.True(s.X == x || s.X + s.Width - 1 == x); // die Ecke, an der begonnen wurde, bleibt
        Assert.True(s.Y == y || s.Y + s.Height - 1 == y);
    });

    [Fact]
    public void FesterRahmenFolgtDerMausUndBleibtImBild() => Wpf.Do(() =>
    {
        var v = View();
        v.Choose(3);
        v.MoveTo(500, 300, false, false);
        Assert.Equal(new Int32Rect(350, 200, 300, 200), v.Selection);
        v.MoveTo(0, 0, false, false);
        Assert.Equal(new Int32Rect(0, 0, 300, 200), v.Selection);
        v.Choose(4); // größer als alles: was da ist
        Assert.Equal(new Int32Rect(0, 0, 1000, 600), v.Selection);
        v.Choose(0);
        Assert.Equal(0, v.Selection.Width);
    });

    [Fact]
    public void WeiterschaltenLaeuftImKreis() => Wpf.Do(() =>
    {
        var v = View();
        List<string?> seen = [];
        for (var i = 0; i < 5; i++)
        {
            v.NextFormat(1);
            seen.Add(v.Format?.Name);
        }
        Assert.Equal(["16:9", "1:1", "300 × 200", "5000 × 5000", null], seen);
        v.NextFormat(-1);
        Assert.Equal("5000 × 5000", v.Format?.Name);
    });

    [Fact]
    public void FelderLassenSichAnklickenAberAuchUeberziehen() => Wpf.Do(() =>
    {
        var m = Grab.MonitorAt(0, 0); // die Felder stehen mittig auf dem echten Bildschirm
        var v = View(m.Width, 600);
        var y = (int)(28 * Grab.ScaleAt(0, 0));
        void Draw()
        {
            v.Measure(new(m.Width, 600));
            v.Arrange(new(0, 0, m.Width, 600));
            v.UpdateLayout();
        }
        v.MoveTo(5, 300, false, false);
        Draw();
        var hit = Enumerable.Range(0, m.Width).Select(x => { v.MoveTo(x, y, false, false); return v.Chip; }).ToList();
        Assert.Equal([0, 1, 2, 3, 4], hit.Where(c => c >= 0).Distinct());
        v.MoveTo(hit.IndexOf(2) + 5, y, false, false);
        v.Begin();
        Draw();
        v.MoveTo(hit.IndexOf(2) + 6, y, false, false);
        Assert.Equal((2, false), (v.Chip, v.Drawn)); // losgelassen gilt es als Klick
        v.MoveTo(hit.IndexOf(2) + 90, y + 90, false, false);
        Assert.True(v.Drawn); // gezogen: eine gewöhnliche Auswahl
    });

    // ---- Hilfslinien

    private static (Surface S, Doc D, Shape A, Shape B) Two()
    {
        App.Settings = new();
        var d = new Doc(Wpf.Plain(400, 300, Colors.White));
        Shape a = new() { Kind = Kind.Rect, X = 50, Y = 40, W = 60, H = 30 }, b = new() { Kind = Kind.Rect, X = 200, Y = 150, W = 80, H = 50 };
        d.Shapes.AddRange([a, b]);
        var s = new Surface { Tool = Tool.Select };
        s.Set(d);
        return (s, d, a, b);
    }

    [Fact]
    public void KanteRastetEinUndLoestSichWieder() => Wpf.Do(() =>
    {
        var (s, _, a, b) = Two();
        s.Press(new(201, 170)); // auf der Kante von b
        s.MoveTo(new(55, 171)); // linke Kante auf 54, a beginnt bei 50
        Assert.Equal(a.X, b.X);
        Assert.Contains((true, 50.0), s.Guides);
        s.MoveTo(new(91, 171)); // weiter weg: genau unter der Maus
        Assert.Equal(90, b.X);
        s.MoveTo(new(55, 171));
        s.Release();
        Assert.Equal((50, 80, 50), (b.X, b.W, b.H)); // nichts aufgelaufen
        Assert.Empty(s.Guides);
    });

    [Fact]
    public void MitteDesBildesUndAbschalten() => Wpf.Do(() =>
    {
        var (s, _, _, b) = Two();
        s.Press(new(201, 170));
        s.MoveTo(new(163, 147)); // Mitte bei 202, 152
        Assert.Equal((160.0, 125.0), (b.X, b.Y)); // Mitte 200, 150
        s.Release();
        App.Settings.SnapLines = false;
        s.Press(new(180, 125));
        s.MoveTo(new(183, 128));
        Assert.Equal((163.0, 128.0), (b.X, b.Y));
        s.Release();
        App.Settings = new();
    });

    [Fact]
    public void GriffRastetNurAnSeinerSeite() => Wpf.Do(() =>
    {
        var (s, _, _, b) = Two();
        s.Pick(b);
        s.Press(new(200, 175)); // linke Kante, Mitte
        s.MoveTo(new(107, 178)); // a endet bei 110
        s.Release();
        Assert.Equal((110, 170, 150, 50), (b.X, b.W, b.Y, b.H));
    });

    [Fact]
    public void EinKlickNebenEinerKanteZeichnetNichts() => Wpf.Do(() =>
    {
        var (s, d, _, _) = Two();
        s.Tool = Tool.Rect;
        s.Press(new(105, 230));
        s.MoveTo(new(106, 230));
        s.Release();
        Assert.Equal(2, d.Shapes.Count);
    });

    // ---- Hinausziehen

    [Fact]
    public void EditorGibtImmerDenStandDenManSieht() => Wpf.Do(() =>
    {
        App.Settings = new();
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        List<string> made = [];
        try
        {
            var saved = Path.Combine(dir, "a.png");
            ImageFiles.Write(Wpf.Plain(40, 30, Colors.White), saved, 90);
            var w = new EditorWindow(new Shot(ImageFiles.Read(saved), "Zug") { Path = saved });
            Assert.Equal(saved, w.Loose()); // unverändert: die gespeicherte Datei selbst
            w.Doc.Mark();
            w.Doc.Shapes.Add(new() { Kind = Kind.Rect, X = 0, Y = 0, W = 40, H = 30, Fill = "#FFFF0000", Shadow = false });
            var one = w.Loose();
            made.Add(one);
            Assert.NotEqual(saved, one);
            Assert.Equal(Colors.Red, Wpf.At(ImageFiles.Read(one), 20, 15));
            Assert.Equal(one, w.Loose()); // gleicher Stand, keine zweite Datei
            w.Doc.Mark();
            w.Doc.Shapes.Clear();
            made.Add(w.Loose());
            Assert.Equal(Colors.White, Wpf.At(ImageFiles.Read(made[1]), 20, 15));
            Assert.Equal(Colors.White, Wpf.At(ImageFiles.Read(saved), 20, 15));
        }
        finally
        {
            made.ForEach(File.Delete);
            Directory.Delete(dir, true);
        }
    });

    [Fact]
    public void GezogenWirdErstAbEinPaarPixeln()
    {
        Assert.False(DragOut.Far(new(10, 10), new(11, 11)));
        Assert.True(DragOut.Far(new(10, 10), new(30, 10)));
        Assert.Equal(["a", "b"], (string[])DragOut.Data(["a", "b"]).GetData(DataFormats.FileDrop)!);
    }
}
