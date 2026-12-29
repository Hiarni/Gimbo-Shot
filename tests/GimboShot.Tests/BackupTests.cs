namespace GimboShot.Tests;

/// <summary>Einstellungen sichern und auf einem anderen PC laden.</summary>
public sealed class BackupTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
    private string File => Path.Combine(_dir, "sicherung.json");
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void AllesKommtZurueck()
    {
        var s = new Settings { KeyRegion = "Ctrl+Alt+R", Format = "webp", Quality = 77, Theme = "warm", Folder = Home + @"\Bilder\Shots", TrashDays = 5 };
        s.Presets.Add(new() { Name = "Blog", Key = "Ctrl+Alt+B", Effect = "shadow", Folder = Home + @"\Blog", Targets = ["file", "clip"] });
        s.Apps.Add(new() { Name = "X", Exe = Home + @"\x.exe" });
        s.Styles["Rect"] = new() { Kind = Editor.Kind.Rect, Thick = 9 };
        s.Export(File);
        Assert.DoesNotContain(Home.Replace(@"\", @"\\"), System.IO.File.ReadAllText(File), StringComparison.OrdinalIgnoreCase); // der Benutzername bleibt hier
        var b = Settings.Import(File, new());
        Assert.Equal(("Ctrl+Alt+R", "webp", 77, "warm", s.Folder, 5), (b.KeyRegion, b.Format, b.Quality, b.Theme, b.Folder, b.TrashDays));
        Assert.Equal(("Blog", "Ctrl+Alt+B", "shadow", Home + @"\Blog"), (b.Presets[0].Name, b.Presets[0].Key, b.Presets[0].Effect, b.Presets[0].Folder));
        Assert.Equal(["file", "clip"], b.Presets[0].Targets);
        Assert.Equal(Home + @"\x.exe", b.Apps[^1].Exe);
        Assert.Equal(9, b.Styles["Rect"].Thick);
    }

    [Fact]
    public void WasZumPcGehoertBleibt()
    {
        new Settings { FfmpegUpdate = "alt-1.0", LastRegion = [1, 2, 3, 4], Counter = 900 }.Export(File);
        var b = Settings.Import(File, new() { FfmpegUpdate = "hier-2.0", Counter = 7 });
        Assert.Equal(("hier-2.0", 7), (b.FfmpegUpdate, b.Counter));
        Assert.Null(b.LastRegion);
    }

    [Fact]
    public void FremdesLaufwerkFaelltZurueck()
    {
        var free = "ZYXWVUTSRQ".First(c => !Directory.Exists(c + @":\"));
        new Settings { Folder = free + @":\Shots" }.Export(File);
        Assert.Equal(new Settings().Folder, Settings.Import(File, new()).Folder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("kein json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"App":7}""")]
    [InlineData("""{"App":"Gimbo Audioman","Theme":"dark"}""")]
    [InlineData("""{"App":"Gimbo Shot","Quality":"viel"}""")]
    [InlineData("""{"App":"Gimbo Shot","App":"Gimbo Shot"}""")]
    public void FremdesWirdAbgelehnt(string text)
    {
        System.IO.File.WriteAllText(File, text);
        Assert.Contains("nichts geändert", Assert.Throws<InvalidOperationException>(() => Settings.Import(File, new())).Message);
    }

    [Fact]
    public void UnmoeglicheWerteWerdenGerichtet()
    {
        System.IO.File.WriteAllText(File, """{"App":"Gimbo Shot","Presets":null,"Apps":[null],"Quality":900,"Format":"exe","Folder":null}""");
        var b = Settings.Import(File, new());
        Assert.Equal((100, "png", 0), (b.Quality, b.Format, b.Presets.Count));
        Assert.Empty(b.Apps);
    }
}
