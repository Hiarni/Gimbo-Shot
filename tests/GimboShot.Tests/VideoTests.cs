using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Video;
using NAudio.Wave;

namespace GimboShot.Tests;

[Collection("FFmpeg")] // einer stellt die Fassung um, während andere sie brauchen
public class VideoTests
{
    private static async Task With(Func<string, Task> test)
    {
        try { await Ffmpeg.Ready(); }
        catch (InvalidOperationException) when (Environment.GetEnvironmentVariable("CI") != "true") { return; } // auf dem PC ohne FFmpeg; im Bau muss es da sein
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try { await test(dir); }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Sekunde für Sekunde: rot, grün, blau, weiß; dazu ein Ton.</summary>
    private static Task Sample(string file) => Ffmpeg.Run(["-y", "-f", "lavfi", "-i", "color=red:s=320x200:r=30:d=1[a];color=lime:s=320x200:r=30:d=1[b];color=blue:s=320x200:r=30:d=1[c];color=white:s=320x200:r=30:d=1[d];[a][b][c][d]concat=n=4,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p",
        "-f", "lavfi", "-i", "sine=440:d=4,volume=0.002", .. Ffmpeg.Encoder(null, "high"), "-c:a", "aac", file]);

    private static async Task<Color> ColorAt(string file, double at)
    {
        var b = await Ffmpeg.Frame(file, at);
        return Wpf.At(b, b.PixelWidth / 2, b.PixelHeight / 2);
    }

    private static void Near(Color want, Color got) => Assert.True(Math.Abs(want.R - got.R) < 14 && Math.Abs(want.G - got.G) < 14 && Math.Abs(want.B - got.B) < 14, $"{want} erwartet, {got} bekommen");

    [Fact]
    public Task KuerzenIstBildgenau() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var c = await Film.Open(src);
        Assert.Equal((320, 200, 30.0, true), (c.Width, c.Height, c.Fps, c.HasSound));
        Assert.InRange(c.Length, 3.95, 4.1);
        var steps = new List<double>();
        await c.Save(Path.Combine(dir, "b.mp4"), new(false, 1, 3, "normal"), steps.Add);
        var b = await Film.Open(Path.Combine(dir, "b.mp4"));
        Assert.InRange(b.Length, 1.95, 2.1);
        Assert.True(b.HasSound);
        Near(Colors.Lime, await ColorAt(b.File, 0));
        Near(Colors.Blue, await ColorAt(b.File, 1.9));
        Assert.All(steps, s => Assert.InRange(s, 0, 1));
        // Ungekürzt: bitgleich, ohne neues Rechnen
        await c.Save(Path.Combine(dir, "c.mp4"), new(false, 0, c.Length, "normal"));
        Assert.Equal(File.ReadAllBytes(src), File.ReadAllBytes(Path.Combine(dir, "c.mp4")));
        Assert.Equal(3, Directory.GetFiles(dir).Length); // keine halben Dateien
    });

    [Theory]
    [InlineData(120, 100)] // kleiner und größer, als die Grafikkarte kann
    [InlineData(5120, 1440)]
    [InlineData(321, 201)] // fremdes Video mit ungeraden Maßen
    public Task KuerzenInJederGroesse(int w, int h) => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mkv");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", $"color=red:s={w}x{h}:r=10:d=1", "-pix_fmt", "yuv444p", "-c:v", "libx264", "-preset", "ultrafast", src]);
        var got = await (await Film.Open(src)).Save(Path.Combine(dir, "b.mp4"), new(false, 0.3, 1, "normal"));
        var c = await Film.Open(got);
        Assert.Equal((w & ~1, h & ~1), (c.Width, c.Height));
        Near(Colors.Red, await ColorAt(got, 0.2));
    });

    [Fact]
    public Task OhneGrafikkarteRechnetDerProzessor() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var c = await Film.Open(src);
        await Ffmpeg.Hardware();
        var field = typeof(Ffmpeg).GetField("_hardware", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var old = field.GetValue(null);
        field.SetValue(null, "h264_nvenc");
        try
        {
            // Diese Breite lässt Fits durch; ob die Karte da ist oder gerade nicht mag, das Video muss entstehen
            var big = Path.Combine(dir, "b.mp4");
            await Ffmpeg.Run(["-y", "-i", src, "-vf", "scale=640:400", big]);
            var got = await (await Film.Open(big)).Save(Path.Combine(dir, "c.mp4"), new(false, 1, 2, "normal"));
            Assert.InRange((await Film.Open(got)).Length, 0.95, 1.1);
        }
        finally
        {
            field.SetValue(null, old);
        }
    });

    /// <summary>Nach dem gekürzten Speichern: der Hinweis bleibt, und ein anderer Ausschnitt gilt wieder als ungespeichert.</summary>
    [Fact]
    public Task WeiterschneidenGiltAlsUngespeichert() => With(async dir =>
    {
        var take = Directory.CreateDirectory(Path.Combine(dir, "aufnahme")).FullName;
        await Sample(Path.Combine(take, "video.mp4"));
        var film = await Film.Open(Path.Combine(take, "video.mp4"));
        Wpf.Do(() =>
        {
            var old = App.Settings;
            App.Settings = new() { Folder = dir, Notify = false, KeepHistory = false };
            var w = new VideoWindow(film, "x", take) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            try
            {
                w.Show();
                LiveTests.Pump(() => w.IsLoaded);
                w.Bar.Set(1, 3);
                var run = w.Save();
                LiveTests.Pump(() => run.IsCompleted, 30000);
                Assert.True(run.Result);
                Assert.False(w.Unsaved);
                Assert.StartsWith("Gespeichert. Das ganze Video", w.Note);
                w.Bar.Set(0, film.Length);
                Assert.True(w.Unsaved);
                // Beenden während des Speicherns: erst fertig, dann zu
                w.Bar.Set(0, 2);
                run = w.Save();
                var quit = App.CloseAll();
                Assert.False(quit.IsCompleted || run.IsCompleted);
                LiveTests.Pump(() => quit.IsCompleted, 30000);
                Assert.True(quit.Result && run.Result);
                Assert.False(w.IsVisible);
            }
            finally
            {
                Ui.Answer = _ => 1;
                w.Close();
                Ui.Answer = null;
                App.Settings = old;
            }
            var done = VideoWindow.Settled();
            LiveTests.Pump(() => done.IsCompleted, 16000);
        });
    });

    [Fact]
    public Task GifBrauchtWenigSpeicher() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", "testsrc=s=1920x1080:r=25:d=12", "-pix_fmt", "yuv420p", "-c:v", "libx264", "-preset", "ultrafast", src]);
        var film = await Film.Open(src);
        var before = Process.GetProcessesByName("ffmpeg").Select(p => p.Id).ToHashSet();
        var save = film.Save(Path.Combine(dir, "a.gif"), new(true, 0, film.Length, "normal", 9999, 25));
        long most = 0;
        while (!save.IsCompleted)
        {
            foreach (var p in Process.GetProcessesByName("ffmpeg").Where(p => !before.Contains(p.Id)))
                try { most = Math.Max(most, p.WorkingSet64); }
                catch (InvalidOperationException) { }
            await Task.Delay(50);
        }
        await save;
        Assert.InRange(most, 1, 900L << 20); // in einem Durchgang wären es 2,5 GB
    });

    [Fact]
    public Task GleicherNameErsetztNichts() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var c = await Film.Open(src);
        var to = Path.Combine(dir, "b.mp4");
        var both = await Task.WhenAll(c.Save(to, new(false, 1, 3, "normal")), c.Save(to, new(false, 1, 2, "normal")));
        Assert.Equal(2, both.Distinct().Count());
        Assert.All(both, f => Assert.True(File.Exists(f)));
        Assert.Equal(to, await c.Save(to, new(false, 0, c.Length, "normal"), replace: true)); // „Speichern unter“ hat gefragt
        Assert.Equal(3, Directory.GetFiles(dir).Length);
    });

    [Fact]
    public Task GanzesVideoLaesstSichAbbrechen() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var c = await Film.Open(src);
        await using (var f = File.OpenWrite(src)) f.SetLength(300L << 20); // so groß wie ein langes
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => c.Save(Path.Combine(dir, "b.mp4"), new(false, 0, c.Length, "normal"), s => { if (s > 0.1) stop.Cancel(); }, stop.Token));
        Assert.Equal([src], Directory.GetFiles(dir));
    });

    [Fact]
    public Task VideoOhneLaengenangabe() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var live = Path.Combine(dir, "a.mkv");
        await Ffmpeg.Run(["-y", "-i", src, "-c", "copy", "-live", "1", live]);
        var c = await Film.Open(live);
        Assert.InRange(c.Length, 3.8, 4.1);
    });

    [Fact]
    public Task MisslungenesVerbindenLaesstKeineHalbeDatei() => With(async dir =>
    {
        File.WriteAllText(Path.Combine(dir, "001.mkv"), "kein Video");
        File.WriteAllText(Path.Combine(dir, "video.mp4"), "halb");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Recorder.Join(dir));
        Assert.False(File.Exists(Path.Combine(dir, "video.mp4")));
        Assert.True(Recorder.Holds(dir));
    });

    /// <summary>Gleich nach dem Öffnen verworfen: FFmpeg liest noch für den Filmstreifen, der Ordner muss trotzdem weg.</summary>
    [Fact]
    public Task SofortVerworfenIstDerOrdnerWeg() => With(async dir =>
    {
        var take = Directory.CreateDirectory(Path.Combine(dir, "aufnahme")).FullName;
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", "testsrc=s=3840x2160:r=30:d=12", "-pix_fmt", "yuv420p", "-c:v", "libx264", "-preset", "ultrafast", Path.Combine(take, "video.mp4")]);
        var film = await Film.Open(Path.Combine(take, "video.mp4"));
        Wpf.Do(() =>
        {
            var w = new VideoWindow(film, "x", take) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            w.Show();
            LiveTests.Pump(() => w.IsLoaded);
            LiveTests.Pump(() => false, 300);
            Ui.Answer = _ => 1; // nicht speichern
            try
            {
                w.Close();
            }
            finally
            {
                Ui.Answer = null;
            }
            Assert.False(w.IsVisible);
            var done = VideoWindow.Settled();
            LiveTests.Pump(() => done.IsCompleted, 16000);
            Assert.False(Directory.Exists(take));
        });
    });

    [Fact]
    public Task Gif() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var gif = Path.Combine(dir, "a.gif");
        await (await Film.Open(src)).Save(gif, new(true, 0.5, 2.5, "normal", 160, 10));
        var c = await Film.Open(gif);
        Assert.Equal((160, 100), (c.Width, c.Height));
        Assert.InRange(c.Length, 1.8, 2.2);
        Near(Colors.Red, await ColorAt(gif, 0));
        Near(Colors.Blue, await ColorAt(gif, 1.9));
    });

    [Fact]
    public Task AbbrechenLaesstNichtsLiegen() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        using var stop = new CancellationTokenSource();
        var c = await Film.Open(src);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => c.Save(Path.Combine(dir, "b.mp4"), new(false, 1, 3, "normal"), stop: stop.Token));
        Assert.Single(Directory.GetFiles(dir));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Film.Open(typeof(VideoTests).Assembly.Location));
    });

    [Fact]
    public Task UnterbrocheneStueckeVerbinden() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var rec = Directory.CreateDirectory(Path.Combine(dir, "it's ein Ordner")).FullName;
        await Ffmpeg.Run(["-i", src, "-c", "copy", Path.Combine(rec, "001.mkv")]);
        // Das zweite Stück ist mittendrin abgerissen, wie nach einem Stromausfall
        var whole = File.ReadAllBytes(Path.Combine(rec, "001.mkv"));
        File.WriteAllBytes(Path.Combine(rec, "002.mkv"), whole[..(whole.Length * 7 / 10)]);
        File.WriteAllBytes(Path.Combine(rec, "003.mkv"), []);
        var c = await Film.Open(await Recorder.Join(rec));
        Assert.InRange(c.Length, 5, 8.2);
    });

    [Fact]
    public void PaketEntpacken()
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            byte[] Zip(string version, string content)
            {
                var ms = new MemoryStream();
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    foreach (var (n, t) in new[] { ("version.txt", version), ("ffmpeg.exe", content), ("a.dll", "x") })
                        using (var w = new StreamWriter(z.CreateEntry(n).Open())) w.Write(t);
                return ms.ToArray();
            }
            var a = Ffmpeg.Unpack(new MemoryStream(Zip("9.1-full", "eins")), dir);
            Assert.Equal(Path.Combine(dir, "9.1-full"), a);
            File.Delete(Path.Combine(a, "a.dll")); // vom Virenscanner geholt
            Ffmpeg.Unpack(new MemoryStream(Zip("9.1-full", "eins")), dir);
            Assert.True(File.Exists(Path.Combine(a, "a.dll")));
            var b = Ffmpeg.Unpack(new MemoryStream(Zip(@"..\9.2 neu", "zwei")), dir);
            Assert.Equal(dir, Path.GetDirectoryName(b));
            Assert.Equal([b], Directory.GetDirectories(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Angaben()
    {
        var c = Film.Parse("x", "  Duration: 01:02:03.50, start: 0.000000, bitrate: 1 kb/s\n  Stream #0:0[0x1](und): Video: h264 (High) (avc1 / 0x31637661), yuv420p(tv, bt709, progressive), 1280x720, 900 kb/s, 59.94 fps, 60 tbr\n")!;
        Assert.Equal((3723.5, 1280, 720, 59.94, false), (c.Length, c.Width, c.Height, c.Fps, c.HasSound));
        Assert.Null(Film.Parse("x", "Invalid data"));
        c = Film.Parse("x", "    title : Test Audio: in 240 fps\n  Duration: 00:00:04.00, start: 0.000000, bitrate: 1 kb/s\n  Stream #0:0: Video: h264, yuv420p, 1280x720, 10 fps, 1k tbr, 90k tbn\n")!;
        Assert.Equal((10, false), (c.Fps, c.HasSound)); // nicht aus dem Titel
        Assert.Equal(("1:05", "1:00:00"), (Film.Time(65.4), Film.Time(3600)));
        Assert.Equal(new(3, 5, 100, 2), Recorder.Even(new(3, 5, 101, 1)));
        Assert.True(Film.Is(@"C:\x\A.MP4") && !Film.Is("a.png"));
    }

    private static void Await(Task t)
    {
        LiveTests.Pump(() => t.IsCompleted, 30000);
        t.GetAwaiter().GetResult();
    }

    [Fact]
    public Task AbspielerZeigtDieRichtigenBilder() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var film = await Film.Open(src);
        Wpf.Do(() =>
        {
            using var p = new Player(film);
            var seen = new List<(double At, Color Color)>();
            var ended = false;
            p.Shown += (b, t) => seen.Add((t, Wpf.At((System.Windows.Media.Imaging.BitmapSource)b, 160, 100)));
            var clock = new Stopwatch(); // ab dem ersten Bild: wie schnell FFmpeg startet, hängt vom PC ab
            p.Shown += (_, _) => clock.Start();
            p.Ended += () =>
            {
                clock.Stop();
                ended = true;
            };
            _ = p.Play(0.5, 2.5);
            LiveTests.Pump(() => ended, 15000);
            Assert.True(ended);
            Assert.InRange(clock.Elapsed.TotalSeconds, 1.7, 12); // in Echtzeit, nicht so schnell es geht; nach oben offen, weil ein ausgelasteter PC bremst
            Assert.True(seen.Count > 20, $"nur {seen.Count} Bilder");
            foreach (var (t, c) in seen.Where(s => Math.Abs(s.At % 1) is > 0.06 and < 0.94)) Near(t < 1 ? Colors.Red : t < 2 ? Colors.Lime : Colors.Blue, c);
            // Mittendrin anhalten: danach kommt nichts mehr
            _ = p.Play(0, 4);
            var n = seen.Count;
            LiveTests.Pump(() => seen.Count > n + 5, 10000);
            p.Stop();
            LiveTests.Pump(() => false, 50);
            n = seen.Count;
            LiveTests.Pump(() => false, 300);
            Assert.Equal(n, seen.Count);
        });
    });

    [Fact]
    public Task VideofensterSpeichertGekuerztUndRaeumtAuf() => With(async dir =>
    {
        var take = Directory.CreateDirectory(Path.Combine(dir, "aufnahme")).FullName;
        var src = Path.Combine(take, "video.mp4");
        await Sample(src);
        var film = await Film.Open(src);
        Wpf.Do(() =>
        {
            var (oldS, oldL) = (App.Settings, App.Library);
            var w = new VideoWindow(film, "Test: Film", take) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            try
            {
                App.Settings = new() { Folder = Path.Combine(dir, "ziel"), Pattern = "${title}", Notify = false };
                App.Library = new(null);
                w.Show();
                w.Bar.Set(1, 3);
                var t = w.Save();
                Await(t);
                Assert.True(t.Result);
                App.Settings.VideoGif = true;
                w.Bar.Set(0, 1);
                Await(w.Save());
                var files = Directory.GetFiles(App.Settings.Folder).Select(Path.GetFileName).Order().ToArray();
                Assert.Equal(2, files.Length);
                Assert.EndsWith(".gif", files[0]);
                Assert.EndsWith(".mp4", files[1]);
                Assert.Equal(2, App.Library.Entries.Count);
                Assert.Equal("", App.Library.Entries.Single(e => e.Path.EndsWith(".mp4")).Text); // Texterkennung überspringt Videos
                Assert.InRange(Task.Run(() => Film.Open(App.Library.Entries.Single(e => e.Path.EndsWith(".mp4")).Path)).Result.Length, 1.95, 2.1);
                Assert.True(App.Moves(App.Library.Entries.Single(e => e.Path.EndsWith(".gif")).Path));
                Assert.NotNull(Task.Run(() => HistoryWindow.Thumb(App.Library.Entries.Single(e => e.Path.EndsWith(".mp4")).Path)).Result);
                w.Close();
                Assert.False(w.IsVisible); // gespeichert: keine Frage
                Assert.False(Directory.Exists(take));
            }
            finally
            {
                (App.Settings, App.Library) = (oldS, oldL);
            }
        });
    });

    [Fact]
    public Task VerschiedenKodierteStueckeVerbinden() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Sample(src);
        var rec = Directory.CreateDirectory(Path.Combine(dir, "stuecke")).FullName;
        // Anderes Profil und andere Kopfdaten, wie beim Wechsel von der Grafikkarte
        await Ffmpeg.Run(["-i", src, "-c:v", "libx264", "-profile:v", "baseline", "-bf", "0", "-c:a", "copy", Path.Combine(rec, "001.mkv")]);
        await Ffmpeg.Run(["-i", src, "-c", "copy", Path.Combine(rec, "002" + Recorder.Soft + ".mkv")]);
        var f = await Recorder.Join(rec);
        Assert.InRange((await Film.Open(f)).Length, 7.9, 8.2);
        Near(Colors.Red, await ColorAt(f, 0.5));
        Near(Colors.Lime, await ColorAt(f, 5.5));
        Near(Colors.White, await ColorAt(f, 7.5));
        await Ffmpeg.Run(["-xerror", "-i", f, "-f", "null", "-"]); // ganz lesbar
    });

    [Fact]
    public void HandyvideoHochkant()
    {
        const string text = "  Duration: 00:00:02.50, start: 0\n  Stream #0:0: Video: h264 (High), yuv420p, 1920x1080, 30 fps\n    displaymatrix: rotation of -90.00 degrees";
        var f = Film.Parse("a.mov", text)!;
        Assert.Equal((1080, 1920, 2.5), (f.Width, f.Height, f.Length));
        Assert.Equal(1920, Film.Parse("a.mov", text.Replace("-90", "180"))!.Width);
    }

    [Fact]
    public Task HerunterfahrenLaesstDieAufnahmeLiegen() => With(async dir =>
    {
        var take = Directory.CreateDirectory(Path.Combine(dir, "aufnahme")).FullName;
        await Sample(Path.Combine(take, "video.mp4"));
        var film = await Film.Open(Path.Combine(take, "video.mp4"));
        Wpf.Do(() =>
        {
            var w = new VideoWindow(film, "x", take) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            w.Show();
            LiveTests.Pump(() => w.IsLoaded);
            App.Ending = true;
            try
            {
                w.Close(); // keine Frage, sonst hinge der Test hier
                Assert.False(w.IsVisible);
                Assert.True(File.Exists(film.File));
            }
            finally
            {
                App.Ending = false;
            }
        });
    });

    /// <summary>Der ganze Weg über die Leiste, mit eigenem Fenster als Motiv.</summary>
    private static void Bar(Action<Int32Rect> test) => Wpf.Do(() =>
    {
        var old = App.Settings;
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Background = Brushes.Lime, Width = 320, Height = 240, Left = 60, Top = 60 };
        try
        {
            App.Settings = new() { VideoCountdown = 0, VideoSound = false, VideoMicrophone = false, Notify = false };
            w.Show();
            LiveTests.Shown(w, Colors.Lime);
            var r = Grab.Describe(new WindowInteropHelper(w).Handle)!.Rect;
            test(new(r.X + 20, r.Y + 20, r.Width - 41, r.Height - 41));
        }
        finally
        {
            App.Settings = old;
            w.Close();
        }
    });

    private static string State(VideoBar b) => typeof(VideoBar).GetField("_state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(b)!.ToString()!;
    private static string[] Takes => Directory.Exists(Recorder.Root) ? Directory.GetDirectories(Recorder.Root) : [];

    /// <summary>Warten samt Leerlauf-Aufgaben: darauf wartet die Leiste vor dem Start.</summary>
    private static void Idle(Func<bool> done, int ms = 5000) => LiveTests.Pump(done, ms, System.Windows.Threading.DispatcherPriority.ContextIdle);

    [LiveFact(Quiet = true)]
    public void LeisteVerwirftZuJedemZeitpunkt() => Bar(area =>
    {
        var before = Takes;
        // 0: noch in der Vorbereitung, 1: Start läuft, 2: beim Anhalten, 3: mit Esc bzw. Alt+F4 geschlossen
        for (var way = 0; way < 4; way++)
        {
            var b = VideoBar.Begin(area, "Test");
            if (way == 1) Idle(() => Takes.Length > before.Length, 15000);
            if (way >= 2)
            {
                Idle(() => State(b) == "Running", 15000);
                Assert.Equal("Running", State(b));
            }
            if (way == 2) b.PauseForTest();
            if (way == 3) b.CloseOnce();
            else Assert.True(b.Discard());
            Idle(() => !b.IsVisible);
            Assert.False(b.IsVisible);
            var gone = b.Gone();
            Idle(() => gone.IsCompleted, 25000);
            Idle(() => false, 300);
            Assert.Equal(before, Takes);
            Assert.False(VideoBar.Running);
        }
    });

    [LiveFact(Quiet = true)]
    public void VerworfenWaehrendDasFortsetzenScheitert() => Bar(area =>
    {
        var before = Takes;
        var b = VideoBar.Begin(area, "Test");
        Idle(() => State(b) == "Running", 15000);
        b.PauseForTest();
        Idle(() => State(b) == "Paused", 15000);
        var take = Takes.Except(before).Single();
        foreach (var n in new[] { "", Recorder.Soft }) Directory.CreateDirectory(Path.Combine(take, "002" + n + ".mkv")); // dorthin kann FFmpeg nicht schreiben
        b.PauseForTest();
        Assert.True(b.Discard());
        var gone = b.Gone();
        Idle(() => gone.IsCompleted, 25000);
        Assert.True(gone.IsCompletedSuccessfully);
        Assert.Equal(before, Takes);
    });

    /// <summary>Kreis und Kürzel müssen im fertigen Video wirklich zu sehen sein, der rote Rahmen und die Leiste nicht.</summary>
    [LiveFact(Quiet = true)]
    public void KlickUndKuerzelSindImVideo() => Bar(area =>
    {
        App.Settings.VideoKeys = true;
        App.Settings.VideoThen = "save";
        App.Settings.KeepHistory = false;
        var dir = App.Settings.Folder = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            var b = VideoBar.Begin(area, "Test");
            Idle(() => State(b) == "Running", 15000);
            Assert.Equal("Running", State(b));
            var m = (Marks)typeof(VideoBar).GetField("_marks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(b)!;
            Idle(() => false, 700);
            m.Key("Strg + S");
            for (var i = 0; i < 4; i++)
            {
                m.Click(area.X + 60, area.Y + 60, false);
                Idle(() => false, 350);
            }
            VideoBar.Toggle();
            Idle(() => !b.IsVisible, 20000);
            var film = Task.Run(() => Film.Open(Directory.GetFiles(dir, "*.mp4").Single())).Result;
            bool ring = false, sign = false;
            for (var t = 0.0; t < film.Length - 0.1; t += 0.1)
            {
                var f = Task.Run(() => Ffmpeg.Frame(film.File, t)).Result;
                ring |= Wpf.At(f, 60, 60) is { R: > 40, G: < 245 };
                sign |= Enumerable.Range(0, f.PixelWidth).Any(x => Wpf.At(f, x, f.PixelHeight - 40) is { R: < 90, G: < 90, B: < 90 });
            }
            Assert.True(ring, "kein Kreis");
            Assert.True(sign, "kein Kürzel");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    });

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Native.POINT p);

    /// <summary>Gezeichnetes kommt mit aufs Video; die Zeichenfläche fängt die Maus nur ab, solange der Stift an ist.</summary>
    [LiveFact(Quiet = true)]
    public void GezeichnetesIstImVideo() => Bar(area =>
    {
        App.Settings.VideoThen = "save";
        App.Settings.KeepHistory = false;
        var dir = App.Settings.Folder = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            var under = WindowFromPoint(new() { X = area.X + 50, Y = area.Y + 50 });
            var b = VideoBar.Begin(area, "Test");
            Idle(() => State(b) == "Running", 15000);
            b.Draw(true);
            var s = b.Sketched!;
            Idle(() => false, 300);
            var middle = new Native.POINT { X = area.X + 50, Y = area.Y + 50 };
            Assert.Equal(new WindowInteropHelper(s).Handle, WindowFromPoint(middle));
            s.Tool = GimboShot.Editor.Kind.Rect;
            s.Press(new(40, 40));
            s.Drag(new(200, 140));
            s.Release();
            b.Clicked(area.X + 50, area.Y + 50, 0.5); // Zeichnen ist kein Klick
            Assert.Equal(0, b.ClicksSeen);
            Idle(() => false, 900);
            b.Draw(false);
            Idle(() => false, 200);
            Assert.Equal(under, WindowFromPoint(middle));
            b.Clicked(area.X + 50, area.Y + 50, 0.9);
            Assert.Equal(1, b.ClicksSeen);
            VideoBar.Toggle();
            Idle(() => !b.IsVisible, 20000);
            Assert.False(s.IsVisible);
            var film = Task.Run(() => Film.Open(Directory.GetFiles(dir, "*.mp4").Single())).Result;
            var f = Task.Run(() => film.Frame(film.Length - 0.2)).Result;
            // Der Strich ist 3 Pixel dünn, und das Video speichert Farbe nur für je 2 × 2: seine Randzeilen mischen sich mit dem Grün
            var line = Enumerable.Range(37, 7).Select(y => Wpf.At(f, 120, y)).ToList();
            Assert.True(line.Any(c => c is { R: > 120, G: < 110 }), $"kein Rahmen: {string.Join(' ', line)}");
            Assert.True(Wpf.At(f, 120, 90) is { G: > 200, R: < 60 }, $"{Wpf.At(f, 120, 90)}");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    });

    [LiveFact(Quiet = true)]
    public void LeisteBisZumFertigenVideo() => Bar(area =>
    {
        var b = VideoBar.Begin(area, "Test");
        var most = Stopwatch.StartNew(); // alles außer der Pause: unter Last hört FFmpeg später auf
        Idle(() => State(b) == "Running", 15000);
        Idle(() => false, 1200);
        b.PauseForTest();
        Idle(() => State(b) == "Paused", 15000);
        most.Stop();
        Idle(() => false, 6000); // länger als alles andere zusammen dauern darf: käme die Pause ins Video, fiele es auf
        most.Start();
        b.PauseForTest();
        Idle(() => State(b) == "Running", 15000);
        b.Clicked(area.X + area.Width / 2, area.Y + area.Height / 4, 1.1);
        b.Clicked(area.X - 5, area.Y, 1.2); // daneben
        Idle(() => false, 800);
        VideoBar.Toggle(); // Taste zum zweiten Mal: fertig
        VideoWindow? w = null;
        Idle(() => (w = System.Windows.Application.Current.Windows.OfType<VideoWindow>().FirstOrDefault()) != null && !b.IsVisible, 20000);
        Assert.NotNull(w);
        try
        {
            Assert.False(b.IsVisible);
            Assert.InRange(w.Bar.To, 1.9, most.Elapsed.TotalSeconds);
            w.ZoomOn(2);
            Assert.Equal((0.5, 0.25), w.Clicks.Where(c => c.At == 1.1).Select(c => (Math.Round(c.X, 2), Math.Round(c.Y, 2))).Single());
        }
        finally
        {
            var take = Takes.MaxBy(Directory.GetCreationTime)!;
            typeof(VideoWindow).GetField("_dirty", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(w, false);
            w.Close();
            var gone = VideoWindow.Settled();
            LiveTests.Pump(() => gone.IsCompleted, 16000);
            Assert.False(Directory.Exists(take));
        }
    });

    [Fact]
    public void GriffeUeberkreuzenSichNie() => Wpf.Do(() =>
    {
        var b = new TrimBar(10);
        b.Set(from: 12);
        Assert.InRange(b.From, 9.8, 9.95);
        b.Set(0, 10);
        b.Set(to: -3);
        Assert.Equal((0, 0.1), (b.From, b.To));
        b.Set(0, 10);
        Assert.False(b.Trimmed);
        b.Set(4, 6);
        b.Set(from: 5.98);
        Assert.InRange(b.To - b.From, 0.0999, 0.11);
    });

    /// <summary>Blinkendes Fenster samt leisem Ton: Bild und Ton müssen zusammenpassen, Pausen fehlen, Stillstand zählt mit.</summary>
    [LiveTheory(Quiet = true)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void EchteAufnahme(int step) => Wpf.Do(() =>
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Background = Brushes.Lime, Width = 320, Height = 240, Left = 60, Top = 60 };
        using var beep = new WasapiPlayerBuilder().WithLatency(40).Build();
        var tone = new Tone();
        try
        {
            w.Show();
            LiveTests.Shown(w, Colors.Lime);
            beep.Init(tone.ToWaveProvider());
            beep.Play();
            var r = Grab.Describe(new WindowInteropHelper(w).Handle)!.Rect;
            var rec = new Recorder(new(Recorder.Even(new(r.X + 20, r.Y + 20, r.Width - 41, r.Height - 41)), 30, "normal", false, true, false), dir);
            typeof(Recorder).GetField("_step", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(rec, step);
            Await(rec.Start());
            Assert.Null(rec.Missing);
            LiveTests.Pump(() => false, 1200);
            void Turn(Brush to, Color seen) // unter Last steht die neue Farbe erst später auf dem Bildschirm
            {
                w.Background = to;
                LiveTests.Pump(() => Wpf.At(Grab.Pixels(new(r.X + r.Width / 2, r.Y + r.Height / 2, 1, 1), false), 0, 0) == seen, 5000);
            }
            Turn(Brushes.Red, Colors.Red);
            tone.On = true;
            LiveTests.Pump(() => false, 600);
            Turn(Brushes.Lime, Colors.Lime);
            tone.On = false;
            Await(rec.Pause());
            LiveTests.Pump(() => false, 1500); // Pause
            w.Background = Brushes.Blue;
            LiveTests.Pump(() => false, 200);
            var first = rec.Time.TotalSeconds; // nach dem Anhalten genau
            var second = Stopwatch.StartNew();
            Await(rec.Start());
            LiveTests.Pump(() => false, 1500); // nichts bewegt sich: die Zeit muss trotzdem im Video sein
            var want = rec.Time.TotalSeconds;
            Await(rec.Pause());
            var most = first + second.Elapsed.TotalSeconds + 0.2; // FFmpeg nimmt schon vor der ersten Meldung auf und noch, bis es wirklich aufhört
            var file = rec.Finish();
            Await(file);
            var c = Task.Run(() => Film.Open(file.Result)).Result;
            Assert.True(c.HasSound);
            // Einzelbilder und Ton zerlegen
            Task.Run(() => Ffmpeg.Run(["-i", file.Result, "-vf", "fps=30,scale=1:1:flags=area:out_range=pc,format=rgb24", "-f", "rawvideo", Path.Combine(dir, "v.raw"), "-af", "bandpass=f=9000:width_type=h:w=120", "-ac", "1", "-ar", "48000", "-f", "f32le", Path.Combine(dir, "a.raw")])).Wait();
            var v = File.ReadAllBytes(Path.Combine(dir, "v.raw"));
            var a = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.Combine(dir, "a.raw"))).ToArray();
            var red = Enumerable.Range(0, v.Length / 3).First(i => v[i * 3] > 180 && v[i * 3 + 1] < 90) / 30.0;
            // Nur genau 9 kHz, je 100 ms im Abstand von 10 ms: Musik, die nebenbei läuft, zählt nicht mit
            var level = Enumerable.Range(0, Math.Max(0, a.Length - 4800) / 480).Select(i =>
            {
                double re = 0, im = 0;
                for (var k = i * 480; k < i * 480 + 4800; k++) (re, im) = (re + a[k] * Math.Cos(Math.Tau * 9000 * k / 48000), im + a[k] * Math.Sin(Math.Tau * 9000 * k / 48000));
                return Math.Sqrt(re * re + im * im) / 2400;
            }).ToArray();
            var peak = level.Max();
            var loud = Array.FindIndex(level, l => l > peak * 0.5) / 100.0 + 0.05;
            var length = level.Count(l => l > peak * 0.5);
            var info = $"Stufe {step} Soll {want:0.00} s, Länge {c.Length:0.00} s, Bilder {v.Length / 3}, rot bei {red:0.00}, Ton bei {loud:0.00}, rot {Enumerable.Range(0, v.Length / 3).Count(i => v[i * 3] > 180 && v[i * 3 + 1] < 90) / 30.0:0.00} s, Ton {length / 100.0:0.00} s";
            info += "\n  " + string.Join(" ", Enumerable.Range(0, a.Length / 4800).Select(i => (a.AsSpan(i * 4800, 4800).ToArray().Max() * 1000).ToString("0.0")));
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "gimboshot-video.txt"), info + "\n");
            Assert.InRange(c.Length, want - 0.2, most); // die Pause dazwischen käme mit mindestens 1,7 s dazu
            Assert.InRange(v.Length / 3 / 30.0, want - 0.2, most);
            Assert.InRange(loud - red, -0.25, 0.25);
            Assert.InRange(length, 50, 100); // auch das Ende kurz vor dem Anhalten
            // Im Ton selbst keine Aussetzer
            for (var i = (int)(loud * 100) + 5; i < (int)(loud * 100) + 50; i++) Assert.True(a.AsSpan(i * 480, 480).ToArray().Max() > peak * 0.2, $"Aussetzer bei {i / 100.0} s");
            Assert.InRange(rec.Time.TotalSeconds, c.Length - 0.3, c.Length + 0.3);
            Assert.True(v[^1] > 240); // am Ende blau
        }
        finally
        {
            w.Close();
            beep.Stop();
            Directory.Delete(dir, true);
        }
    });

    private sealed class Tone : ISampleProvider
    {
        private long _n;
        public volatile bool On;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

        public int Read(Span<float> buffer)
        {
            for (var i = 0; i < buffer.Length; i++) buffer[i] = On ? (float)(0.002 * Math.Sin(2 * Math.PI * 9000 * (_n++ / 2) / 48000)) : 0;
            return buffer.Length;
        }
    }
}
