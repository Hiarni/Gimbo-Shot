using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot.Tests;

/// <summary>Nichts geht still verloren, und Abgedecktes bleibt abgedeckt.</summary>
public class KeepTests
{
    private static bool Dirty(EditorWindow w) => (bool)typeof(EditorWindow).GetProperty("Dirty", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w)!;

    private static Shape Box(Kind k, double x, double y, double w, double h, string fill = "#FF000000") => new() { Kind = k, X = x, Y = y, W = w, H = h, Fill = fill, Stroke = "#FF000000", Thick = 0, Shadow = false, Amount = 10 };

    private static string Temp() => Directory.CreateTempSubdirectory("gimboshot").FullName;

    private static bool Has(System.Windows.Media.Imaging.BitmapSource b, Color c)
    {
        var px = Filters.Pixels(b);
        for (var i = 0; i < px.Length; i += 4)
            if (Math.Abs(px[i] - c.B) < 40 && Math.Abs(px[i + 1] - c.G) < 40 && Math.Abs(px[i + 2] - c.R) < 40) return true;
        return false;
    }

    [Fact]
    public void ProgrammBekommtImmerDenBearbeitetenStand() => Wpf.Do(() =>
    {
        var dir = Temp();
        string old = Path.Combine(dir, "alt.png"), got = Path.Combine(dir, "bekommen.png");
        ImageFiles.Write(Wpf.Plain(60, 40, Colors.White), old, 90);
        var apps = App.Settings.Apps;
        App.Settings.Apps = [new() { Name = "Kopie", Exe = "cmd.exe", Args = $"/c \"copy /y \"{{0}}\" \"{got}\"\"" }];
        try
        {
            var w = new EditorWindow(new Shot(ImageFiles.Read(old), "x") { Path = old });
            w.Doc.Mark();
            w.Doc.Shapes.Add(Box(Kind.Rect, 0, 0, 60, 40));
            for (var i = 0; i < 2; i++) // das zweite Mal gilt der Stand schon als weitergegeben
            {
                File.Delete(got);
                var run = w.ExportForTest("app:Kopie");
                LiveTests.Pump(() => run.IsCompleted && File.Exists(got) && new FileInfo(got).Length > 0, 15000);
                LiveTests.Pump(() => false, 200);
                Assert.Equal(Colors.Black, Wpf.At(ImageFiles.Read(got), 30, 20));
            }
        }
        finally
        {
            App.Settings.Apps = apps;
            Directory.Delete(dir, true);
        }
    });

    [Fact]
    public void ProjektBleibtProjekt() => Wpf.Do(() =>
    {
        var dir = Temp();
        var path = Path.Combine(dir, "a.gimboshot");
        var doc = new Doc(Wpf.Plain(60, 40, Colors.White));
        Project.Save(doc, path);
        var apps = App.Settings.Apps;
        App.Settings.Apps = [new() { Name = "Nichts", Exe = "cmd.exe", Args = "/c rem {0}" }];
        try
        {
            var w = new EditorWindow(Project.Load(path), path);
            Assert.False(Dirty(w));
            w.Doc.Mark();
            w.Doc.Shapes.Add(Box(Kind.Rect, 5, 5, 10, 10));
            Assert.True(w.ExportForTest("app:Nichts").GetAwaiter().GetResult());
            Assert.True(Dirty(w)); // nur eine Kopie ging hinaus
            Assert.True(w.ExportForTest("file").GetAwaiter().GetResult());
            Assert.False(Dirty(w));
            Assert.Single(Project.Load(path).Shapes);
        }
        finally
        {
            App.Settings.Apps = apps;
            Directory.Delete(dir, true);
        }
    });

    [Fact]
    public void FehlendesUnterbildUndUnsinnKostenNichtDasProjekt() => Wpf.Do(() =>
    {
        var dir = Temp();
        try
        {
            var path = Path.Combine(dir, "b.gimboshot");
            var doc = new Doc(Wpf.Plain(60, 40, Colors.White));
            var pic = Doc.AddPicture(Wpf.Plain(5, 5, Colors.Red));
            doc.Shapes.AddRange([new() { Kind = Kind.Image, Picture = "gibtsnicht", W = 5, H = 5 }, new() { Kind = Kind.Image, Picture = pic, W = 5, H = 5 }, new() { Kind = Kind.Image, Picture = pic, W = 5, H = 5 },
                new() { Kind = Kind.Text, Font = null!, Fill = null!, Size = 1e300, W = 1e300, H = 20, Text = "x" }, new() { Kind = Kind.Obscure, Filter = Filter.Grayscale, Amount = -5, W = 1e200, H = 1e200 }]);
            Project.Save(doc, path);
            var back = Project.Load(path);
            Assert.Equal([Kind.Image, Kind.Image, Kind.Text, Kind.Obscure], back.Shapes.Select(s => s.Kind));
            Assert.Equal(back.Shapes[0].Picture, back.Shapes[1].Picture);
            Assert.Equal(Filter.Pixelate, back.Shapes[3].Filter);
            Assert.Equal(60, back.Flatten().PixelWidth);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    });

    [Theory]
    [InlineData(Kind.Image)]
    [InlineData(Kind.Text)]
    public void DrehenLegtNichtsFrei(Kind below) => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Plain(400, 300, Colors.White));
        doc.Shapes.Add(below == Kind.Image
            ? new() { Kind = Kind.Image, Picture = Doc.AddPicture(Wpf.Plain(200, 20, Colors.Red)), X = 25, Y = 25, W = 200, H = 20, Shadow = false }
            : new() { Kind = Kind.Text, Text = "MMMMMMMM", Size = 30, Stroke = "#FFFF0000", X = 25, Y = 25, W = 200, H = 40, Thick = 0, Shadow = false });
        doc.Shapes.Add(Box(Kind.Rect, 20, 20, 210, 50));
        Assert.False(Has(doc.Flatten(), Colors.Red));
        doc.Rotate(true);
        Assert.False(Has(doc.Flatten(), Colors.Red));
        doc.Undo();
        Assert.Equal(2, doc.Shapes.Count);
        if (below != Kind.Text) return;
        doc.Resize(200, 40);
        Assert.False(Has(doc.Flatten(), Colors.Red));
    });

    [Theory]
    [InlineData(Filter.Pixelate)]
    [InlineData(Filter.Blur)]
    public void VerpixeltDecktAuchAufDurchsichtigem(Filter f) => Wpf.Do(() =>
    {
        var px = new byte[60 * 40 * 4];
        for (var y = 0; y < 40; y++) px[(y * 60 + 25) * 4 + 3] = 255; // eine schwarze Spalte auf durchsichtigem Grund
        var doc = new Doc(Filters.Image(px, 60, 40));
        var s = Box(Kind.Obscure, 10, 10, 40, 20);
        s.Filter = f;
        doc.Shapes.Add(s);
        var flat = doc.Flatten();
        Color inside = Wpf.At(flat, 25, 20), next = Wpf.At(flat, 24, 20);
        Assert.True(inside.A == 255 && inside.R > 150, inside.ToString());
        Assert.InRange(inside.R - next.R, -25, 25);
        Assert.Equal(Colors.Black, Wpf.At(flat, 25, 5));
    });

    [Fact]
    public void AbdeckungReichtBisZurLetztenSpalte() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Grid(60, 40));
        doc.Shapes.Add(Box(Kind.Obscure, 10.9, 10.9, 20, 10));
        var flat = doc.Flatten();
        Assert.Equal(Wpf.At(flat, 20, 20), Wpf.At(flat, 29, 20)); // unverpixelt trüge jede Spalte ihren eigenen Wert
        Assert.Equal(Wpf.At(flat, 30, 10), Wpf.At(flat, 30, 19));
    });

    [Fact]
    public void KlickLaesstWiederholenStehen() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Plain(60, 40, Colors.White));
        doc.Mark();
        doc.Shapes.Add(Box(Kind.Rect, 5, 5, 20, 20));
        doc.Undo();
        var s = new Surface();
        s.Set(doc);
        s.Tool = Tool.Rect;
        s.Press(new(30, 30));
        s.Release();
        Assert.True(doc.CanRedo);
        doc.Redo();
        Assert.Single(doc.Shapes);
    });

    [Fact]
    public void AlteBilderHabenEineGrenze() => Wpf.Do(() =>
    {
        var before = Doc.Budget;
        Doc.Budget = 3 * 4 * 100 * 50;
        try
        {
            var doc = new Doc(Wpf.Plain(100, 50, Colors.White));
            for (var i = 0; i < 10; i++) doc.Rotate(true);
            var n = 0;
            while (doc.Undo()) n++;
            Assert.Equal(3, n);
        }
        finally
        {
            Doc.Budget = before;
        }
    });

    private static void Press(Window w, Key k) => w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w)!, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static void InEditor(Action<EditorWindow> test) => Wpf.Do(() =>
    {
        var (ask, styles) = (App.Settings.AskOnClose, App.Settings.Styles);
        (App.Settings.AskOnClose, App.Settings.Styles) = (false, []);
        var w = new EditorWindow(new Shot(Wpf.Plain(300, 200, Colors.White), "x")) { ShowActivated = false, Left = -5000, WindowStartupLocation = WindowStartupLocation.Manual };
        try
        {
            w.Show();
            LiveTests.Pump(() => false, 200);
            test(w);
        }
        finally
        {
            w.Close();
            (App.Settings.AskOnClose, App.Settings.Styles) = (ask, styles);
        }
    });

    [Fact]
    public void GeleerterTextKommtMitRueckgaengigWieder() => InEditor(w =>
    {
        var t = new Shape { Kind = Kind.Text, Text = "bleib", X = 10, Y = 10, W = 100, H = 30 };
        w.Doc.Shapes.Add(t);
        w.Surface.Pick(t);
        Press(w, Key.Enter);
        w.Typing!.Text = "";
        Press(w, Key.Escape); // Fokus liegt im Test nicht im Feld: dasselbe wie nach einem Klick in die Leiste
        Assert.Null(w.Typing);
        Assert.Empty(w.Doc.Shapes);
        Assert.True(w.Doc.CanUndo);
        w.Doc.Undo();
        Assert.Equal("bleib", Assert.Single(w.Doc.Shapes).Text);
    });

    [Fact]
    public void BuchstabenGehoerenDemOffenenText() => InEditor(w =>
    {
        var t = new Shape { Kind = Kind.Text, Text = "da", X = 10, Y = 10, W = 100, H = 30 };
        w.Doc.Shapes.Add(t);
        w.Surface.Pick(t);
        Press(w, Key.Enter);
        Keyboard.ClearFocus();
        Press(w, Key.R);
        Press(w, Key.Delete);
        Assert.NotNull(w.Typing);
        Assert.Equal(Tool.Select, w.Surface.Tool);
        Assert.Single(w.Doc.Shapes);
    });

    [Fact]
    public void FilterGiltNurFuerSeineArt() => InEditor(w =>
    {
        Shape high = Box(Kind.Highlight, 10, 10, 50, 20), cover = Box(Kind.Obscure, 10, 50, 50, 20);
        high.Filter = Filter.Marker;
        w.Doc.Shapes.AddRange([high, cover]);
        w.Surface.Pick(high, cover);
        var change = typeof(EditorWindow).GetMethods(BindingFlags.NonPublic | BindingFlags.Instance).Single(m => m.Name == "Change" && m.GetParameters().Length == 3);
        change.Invoke(w, ["filter", (Kind?)Kind.Highlight, (Action<Shape>)(s => s.Filter = Filter.Grayscale)]);
        Assert.Equal((Filter.Grayscale, Filter.Pixelate), (high.Filter, cover.Filter));
        Assert.False(App.Settings.Styles.ContainsKey("Obscure"));
    });
}
