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
    [InlineData(Kind.Text)]
    [InlineData(Kind.Bubble)]
    [InlineData(Kind.Counter)]
    public void GefuelltesDecktNachDemDrehenNochImmer(Kind k) => Wpf.Do(() =>
    {
        // Rote Zeile fest im Bild, darüber ein gefülltes Element
        var px = Filters.Pixels(Wpf.Plain(400, 300, Colors.White));
        var w = k == Kind.Counter ? 14 : 200;
        for (var y = 110; y < 120; y++)
            for (var x = 100; x < 100 + w; x++) (px[(y * 400 + x) * 4], px[(y * 400 + x) * 4 + 1]) = (0, 0);
        var doc = new Doc(Filters.Image(px, 400, 300));
        var s = k == Kind.Counter ? Box(k, 92, 100, 30, 30) : Box(k, 95, 95, w + 10, 40);
        (s.Text, s.Stroke, s.TailX, s.TailY) = (" ", "#FF000000", 20, 60);
        doc.Shapes.Add(s);
        Assert.False(Has(doc.Flatten(), Colors.Red));
        doc.Rotate(true);
        Assert.False(Has(doc.Flatten(), Colors.Red));
        Assert.Equal(k == Kind.Counter, doc.Shapes.Count == 1);
    });

    [Theory]
    [InlineData("schmal", Kind.Text), InlineData("rahmen", Kind.Text), InlineData("rahmen", Kind.Bubble), InlineData("zeichen", Kind.Text), InlineData("oval", Kind.Counter), InlineData("klein", Kind.Bubble)]
    public void AuchUngewoehnlicheAbdeckungHaelt(string how, Kind k) => Wpf.Do(() =>
    {
        var s = Box(k, 100, 100, 200, how == "oval" ? 60 : 50, how is "rahmen" or "schmal" or "zeichen" ? "#00FFFFFF" : "#FF000000");
        (s.Text, s.TailX, s.TailY, s.Size) = (how == "zeichen" ? "██████" : " ", 40, 90, 40);
        if (how is "rahmen" or "schmal") s.Thick = how == "rahmen" ? 30 : 3;
        // Rot genau dort, wo das Element deckt
        var probe = new Doc(Wpf.Plain(400, 300, Colors.White));
        probe.Shapes.Add(s.Clone());
        var px = Filters.Pixels(probe.Flatten());
        for (var i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2]) = px[i + 2] == 0 ? ((byte)0, (byte)0, (byte)255) : ((byte)255, (byte)255, (byte)255);
        var doc = new Doc(Filters.Image(px, 400, 300));
        doc.Shapes.Add(s);
        Assert.False(Has(doc.Flatten(), Colors.Red));
        if (how == "klein") Assert.False(doc.Resize(160, 120));
        else Assert.True(doc.Rotate(true));
        Assert.False(Has(doc.Flatten(), Colors.Red));
    });

    [Fact]
    public void NurDasNoetigeWirdFestUebernommen() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Plain(400, 300, Colors.White));
        doc.Shapes.AddRange([Box(Kind.Rect, 10, 10, 30, 30), Box(Kind.Bubble, 100, 100, 80, 40, "#FFFFFFFF"), Box(Kind.Rect, 200, 10, 30, 30), Box(Kind.Counter, 300, 10, 30, 30)]);
        Assert.True(doc.Rotate(true));
        Assert.Equal([Kind.Rect, Kind.Counter], doc.Shapes.Select(s => s.Kind));
        doc.Undo();
        Assert.Equal(4, doc.Shapes.Count);
        doc.Shapes.Insert(0, Box(Kind.Counter, 5, 200, 30, 30));
        Assert.True(doc.Rotate(true)); // sonst stünde auf dem zweiten Zähler wieder eine 1
        Assert.Empty(doc.Shapes);
    });

    [Fact]
    public void SchwarzerTextmarkerDecktWeiter() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Plain(400, 300, Colors.White));
        doc.Shapes.Add(new() { Kind = Kind.Text, Text = "MMMMMM", Size = 24, Stroke = "#FFFF0000", X = 60, Y = 60, W = 200, H = 34, Thick = 0, Shadow = false });
        var s = Box(Kind.Highlight, 50, 50, 230, 60);
        s.Filter = Filter.Marker;
        doc.Shapes.Add(s);
        Assert.False(Has(doc.Flatten(), Colors.Red));
        doc.Rotate(true);
        Assert.False(Has(doc.Flatten(), Colors.Red));
    });

    [Theory]
    [InlineData("sc#1,2"), InlineData("Unsinn"), InlineData(""), InlineData("ContextColor x")]
    public void UnsinnigeFarbeWirftNicht(string c) => Wpf.Do(() => _ = Painter.Color(c));

    // Während ein Ziel noch arbeitet, zeichnet man weiter: das Neue ist damit nicht gespeichert
    [Fact]
    public void WeitergezeichnetesGiltNichtAlsGespeichert() => InEditor(w =>
    {
        var all = Application.Current.Windows.OfType<EditorWindow>().ToArray();
        var wait = (Window)Activator.CreateInstance(typeof(Capture.Overlay), BindingFlags.NonPublic | BindingFlags.Instance, null,
            [Wpf.Plain(5, 5, Colors.White), new Int32Rect(0, 0, 5, 5), new List<Capture.WindowInfo>(), Capture.Pick.Region, null], null)!; // offene Auswahl: das Ziel wartet
        var run = w.ExportForTest("editor");
        Assert.False(run.IsCompleted);
        w.Doc.Mark();
        w.Doc.Shapes.Add(Box(Kind.Rect, 5, 5, 10, 10));
        wait.Close();
        LiveTests.Pump(() => run.IsCompleted, 5000);
        Assert.True(run.Result);
        Assert.True(Dirty(w));
        foreach (var e in Application.Current.Windows.OfType<EditorWindow>().Except(all).ToArray()) e.Close();
    });

    [Fact]
    public void DickerStrichDecktWeiter() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Plain(400, 300, Colors.White));
        doc.Shapes.Add(new() { Kind = Kind.Text, Text = "MMMMMM", Size = 24, Stroke = "#FFFF0000", X = 60, Y = 60, W = 200, H = 34, Thick = 0, Shadow = false });
        doc.Shapes.Add(new() { Kind = Kind.Line, X = 40, Y = 77, W = 260, H = 0, Thick = 40, Stroke = "#FF000000", Shadow = false });
        Assert.False(Has(doc.Flatten(), Colors.Red));
        doc.Rotate(false);
        Assert.False(Has(doc.Flatten(), Colors.Red));

        var px = Filters.Pixels(Wpf.Plain(400, 300, Colors.White));
        for (var y = 65; y < 90; y++)
            for (var x = 60; x < 260; x++) (px[(y * 400 + x) * 4], px[(y * 400 + x) * 4 + 1]) = (0, 0);
        doc = new Doc(Filters.Image(px, 400, 300));
        doc.Shapes.Add(new() { Kind = Kind.Line, X = 40, Y = 77, W = 260, H = 0, Thick = 34, Stroke = "#FF000000", Shadow = false });
        doc.Resize(200, 300);
        Assert.False(Has(doc.Flatten(), Colors.Red));
    });

    [Theory]
    [InlineData(Filter.Pixelate, 12)]
    [InlineData(Filter.Blur, 8)]
    [InlineData(Filter.Pixelate, 80)]
    public void VergroessernMachtNichtsLesbar(Filter f, double amount) => Wpf.Do(() =>
    {
        var px = new byte[240 * 120 * 4];
        for (var i = 0; i < 240 * 120; i++) px.AsSpan(i * 4, 4).Fill((i % 240 / 6 + i / 240 / 6) % 2 == 0 ? (byte)255 : (byte)0);
        for (var i = 3; i < px.Length; i += 4) px[i] = 255;
        var doc = new Doc(Filters.Image(px, 240, 120));
        var s = Box(Kind.Obscure, 0, 0, 240, 120);
        (s.Filter, s.Amount) = (f, amount);
        doc.Shapes.Add(s);
        int Contrast(int margin)
        {
            var p = Filters.Pixels(doc.Flatten());
            var v = Enumerable.Range(margin, doc.Height - 2 * margin).SelectMany(y => Enumerable.Range(margin, doc.Width - 2 * margin).Select(x => p[(y * doc.Width + x) * 4])).ToArray();
            return v.Max() - v.Min();
        }
        var before = Contrast(12);
        doc.Resize(960, 480);
        Assert.InRange(Contrast(48), 0, before + 6);
    });

    [Fact]
    public void DrehenSammeltKeineBilderAn() => Wpf.Do(() =>
    {
        var doc = new Doc(Wpf.Plain(60, 40, Colors.White));
        var id = Doc.AddPicture(Wpf.Grid(8, 5));
        doc.Shapes.Add(new() { Kind = Kind.Image, Picture = id, W = 8, H = 5 });
        var before = Doc.Pictures.Count;
        for (var i = 0; i < 20; i++) doc.Rotate(i % 7 != 3);
        Assert.InRange(Doc.Pictures.Count - before, 1, 3);
        while (doc.Shapes[0].Picture != id) doc.Rotate(true);
        Assert.Equal((8, 5), (doc.Shapes[0].W, doc.Shapes[0].H));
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
    public void LeerGelassenerTextHinterlaesstNichts() => InEditor(w =>
    {
        w.Doc.Mark();
        w.Doc.Shapes.Add(Box(Kind.Rect, 5, 5, 10, 10));
        w.Doc.Undo();
        var revision = w.Doc.Revision;
        w.Surface.Tool = Tool.Text;
        w.Surface.Press(new(40, 40));
        w.Surface.Release();
        Assert.NotNull(w.Typing);
        var change = typeof(EditorWindow).GetMethods(BindingFlags.NonPublic | BindingFlags.Instance).Single(m => m.Name == "Change" && m.GetParameters().Length == 2);
        change.Invoke(w, ["stroke", (Action<Shape>)(s => s.Stroke = "#FF00FF00")]);
        Press(w, Key.Escape);
        Assert.Null(w.Typing);
        Assert.Equal(revision, w.Doc.Revision);
        Assert.False(w.Doc.CanUndo);
        Assert.True(w.Doc.CanRedo);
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
        w.UpdateLayout();
        // Über den echten Umschalter in der Leiste, je nachdem, welches der beiden sie zeigt
        static IEnumerable<DependencyObject> All(DependencyObject o) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(o)).Select(i => VisualTreeHelper.GetChild(o, i)).SelectMany(c => All(c).Prepend(c));
        var other = All(w).OfType<RadioButton>().Single(r => r.Content is "Graustufen" or "Weichzeichnen");
        other.IsChecked = true;
        Assert.Equal((string)other.Content == "Graustufen" ? (Filter.Grayscale, Filter.Pixelate) : (Filter.Marker, Filter.Blur), (high.Filter, cover.Filter));
        Assert.Single(App.Settings.Styles);
    });
}
