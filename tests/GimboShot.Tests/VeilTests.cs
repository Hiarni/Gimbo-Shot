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
        Assert.Equal("", Veil.Chain([new(Box, 3, 4)], f, 0, 2));
        Assert.Equal("", Veil.Chain([new(Box, 3, 4)], f, 1, 1));
        Assert.Equal("", Veil.Chain(null, f, 0, 4));
        Assert.NotEqual("", Veil.Chain([new(Box, 3, 4)], f, 3, 3));
        await f.Save(Path.Combine(dir, "c.mp4"), new(false, 0, f.Length, "high", Veils: []));
        Assert.Equal(File.ReadAllBytes(f.File), File.ReadAllBytes(Path.Combine(dir, "c.mp4")));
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
