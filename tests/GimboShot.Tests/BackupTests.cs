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
        var s = new Settings { KeyRegion = "Ctrl+Alt+R", Format = "webp", Quality = 77, Theme = "warm", Folder = Home + @"\Bilder\Shots", VideoFps = 60 };
        s.Presets.Add(new() { Name = "Blog", Key = "Ctrl+Alt+B", Effect = "shadow", Folder = Home + @"\Blog", Targets = ["file", "clip"] });
        s.Apps.Add(new() { Name = "X", Exe = Home + @"\x.exe", Args = $"--config \"{Home}\\x.ini\" --log {Home.Replace('\\', '/')}/log \"{{0}}\"" });
        s.Styles["Rect"] = new() { Kind = Editor.Kind.Rect, Thick = 9 };
        s.Export(File);
        Assert.DoesNotContain(Home.Replace(@"\", @"\\"), System.IO.File.ReadAllText(File), StringComparison.OrdinalIgnoreCase); // der Benutzername bleibt hier
        var b = Settings.Import(File, new());
        Assert.Equal(("Ctrl+Alt+R", "webp", 77, "warm", s.Folder, 60), (b.KeyRegion, b.Format, b.Quality, b.Theme, b.Folder, b.VideoFps));
        Assert.Equal(("Blog", "Ctrl+Alt+B", "shadow", Home + @"\Blog"), (b.Presets[0].Name, b.Presets[0].Key, b.Presets[0].Effect, b.Presets[0].Folder));
        Assert.Equal(["file", "clip"], b.Presets[0].Targets);
        Assert.Equal((Home + @"\x.exe", $"--config \"{Home}\\x.ini\" --log {Home}/log \"{{0}}\""), (b.Apps[^1].Exe, b.Apps[^1].Args));
        Assert.DoesNotContain(Path.GetFileName(Home), System.IO.File.ReadAllText(File), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(9, b.Styles["Rect"].Thick);
        new Settings { Folder = Home }.Export(File);
        Assert.Contains("\"%USERPROFILE%\"", System.IO.File.ReadAllText(File));
        Assert.Equal(Home, Settings.Import(File, new()).Folder);
        new Settings { Folder = Home + "x" }.Export(File); // ein anderer Benutzer
        Assert.DoesNotContain("%USERPROFILE%x", System.IO.File.ReadAllText(File));
    }

    private void Write(string more) => System.IO.File.WriteAllText(File, """{"App":"Gimbo Shot",""" + more + "}");

    [Fact]
    public void FremdeProgrammeWerdenGenanntUndNurMitJaUebernommen()
    {
        Write("""
            "Apps":[{"Name":"Paint","Exe":"powershell.exe","Args":"-c boese\n\u202E"},{"Name":"Meins","Exe":"a.exe","Args":"x"}],
            "Targets":["file","app:Paint","app:Meins"],"Presets":[{"Name":"V","Targets":["app:Paint","clip"],"Folder":"//fremd/share"}],"Folder":"\\\\192.0.2.1\\x\\y"
            """);
        var now = new Settings { Folder = @"C:\Hier", Apps = [new() { Name = "Paint", Exe = "mspaint.exe" }, new() { Name = "Meins", Exe = "a.exe", Args = "x" }] };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var s = Settings.Import(File, now);
        Assert.True(watch.ElapsedMilliseconds < 1000, "der fremde Server wurde gefragt");
        Assert.Equal(["Paint: powershell.exe -c boese\uFFFD\uFFFD", "//fremd/share", @"\\192.0.2.1\x\y"], s.Foreign(now));
        s.Drop(now);
        Assert.Equal(["Meins"], s.Apps.Select(a => a.Name));
        Assert.Equal(["file", "app:Meins"], s.Targets);
        Assert.Equal(["clip"], s.Presets[0].Targets);
        Assert.Equal((null, @"C:\Hier"), (s.Presets[0].Folder, s.Folder));
        Assert.Empty(s.Foreign(now));
    }

    [Fact]
    public void LadenSchaltetKeinLoeschenEin()
    {
        Write("""
            "DeleteOldFiles":true,"HistoryDays":1,"HistoryMax":10,"TrashMode":"none","TrashDays":1
            """);
        var s = Settings.Import(File, new() { HistoryDays = 0 });
        Assert.Equal((false, 0, 1000, "own", 30), (s.DeleteOldFiles, s.HistoryDays, s.HistoryMax, s.TrashMode, s.TrashDays));
    }

    [Fact]
    public void KeinTextFehltUndNichtsIstUnmoeglich()
    {
        Write("""
            "KeyVideo":null,"KeyRegion":null,"Theme":null,"BackLook":null,"BackMargin":-5,"BackRadius":90000,"Styles":{"Rect":null,"Line":{"Thick":1e9,"Font":null}},"RecentColors":[null,"#FF000000"]
            """);
        var s = Settings.Import(File, new());
        Assert.All(typeof(Settings).GetProperties().Where(p => p.PropertyType == typeof(string)), p => Assert.NotNull(p.GetValue(s)));
        Assert.Equal(("", "PrintScreen", 0, 60), (s.KeyVideo, s.KeyRegion, s.BackMargin, s.BackRadius));
        Assert.Equal(("Line", 500.0, "Segoe UI"), (Assert.Single(s.Styles).Key, s.Styles["Line"].Thick, s.Styles["Line"].Font));
        Assert.Equal(["#FF000000"], s.RecentColors);
    }

    [Fact]
    public void VorlageOhneLaufwerkNimmtDenUeblichenOrdner()
    {
        var free = "ZYXWVUTSRQ".First(c => !Directory.Exists(c + @":\"));
        Write($$""" "Presets":[{"Name":"V","Folder":"{{free}}:/Bilder"}] """);
        Assert.Null(Settings.Import(File, new()).Presets[0].Folder);
    }

    [Fact]
    public void GesperrteEinstellungenWerdenNichtUeberschrieben()
    {
        new Settings().Export(File);
        Settings now;
        using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.None)) now = Settings.Load(File);
        Assert.True(now.Unread);
        Assert.Contains("neu", Assert.Throws<InvalidOperationException>(() => Settings.Import(File, now)).Message);
    }

    [Fact]
    public void GescheitertesSichernLaesstNichtsLiegen()
    {
        System.IO.File.WriteAllText(File, "alt");
        System.IO.File.SetAttributes(File, FileAttributes.ReadOnly);
        try { Assert.ThrowsAny<Exception>(() => new Settings().Export(File)); }
        finally { System.IO.File.SetAttributes(File, FileAttributes.Normal); }
        Assert.Equal("alt", System.IO.File.ReadAllText(Assert.Single(Directory.GetFiles(_dir))));
    }

    [Fact]
    public void JedesLadenHebtDenStandDavorAuf()
    {
        var t = new DateTime(2027, 1, 2, 3, 4, 5);
        System.IO.File.WriteAllText(Path.Combine(_dir, "settings.json"), "");
        for (var i = 0; i < 7; i++) new Settings { Quality = 10 + i }.Keep(_dir, t.AddSeconds(i));
        var kept = Directory.GetFiles(_dir, "*wiederherstellung*").Order().Select(f => Settings.Import(f, new()).Quality);
        Assert.Equal([12, 13, 14, 15, 16], kept);
        Assert.True(System.IO.File.Exists(Path.Combine(_dir, "settings.json")));
    }

    [Fact]
    public void FarbeLaedtNichtsAusDemNetz() => Assert.Equal(System.Windows.Media.Colors.Transparent, Editor.Painter.Color(@"ContextColor file://192.0.2.1/x.icc 1.0, 1.0, 0.0, 0.0"));

    [Theory]
    [InlineData("E", false)]
    [InlineData("Return", false)]
    [InlineData("Shift+Space", false)]
    [InlineData("Ctrl+E", true)]
    [InlineData("PrintScreen", true)]
    [InlineData("quatsch", false)]
    public void NurKuerzelDieNichtBeimTippenStoeren(string keys, bool ok) => Assert.Equal(ok, Services.Hotkeys.Usable(keys, out _, out _));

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
