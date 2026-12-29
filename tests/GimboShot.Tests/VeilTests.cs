using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GimboShot.Video;

namespace GimboShot.Tests;

/// <summary>Verpixeln im Video.</summary>
[Collection("FFmpeg")]
public sealed class VeilTests
{
    private static async Task With(Func<string, Task> test)
    {
        try { await Ffmpeg.Ready(); }
        catch (InvalidOperationException) when (Environment.GetEnvironmentVariable("CI") != "true") { return; }
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try { await test(dir); }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Feine senkrechte Streifen, vier Sekunden: unverpixelt wechselt es alle zwei Pixel, verpixelt gar nicht mehr.</summary>
    private static async Task<Film> Stripes(string dir, int w = 640, int h = 400)
    {
        var f = Path.Combine(dir, "a.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", $"color=black:s={w}x{h}:r=30:d=4,geq=lum='if(mod(floor(X/2),2),235,16)':cb=128:cr=128", "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(null, "high"), f]);
        return await Film.Open(f);
    }

    /// <summary>Wie stark es in diesem Stück wechselt: 0 heißt eine Fläche.</summary>
    private static async Task<int> Sharp(string file, double at, int x, int y, int w = 24)
    {
        var b = await Ffmpeg.Frame(file, at);
        var v = Enumerable.Range(x, w).Select(i => (int)Wpf.At(b, i, y).G).ToList();
        return v.Max() - v.Min();
    }

    private static readonly Rect Box = new(0.25, 0.25, 0.5, 0.5); // 160,100 bis 480,300

    [Fact]
    public Task NurDieStelleUndNurDieZeit() => With(async dir =>
    {
        var f = await Stripes(dir);
        var got = await f.Save(Path.Combine(dir, "b.mp4"), new(false, 0, f.Length, "high", Veils: [new(Box, 1, 2)]));
        foreach (var (t, on) in new[] { (0.5, false), (1.0, true), (1.5, true), (2.0, true), (2.5, false) })
            foreach (var (x, y) in new[] { (161, 101), (300, 200), (455, 298) })
            {
                var s = await Sharp(got, t, x, y);
                Assert.True(on ? s < 60 : s > 120, $"{t} s bei {x},{y}: {s}");
            }
        foreach (var (x, y) in new[] { (120, 200), (490, 200), (300, 90), (300, 310) }) Assert.True(await Sharp(got, 1.5, x, y) > 120, $"daneben: {x},{y}");
    });

    [Fact]
    public Task GekuerztBleibtDieZeitRichtig() => With(async dir =>
    {
        var f = await Stripes(dir);
        var got = await f.Save(Path.Combine(dir, "b.mp4"), new(false, 1.5, 4, "high", Veils: [new(Box, 2, 3)]));
        Assert.True(await Sharp(got, 0.2, 300, 200) > 120);
        Assert.True(await Sharp(got, 0.5, 300, 200) < 60);
        Assert.True(await Sharp(got, 1.4, 300, 200) < 60);
        Assert.True(await Sharp(got, 1.9, 300, 200) > 120);
    });

    [Fact]
    public Task AuchAlsGifUndZweiZugleich() => With(async dir =>
    {
        var f = await Stripes(dir);
        List<Veil> two = [new(new(0, 0, 0.2, 0.2), 0, f.Length), new(new(0.8, 0.8, 0.2, 0.2), 0, f.Length)];
        foreach (var gif in new[] { false, true })
        {
            var got = await f.Save(Path.Combine(dir, gif ? "b.gif" : "b.mp4"), new(gif, 0, f.Length, "high", 9999, 8, two));
            Assert.True(await Sharp(got, 1, 2, 2) < 60);
            Assert.True(await Sharp(got, 1, 610, 397) < 60);
            Assert.True(await Sharp(got, 1, 300, 200) > 120);
        }
    });

    [Fact]
    public Task AusserhalbDesAusschnittsBleibtEsEineKopie() => With(async dir =>
    {
        var f = await Stripes(dir);
        Assert.Equal("", Veil.Chain([new(Box, 3, 4)], f, 0, 2, 0));
        Assert.Equal("", Veil.Chain([new(Box, 3, 4)], f, 1, 1, 1));
        Assert.Equal("", Veil.Chain(null, f, 0, 4, 0));
        Assert.NotEqual("", Veil.Chain([new(Box, 3, 4)], f, 3, 3, 3));
        await f.Save(Path.Combine(dir, "c.mp4"), new(false, 0, f.Length, "high", Veils: []));
        Assert.Equal(File.ReadAllBytes(f.File), File.ReadAllBytes(Path.Combine(dir, "c.mp4")));
    });

    /// <summary>Das nächste Schlüsselbild wird lange vor dem stehenden Bild davor dekodiert: ein einfacher Sprung landet dahinter.</summary>
    [Theory]
    [InlineData(".mp4")]
    [InlineData(".mkv")]
    public Task SprungHinterDasStehendeBild(string kind) => With(async dir =>
    {
        var s = await Stripes(dir);
        var file = Path.Combine(dir, "sprung" + kind);
        await Ffmpeg.Run(["-y", "-i", s.File, "-vf", "select='lte(t,1.001)+gte(t,3)'", "-fps_mode", "vfr", "-c:v", "libx264", "-bf", "3", "-b_strategy", "0", "-force_key_frames", "3", file]);
        var f = await Film.Open(file);
        var v = new Veil(Box, 2.5, 3.5);
        Assert.InRange((await f.Shown(2.5)).Start, 0.99, 1.01);
        foreach (var gif in new[] { false, true })
        {
            var got = await f.Save(Path.Combine(dir, gif ? "b.gif" : "b.mp4"), new(gif, 0, f.Length, "high", 9999, 25, [v]));
            foreach (var t in new[] { 1.1, 2, 2.7, 2.9, 3.2 }) Assert.True(await Sharp(got, t, 300, 200) < 60, $"{gif} {t}");
            foreach (var t in new[] { 0.5, 3.8 }) Assert.True(await Sharp(got, t, 300, 200) > 120, $"{gif} {t}");
        }
        foreach (var t in new[] { 1.1, 2.5, 2.9, 3.2 }) Assert.True(await Still(f, t, v) < 60, $"{t}");
        var cut = await f.Save(Path.Combine(dir, "c.mp4"), new(false, 2.5, 3.9, "high", Veils: [new(Box, 2.8, 2.9)])); // nur das stehende Bild
        Assert.True(await Sharp(cut, 0, 300, 200) < 60);
        Assert.True(await Sharp(cut, 0.8, 300, 200) > 120);
        Assert.InRange((await Film.Open(cut)).Length, 1.35, 1.45);
    });

    /// <summary>Ein Fenster, viele Handgriffe: was vorher angesehen wurde, ändert nichts am Ergebnis.</summary>
    [Theory]
    [InlineData(250, 8, 2, 5)]
    [InlineData(60, 3.9, 2.1, 3.2)]
    [InlineData(60, 1.9, 0.2, 1.2)]
    [InlineData(60, 1.9, 0, 0.3)]
    public Task SpeichernNachDemAnsehenEinerSpaeterenStelle(int keys, double seen, double from, double to) => With(async dir =>
    {
        var file = Path.Combine(dir, "a.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", "color=black:s=64x64:r=30:d=10", "-vf", "geq=lum='20+mod(N*37,200)':cb=128:cr=128", "-pix_fmt", "yuv420p", "-c:v", "libx264", "-crf", "10", "-g", $"{keys}", "-sc_threshold", "0", file]); // keine weiteren Schlüsselbilder bei Helligkeitssprüngen
        var fresh = await (await Film.Open(file)).Save(Path.Combine(dir, "frisch.mp4"), new(false, from, to, "high"));
        var f = await Film.Open(file);
        await f.Frame(seen);
        var got = await f.Save(Path.Combine(dir, "b.mp4"), new(false, from, to, "high"));
        Assert.Equal(await Greys(fresh), await Greys(got));
        Assert.InRange((await Film.Open(got)).Length, to - from - 0.05, to - from + 0.05);
        // Eine Stelle weit hinter dem Schnitt, im selben Abschnitt
        f = await Film.Open(file);
        got = await f.Save(Path.Combine(dir, "c.mp4"), new(false, from, to, "high", Veils: [new(Box, from + 0.1, from + 0.2), new(Box, seen, 9)]));
        Assert.InRange((await Greys(got)).Length, (to - from) * 30 - 1, (to - from) * 30 + 1);
        Assert.InRange((await Film.Open(await f.Save(Path.Combine(dir, "d.gif"), new(true, from, to, "high")))).Length, to - from - 0.1, to - from + 0.1);
    });

    private static async Task<int> Still(Film f, double at, params Veil[] all)
    {
        var b = await f.Frame(at, veils: all);
        var v = Enumerable.Range(300, 24).Select(i => (int)Wpf.At(b, i, 200).G).ToList();
        return v.Max() - v.Min();
    }

    /// <summary>Entscheidend ist das Bild, das wirklich kommt, nicht die Stelle auf der Leiste.</summary>
    [Fact]
    public Task StandbildKnappDavorUndGanzAmEnde() => With(async dir =>
    {
        var f = await Stripes(dir);
        Assert.True(await Still(f, 2 - 1 / 30.0, new Veil(Box, 2, 3)) < 60);
        Assert.True(await Still(f, 4, new Veil(Box, 0, 3.95)) < 60);
        Assert.True(await Still(f, f.Length, new Veil(Box, f.Length, f.Length)) < 60);
        Assert.True(await Still(f, 1.5, new Veil(Box, 2, 3)) > 120);
        Assert.True(await Still(f, 3.5, new Veil(Box, 2, 3)) > 120);
    });

    /// <summary>Bildschirmaufnahmen vom Handy haben nur dann ein neues Bild, wenn sich etwas ändert.</summary>
    [Fact]
    public Task StehendesBildWirdMittendrinVerpixelt() => With(async dir =>
    {
        var s = await Stripes(dir);
        var file = Path.Combine(dir, "vfr.mp4");
        await Ffmpeg.Run(["-y", "-i", s.File, "-vf", "select='eq(n,0)+eq(n,30)+eq(n,90)+eq(n,119)'", "-fps_mode", "vfr", .. Ffmpeg.Encoder(null, "high"), file]);
        var f = await Film.Open(file);
        Assert.True(f.Fps < 5, $"{f.Fps}");
        var got = await f.Save(Path.Combine(dir, "b.mp4"), new(false, 0, f.Length, "high", Veils: [new(Box, 2, 4)]));
        foreach (var t in new[] { 0.5, 0.9 }) Assert.True(await Sharp(got, t, 300, 200) > 120, $"{t}");
        foreach (var t in new[] { 1.1, 2, 2.4, 2.9, 3.5 }) Assert.True(await Sharp(got, t, 300, 200) < 60, $"{t}");
        Assert.True(await Still(f, 2.4, new Veil(Box, 2, 4)) < 60);
        Assert.True(await Still(f, 2.4, new Veil(Box, 0, 0.9)) > 120); // das Bild ab 1 s gehört nicht mehr dazu
    });

    /// <summary>Vom Handy: das letzte Bild steht noch, während der Ton weiterläuft.</summary>
    [Fact]
    public Task LetztesBildUnterLaengeremTon() => With(async dir =>
    {
        var s = await Stripes(dir);
        var file = Path.Combine(dir, "ton.mp4");
        await Ffmpeg.Run(["-y", "-i", s.File, "-f", "lavfi", "-i", "sine=d=5", "-vf", "select='eq(n,0)+eq(n,30)'", "-fps_mode", "vfr", .. Ffmpeg.Encoder(null, "high"), "-c:a", "aac", file]);
        var f = await Film.Open(file);
        Assert.InRange(f.Length, 4.9, 5.2);
        foreach (var gif in new[] { false, true })
        {
            var got = await f.Save(Path.Combine(dir, gif ? "b.gif" : "b.mp4"), new(gif, 0, f.Length, "high", 9999, 15, [new(Box, 3, f.Length)]));
            Assert.True(await Sharp(got, 0.5, 300, 200) > 120);
            foreach (var t in new[] { 1.1, 3.2, 4, 4.8 }) Assert.True(await Sharp(got, t, 300, 200) < 60, $"{gif} {t}");
        }
    });

    /// <summary>„Ab hier“ spät und „Bis hier“ früh auf einem Bild: das ganze Bild ist verdeckt, so wie es die Vorschau zeigt.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(15)]
    [InlineData(24)]
    public Task JedesBildIstGanzVerdeckt(int fps) => With(async dir =>
    {
        var s = await Stripes(dir);
        var file = Path.Combine(dir, "langsam.mp4");
        await Ffmpeg.Run(["-y", "-i", s.File, "-r", $"{fps}", .. Ffmpeg.Encoder(null, "high"), file]);
        var f = await Film.Open(file);
        double one = 1.0 / fps;
        var v = new Veil(Box, 1 + one * 0.95, 2 + one * 0.05); // auf den Bildern, die bei 1 und 2 s beginnen
        foreach (var gif in new[] { false, true })
        {
            var got = await f.Save(Path.Combine(dir, gif ? "b.gif" : "b.mp4"), new(gif, 0, f.Length, "high", 9999, 25, [v]));
            foreach (var t in new[] { 1.02, 1 + one / 2, 2 + one / 2, 2 + one * 0.75 }) Assert.True(await Sharp(got, t, 300, 200) < 60, $"{gif} {t}");
            foreach (var t in new[] { 0.5, Math.Max(2 + one, 2.1) + 0.1 }) Assert.True(await Sharp(got, t, 300, 200) > 120, $"{gif} {t}");
        }
        // Gekürzt mitten in dem Bild davor und in dem danach
        var cut = await f.Save(Path.Combine(dir, "c.mp4"), new(false, 1 + one * 0.4, 3, "high", Veils: [v]));
        Assert.True(await Sharp(cut, 0, 300, 200) < 60);
        cut = await f.Save(Path.Combine(dir, "d.mp4"), new(false, 2 + one * 0.6, 4, "high", Veils: [v]));
        Assert.True(await Sharp(cut, 0, 300, 200) < 60);
        foreach (var t in new[] { 1.02, v.From, v.To, 2 + one * 0.75 }) Assert.True(await Still(f, t, v) < 60, $"{t}");
        Assert.True(await Still(f, 0.5, v) > 120);
    });

    /// <summary>Dicht und dünn gemischt: der Durchschnitt sagt nichts darüber, wie lange ein Bild steht.</summary>
    [Theory]
    [InlineData(".mp4")]
    [InlineData(".mkv")]
    public Task WechselndeBildrateIstGanzVerdeckt(string kind) => With(async dir =>
    {
        var s = await Stripes(dir);
        var file = Path.Combine(dir, "vfr" + kind);
        await Ffmpeg.Run(["-y", "-i", s.File, "-vf", "select='not(between(n,60,90))+not(mod(n,6))'", "-fps_mode", "vfr", .. Ffmpeg.Encoder(null, "high"), .. (kind == ".mkv" ? new[] { "-output_ts_offset", "7.3" } : []), file]);
        var f = await Film.Open(file);
        Assert.InRange(f.Length, 3.9, 4.1);
        Assert.True(f.Fps > 15);
        foreach (var gif in new[] { false, true })
        {
            var got = await f.Save(Path.Combine(dir, gif ? "b.gif" : "b.mp4"), new(gif, 0, f.Length, "high", 9999, 25, [new(Box, 2.39, 2.81)])); // auf den Bildern ab 2,2 und 2,8 s
            foreach (var t in new[] { 2.22, 2.3, 2.38, 2.6, 2.83, 2.9, 2.97 }) Assert.True(await Sharp(got, t, 300, 200) < 60, $"{gif} {t}");
            foreach (var t in new[] { 1, 2.1, 3.15, 3.6 }) Assert.True(await Sharp(got, t, 300, 200) > 120, $"{gif} {t}");
        }
    });

    /// <summary>Vor und zurück über den Filmstreifen: es kommt immer genau das Bild, das dort steht.</summary>
    [Theory]
    [InlineData(24)]
    [InlineData(30)]
    [InlineData(7)]
    public Task StandbildIstImmerDasRichtige(int fps) => With(async dir =>
    {
        var file = Path.Combine(dir, "a.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", $"color=black:s=64x64:r={fps}:d=6", "-vf", "geq=lum='20+mod(N*37,200)':cb=128:cr=128", "-pix_fmt", "yuv420p", "-c:v", "libx264", "-crf", "10", "-g", "40", file]);
        var f = await Film.Open(file);
        foreach (var t in new[] { 3.31, 2.77, 0.52, 3.9, 4.6, 1.02, 0, 5.99, 0.27, 5.2, 2.03 })
        {
            var n = Math.Min((int)Math.Floor(t * fps + 0.001), 6 * fps - 1);
            var want = (20 + n * 37 % 200 - 16) * 255 / 219;
            Assert.InRange((int)Wpf.At(await f.Frame(t), 30, 30).G, want - 6, want + 6);
        }
    });

    /// <summary>Helligkeit aller Bilder, so wie sie in der Datei stehen.</summary>
    private static async Task<byte[]> Greys(string file) => await Ffmpeg.Pipe(["-i", file, "-map", "0:v:0", "-fps_mode", "passthrough", "-vf", "scale=1:1:flags=area,format=gray", "-f", "rawvideo", "pipe:1"], default);

    /// <summary>Kürzen ändert nichts an den Bildern: keines fällt weg, und die Länge stimmt, auch wenn das Ende in einem stehenden Bild liegt.</summary>
    [Theory]
    [InlineData("1", 25, 0.5, 3.5, 75, 75)]
    [InlineData("1", 30, 0.516, 3.516, 90, 90)] // Schnitt mitten in einem Bild
    [InlineData("1", 30, 0.53, 3.53, 90, 90)]
    [InlineData("1", 60, 0.5, 3.5, 180, 180)]
    [InlineData("lt(t,2)+not(mod(n,2))", 60, 0.5, 3.5, 180, 135)] // 60, dann 30 je Sekunde
    [InlineData("gte(t,2)+not(mod(n,60))", 60, 0.5, 4, 210, 122)] // meist stehend, dann schnell: das erste Bild steht schon seit 0
    [InlineData("gte(t,3.5)+not(mod(n,60))", 60, 0.5, 4, 210, 34)]
    [InlineData("lt(t,1.51)+gte(t,3.5)", 30, 0, 3, 90, 46)] // Ende im stehenden Bild
    [InlineData("lt(t,1.51)+gte(t,3.5)", 30, 0.5, 3, 75, 31)]
    [InlineData("lt(t,1.51)+gte(t,3.5)", 30, 2, 3, 30, 1)] // Anfang und Ende im selben
    [InlineData("lt(t,12)*not(mod(n,2))+gte(t,12)", 60, 12.5, 14.5, 120, 120)] // wird erst spät schneller
    [InlineData("lt(t,12)*not(mod(n,6))+gte(t,12)", 60, 12.5, 14.5, 120, 120)]
    public Task KuerzenBehaeltAlleBilder(string pick, int fps, double from, double to, int all, int own) => With(async dir =>
    {
        foreach (var kind in new[] { ".mp4", ".mkv" })
        {
            var file = Path.Combine(dir, "a" + kind);
            // Jedes Bild ist merklich heller oder dunkler als das vorige
            await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", $"color=black:s=64x64:r={fps}:d={(to > 4 ? 16 : 4)}", "-vf", $"geq=lum='20+mod(N*37,200)':cb=128:cr=128,select='{pick}'", "-fps_mode", "vfr", "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(null, "high"), file]);
            var got = await (await Film.Open(file)).Save(Path.Combine(dir, "b.mp4"), new(false, from, to, "high"), replace: true);
            var g = await Greys(got);
            Assert.InRange(1 + g.Zip(g.Skip(1)).Count(x => Math.Abs(x.First - x.Second) > 12), own - 1, own + 1);
            Assert.InRange((await Film.Open(got)).Length, to - from - 0.05, to - from + 0.05);
            if (kind == ".mp4") Assert.InRange(g.Length, own == 1 ? 10 : all - 1, all + 1); // und nicht mehr als nötig
        }
    });

    /// <summary>Beginnt das Bild erst nach dem Ton, bleibt der Ton von Anfang an.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(0.3)]
    public Task TonVorDemErstenBildBleibt(double from) => With(async dir =>
    {
        var s = await Stripes(dir);
        var file = Path.Combine(dir, "spaet.mp4");
        await Ffmpeg.Run(["-y", "-itsoffset", "0.7", "-i", s.File, "-f", "lavfi", "-i", "sine=d=4", "-c:v", "copy", "-c:a", "aac", file]);
        var f = await Film.Open(file);
        var got = await f.Save(Path.Combine(dir, "b.mp4"), new(false, from, 3, "high", Veils: [new(Box, 1, 2)]));
        var pcm = await Ffmpeg.Pipe(["-i", got, "-vn", "-ac", "1", "-ar", "8000", "-af", "aresample=async=1:first_pts=0", "-f", "s16le", "pipe:1"], default);
        Assert.InRange(pcm.Length / 16000.0, 2.9 - from, 3.1 - from);
        Assert.Contains(MemoryMarshal.Cast<byte, short>(pcm.AsSpan(1600, 3200)).ToArray(), x => x > 1000);
        Assert.True(await Sharp(got, 1.5 - from, 300, 200) < 60);
        Assert.True(await Sharp(got, 2.5 - from, 300, 200) > 120);
    });

    [Fact]
    public Task FensterUndEditorZeigenDieStelleVerpixelt() => With(async dir =>
    {
        var f = await Stripes(dir);
        Window(f, dir, null, w =>
        {
            static int Wild(ImageSource? s)
            {
                var b = (System.Windows.Media.Imaging.BitmapSource)s!;
                var v = Enumerable.Range(300, 24).Select(i => (int)Wpf.At(b, i, 200).G).ToList();
                return v.Max() - v.Min();
            }
            w.Seek(1);
            LiveTests.Pump(() => false, 500);
            Assert.True(Wild(w.Seen) > 120);
            w.Veils.Add(Box);
            LiveTests.Pump(() => Wild(w.Seen) < 60, 10000);
            Assert.True(Wild(w.Seen) < 60);
            var run = w.Now();
            LiveTests.Pump(() => run.IsCompleted);
            Assert.True(Wild(run.Result.Image) < 60);
        });
    });

    /// <summary>Gekürzt mitten in einem stehenden Bild: es beginnt mit dem, was dort zu sehen war, und ist genau so lang.</summary>
    [Fact]
    public Task StehendesBildBleibtBeimKuerzen() => With(async dir =>
    {
        // rot bis 2 s, grün bis 6 s, blau; nur drei Bilder und eines am Ende
        var file = Path.Combine(dir, "vfr.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", "color=red:s=320x240:r=30:d=2", "-f", "lavfi", "-i", "color=lime:s=320x240:r=30:d=4", "-f", "lavfi", "-i", "color=blue:s=320x240:r=30:d=2",
            "-filter_complex", "[0][1][2]concat=n=3:v=1,select='eq(n,0)+eq(n,60)+eq(n,180)+eq(n,239)'", "-fps_mode", "vfr", "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(null, "high"), file]);
        var f = await Film.Open(file);
        static async Task Is(Color want, string file, double at)
        {
            var got = Wpf.At(await Ffmpeg.Frame(file, at), 50, 50);
            Assert.True(Math.Abs(want.R - got.R) < 40 && Math.Abs(want.G - got.G) < 40 && Math.Abs(want.B - got.B) < 40, $"{Path.GetExtension(file)} {at}: {got}");
        }
        foreach (var gif in new[] { false, true })
        {
            var a = await f.Save(Path.Combine(dir, gif ? "a.gif" : "a.mp4"), new(gif, 3, 5, "high"));
            Assert.InRange((await Film.Open(a)).Length, 1.9, 2.15);
            foreach (var t in new[] { 0, 1, 1.8 }) await Is(Colors.Lime, a, t);
            var b = await f.Save(Path.Combine(dir, gif ? "b.gif" : "b.mp4"), new(gif, 1, 7, "high"));
            foreach (var (t, c) in new[] { (0.5, Colors.Red), (1.3, Colors.Lime), (4.7, Colors.Lime), (5.3, Colors.Blue) }) await Is(c, b, t);
        }
    });

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(0.999, 0.999, 0.001, 0.001)]
    [InlineData(0.3331, 0.1117, 0.0101, 0.0503)]
    public void PixelDeckenDieStelleGanz(double x, double y, double w, double h)
    {
        foreach (var (W, H) in new[] { (1920, 1080), (640, 400), (321, 201), (2, 2) })
        {
            var r = new Veil(new(x, y, w, h), 0, 1).Pixels(W, H);
            Assert.True(r.X >= 0 && r.Y >= 0 && r.X + r.W <= W && r.Y + r.H <= H && r.X % 2 == 0 && r.Y % 2 == 0, $"{r} in {W}x{H}");
            Assert.True(r.X <= x * W + 0.001 && r.Y <= y * H + 0.001 || W < 10 || W % 2 == 1);
            if (W % 2 == 0 && W > 10) Assert.True(r.X + r.W >= (x + w) * W - 0.001 && r.Y + r.H >= (y + h) * H - 0.001);
        }
    }

    // ---- Bedienen

    private static (VeilLayer Layer, Grid Host) Layer(double now)
    {
        var img = new Image { Source = Wpf.Plain(400, 200, Colors.White), Stretch = Stretch.Uniform };
        var l = new VeilLayer(img, () => now, () => 10);
        var g = new Grid { Width = 400, Height = 300, Children = { img, l } }; // oben und unten je 50 leer
        g.Measure(new(400, 300));
        g.Arrange(new(0, 0, 400, 300));
        g.UpdateLayout();
        return (l, g);
    }

    private static void Pull(VeilLayer l, Point a, Point b)
    {
        l.Press(a);
        l.Drag(b);
        l.Release();
    }

    [Fact]
    public void AufziehenVerschiebenAendernEntfernen() => Wpf.Do(() =>
    {
        var (l, _) = Layer(5);
        int changed = 0, tapped = 0;
        l.Changed += () => changed++;
        l.Tapped += () => tapped++;
        l.Drawing = true;
        Pull(l, new(100, 100), new(200, 150));
        Assert.Equal(new Rect(0.25, 0.25, 0.25, 0.25), l.Chosen!.Area);
        Assert.Equal((0.0, 10.0, false, 1), (l.Chosen.From, l.Chosen.To, l.Drawing, changed));
        Pull(l, new(150, 120), new(900, 900)); // weit hinaus: bleibt am Rand stehen
        Assert.Equal(new Rect(0.75, 0.75, 0.25, 0.25), l.Chosen.Area);
        Pull(l, new(300, 200), new(200, 150)); // Ecke links oben
        Assert.Equal(new Rect(0.5, 0.5, 0.5, 0.5), l.Chosen.Area);
        Assert.Equal(3, changed);
        l.Press(new(20, 60)); // daneben: Auswahl weg, erst beim zweiten Mal abspielen
        l.Release();
        Assert.Null(l.Chosen);
        Assert.Equal(0, tapped);
        l.Press(new(20, 60));
        l.Release();
        l.Release(); // die Maus meldet sich ein zweites Mal
        Assert.Equal(1, tapped);
        l.Press(new(300, 200));
        l.Release();
        l.Remove();
        Assert.Empty(l.All);
        Assert.Equal(4, changed);
    });

    [Fact]
    public void ZeitspanneIstNieVerkehrtHerum() => Wpf.Do(() =>
    {
        var (l, _) = Layer(9);
        l.Add(new(0, 0, 0.5, 0.5));
        l.Time(from: 3);
        l.Time(to: 6);
        Assert.Equal((3.0, 6.0), (l.Chosen!.From, l.Chosen.To));
        l.Time(from: 8);
        Assert.Equal((8.0, 10.0), (l.Chosen.From, l.Chosen.To));
        l.Time(to: 2);
        Assert.Equal((0.0, 2.0), (l.Chosen.From, l.Chosen.To));
        l.Leave();
        l.Press(new(50, 80)); // jetzt (9 s) ist dort nichts zu sehen
        l.Release();
        Assert.Null(l.Chosen);
    });

    [Fact]
    public void EinTippenIstKeinBereich() => Wpf.Do(() =>
    {
        var (l, _) = Layer(0);
        l.Drawing = true;
        Pull(l, new(100, 100), new(101, 101));
        Assert.Empty(l.All);
        Assert.True(l.Drawing);
    });

    [Fact]
    public void EscMittenImZiehenMachtAllesRueckgaengig() => Wpf.Do(() =>
    {
        var (l, _) = Layer(5);
        l.Drawing = true;
        l.Press(new(100, 100));
        l.Drag(new(200, 150));
        l.Leave();
        l.Drag(new(210, 160));
        l.Release();
        Assert.Empty(l.All);
        l.Add(new(0.25, 0.25, 0.25, 0.25));
        foreach (var stop in new Action[] { l.Leave, () => l.Drawing = true })
        {
            l.Drawing = false;
            l.Press(new(150, 120));
            l.Drag(new(200, 140));
            stop();
            l.Drag(new(220, 150)); // die Maus bewegt sich noch
            l.Release();
            Assert.Equal(new Rect(0.25, 0.25, 0.25, 0.25), Assert.Single(l.All).Area);
        }
        l.Drawing = false;
        l.Press(new(150, 120));
        l.Drag(new(200, 140));
        l.Remove();
        l.Drag(new(220, 150));
        l.Release();
        Assert.Empty(l.All);
    });

    private static void Window(Film f, string dir, string? take, Action<VideoWindow> test) => Wpf.Do(() =>
    {
        var old = App.Settings;
        App.Settings = new() { Folder = dir, Notify = false, KeepHistory = false };
        var w = new VideoWindow(f, "x", take) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
        try
        {
            w.Show();
            LiveTests.Pump(() => w.IsLoaded);
            w.Seek(0);
            LiveTests.Pump(() => !w.Veils.Shown.IsEmpty); // das erste Bild ist da
            test(w);
        }
        finally
        {
            App.Ending = true; // ohne Rückfrage
            w.Close();
            App.Ending = false;
            LiveTests.Pump(() => false, 300);
            App.Settings = old;
        }
    });

    private static void Save(VideoWindow w, string to)
    {
        var run = w.Write(to, false, false, true);
        LiveTests.Pump(() => run.IsCompleted, 60000);
        Assert.True(run.Result);
    }

    [Fact]
    public Task SpeichernMittenImAufziehenNimmtDieStelleMit() => With(async dir =>
    {
        var f = await Stripes(dir);
        var to = Path.Combine(dir, "b.mp4");
        Window(f, dir, null, w =>
        {
            w.Veils.Drawing = true;
            w.Veils.Press(new(w.Veils.ActualWidth / 2 - 60, w.Veils.ActualHeight / 2 - 60));
            w.Veils.Drag(new(w.Veils.ActualWidth / 2 + 60, w.Veils.ActualHeight / 2 + 60));
            Save(w, to);
            Assert.Single(w.Veils.All);
            Assert.False(w.Unsaved);
        });
        Assert.True(await Sharp(to, 1, 308, 200) < 60);
    });

    [Fact]
    public Task SpeichernMitGedrueckterMausSpieltNichtAb() => With(async dir =>
    {
        var f = await Stripes(dir);
        Window(f, dir, null, w =>
        {
            w.Bar.Set(1, 3);
            w.Seek(1.5);
            w.Veils.Press(new(w.Veils.ActualWidth / 2, w.Veils.ActualHeight / 2));
            Save(w, Path.Combine(dir, "b.mp4"));
            LiveTests.Pump(() => false, 300);
            Assert.Equal(1.5, w.Bar.At);
        });
    });

    [Fact]
    public Task UeberschriebenesOriginalGiltNichtMehrAlsGespeichert() => With(async dir =>
    {
        var take = Directory.CreateDirectory(Path.Combine(dir, "aufnahme")).FullName;
        var f = await Stripes(take);
        string to = Path.Combine(dir, "b.mp4"), other = Path.Combine(dir, "c.mp4");
        Window(f, dir, take, w =>
        {
            Save(w, to);
            Assert.False(w.Unsaved);
            w.Veils.Add(Box);
            Assert.True(App.OnlyInMemory(w));
            Save(w, other);
            Assert.StartsWith("Gespeichert. Das Video ohne", w.Note);
            Save(w, to.ToUpperInvariant());
            Assert.StartsWith("Gespeichert. Das ganze Video ist weg", w.Note);
            Assert.False(App.OnlyInMemory(w));
            w.Veils.Remove();
            Assert.True(w.Unsaved);
            Assert.False(App.OnlyInMemory(w)); // die Aufnahme selbst liegt auf der Platte
        });
    });

    [Fact]
    public Task RahmenFolgenDerZeit() => With(async dir =>
    {
        var f = await Stripes(dir);
        Window(f, dir, null, w =>
        {
            w.Veils.Add(Box);
            w.Veils.Time(from: 2);
            w.Veils.Leave();
            int Lit()
            {
                LiveTests.Pump(() => false, 50);
                var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)w.Veils.ActualWidth, (int)w.Veils.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                b.Render(w.Veils);
                var px = new byte[b.PixelWidth * b.PixelHeight * 4];
                b.CopyPixels(px, b.PixelWidth * 4, 0);
                return px.Count(x => x > 0);
            }
            w.Seek(3);
            Assert.True(Lit() > 0);
            w.Seek(1);
            Assert.Equal(0, Lit());
        });
    });

    [Fact]
    public Task FensterZeigtFragtUndSpeichert() => With(async dir =>
    {
        var f = await Stripes(dir);
        Wpf.Do(() =>
        {
            var old = App.Settings;
            App.Settings = new() { Folder = Directory.CreateDirectory(Path.Combine(dir, "ziel")).FullName, Notify = false, KeepHistory = false };
            var w = new VideoWindow(f, "x", null) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            try
            {
                w.Show();
                Assert.False(w.Unsaved);
                w.Veils.Add(Box);
                Assert.True(w.Unsaved);
                w.Veils.Remove();
                Assert.False(w.Unsaved); // wieder wie vorher
                w.Veils.Add(Box);
                var save = w.Save();
                LiveTests.Pump(() => save.IsCompleted, 60000);
                Assert.True(save.Result);
                Assert.False(w.Unsaved);
            }
            finally
            {
                w.Close();
                LiveTests.Pump(() => false, 300);
                App.Settings = old;
            }
        });
        var got = Assert.Single(Directory.GetFiles(Path.Combine(dir, "ziel")));
        Assert.True(await Sharp(got, 1, 300, 200) < 60);
        Assert.True(await Sharp(got, 1, 20, 20) > 120);
    });
}
