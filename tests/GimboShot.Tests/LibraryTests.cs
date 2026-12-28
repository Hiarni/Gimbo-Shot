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
        lib.Clean(new Settings { HistoryDays = 90 }, Now);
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
        lib.Delete([Put(dir, lib, "weg.png", 1)], "own");
        lib.Clean(new Settings { HistoryDays = 0, TrashDays = 0, DeleteOldFiles = true }, Now.AddYears(5));
        Assert.Single(lib.Entries);
        Assert.Single(lib.Trash);
    });

    [Fact]
    public void AlteDateienNurAufWunschUndUnveraendert() => With((dir, lib) =>
    {
        var old = Put(dir, lib, "alt.png", 91);
        var edited = Put(dir, lib, "bearbeitet.png", 91);
        File.SetLastWriteTime(edited.Path, Now.AddDays(-2));
        lib.Clean(new Settings { HistoryDays = 90, DeleteOldFiles = true }, Now);
        Assert.False(File.Exists(old.Path));
        Assert.True(File.Exists(edited.Path));
        var t = Assert.Single(lib.Trash);
        Assert.True(lib.Restore(t));
        Assert.Equal("alt.png", File.ReadAllText(old.Path));
    });

    [Fact]
    public void Hoechstzahl() => With((dir, lib) =>
    {
        for (var i = 0; i < 15; i++) Put(dir, lib, i + ".png", i);
        lib.Clean(new Settings { HistoryMax = 10 }, Now);
        Assert.Equal(Enumerable.Range(0, 10).Select(i => i + ".png"), lib.Entries.Select(e => e.Name));
        Assert.Equal(15, Directory.GetFiles(Path.Combine(dir, "bilder")).Length);
    });

    [Fact]
    public void PapierkorbHinUndZurueck() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "a.png", 1);
        Assert.Empty(lib.Delete([e], "own"));
        Assert.False(File.Exists(e.Path));
        File.WriteAllText(e.Path, "inzwischen etwas anderes");
        var after = Again(dir); // Neustart
        Assert.True(after.Restore(Assert.Single(after.Trash)));
        Assert.Equal("inzwischen etwas anderes", File.ReadAllText(e.Path));
        var back = Assert.Single(after.Entries);
        Assert.NotEqual(e.Path, back.Path);
        Assert.Equal("a.png", File.ReadAllText(back.Path));
        Assert.Empty(after.Trash);
    });

    [Fact]
    public void PapierkorbLeertSichNachFrist() => With((dir, lib) =>
    {
        lib.Delete([Put(dir, lib, "a.png", 1)], "own");
        var file = lib.FileOf(lib.Trash[0]);
        lib.Clean(new Settings { TrashDays = 30 }, DateTime.Now.AddDays(29));
        Assert.True(File.Exists(file));
        lib.Clean(new Settings { TrashDays = 30 }, DateTime.Now.AddDays(31));
        Assert.False(File.Exists(file));
        Assert.Empty(Again(dir).Trash);
    });

    [Fact]
    public void OhnePapierkorbIstEsWeg() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "a.png", 1);
        lib.Delete([e], "none");
        Assert.False(File.Exists(e.Path));
        Assert.Empty(lib.Trash);
        Assert.Empty(lib.Entries);
    });

    [Fact]
    public void GesperrtesBleibtImVerlauf() => With((dir, lib) =>
    {
        var e = Put(dir, lib, "a.png", 1);
        using (File.Open(e.Path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal([e], lib.Delete([e], "own"));
        Assert.Equal([e], lib.Entries);
        Assert.Empty(lib.Trash);
    });

    [Fact]
    public void KaputteListeVerliertDenPapierkorbNicht() => With((dir, lib) =>
    {
        lib.Delete([Put(dir, lib, "a.png", 1)], "own");
        File.WriteAllText(Path.Combine(dir, "daten", "verlauf.json"), "{ kaputt");
        Assert.Single(Again(dir).Trash);
        Assert.True(File.Exists(Path.Combine(dir, "daten", "verlauf.json.kaputt")));
    });

    [Fact]
    public void Suche()
    {
        List<Entry> list = [new() { Path = @"C:\x\rechnung.png", Title = "Büro", Text = "Summe 128 €\nCafé am See", Time = Now }, new() { Path = @"C:\x\b.png", Title = "Karte", Time = Now }];
        Assert.Equal(2, Library.Search(list, "").Count());
        foreach (var hit in new[] { "SUMME", "cafe see", "buro rechnung", "128", "15.06" }) Assert.True(Library.Search(list, hit).Contains(list[0]), hit);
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
}
