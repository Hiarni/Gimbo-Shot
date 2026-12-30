using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GimboShot.Video;

namespace GimboShot.Tests;

/// <summary>Neueres FFmpeg suchen, laden, prüfen, einsetzen und zurückstellen. Nichts davon geht ins Internet.</summary>
[Collection("FFmpeg")]
public class FfmpegTests
{
    private static readonly string Sha = new('a', 64);

    private static string Json(string tag, string? name = null, string? digest = null, string url = "https://example.org/x.zip", bool pre = false) => JsonSerializer.Serialize(new
    {
        tag_name = tag, prerelease = pre,
        assets = new object[] { new { name = "ffmpeg-" + tag + "-essentials_build.zip", browser_download_url = url, digest = "sha256:" + Sha, size = 1 }, new { name = name ?? $"ffmpeg-{tag}-full_build-shared.zip", browser_download_url = url, digest = digest ?? "sha256:" + Sha, size = 95_000_000 } },
    });

    /// <summary>GitHub von hier: die Auskunft und das Paket.</summary>
    private sealed class GitHub(Func<string> json, Func<Stream>? zip = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => r.RequestUri == FfmpegUpdate.LatestUrl
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json()) })
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(zip!()) });
    }

    [Fact]
    public void NurDasPassendePaketZaehlt()
    {
        Assert.Equal(new FfmpegRelease("8.1", new("https://example.org/x.zip"), Sha, 95_000_000), FfmpegUpdate.Parse(Json("8.1")));
        Assert.Equal("8.1-full_build-shared", FfmpegUpdate.Parse(Json("8.1"))!.Build);
        Assert.Null(FfmpegUpdate.Parse(Json("8.1", name: "ffmpeg-8.1-full_build.zip")));
        Assert.Null(FfmpegUpdate.Parse(Json("8.1", digest: "")));
        Assert.Null(FfmpegUpdate.Parse(Json("8.1", digest: "sha256:12")));
        Assert.Null(FfmpegUpdate.Parse(Json("8.1", url: "http://example.org/x.zip")));
        Assert.Null(FfmpegUpdate.Parse(Json("8.1", pre: true)));
        Assert.Null(FfmpegUpdate.Parse(Json("2026-12-20-git-1a2b3c"))); // täglicher Bau
        Assert.Null(FfmpegUpdate.Parse(Json("8.1/../../x")));
        Assert.Null(FfmpegUpdate.Parse("[]"));
    }

    [Theory]
    [InlineData("8.0.1-full_build-shared", "8.0.1")]
    [InlineData("ffmpeg version 7.1-essentials_build-www.gyan.dev Copyright", "7.1")]
    [InlineData("2026-12-20-git-1a2b3c", null)]
    [InlineData("", null)]
    public void NummerAusDemNamen(string text, string? number) => Assert.Equal(number, FfmpegUpdate.Number(text));

    [Theory]
    [InlineData("8.1", "8.0.1-full_build-shared", true)]
    [InlineData("8.10", "8.9", true)]
    [InlineData("8.0", "8.0.0", false)]
    [InlineData("8.0", "8.1", false)]
    [InlineData("8.0", null, true)]
    [InlineData("unklar", "8.0", false)]
    public void Neuer(string offered, string? current, bool newer) => Assert.Equal(newer, FfmpegUpdate.IsNewer(offered, current));

    [Fact]
    public void GefragtWirdNichtNachEinemNein()
    {
        var now = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(FfmpegUpdate.ShouldAsk("8.1", new(), now));
        Assert.False(FfmpegUpdate.ShouldAsk("8.1", new() { FfmpegSkipped = "8.1" }, now));
        Assert.True(FfmpegUpdate.ShouldAsk("8.1.1", new() { FfmpegSkipped = "8.1" }, now));
        Assert.False(FfmpegUpdate.ShouldAsk("8.1", new() { FfmpegRolledBack = "8.1" }, now));
        Assert.False(FfmpegUpdate.ShouldAsk("8.1", new() { FfmpegLaterUntil = now.AddDays(6) }, now));
        Assert.True(FfmpegUpdate.ShouldAsk("8.1", new() { FfmpegLaterUntil = now.AddMinutes(-1) }, now));
        Assert.True(FfmpegUpdate.ShouldAsk("8.1", new() { FfmpegLaterUntil = now.AddYears(1) }, now)); // die Uhr stand falsch
    }

    [Theory]
    [InlineData("8.1-full_build-shared", "8.1-full_build-shared")]
    [InlineData(@"..\..\fremd", "")]
    [InlineData("..", "")]
    [InlineData(@"C:\fremd", "")]
    [InlineData(null, "")]
    public void EinstellungNenntNurEinenOrdnernamen(string? name, string want)
    {
        var s = new Settings { FfmpegUpdate = name!, FfmpegPrevious = name! }.Checked();
        Assert.Equal((want, want), (s.FfmpegUpdate, s.FfmpegPrevious));
    }

    /// <summary>Der Bau und das Programm legen dasselbe Maß an.</summary>
    [Fact]
    public void BauPrueftDieselbenTeile()
    {
        static string Here([CallerFilePath] string f = "") => f;
        var script = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", ".github", "scripts", "ffmpeg.ps1"));
        var list = Regex.Match(script, @"\$FfmpegRequired = (.+)").Groups[1].Value;
        Assert.Equal(FfmpegUpdate.Needed.Order(), Regex.Matches(list, "'([^']+)'").Select(m => m.Groups[1].Value).Append("gdigrab").Order());
    }

    [Fact]
    public void FehlendeTeileFallenAuf()
    {
        var says = string.Join('\n', FfmpegUpdate.Needed.Where(n => n is not ("aac" or "tile")).Select(n => $" V....D {n}   x")) + "\n A....D aac_mf   x\n ... untile V->V x tile \n";
        Assert.Equal(["aac", "tile"], FfmpegUpdate.Missing(says));
    }

    private static (byte[] Zip, string Sha) Package(params (string Name, string Text)[] files)
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
            foreach (var (name, text) in files)
                using (var w = new StreamWriter(z.CreateEntry("ffmpeg-8.1/" + name).Open())) w.Write(text);
        return (m.ToArray(), Convert.ToHexString(SHA256.HashData(m.ToArray())).ToLowerInvariant());
    }

    private static async Task In(Func<string, Task> test)
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try { await test(dir); }
        finally { Directory.Delete(dir, true); }
    }

    private static readonly Func<string, CancellationToken, Task> Fine = (_, _) => Task.CompletedTask;

    [Fact]
    public Task GeladenWirdNurWasGebrauchtWird() => In(async root =>
    {
        var (zip, sha) = Package(("bin/ffmpeg.exe", "neu"), ("bin/avcodec-62.dll", "x"), ("bin/ffplay.exe", "x"), ("bin/ffprobe.exe", "x"), ("lib/fremd.dll", "x"), ("LICENSE", "x"));
        using var http = new HttpClient(new GitHub(() => "", () => new MemoryStream(zip)));
        var r = new FfmpegRelease("8.1", new("https://example.org/x.zip"), sha);
        // Ein Rest gleichen Namens wird ersetzt
        Directory.CreateDirectory(Path.Combine(root, r.Build));
        File.WriteAllText(Path.Combine(root, r.Build, "ffmpeg.exe"), "halb");
        var dir = await FfmpegUpdate.Fetch(http, r, root, probe: Fine);
        Assert.Equal(Path.Combine(root, "8.1-full_build-shared"), dir);
        Assert.Equal(["avcodec-62.dll", "ffmpeg.exe"], Directory.GetFiles(dir).Select(Path.GetFileName).Order());
        Assert.Equal("neu", File.ReadAllText(Path.Combine(dir, "ffmpeg.exe")));
        Assert.Equal([dir], Directory.GetFileSystemEntries(root)); // weder Paket noch Zwischenordner
    });

    [Theory]
    [InlineData("Prüfsumme")]
    [InlineData("ohne FFmpeg")]
    [InlineData("kein Programm")]
    [InlineData("fehlende Teile")]
    [InlineData("abgebrochen")]
    public Task NachEinemFehlerBleibtAllesBeimAlten(string how) => In(async root =>
    {
        Directory.CreateDirectory(Path.Combine(root, "8.0"));
        var (zip, sha) = Package((how == "ohne FFmpeg" ? "bin/x.exe" : "bin/ffmpeg.exe", "das ist kein Programm"));
        using var http = new HttpClient(new GitHub(() => "", () => new MemoryStream(zip)));
        using var stop = new CancellationTokenSource();
        Func<string, CancellationToken, Task>? probe = how switch
        {
            "fehlende Teile" => (_, _) => throw new InvalidOperationException("fehlt"),
            "abgebrochen" => (_, ct) =>
            {
                stop.Cancel();
                return Task.Delay(Timeout.Infinite, ct);
            },
            _ => null, // der echte Probelauf
        };
        var load = FfmpegUpdate.Fetch(http, new("8.1", new("https://example.org/x.zip"), how == "Prüfsumme" ? Sha : sha), root, stop: stop.Token, probe: probe);
        if (how == "abgebrochen") await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
        else await Assert.ThrowsAsync<InvalidOperationException>(() => load);
        Assert.Equal([Path.Combine(root, "8.0")], Directory.GetFileSystemEntries(root));
    });

    [Fact]
    public Task AufraeumenLaesstDieGueltigenStehen() => In(root =>
    {
        foreach (var d in new[] { "8.1", "8.0", "7.1", "8.2.tmp-123456" }) File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, d)).FullName, "a.dll"), "x");
        File.WriteAllText(Path.Combine(root, "download-123456.zip"), "x");
        FfmpegUpdate.Prune(root, "8.1", "8.0");
        Assert.Equal(["8.0", "8.1"], Directory.GetFileSystemEntries(root).Select(Path.GetFileName).Order());
        FfmpegUpdate.Prune(Path.Combine(root, "gibt es nicht"));
        return Task.CompletedTask;
    });

    /// <summary>Der ganze Weg mit einem echten FFmpeg: finden, einsetzen, benutzen, zurückstellen.</summary>
    [Fact]
    public async Task VomFundBisZurueck()
    {
        string real;
        try { real = await Ffmpeg.Ready(); }
        catch (InvalidOperationException) when (Environment.GetEnvironmentVariable("CI") != "true") { return; } // auf dem PC ohne FFmpeg; im Bau muss es da sein
        if (Directory.Exists(FfmpegUpdate.Root)) Directory.Delete(FfmpegUpdate.Root, true);
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        var zip = Path.Combine(dir, "x.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var f in Directory.GetFiles(Path.GetDirectoryName(real)!).Where(f => Path.GetFileName(f) == "ffmpeg.exe" || f.EndsWith(".dll"))) z.CreateEntryFromFile(f, "p/bin/" + Path.GetFileName(f), CompressionLevel.NoCompression);
        string sha;
        using (var s = File.OpenRead(zip)) sha = Convert.ToHexString(SHA256.HashData(s));
        var film = Path.Combine(dir, "a.mp4");
        await Ffmpeg.Run(["-f", "lavfi", "-i", "testsrc=s=320x200:r=30:d=1", "-pix_fmt", "yuv420p", film]);
        var clip = await Film.Open(film);
        try
        {
            Wpf.Do(() =>
            {
                var (before, http) = (App.Settings, FfmpegUpdate.Http);
                Window? w = null;
                try
                {
                    App.Settings = new();
                    var offline = false;
                    FfmpegUpdate.Http = new(new GitHub(() => offline ? throw new HttpRequestException("kein Netz") : Json("99.1", digest: "sha256:" + sha), () => File.OpenRead(zip)));
                    void Done(Task t, int ms = 60000)
                    {
                        LiveTests.Pump(() => t.IsCompleted, ms);
                        Assert.True(t.IsCompletedSuccessfully, t.Exception?.ToString() ?? "hängt");
                    }
                    Done(FfmpegUpdate.Check());
                    Assert.Equal("99.1", FfmpegUpdate.Offer?.Version);
                    Assert.True(FfmpegUpdate.Asks);
                    offline = true;
                    Done(FfmpegUpdate.Check());
                    Assert.NotNull(FfmpegUpdate.Error);
                    Assert.Equal("99.1", FfmpegUpdate.Offer?.Version); // ohne Netz bleibt der Fund stehen

                    // Fragen: überspringen nimmt es aus dem Menü, zugestimmt wird geladen
                    Ui.Answer = _ => 2;
                    FfmpegUpdate.Ask(null);
                    Assert.False(FfmpegUpdate.Asks);
                    App.Settings.FfmpegSkipped = "";
                    Ui.Answer = _ => -1;
                    FfmpegUpdate.Ask(null);
                    Assert.False(FfmpegUpdate.Asks || FfmpegUpdate.Working);

                    // Solange ein Video offen ist, bleibt dessen FFmpeg in Gebrauch
                    w = new VideoWindow(clip, "Test", null);
                    var load = FfmpegUpdate.Install();
                    LiveTests.Pump(() => FfmpegUpdate.Waiting || load.IsCompleted, 60000);
                    Assert.True(FfmpegUpdate.Waiting, FfmpegUpdate.Error);
                    Assert.Equal("", App.Settings.FfmpegUpdate);
                    Assert.False(FfmpegUpdate.CanGoBack);
                    w.Close();
                    Done(load);
                    Assert.Null(FfmpegUpdate.Error);
                    Assert.Equal(("99.1-full_build-shared", ""), (App.Settings.FfmpegUpdate, App.Settings.FfmpegPrevious));
                    Assert.Equal("99.1", FfmpegUpdate.Current);
                    var exe = Task.Run(Ffmpeg.Ready);
                    Done(exe);
                    Assert.Equal(Path.Combine(FfmpegUpdate.Root, "99.1-full_build-shared", "ffmpeg.exe"), exe.Result);

                    // Zurück: wieder das vorige, und nach 99.1 wird nicht mehr gefragt
                    FfmpegUpdate.GoBack();
                    offline = false;
                    Done(FfmpegUpdate.Check());
                    Assert.Equal("99.1", FfmpegUpdate.Offer?.Version);
                    Assert.False(FfmpegUpdate.Asks);
                    exe = Task.Run(Ffmpeg.Ready);
                    Done(exe);
                    Assert.Equal(real, exe.Result);
                    Done(FfmpegUpdate.Stop()); // aufgeräumt wird nebenher
                    Assert.Empty(Directory.GetFileSystemEntries(FfmpegUpdate.Root));

                    // Dieselbe noch einmal, weil sie beschädigt ist: der Rückweg bleibt der alte
                    foreach (var d in new[] { "99.1-full_build-shared", "98.0" }) Directory.CreateDirectory(Path.Combine(FfmpegUpdate.Root, d));
                    (App.Settings.FfmpegUpdate, App.Settings.FfmpegPrevious) = ("99.1-full_build-shared", "98.0");
                    Done(FfmpegUpdate.Install());
                    Assert.Equal(("99.1-full_build-shared", "98.0"), (App.Settings.FfmpegUpdate, App.Settings.FfmpegPrevious));
                    Assert.Equal(2, Directory.GetDirectories(FfmpegUpdate.Root).Length);

                    // Einstellungen nicht lesbar: weder installieren noch aufräumen
                    var file = Path.Combine(dir, "settings.json");
                    File.WriteAllText(file, "{}");
                    using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None)) App.Settings = Settings.Load(file);
                    Assert.True(App.Settings.Unread);
                    Ffmpeg.Forget();
                    Done(FfmpegUpdate.Check());
                    Done(FfmpegUpdate.Install());
                    Assert.NotNull(FfmpegUpdate.Error);
                    Assert.Equal(2, Directory.GetDirectories(FfmpegUpdate.Root).Length);

                    // Abbrechen beim Laden lässt nichts liegen
                    App.Settings = new();
                    Directory.Delete(FfmpegUpdate.Root, true);
                    load = FfmpegUpdate.Install();
                    Done(FfmpegUpdate.Stop());
                    Assert.True(load.IsCompleted);
                    Assert.Equal("", App.Settings.FfmpegUpdate);
                    Assert.Empty(Directory.GetFileSystemEntries(FfmpegUpdate.Root));
                }
                finally
                {
                    w?.Close();
                    foreach (var t in Application.Current.Windows.OfType<Toast>().ToList()) t.Close();
                    Ui.Answer = null;
                    (App.Settings, FfmpegUpdate.Http) = (before, http);
                    Ffmpeg.Forget();
                }
            });
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>Von selbst gemeldet wird höchstens einmal am Tag, auch nach einem Neustart.</summary>
    [Fact]
    public void GemeldetWirdEinmalAmTag() => Wpf.Do(() =>
    {
        var (before, http) = (App.Settings, FfmpegUpdate.Http);
        var used = Path.Combine(Ffmpeg.LocalDir, "ffmpeg");
        var mine = !Directory.Exists(used);
        Directory.CreateDirectory(used); // hat schon Videos gemacht
        try
        {
            Toast.Show(null, "Etwas anderes", "x", null, error: true); // auch andere Tests lassen Meldungen stehen: die zählen nicht
            FfmpegUpdate.Http = new(new GitHub(() => Json("99.3")));
            foreach (var (told, want) in new[] { (DateTime.UtcNow.AddHours(-2), 0), (DateTime.UtcNow.AddDays(-1), 1) })
            {
                typeof(FfmpegUpdate).GetProperty("Checked")!.SetValue(null, null); // frisch gestartet
                App.Settings = new() { FfmpegTold = told };
                var t = FfmpegUpdate.Check(automatic: true);
                LiveTests.Pump(() => t.IsCompleted, 60000);
                Assert.True(t.IsCompletedSuccessfully && FfmpegUpdate.Asks);
                Assert.Equal(want, Application.Current.Windows.OfType<Toast>().Count(w => All(w).OfType<TextBlock>().Any(x => x.Text.StartsWith("FFmpeg 99.3"))));
            }
        }
        finally
        {
            foreach (var t in Application.Current.Windows.OfType<Toast>().ToList()) t.Close();
            (App.Settings, FfmpegUpdate.Http) = (before, http);
            if (mine) Directory.Delete(used);
        }

        static IEnumerable<DependencyObject> All(DependencyObject o) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(o)).Select(i => VisualTreeHelper.GetChild(o, i)).SelectMany(c => All(c).Prepend(c));
    });

    /// <summary>Wer im Oberflächen-Thread auf ein WebP wartet, hält diesen Thread an: die Nachfrage bei FFmpeg muss trotzdem fertig werden.</summary>
    [Fact]
    public async Task NachfrageKommtOhneDenOberflaechenThreadAus()
    {
        string exe;
        try { exe = await Ffmpeg.Ready(); }
        catch (InvalidOperationException) when (Environment.GetEnvironmentVariable("CI") != "true") { return; }
        Wpf.Do(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            var says = Ffmpeg.Text(exe, "-version");
            Assert.True(says.Wait(20000));
            Assert.StartsWith("ffmpeg version", says.Result);
        });
    }

    [Fact]
    public void KaputtesUpdateWeichtDemEingebauten() => Wpf.Do(() =>
    {
        var before = App.Settings;
        var dir = Directory.CreateDirectory(Path.Combine(FfmpegUpdate.Root, "99.2-full_build-shared")).FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "ffmpeg.exe"), "abgeschnitten");
            App.Settings = new() { FfmpegUpdate = "99.2-full_build-shared" };
            Ffmpeg.Forget();
            Assert.Equal("99.2", FfmpegUpdate.Current);
            var exe = Task.Run(Ffmpeg.Ready);
            LiveTests.Pump(() => exe.IsCompleted, 30000);
            Assert.True(exe.IsFaulted || exe.IsCompletedSuccessfully && !exe.Result.StartsWith(dir));
            Assert.True(Ffmpeg.Refused); // das steht dann auch in den Einstellungen
            Assert.NotEqual("99.2", FfmpegUpdate.Current);
        }
        finally
        {
            App.Settings = before;
            Ffmpeg.Forget();
            Directory.Delete(dir, true);
        }
    });

    /// <summary>Bringt Gimbo Shot selbst ein mindestens so neues mit, gilt wieder das eingebaute.</summary>
    [Fact]
    public void UeberholtesUpdateFaelltWeg() => Wpf.Do(() =>
    {
        var before = App.Settings;
        var dir = Directory.CreateDirectory(Path.Combine(FfmpegUpdate.Root, "8.1-full_build-shared")).FullName;
        File.WriteAllText(Path.Combine(dir, "ffmpeg.exe"), "x");
        try
        {
            foreach (var (built, stays) in new[] { ("8.0.1-full_build-shared", true), ("8.1-full_build-shared", false) })
            {
                Ffmpeg.BuiltVersion = built;
                App.Settings = new() { FfmpegUpdate = "8.1-full_build-shared", FfmpegPrevious = "7.1" };
                Assert.Equal(stays, FfmpegUpdate.Active != null);
                FfmpegUpdate.Tidy();
                var done = FfmpegUpdate.Stop();
                LiveTests.Pump(() => done.IsCompleted);
                Assert.Equal((stays, stays), (App.Settings.FfmpegUpdate.Length > 0, Directory.Exists(dir)));
            }
        }
        finally
        {
            Ffmpeg.BuiltVersion = null;
            App.Settings = before;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    });
}
