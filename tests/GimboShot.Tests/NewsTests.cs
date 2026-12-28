using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Output;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace GimboShot.Tests;

/// <summary>Vergleich, Anleitung, Text im Bild und Vorlagen.</summary>
public class NewsTests
{
    internal static BitmapSource Text(params string[] lines) => Differ.Draw(700, 40 + lines.Length * 60, dc =>
    {
        dc.DrawRectangle(Brushes.White, null, new(0, 0, 700, 40 + lines.Length * 60));
        for (var i = 0; i < lines.Length; i++)
            dc.DrawText(new FormattedText(lines[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 28, Brushes.Black, 1), new(20, 20 + i * 60));
    });

    private static BitmapSource With(BitmapSource b, Color c, params Rect[] at) => Differ.Draw(b.PixelWidth, b.PixelHeight, dc =>
    {
        dc.DrawImage(b, new(0, 0, b.PixelWidth, b.PixelHeight));
        foreach (var r in at) dc.DrawRectangle(new SolidColorBrush(c), null, r);
    });

    [Fact]
    public void VergleichFindetGenauDieAenderungen() => Wpf.Do(() =>
    {
        var a = Wpf.Plain(300, 200, Colors.White);
        Assert.Empty(Differ.Find(a, a, 0));
        var b = With(a, Colors.Black, new(10, 12, 31, 9), new(200, 150, 100, 50));
        Assert.Equal([new(10, 12, 31, 9), new(200, 150, 100, 50)], Differ.Find(a, b, 24));
        var faint = With(a, Color.FromRgb(240, 240, 240), new Rect(50, 50, 20, 20));
        Assert.Empty(Differ.Find(a, faint, 24));
        Assert.Single(Differ.Find(a, faint, 10));
        // Verschieden große Bilder: verglichen wird das Gemeinsame
        Assert.Empty(Differ.Find(a, Wpf.Plain(100, 400, Colors.White), 0));
        Assert.Equal((300, 200), (Differ.Marked(b, Differ.Find(a, b, 24)).PixelWidth, 200));
        Assert.Equal(Colors.Black, Wpf.At(Differ.Beside(a, b, "a", "b"), 300 + 16 + 205, 34 + 155));
    });

    [Fact]
    public void AnleitungAlsPdf() => Wpf.Do(() =>
    {
        var red = Wpf.Plain(400, 300, Colors.Red);
        var steps = Enumerable.Range(1, 5).Select(i => (i == 2 ? string.Join(' ', Enumerable.Repeat("Ein langer Text mit Umlauten äöüß €", 30)) : $"Schritt „{i}“ 😀 (\\)", (BitmapSource)red)).ToList();
        var data = Pdf.Guide("Prüfung", steps);
        // Windows selbst muss es lesen und zeichnen können
        var (pages, page) = Task.Run(async () =>
        {
            using var s = new InMemoryRandomAccessStream();
            using (var w = new DataWriter(s.GetOutputStreamAt(0)))
            {
                w.WriteBytes(data);
                await w.StoreAsync();
            }
            var pdf = await PdfDocument.LoadFromStreamAsync(s);
            using var p = pdf.GetPage(0);
            using var o = new InMemoryRandomAccessStream();
            await p.RenderToStreamAsync(o);
            var bytes = new byte[o.Size];
            using var r = new DataReader(o.GetInputStreamAt(0));
            await r.LoadAsync((uint)o.Size);
            r.ReadBytes(bytes);
            return (pdf.PageCount, bytes);
        }).Result;
        Assert.InRange(pages, 2u, 5u);
        var px = Filters.Pixels(ImageFiles.Read(new MemoryStream(page)));
        int reds = 0, dark = 0;
        for (var i = 0; i < px.Length; i += 4)
            if (px[i + 2] > 200 && px[i + 1] < 40) reds++;
            else if (px[i + 2] < 80 && px[i + 1] < 80) dark++;
        Assert.True(reds > 20000, $"Bild fehlt: {reds}");
        Assert.True(dark > 500, $"Schrift fehlt: {dark}");
    });

    [Fact]
    public void AnleitungLeer() => Wpf.Do(() => Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(Pdf.Guide("", [("", Wpf.Plain(1, 1, Colors.Red))]), 0, 8)));

    [Theory]
    [InlineData("Datei", "menu", false, "Im Menü „Datei“ wählen")]
    [InlineData("OK", "button", false, "Auf „OK“ klicken")]
    [InlineData("OK", "button", true, "Rechtsklick auf „OK“")]
    [InlineData("", "field", false, "In das Feld klicken")]
    [InlineData(" \r\n", "", false, "Hier klicken")]
    public void SchrittText(string name, string kind, bool right, string text) => Wpf.Do(() => Assert.Equal(text, GuideStep.Describe(new(Wpf.Plain(1, 1, Colors.Red), new(), right, name, kind))));

    [Fact]
    public void SchrittMitRing() => Wpf.Do(() =>
    {
        var s = new GuideStep([], new(50, 50), "x");
        s.Pack(Wpf.Plain(100, 100, Colors.White));
        Assert.Equal(Colors.White, Wpf.At(s.Image(false), 72, 50));
        Assert.True(Wpf.At(s.Image(true), 72, 50) is { R: > 200, G: < 100 });
        s.Replace(Wpf.Plain(100, 100, Colors.Blue)); // im Editor bearbeitet: kein zweiter Ring
        Assert.Equal(Colors.Blue, Wpf.At(s.Image(true), 72, 50));
    });

    [Fact]
    public void BearbeitenGibtAnDieAnleitungZurueck() => Wpf.Do(() =>
    {
        BitmapSource? got = null;
        var w = new EditorWindow(new Shot(Wpf.Plain(60, 40, Colors.Red), "x"), back: b => got = b) { ShowActivated = false, Left = -20000, WindowStartupLocation = WindowStartupLocation.Manual };
        w.Show();
        var run = w.ExportForTest("file");
        LiveTests.Pump(() => run.IsCompleted);
        Assert.Equal((60, 40), (got!.PixelWidth, got.PixelHeight));
        Assert.False(w.IsVisible);
        Assert.DoesNotContain(App.Library.Entries, e => e.Title == "x");
    });

    private static Word W(string t, double x, double y) => new(t, new(x, y, 40, 20));

    [Fact]
    public void TextImBildMarkieren() => Wpf.Do(() =>
    {
        var s = EditorTests.On(new Doc(Wpf.Plain(400, 200, Colors.White)), Tool.Words);
        s.Lines = [[W("Drei", 10, 10), W("Tage", 60, 10), W("am", 110, 10)], [W("See", 10, 50), W("ruhig", 60, 50)]];
        void Drag(Point a, Point b)
        {
            s.Press(a);
            s.MoveTo(b);
            s.Release();
        }
        Drag(new(70, 20), new(20, 60));
        Assert.Equal("Tage am" + Environment.NewLine + "See", s.MarkedText);
        Drag(new(20, 60), new(70, 20)); // rückwärts gezogen ist dasselbe
        Assert.Equal("Tage am" + Environment.NewLine + "See", s.MarkedText);
        s.Press(new(70, 20));
        s.Release();
        Assert.Equal("Tage", s.MarkedText);
        s.Press(new(300, 180));
        s.Release();
        Assert.Equal("", s.MarkedText);
        s.MarkAllText();
        Assert.Equal("Drei Tage am" + Environment.NewLine + "See ruhig", s.MarkedText);
        Assert.Empty(s.Doc.Shapes);
        s.Tool = Tool.Select;
        Assert.Null(s.Lines);
    });

    [Fact]
    public void ErkennungAusDemOberflaechenThread() => Wpf.Do(() =>
    {
        if (!Reader.Available) return;
        var run = Reader.Lines(Text("Regenjacke einpacken", "Abfahrt Freitag"));
        LiveTests.Pump(() => run.IsCompleted, 20000);
        Assert.Contains("Regenjacke", string.Join(' ', run.Result.SelectMany(l => l).Select(w => w.Text)));
    });

    [Fact]
    public void VorlageBleibtUndWirdGeprueft() => Wpf.Do(() =>
    {
        var s = new Settings { Presets = [new() { Name = "Blog", Mode = Mode.PickWindow, Effect = "shadow", Format = "jpg", Folder = @"C:\x", Delay = 3, Targets = ["clip"] }, new() { Mode = (Mode)99, Effect = "gibtsnicht", Format = "exe", Folder = " ", Delay = 900 }] };
        var t = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(s))!;
        foreach (var x in t.Presets) x.Checked();
        Assert.Equal(("Blog", Mode.PickWindow, "shadow", "jpg", @"C:\x", 3), (t.Presets[0].Name, t.Presets[0].Mode, t.Presets[0].Effect, t.Presets[0].Format, t.Presets[0].Folder, t.Presets[0].Delay));
        Assert.Equal((Mode.Region, "", null, null, 30), (t.Presets[1].Mode, t.Presets[1].Effect, t.Presets[1].Format, t.Presets[1].Folder, t.Presets[1].Delay));
    });

    [Fact]
    public void VorlageSpeichertInEigenenOrdnerUndFormat() => Wpf.Do(() =>
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot");
        var old = App.Settings;
        App.Settings = new Settings { Folder = @"Z:\gibt\es\nicht", Format = "png", Pattern = "v", Notify = false, CopyPath = false, KeepHistory = false };
        try
        {
            foreach (var e in Preset.Effects) Assert.NotNull(new Preset { Effect = e }.Finish(Wpf.Plain(80, 60, Colors.Red)));
            var shot = new Shot(new Preset { Effect = "gray" }.Finish(Wpf.Plain(30, 20, Colors.Red)), "") { Folder = dir.FullName, Format = "jpg" };
            var run = Targets.RunChosen(shot, ["file"]);
            LiveTests.Pump(() => run.IsCompleted);
            var c = Wpf.At(ImageFiles.Read(Path.Combine(dir.FullName, "v.jpg")), 5, 5);
            Assert.InRange(c.R - c.B, -3, 3);
        }
        finally
        {
            App.Settings = old;
            dir.Delete(true);
        }
    });
}
