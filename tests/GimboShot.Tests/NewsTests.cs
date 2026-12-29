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
        var lib = App.Library;
        App.Library = new(null); // im gemeinsamen stehen die Aufnahmen anderer Tests
        var w = new EditorWindow(new Shot(Wpf.Plain(60, 40, Colors.Red), "x"), back: b => got = b) { ShowActivated = false, Left = -20000, WindowStartupLocation = WindowStartupLocation.Manual };
        w.Show();
        var run = w.ExportForTest("file");
        LiveTests.Pump(() => run.IsCompleted);
        Assert.Equal((60, 40), (got!.PixelWidth, got.PixelHeight));
        Assert.False(w.IsVisible);
        var kept = App.Library.Entries.Count;
        App.Library = lib;
        Assert.Equal(0, kept);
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

    private static GuideWindow Guide(params BitmapSource[] images)
    {
        var steps = images.Select(i =>
        {
            var s = new GuideStep([], null, "Schritt");
            s.Pack(i);
            return s;
        }).ToList();
        var g = new GuideWindow(steps) { ShowActivated = false, Left = -20000, Top = -20000, WindowStartupLocation = WindowStartupLocation.Manual };
        g.Show();
        LiveTests.Pump(() => g.IsLoaded && g.Drawn.IsCompleted, 15000);
        return g;
    }

    private static EditorWindow Edit(GuideWindow g)
    {
        var edit = Buttons(g.CardAt(0)).First(b => (string?)System.Windows.Automation.AutomationProperties.GetName(b) == L.T("Bild bearbeiten", "Edit image"));
        edit.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        LiveTests.Pump(() => g.OwnedWindows.OfType<EditorWindow>().Any(w => w.IsLoaded));
        return Assert.Single(g.OwnedWindows.OfType<EditorWindow>());
    }

    private static IEnumerable<System.Windows.Controls.Button> Buttons(DependencyObject o)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var c = VisualTreeHelper.GetChild(o, i);
            if (c is System.Windows.Controls.Button b) yield return b;
            foreach (var x in Buttons(c)) yield return x;
        }
    }

    private static void Redact(EditorWindow w)
    {
        w.Surface.Doc.Mark();
        w.Surface.Doc.Shapes.Add(new Shape { Kind = Kind.Rect, X = 5, Y = 5, W = 40, H = 30, Fill = "#FF000000" });
        Assert.True(w.Unsaved);
    }

    [Fact]
    public void KopierenUebernimmtNichtInDieAnleitung() => Wpf.Do(() =>
    {
        var old = App.Settings;
        // Ein Programm, das ohne Aufgabe sofort wieder endet; die Zwischenablage gehört dem Nutzer
        App.Settings = new() { CloseAfterExport = true, AskOnClose = false, Apps = [new() { Name = "Nichts", Exe = Path.Combine(Environment.SystemDirectory, "rundll32.exe"), Args = "" }] };
        var g = Guide(Wpf.Plain(60, 40, Colors.Red));
        try
        {
            var w = Edit(g);
            Redact(w);
            var run = w.ExportForTest("app:Nichts");
            LiveTests.Pump(() => run.IsCompleted);
            Assert.True(run.Result);
            Assert.True(w.Unsaved && w.IsVisible);
            // Auch als Projekt ist es nur eine Kopie
            var project = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + Project.Extension);
            Assert.True(w.SaveTo(project));
            File.Delete(project);
            Assert.True(w.Unsaved);
            var asked = 0;
            Ui.Answer = _ =>
            {
                asked++;
                return 2;
            };
            w.Close(); // fragt trotz „Beim Schließen nicht fragen“
            Assert.True(asked == 1 && w.IsVisible);
        }
        finally
        {
            Ui.Answer = _ => 1;
            g.Close();
            Ui.Answer = null;
            App.Settings = old;
        }
    });

    [Fact]
    public void AnleitungSchliesstErstNachDemEditor() => Wpf.Do(() =>
    {
        var g = Guide(Wpf.Plain(60, 40, Colors.Red));
        try
        {
            var w = Edit(g);
            Assert.Same(w, Edit(g)); // kein zweiter Editor für denselben Schritt
            Redact(w);
            g.Saved(); // schon einmal als PDF gespeichert
            var asked = new List<string>();
            Ui.Answer = q =>
            {
                asked.Add(q);
                return 2; // Abbrechen
            };
            g.Close();
            Assert.True(g.IsVisible && w.IsVisible);
            Assert.Equal([L.T("Änderungen übernehmen?", "Apply the changes?")], asked);
            Ui.Answer = q =>
            {
                asked.Add(q);
                return q == asked[0] ? 0 : 2; // Übernehmen, dann die Anleitung doch offen lassen
            };
            g.Close();
            Assert.True(g.IsVisible);
            Assert.False(w.IsVisible);
            Assert.Equal(L.T("Anleitung speichern?", "Save the guide?"), asked[^1]); // weiß, dass sie wieder ungespeichert ist
            var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
            var run = g.SaveTo(Path.Combine(dir, "a.pdf"));
            LiveTests.Pump(() => run.IsCompleted, 15000);
            Assert.True(run.Result);
            Assert.False(g.Unsaved);
            Assert.Equal(["a.pdf"], Directory.GetFiles(dir).Select(Path.GetFileName));
            Directory.Delete(dir, true);
        }
        finally
        {
            Ui.Answer = _ => 1;
            g.Close();
            Ui.Answer = null;
        }
    });

    /// <summary>Beenden, während das PDF noch geschrieben wird: warten, bei einem Fehler nichts verlieren, und ein Editor von zwischendurch fragt auch noch.</summary>
    [Fact]
    public void BeendenWartetAufDasPdf() => Wpf.Do(() =>
    {
        var g = Guide(Wpf.Plain(60, 40, Colors.Red));
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        var file = Path.Combine(dir, "a.pdf");
        var asked = new List<string>();
        try
        {
            // Datei gesperrt: gleich beim Melden gilt sie wieder als ungespeichert, dann „Abbrechen“
            Ui.Answer = q =>
            {
                Assert.True(g.Unsaved);
                asked.Add(q);
                return 2;
            };
            using (var held = File.Create(file))
            {
                var run = g.SaveTo(file);
                g.Close();
                g.Close(); // zweimal: Going bleibt das laufende
                Assert.False(g.Going.IsCompleted);
                var quit = App.CloseAll();
                LiveTests.Pump(() => quit.IsCompleted, 15000);
                Assert.False(quit.Result);
                Assert.True(g.IsVisible && g.Unsaved);
                Assert.Equal([L.T("Nicht gespeichert", "Not saved"), L.T("Anleitung speichern?", "Save the guide?")], asked);
            }

            // „Als PDF speichern“, währenddessen einen Schritt schwärzen: Der Editor fragt noch
            asked.Clear();
            g.Target = file;
            Ui.Answer = q =>
            {
                asked.Add(q);
                return q == L.T("Anleitung speichern?", "Save the guide?") ? 0 : 2;
            };
            var again = App.CloseAll();
            var w = Edit(g);
            Redact(w);
            LiveTests.Pump(() => again.IsCompleted, 15000);
            Assert.False(again.Result);
            Assert.True(g.IsVisible && w.IsVisible);
            Assert.Equal(L.T("Änderungen übernehmen?", "Apply the changes?"), asked[^1]);

            // Übernehmen und speichern: jetzt geht alles zu
            Ui.Answer = _ => 0;
            var last = App.CloseAll();
            LiveTests.Pump(() => last.IsCompleted, 15000);
            Assert.True(last.Result);
            Assert.False(g.IsVisible || w.IsVisible);
            Assert.True(new FileInfo(file).Length > 0);
        }
        finally
        {
            Ui.Answer = _ => 1;
            g.Close();
            Ui.Answer = null;
            Directory.Delete(dir, true);
        }
    });

    [Fact]
    public void GesperrtesPdfLaesstNichtsLiegen() => Wpf.Do(() =>
    {
        var g = Guide(Wpf.Plain(60, 40, Colors.Red));
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            Ui.Answer = _ => 0;
            var file = Path.Combine(dir, "a.pdf");
            using (File.Create(file))
            {
                var run = g.SaveTo(file);
                LiveTests.Pump(() => run.IsCompleted, 15000);
                Assert.False(run.Result);
            }
            Assert.True(g.Unsaved);
            Assert.Equal(["a.pdf"], Directory.GetFiles(dir).Select(Path.GetFileName));
        }
        finally
        {
            Ui.Answer = _ => 1;
            g.Close();
            Ui.Answer = null;
            Directory.Delete(dir, true);
        }
    });

    [Fact]
    public void LeisteDerAnleitungFragtUndZaehltRichtig() => Wpf.Do(() =>
    {
        var bar = new GuideBar { ShowActivated = false };
        Click C() => new(Wpf.Plain(20, 20, Colors.Red), new(5, 5), false, "", "");
        for (var i = 0; i < 201; i++) bar.AddForTest(C());
        bar.Show();
        LiveTests.Pump(() => bar.Steps.Count == 200 && bar.IsLoaded, 15000);
        LiveTests.Pump(() => false, 100);
        var last = bar.Steps[^1].Text;
        bar.TwiceForTest(); // der 201. Klick wurde keiner
        Assert.Equal(last, bar.Steps[^1].Text);
        var asked = 0;
        Ui.Answer = _ =>
        {
            asked++;
            return asked == 1 ? 1 : 0; // erst weitermachen, dann verwerfen
        };
        try
        {
            bar.CloseOnce();
            LiveTests.Pump(() => asked == 1);
            Assert.True(bar.IsVisible);
            Assert.Equal(200, bar.Steps.Count);
            bar.CloseOnce();
            LiveTests.Pump(() => !bar.IsVisible);
            Assert.False(bar.IsVisible);
        }
        finally
        {
            Ui.Answer = null;
            bar.CloseFreely();
            bar.CloseOnce();
        }
    });

    [Fact]
    public void KaputterSchrittKostetNichtDieAnleitung() => Wpf.Do(() =>
    {
        var bad = new GuideStep([], null, "kaputt");
        var good = new GuideStep([], null, "gut");
        good.Pack(Wpf.Plain(60, 1000, Colors.Red));
        Assert.Equal((0, 1000), (bad.High, good.High));
        var g = new GuideWindow([bad, good]) { ShowActivated = false, Left = -20000, WindowStartupLocation = WindowStartupLocation.Manual };
        g.Show();
        LiveTests.Pump(() => g.Drawn.IsCompleted, 15000);
        Assert.True(g.Drawn.IsCompletedSuccessfully);
        // Lässt sich ein Bild nicht zeichnen, ist nichts gespeichert, und das wird gesagt
        var asked = 0;
        Ui.Answer = _ => ++asked;
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
        var run = g.SaveTo(file);
        LiveTests.Pump(() => run.IsCompleted, 15000);
        Ui.Answer = null;
        Assert.False(run.Result || File.Exists(file));
        Assert.True(g.Unsaved && asked == 1);
        g.Saved();
        g.Close();
        Assert.False(g.IsVisible);
    });

    [Fact]
    public void PdfTextIstDasWasDasteht() => Wpf.Do(() =>
    {
        var data = Pdf.Guide("", [("\U0010FFFD nein?\u00A0ja", Wpf.Plain(9, 9, Colors.Red))]);
        // Alle gepackten Teile durchsehen: in der Zeichenliste steht das Fragezeichen, nicht das Zeichen, das es nicht gibt
        var all = new System.Text.StringBuilder();
        for (var i = 0; i < data.Length - 8; i++)
            if (data.AsSpan(i, 7).SequenceEqual("stream\n"u8) && data[i - 1] == (byte)'\n')
                try
                {
                    using var z = new System.IO.Compression.ZLibStream(new MemoryStream(data, i + 7, data.Length - i - 7), System.IO.Compression.CompressionMode.Decompress);
                    using var r = new StreamReader(z, System.Text.Encoding.Latin1);
                    all.Append(r.ReadToEnd());
                }
                catch (InvalidDataException) { }
        var map = all.ToString();
        Assert.Contains("<003F>", map);
        Assert.Contains("<0020>", map);
        Assert.DoesNotContain("<00A0>", map);
        Assert.DoesNotContain("<DBFFDFFD>", map);
    });

    [Theory]
    [InlineData(unchecked((int)0x94000000), "#32768", true)]
    [InlineData(unchecked((int)0x96000000), "Shell_TrayWnd", false)]
    [InlineData(unchecked((int)0x96000000), "Progman", false)]
    [InlineData(0x14CF0000, "CabinetWClass", false)]
    [InlineData(unchecked((int)0x94C80000), "#32770", false)] // Dialog mit Titelleiste
    public void NurMenuesNehmenDasFensterDahinterMit(int style, string type, bool menu) => Assert.Equal(menu, ClickWatch.IsMenu(style, type));

    [Fact]
    public void UmbenanntesProgrammBleibtInDenVorlagen()
    {
        var s = new Settings { Targets = ["file", "app:Paint"], Presets = [new() { Targets = ["app:Paint", "clip"] }] };
        SettingsWindow.Retarget(s, "app:Paint", "app:MS Paint");
        Assert.Equal(["file", "app:MS Paint"], s.Targets);
        Assert.Equal(["app:MS Paint", "clip"], s.Presets[0].Targets);
        SettingsWindow.Retarget(s, "app:MS Paint", null);
        Assert.Equal(["clip"], s.Presets[0].Targets);
    }

    [Fact]
    public void VergleichMerktSichKeineAltenEinstellungen() => Wpf.Do(() =>
    {
        var old = App.Settings;
        App.Settings = new() { CompareTolerance = 77 };
        try
        {
            var shot = new Shot(Wpf.Plain(60, 40, Colors.Red), "x");
            var w = new CompareWindow(shot, shot, 0) { ShowActivated = false, Left = -20000, WindowStartupLocation = WindowStartupLocation.Manual };
            w.Show();
            var fresh = App.Settings = new();
            var slider = Sliders(w).First();
            slider.Value = 40;
            Assert.Equal(40, fresh.CompareTolerance);
            w.Close();
        }
        finally
        {
            App.Settings = old;
        }
        static IEnumerable<System.Windows.Controls.Slider> Sliders(DependencyObject o)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var c = VisualTreeHelper.GetChild(o, i);
                if (c is System.Windows.Controls.Slider s) yield return s;
                foreach (var x in Sliders(c)) yield return x;
            }
        }
    });
}
