using System.Windows.Media;
using GimboShot.Output;
using GimboShot.Services;

namespace GimboShot.Tests;

public class LibraryTests
{
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0);

    /// <summary>Verlauf in einem eigenen Ordner; dir enthält „bilder“ (Ordner des Nutzers) und „daten“.</summary>
    private static void With(Action<string, Library> test) => Wpf.Do(() =>
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            test(dir, new Library(Path.Combine(dir, "daten")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    });

    private static Entry Put(string dir, Library lib, string name, int days, bool own = false)
    {
        var file = Path.Combine(dir, own ? @"daten\Verlauf" : "bilder", name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, name);
        File.SetLastWriteTime(file, Now.AddDays(-days));
        return lib.Add(file, "Titel " + name, Now.AddDays(-days), 10, 10, own);
    }

    private static Library Again(string dir) => new(Path.Combine(dir, "daten"));

    [Fact]
    public void FristKuerztNurDieListe() => With((dir, lib) =>
    {
        var old = Put(dir, lib, "alt.png", 91);
        var copy = Put(dir, lib, "kopie.png", 91, own: true);
        Put(dir, lib, "neu.png", 89);
        lib.Clean(new Settings { HistoryDays = 90 }, Now).Wait();
        Assert.Equal(["neu.png"], lib.Entries.Select(e => e.Name));
        Assert.True(File.Exists(old.Path)); // gespeicherte Bilder gehören dem Nutzer
        Assert.False(File.Exists(copy.Path));
        Assert.Empty(lib.Trash);
        Assert.Single(Again(dir).Entries);
    });

    [Fact]
    public void OhneFristBleibtAlles() => With((dir, lib) =>
    {
        Put(dir, lib, "alt.png", 5000);
        lib.Delete([Put(dir, lib, "weg.png", 1)], "own").Wait();
        lib.Clean(new Settings { HistoryDays = 0, TrashDays = 0, DeleteOldFiles = true }, Now.AddYears(5)).Wait();
        Assert.Single(lib.Entries);
        Assert.Single(lib.Trash);
    });

    [Fact]
    public void AlteDateienNurAufWunschUndUnveraendert() => With((dir, lib) =>
    {
        var old = Put(dir, lib, "alt.png", 91);
        var edited = Put(dir, lib, "bearbeitet.png", 91);
        File.SetLastWriteTime(edited.Path, Now.AddDays(-2));
        lib.Clean(new Settings { HistoryDays = 90, DeleteOldFiles = true }, Now).Wait();
        Assert.False(File.Exists(old.Path));
        Assert.True(File.Exists(edited.Path));
        var t = Assert.Single(lib.Trash);
        Assert.True(lib.Restore(t).Result);
        Assert.Equal("alt.png", File.ReadAllText(old.Path));
    });

    [Fact]
    public void Hoechstzahl() => With((dir, lib) =>
    {
        for (var i = 0; i < 15; i++) Put(dir, lib, i + ".png", i);
        lib.Clean(new Settings { HistoryMax = 10 }, Now).Wait();
        Assert.Equal(Enumerable.Range(0, 10).Select(i => i + ".png"), lib.Entries.Select(e => e.Name));
        Assert.Equal(15, Directory.GetFiles(Path.Combine(dir, "bilder")).Length);
    });

    [Fact]
    public void FavoritenBleibenBeimAufraeumen() => With((dir, lib) =>
    {
        var old = Put(dir, lib, "alt.png", 500);
        var copy = Put(dir, lib, "kopie.png", 400, own: true);
        Put(dir, lib, "weg.png", 300);
        lib.Star([old, copy], true);
        for (var i = 0; i < 3; i++) Put(dir, lib, $"neu{i}.png", i);
        Assert.Equal(["weg.png"], lib.Expired(90, Now).Result.Select(e => e.Name));
        lib.Clean(new Settings { HistoryDays = 90, DeleteOldFiles = true, HistoryMax = 2 }, Now).Wait();
        Assert.Equal(["neu0.png", "neu1.png", "Titel kopie.png", "alt.png"], lib.Entries.Select(e => e.Name)); // Favoriten zählen bei der Höchstzahl nicht mit
        Assert.True(File.Exists(old.Path) && File.Exists(copy.Path));
        Assert.Equal(2, Again(dir).Entries.Count(e => e.Favorite));

        // Unter demselben Namen neu gespeichert bleibt er Favorit; von Hand löschen und zurückholen auch
        old = lib.Add(old.Path, "neu gespeichert", Now, 10, 10);
        Assert.True(old.Favorite);
        lib.Delete([old], "own").Wait();
        Assert.True(lib.Restore(Assert.Single(lib.Trash, t => t.Entry == old)).Result && old.Favorite);
        lib.Star([old, copy], false);
        lib.Clean(new Settings { HistoryDays = 90, HistoryMax = 2 }, Now).Wait();
        Assert.False(File.Exists(copy.Path));
        Assert.DoesNotContain("Favorite", File.ReadAllText(Path.Combine(dir, "daten", "verlauf.json")));
    });

    [Fact]
    public void FilterUndSternImFenster() => With((dir, lib) =>
    {
        var had = App.Library;
        App.Library = lib;
        try
        {
            foreach (var n in new[] { "a.png", "b.mp4", "c.jpg", "d.gif" }) Put(dir, lib, n, 1);
            var w = new HistoryWindow { Left = -4000, WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, ShowActivated = false };
            string[] Names() => [.. w.List.Items.Cast<System.Windows.Controls.ListBoxItem>().Select(i => Path.GetFileName(((Entry)i.Tag).Path)).Order()];
            w.Show();
            w.Show("Films");
            Assert.Equal(["b.mp4"], Names());
            w.Show("Pictures");
            Assert.Equal(["a.png", "c.jpg", "d.gif"], Names());
            w.Show("Favorites");
            Assert.Empty(Names());
            w.Show("All");
            LiveTests.Pump(() => false, 200);
            var card = w.List.Items.Cast<TileItem>().First(i => ((Entry)i.Tag).Path.EndsWith("c.jpg"));
            card.IsSelected = true;
            card.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, System.Windows.PresentationSource.FromVisual(card), 0, System.Windows.Input.Key.F) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
            LiveTests.Pump(() => false, 200);
            Assert.EndsWith("c.jpg", Assert.Single(lib.Entries, e => e.Favorite).Path);
            Assert.Same(card, w.List.Items.Cast<TileItem>().First(i => i.Tag == card.Tag)); // nur der Stern kommt dazu, die Karte bleibt
            Assert.True(card.Content is System.Windows.Controls.StackPanel { Children: [System.Windows.Controls.Grid { Children: [_, _, { Visibility: System.Windows.Visibility.Visible }] }, ..] });
            w.Show("Favorites");
            Assert.Equal(["c.jpg"], Names());
            w.Close();
        }
        finally
        {
            App.Library = had;
        }
    });

    [Fact]
    public void PapierkorbHinUndZurueck() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "a.png", 1);
        Assert.Empty(lib.Delete([e], "own").Result);
        Assert.False(File.Exists(e.Path));
        File.WriteAllText(e.Path, "inzwischen etwas anderes");
        var after = Again(dir); // Neustart
        Assert.True(after.Restore(Assert.Single(after.Trash)).Result);
        Assert.Equal("inzwischen etwas anderes", File.ReadAllText(e.Path));
        var back = Assert.Single(after.Entries);
        Assert.NotEqual(e.Path, back.Path);
        Assert.Equal("a.png", File.ReadAllText(back.Path));
        Assert.Empty(after.Trash);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WiederhergestelltesBleibt(bool own) => With((dir, lib) =>
    {
        var e = Put(dir, lib, "alt.png", 100, own);
        lib.Delete([e], "own").Wait();
        Assert.True(lib.Restore(lib.Trash[0]).Result);
        var after = Again(dir);
        after.Clean(new Settings { HistoryDays = 90, DeleteOldFiles = true }, DateTime.Now.AddMinutes(5)).Wait();
        Assert.True(File.Exists(Assert.Single(after.Entries).Path));
        after.Clean(new Settings { HistoryDays = 10, DeleteOldFiles = true }, DateTime.Now.AddDays(11)).Wait();
        Assert.Empty(after.Entries);
    });

    [Theory]
    [InlineData("{ kaputt")]
    [InlineData("")]
    [InlineData(null)]
    public void OhneListeBleibenNichtGespeicherteAufnahmen(string? content) => With((dir, lib) =>
    {
        var a = Put(dir, lib, "a.png", 100, own: true);
        var b = Put(dir, lib, "b.png", 3, own: true);
        var list = Path.Combine(dir, "daten", "verlauf.json");
        if (content == null) File.Delete(list);
        else File.WriteAllText(list, content);
        Again(dir);
        var after = Again(dir); // auch nach dem nächsten Neustart
        after.Clean(new Settings { HistoryDays = 90 }, DateTime.Now).Wait();
        Assert.Equal(2, after.Entries.Count);
        Assert.True(File.Exists(a.Path) && File.Exists(b.Path));
    });

    [Fact]
    public void ZeitsprungLoeschtNichts() => With((dir, lib) =>
    {
        lib.Delete([Put(dir, lib, "weg.png", 1)], "own").Wait();
        var copy = Put(dir, lib, "kopie.png", 1, own: true);
        var s = new Settings { HistoryDays = 90, TrashDays = 30 };
        var now = DateTime.Now;
        copy.Time = now;
        lib.Clean(s, now).Wait();
        foreach (var h in new[] { 0, 1, 20 }) lib.Clean(s, now.AddYears(5).AddHours(h)).Wait();
        Assert.Single(lib.Trash);
        Assert.Single(lib.Entries);
        lib.Clean(s, now.AddHours(30)).Wait(); // Uhr wieder richtig
        Assert.Single(lib.Trash);
        // Wirklich lange nicht benutzt: nach einem Tag geht es normal weiter
        lib.Clean(s, now.AddDays(200)).Wait();
        Assert.Single(lib.Trash);
        lib.Clean(s, now.AddDays(201.1)).Wait();
        Assert.Empty(lib.Trash);
        Assert.Empty(lib.Entries);
    });

    [Fact]
    public void FremdeDateiAmSelbenPlatzBleibt() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "alt.png", 91);
        File.WriteAllText(e.Path, "eine ganz andere, ältere Datei");
        File.SetLastWriteTime(e.Path, Now.AddDays(-400));
        Assert.Empty(lib.Expired(90, Now).Result);
        lib.Clean(new Settings { HistoryDays = 90, DeleteOldFiles = true }, Now).Wait();
        Assert.True(File.Exists(e.Path));
    });

    [Fact]
    public void UnbekannteFristenLoeschenNichts() => With((dir, lib) =>
    {
        var file = Path.Combine(dir, "settings.json");
        File.WriteAllText(file, "{ kaputt");
        var s = Settings.Load(file);
        Assert.Equal((0, 5000, 0, false, false), (s.HistoryDays, s.HistoryMax, s.TrashDays, s.DeleteOldFiles, s.SearchText));
    });

    [Fact]
    public void PapierkorbVonWindowsNurAufFestplatten()
    {
        _ = Library.HasWindowsBin(Environment.SystemDirectory); // je nach Einstellung des PCs, darf nur nicht scheitern
        Assert.False(Library.HasWindowsBin(@"\\server\freigabe\a.png"));
    }

    [Fact]
    public void PapierkorbLeertSichNachFrist() => With((dir, lib) =>
    {
        lib.Delete([Put(dir, lib, "a.png", 1)], "own").Wait();
        var file = lib.FileOf(lib.Trash[0]);
        lib.Clean(new Settings { TrashDays = 30 }, DateTime.Now.AddDays(29)).Wait();
        Assert.True(File.Exists(file));
        lib.Clean(new Settings { TrashDays = 30 }, DateTime.Now.AddDays(31)).Wait();
        Assert.False(File.Exists(file));
        Assert.Empty(Again(dir).Trash);
    });

    [Fact]
    public void OhnePapierkorbIstEsWeg() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "a.png", 1);
        lib.Delete([e], "none").Wait();
        Assert.False(File.Exists(e.Path));
        Assert.Empty(lib.Trash);
        Assert.Empty(lib.Entries);
    });

    [Fact]
    public void GesperrtesBleibtImVerlauf() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "a.png", 1);
        using (File.Open(e.Path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal([e], lib.Delete([e], "own").Result);
        Assert.Equal([e], lib.Entries);
        Assert.Empty(lib.Trash);
    });

    [Fact]
    public void KaputteListeVerliertDenPapierkorbNicht() => With((dir, lib) =>
    {
        lib.Delete([Put(dir, lib, "a.png", 1)], "own").Wait();
        File.WriteAllText(Path.Combine(dir, "daten", "verlauf.json"), "{ kaputt");
        Assert.Single(Again(dir).Trash);
        Assert.True(File.Exists(Path.Combine(dir, "daten", "verlauf.json.kaputt")));
    });

    [Fact]
    public void Suche()
    {
        List<Entry> list = [new() { Path = @"C:\x\rechnung.png", Title = "Büro", Text = "Summe 128 €\nCafé am See", Time = Now }, new() { Path = @"C:\x\b.png", Title = "Karte", Time = Now }];
        Assert.Equal(2, Library.Search(list, "").Count());
        foreach (var hit in new[] { "SUMME", "cafe see", "buro rechnung", "128" }) Assert.True(Library.Search(list, hit).Contains(list[0]), hit);
        // Das Datum zählt so, wie Windows es anzeigt
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            foreach (var (culture, date) in new[] { ("de-DE", "15.06"), ("en-US", "6/15") })
            {
                System.Globalization.CultureInfo.CurrentCulture = new(culture);
                Assert.True(Library.Search(list, date).Contains(list[0]), date);
            }
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
        Assert.Empty(Library.Search(list, "Summe Karte"));
        Assert.Contains("Café am See", Library.Snippet(list[0], "cafe"));
        Assert.Null(Library.Snippet(list[1], "karte"));
    }

    [Fact]
    public void UngespeichertesWirdErsetztSobaldEsGespeichertIst() => With((dir, lib) =>
    {
        var shot = new Shot(Wpf.Plain(20, 10, Colors.Red), "Fenster");
        lib.Keep(shot);
        var e = Assert.Single(lib.Entries);
        shot.Kept!.Value.Writing.Wait();
        Assert.True(e.Own && File.Exists(e.Path));
        var done = lib.Release(shot);
        LiveTests.Pump(() => done.IsCompleted);
        Assert.Empty(lib.Entries);
        Assert.False(File.Exists(e.Path));
    });

    [Fact]
    public void TextAusBildernUndWiederVergessen() => With((dir, lib) =>
    {
        if (!Reader.Available) return;
        var old = App.Settings;
        App.Settings = new Settings { SearchText = true };
        try
        {
            var file = Path.Combine(dir, "t.png");
            ImageFiles.Write(NewsTests.Text("Regenjacke einpacken"), file, 100);
            lib.Add(file, "", Now, 1, 1);
            var run = lib.ReadTexts();
            LiveTests.Pump(() => run.IsCompleted, 20000);
            Assert.False(lib.NoReader);
            Assert.Single(Library.Search(lib.Entries, "regenjacke"));
            Assert.Contains("Regenjacke", File.ReadAllText(Path.Combine(dir, "daten", "verlauf.json")));
            lib.ForgetTexts();
            Assert.DoesNotContain("Regenjacke", File.ReadAllText(Path.Combine(dir, "daten", "verlauf.json")));
        }
        finally
        {
            App.Settings = old;
        }
    });

    /// <summary>Ein Laufwerksbuchstabe, den es nicht gibt.</summary>
    private static string Nowhere => Enumerable.Range('D', 23).Select(c => (char)c + @":\").Reverse().First(d => !Directory.Exists(d) && new DriveInfo(d).DriveType == DriveType.NoRootDirectory);

    [Fact]
    public void AbgezogenesLaufwerkGiltNichtAlsGeloescht() => With((dir, lib) =>
    {
        var far = lib.Add(Nowhere + @"bilder\a.png", "fern", Now, 1, 1);
        var gone = Put(dir, lib, "b.png", 1);
        File.Delete(gone.Path);
        var run = lib.Delete([far, gone], "own");
        LiveTests.Pump(() => run.IsCompleted);
        Assert.Equal([far], run.Result);
        Assert.Equal([far], lib.Entries);
    });

    [Fact]
    public void GesperrteListeVerliertNeueAufnahmenNicht() => With((dir, lib) =>
    {
        Put(dir, lib, "a.png", 1);
        Entry e;
        using (File.Open(Path.Combine(dir, "daten", "verlauf.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var blind = Again(dir);
            Assert.Empty(blind.Entries);
            var shot = new Shot(Wpf.Plain(20, 10, Colors.Red), "x");
            blind.Keep(shot);
            shot.Kept!.Value.Writing.Wait();
            e = blind.Entries[0];
        }
        File.SetLastWriteTime(e.Path, DateTime.Now.AddHours(-2));
        var after = Again(dir);
        after.Clean(new Settings { HistoryDays = 0 }, DateTime.Now).Wait();
        Assert.True(File.Exists(e.Path));
        Assert.Contains(after.Entries, x => x.Path == e.Path && x.Own);
        Assert.Equal(2, after.Entries.Count);
    });

    [Fact]
    public void GeloeschtesKommtNichtAlsWiedergefundenZurueck() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "kopie.png", 1, own: true);
        using (File.Open(e.Path, FileMode.Open, FileAccess.Read, FileShare.None)) lib.Forget([e]);
        Assert.True(File.Exists(e.Path));
        var after = Again(dir);
        Assert.Empty(after.Entries);
        after.Clean(new Settings(), DateTime.Now).Wait();
        Assert.False(File.Exists(e.Path));
        Assert.Empty(Again(dir).Entries);
    });

    [Fact]
    public void SchreibgeschuetztesLaesstSichAusDemPapierkorbLoeschen() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "a.png", 1);
        File.SetAttributes(e.Path, FileAttributes.ReadOnly);
        Assert.Empty(lib.Delete([e], "own").Result);
        var file = lib.FileOf(lib.Trash[0]);
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None)) Assert.Single(lib.Purge(lib.Trash));
        Assert.Empty(lib.Purge(lib.Trash));
        Assert.False(File.Exists(file));
    });

    [Fact]
    public void PapierkorbVonWindowsMussGrossGenugSein()
    {
        Assert.False(Library.BinHolds(3L << 30, 1024, 1L << 40));
        Assert.True(Library.BinHolds(3L << 30, 4096, 1L << 40));
        Assert.True(Library.BinHolds(3L << 30, null, 1L << 40));
        Assert.False(Library.BinHolds(3L << 30, null, 60L << 30));
    }

    [Fact]
    public void VideosWerdenNieAlsBildGelesen() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "a.mp4", 1);
        lib.ForgetTexts();
        Assert.Equal("", e.Text);
    });

    [Fact]
    public void GesperrtesBildWirdSpaeterGelesen() => With((dir, lib) =>
    {
        if (!Reader.Available) return;
        var old = App.Settings;
        App.Settings = new Settings { SearchText = true };
        try
        {
            var file = Path.Combine(dir, "t.png");
            ImageFiles.Write(NewsTests.Text("Regenjacke einpacken"), file, 100);
            var e = lib.Add(file, "", Now, 1, 1);
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var run = lib.ReadTexts();
                LiveTests.Pump(() => run.IsCompleted, 20000);
                Assert.True(run.IsCompletedSuccessfully);
            }
            Assert.Null(e.Text);
            var again = lib.ReadTexts();
            LiveTests.Pump(() => again.IsCompleted, 20000);
            Assert.Contains("Regenjacke", e.Text);
        }
        finally
        {
            App.Settings = old;
        }
    });

    [Fact]
    public void VorDemBeendenIstDieKopieGeschrieben() => With((dir, lib) =>
    {
        lib.Keep(new Shot(Wpf.Plain(3000, 3000, Colors.Red), "x"));
        var done = lib.Settled(stop: true);
        LiveTests.Pump(() => done.IsCompleted, 20000);
        Assert.True(File.Exists(lib.Entries[0].Path));
    });

    [Fact]
    public void SofortGeloeschteKopieKommtNichtZurueck() => With((dir, lib) =>
    {
        lib.Keep(new Shot(Wpf.Plain(3000, 3000, Colors.Red), "x")); // schreibt noch
        lib.Forget(lib.Entries);
        var done = lib.Settled(stop: true);
        LiveTests.Pump(() => done.IsCompleted, 20000);
        Assert.Empty(Again(dir).Entries);
    });

    [Fact]
    public void AufEinAnderesLaufwerkVerschieben() => With((dir, _) =>
    {
        string a = Path.Combine(dir, "a.png"), b = Path.Combine(dir, "b.png");
        File.WriteAllText(a, "x");
        File.SetAttributes(a, FileAttributes.ReadOnly);
        Library.Carry(a, b, far: true);
        Assert.Equal([b], Directory.GetFiles(dir));
        // Das Original lässt sich lesen, aber nicht wegnehmen: es bleibt bei dem einen
        using (File.Open(b, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.ThrowsAny<IOException>(() => Library.Carry(b, a, far: true));
        Assert.Equal([b], Directory.GetFiles(dir));
    });

    [Fact]
    public void ZweimalWiederherstellenIstKeinFehler() => With((dir, lib) =>
    {
        lib.Delete([Put(dir, lib, "a.png", 1)], "own").Wait();
        var t = lib.Trash[0];
        Assert.True(lib.Restore(t).Result);
        Assert.True(lib.Restore(t).Result);
        Assert.Single(lib.Entries);
        Assert.Single(Directory.GetFiles(Path.Combine(dir, "bilder")));
    });

    /// <summary>Während ein langes Löschen läuft, aus dem Verlauf genommen: diese Datei bleibt.</summary>
    [Fact]
    public void WaehrendDesLoeschensHerausgenommen() => With((dir, lib) =>
    {
        Entry a = Put(dir, lib, "a.png", 1), b = Put(dir, lib, "b.png", 2);
        lib.Far = true;
        var run = lib.Delete([a, b], "own");
        lib.Forget([b]);
        LiveTests.Pump(() => run.IsCompleted, 10000);
        Assert.False(File.Exists(a.Path));
        Assert.True(File.Exists(b.Path));
        Assert.Equal([a], lib.Trash.Select(t => t.Entry));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BeendenHaeltLangesLoeschenAnEinUpdateNicht(bool stop) => With((dir, lib) =>
    {
        var all = Enumerable.Range(0, 5).Select(i => Put(dir, lib, i + ".png", 1)).ToList();
        lib.Far = true;
        var changed = 0;
        lib.Changed += () => changed++;
        var run = lib.Delete(all, "own");
        var done = lib.Settled(stop);
        LiveTests.Pump(() => done.IsCompleted, 10000);
        Assert.True(run.IsCompletedSuccessfully);
        Assert.Equal(1, changed); // nicht nach jeder Datei
        Assert.Equal(stop ? 4 : 0, lib.Entries.Count);
        Assert.All(lib.Entries, e => Assert.True(File.Exists(e.Path)));
        var again = Again(dir);
        Assert.Equal(stop ? 1 : 5, again.Trash.Count);
        Assert.All(again.Trash, t => Assert.Contains("bilder", t.Entry.Path)); // mit altem Ort
    });

    /// <summary>Erst vom selben Laufwerk, dann ein langes von einem anderen: Das Erste steht schon in der Liste, falls jetzt Schluss ist.</summary>
    [Fact]
    public void GemischteLaufwerkeStehenGleichInDerListe() => With((dir, lib) =>
    {
        var near = Put(dir, lib, "a.png", 1);
        var far = Put(dir, lib, "b.png", 2);
        lib.FarOnly = far.Path;
        var run = lib.Delete([near, far], "own");
        Assert.False(run.IsCompleted);
        Assert.Contains(Again(dir).Trash, t => t.Entry.Path == near.Path);
        LiveTests.Pump(() => run.IsCompleted, 10000);
        Assert.Empty(lib.Entries);
    });

    [Theory]
    [InlineData("aus")]
    [InlineData("papierkorb")]
    [InlineData("zurueckgesetzt")]
    public void AufraeumenHoertAufWennGeaendert(string what) => With((dir, lib) =>
    {
        Put(dir, lib, "a.png", 100);
        Put(dir, lib, "b.png", 101);
        lib.Far = true;
        var s = new Settings { HistoryDays = 30, DeleteOldFiles = true, KeepHistory = true, TrashMode = "none" };
        var before = App.Settings;
        try
        {
            var run = lib.Clean(s, Now);
            if (what == "aus") s.DeleteOldFiles = false;
            else if (what == "papierkorb") s.TrashMode = "own";
            else App.Settings = new();
            LiveTests.Pump(() => run.IsCompleted, 10000);
        }
        finally
        {
            App.Settings = before;
        }
        Assert.Equal(2, Directory.GetFiles(Path.Combine(dir, "bilder")).Length);
    });
}
