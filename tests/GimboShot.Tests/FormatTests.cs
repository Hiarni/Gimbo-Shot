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
    [InlineData("16:9,4:3,800x600", "16:9|4:3|800 × 600")]
    [InlineData("16:9, 2,35:1", "16:9")]
    [InlineData("16:9,4:3,2.35:1", "16:9|4:3")]
    [InlineData("16:9,2,35:1,4:3", "16:9|4:3")]
    [InlineData("5, 4:3", "4:3")]
    [InlineData("16:9, 1:1,91", "16:9")]
    [InlineData("1:2,35", "")]
    [InlineData("1:1,91;4:3", "4:3")]
    [InlineData("\u0661\u0666:\u0669, \uFF11\uFF16:\uFF19, 4:3", "4:3")] // Ziffern anderer Schriften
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

    [Theory]
    [InlineData(1, false)] // 16:9
    [InlineData(2, false)] // 1:1
    [InlineData(0, true)] // Umschalt hält das Quadrat
    public void LeertasteVerschiebtDenRahmenOhneIhnZuAendern(int chip, bool square) => Wpf.Do(() =>
    {
        var v = View();
        v.Choose(chip);
        v.MoveTo(100, 100, false, false);
        v.Begin();
        v.MoveTo(200, 350, false, square);
        var s = v.Selection;
        v.MoveTo(201, 350, true, square);
        Assert.Equal(new Int32Rect(s.X + 1, s.Y, s.Width, s.Height), v.Selection);
        v.MoveTo(900, 599, true, square); // gegen den Rand
        Assert.Equal((s.Width, s.Height), (v.Selection.Width, v.Selection.Height));
        v.MoveTo(0, 0, true, square);
        Assert.Equal(new Int32Rect(0, 0, s.Width, s.Height), v.Selection);
    });

    [Fact]
    public void FreiGezogenKommtDieGroesseVomRandZurueck() => Wpf.Do(() =>
    {
        var v = View();
        v.MoveTo(100, 100, false, false);
        v.Begin();
        v.MoveTo(300, 200, false, false);
        v.MoveTo(100, 200, true, false);
        Assert.Equal(new Int32Rect(0, 100, 101, 101), v.Selection);
        v.MoveTo(300, 200, true, false);
        Assert.Equal(new Int32Rect(100, 100, 201, 101), v.Selection);
    });

    [Fact]
    public void PfeiltasteRuecktDenRahmenSofort() => Wpf.Do(() =>
    {
        var v = View();
        void Step(int dx, int dy)
        {
            var (x, y) = v.Step(dx, dy);
            v.MoveTo(x, y, false, false);
        }
        v.Choose(3); // 300 × 200
        v.MoveTo(5, 5, false, false);
        Step(1, 0);
        Step(0, 10);
        Assert.Equal(new Int32Rect(1, 10, 300, 200), v.Selection);
        v.Choose(1);
        foreach (var (x, y) in new[] { (300, 590), (700, 590), (300, 150), (700, 150) })
        {
            v.MoveTo(500, 300, false, false);
            v.Begin();
            v.MoveTo(x, y, false, false);
            var s = v.Selection;
            Step(x > 500 ? -1 : 1, 0);
            Assert.Equal(s.Width - 1, v.Selection.Width);
            Step(0, y > 300 ? -1 : 1);
            Assert.InRange(s.Height - v.Selection.Height, 1, 2);
            Assert.InRange(v.Selection.Width / 16.0 * 9, v.Selection.Height - 1, v.Selection.Height + 1);
            v.Cancel();
        }
        // Vom Anfang aus in jede Richtung, auch ohne die Maus
        foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -10), (0, 10), (-10, 0) })
        {
            v.MoveTo(500, 300, false, false);
            v.Begin();
            Step(dx, dy);
            var s = v.Selection;
            Assert.Equal(1 + Math.Abs(dx + dy), dx != 0 ? s.Width : s.Height);
            Assert.Equal(dx < 0 ? 500 + dx : 500, s.X);
            Assert.Equal(dy < 0 ? 300 + dy : 300, s.Y);
            v.Cancel();
        }
        // Und gedrückt gehalten von der einen Seite auf die andere
        v = new(Wpf.Plain(1000, 600, Colors.Gray), new(0, 0, 1000, 600), []) { Width = 1000, Height = 600, Screen = new(0, 0, 1000, 600), Formats = Format.Read("16:9, 9:16, 4:3, 21:9") };
        for (var chip = 1; chip <= 4; chip++)
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                v.Choose(chip);
                v.MoveTo(500, 300, false, false);
                v.Begin();
                for (var i = 0; i < 4; i++) Step(dx, dy);
                for (var i = 0; i < 12; i++)
                {
                    var was = v.Selection;
                    Step(-dx, -dy);
                    Assert.NotEqual(was, v.Selection);
                }
                var s = v.Selection;
                Assert.True((dx, dy) switch { (1, _) => s.X < 499, (-1, _) => s.X + s.Width > 502, (_, 1) => s.Y < 299, _ => s.Y + s.Height > 302 }, $"{chip} {dx} {dy}: {s}");
                v.Cancel();
            }
        v.Choose(0);
        v.MoveTo(50, 60, false, false);
        Assert.Equal((49, 60), v.Step(-1, 0));
    });

    [Fact]
    public void AlleFelderPassenAuchAufEinenSchmalenBildschirm() => Wpf.Do(() =>
    {
        var v = new OverlayView(Wpf.Plain(700, 900, Colors.Gray), new(0, 0, 700, 900), []) { Width = 700, Height = 900, Screen = new(0, 0, 700, 900), Formats = Format.Read(string.Join(",", Enumerable.Range(0, 12).Select(i => $"{1900 + i}x1080"))) };
        v.MoveTo(5, 800, false, false);
        v.Measure(new(700, 900));
        v.Arrange(new(0, 0, 700, 900));
        v.UpdateLayout();
        HashSet<int> seen = [];
        for (var y = 0; y < 500; y += 4)
            for (var x = 0; x < 700; x += 4)
            {
                v.MoveTo(x, y, false, false);
                seen.Add(v.Chip);
            }
        Assert.Equal(Enumerable.Range(-1, 14), seen.Order());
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
        v.Cancel();
        // Fester Rahmen: auf ein Feld drücken und daneben loslassen nimmt nichts auf, und umgekehrt wechselt nichts
        void To(int chip) => v.MoveTo(chip < 0 ? 5 : hit.IndexOf(chip) + 5, chip < 0 ? 300 : y, false, false);
        v.Choose(3);
        Draw();
        To(0);
        v.Press();
        To(-1);
        Assert.False(v.Release());
        Assert.Equal("300 × 200", v.Format?.Name);
        v.Press();
        To(1);
        Assert.False(v.Release());
        Assert.Equal("300 × 200", v.Format?.Name);
        v.Press();
        Assert.False(v.Release());
        Assert.Equal("16:9", v.Format?.Name);
        v.Choose(3);
        To(-1);
        v.Press();
        Assert.True(v.Release());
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

    [Theory]
    [InlineData(0, 5)]
    [InlineData(3, 8)]
    [InlineData(395, 399)]
    public void SchmalesFaelltNichtZusammen(double from, double to) => Wpf.Do(() =>
    {
        var (s, d, _, _) = Two();
        s.Tool = Tool.Obscure;
        s.Press(new(from, 100));
        s.MoveTo(new(to, 200));
        s.Release();
        Assert.Equal((from, to - from), (d.Shapes[^1].X, d.Shapes[^1].W));
    });

    [Fact]
    public void GriffFaelltNichtAufDieGegenseite() => Wpf.Do(() =>
    {
        var (s, _, _, b) = Two();
        s.Pick(b);
        s.Press(new(280, 175)); // rechte Kante; links bei 200 liegt auch die Bildmitte
        s.MoveTo(new(204, 175));
        s.Release();
        Assert.Equal((200, 4), (b.X, b.W));
    });

    [Fact]
    public void LinienVerschwindenWennNichtsMehrEinrastet() => Wpf.Do(() =>
    {
        var (s, _, _, _) = Two();
        s.Tool = Tool.Rect;
        s.Press(new(180, 100));
        s.MoveTo(new(202, 130));
        Assert.NotEmpty(s.Guides);
        s.MoveTo(new(183, 103));
        Assert.Empty(s.Guides);
        s.Release();
    });

    [Fact]
    public void WiederAmSelbenPlatzIstNichtsGeaendert() => Wpf.Do(() =>
    {
        var (s, d, a, b) = Two();
        b.X = a.X;
        var was = d.Revision;
        s.Press(new(51, 170)); // auf der Kante von b
        s.MoveTo(new(55, 170));
        s.Release();
        Assert.Equal((a.X, was, false), (b.X, d.Revision, d.CanUndo));
        s.Pick(b);
        s.Press(new(50, 175)); // linker Griff
        s.MoveTo(new(54, 175));
        s.Release();
        Assert.Equal((a.X, 80, was, false), (b.X, b.W, d.Revision, d.CanUndo));
        s.Press(new(51, 160));
        s.MoveTo(new(91, 160));
        s.Release();
        Assert.True(d.CanUndo && b.X > a.X);
    });

    // ---- Hinausziehen

    [Fact]
    public void GesperrterEncoderGibtEineMeldungStattEinerAusnahme() => Wpf.Do(() =>
        Assert.Empty(DragOut.Get(() => throw new System.ComponentModel.Win32Exception(5))));

    /// <summary>Im Verlauf hält eine Mehrfachauswahl den Druck fest; ziehen lässt sie sich trotzdem.</summary>
    [Fact]
    public void SchonBehandelterDruckZaehltAuch() => Wpf.Do(() =>
    {
        var b = new System.Windows.Controls.Border();
        b.PreviewMouseLeftButtonDown += (_, a) => a.Handled = true;
        var armed = DragOut.From(b, () => []);
        Assert.False(armed());
        b.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
        Assert.True(armed());
    });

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
            Assert.True(DragOut.Left(DragDropEffects.Copy));
            Assert.False(DragOut.Left(DragDropEffects.None));
            w.Insert([saved]); // im eigenen Fenster abgelegt: gespeichert ist damit nichts
            Assert.False(DragOut.Left(DragDropEffects.Copy));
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
