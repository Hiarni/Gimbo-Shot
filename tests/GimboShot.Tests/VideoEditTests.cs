using System.Windows;
using System.Windows.Media;
using GimboShot.Video;

namespace GimboShot.Tests;

[Collection("FFmpeg")] // einer stellt die Fassung um, während andere sie brauchen
public class VideoEditTests
{
    private static async Task With(Func<string, Task> test)
    {
        try { await Ffmpeg.Ready(); }
        catch (InvalidOperationException) when (Environment.GetEnvironmentVariable("CI") != "true") { return; } // auf dem PC ohne FFmpeg; im Bau muss es da sein
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try { await test(dir); }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Vier Sekunden: rot, grün, blau, weiß; Ton nur in den ersten beiden Sekunden.</summary>
    private static async Task<Film> Colors4(string dir)
    {
        var file = Path.Combine(dir, "a.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", "color=red:s=320x200:r=30:d=1[a];color=lime:s=320x200:r=30:d=1[b];color=blue:s=320x200:r=30:d=1[c];color=white:s=320x200:r=30:d=1[d];[a][b][c][d]concat=n=4,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p",
            "-f", "lavfi", "-i", "sine=f=440:d=2", "-c:v", "libx264", "-colorspace", "bt709", "-color_range", "tv", "-c:a", "aac", file]);
        return await Film.Open(file);
    }

    private static async Task<string> Seen(Film f, double at)
    {
        var c = Wpf.At(await f.Frame(at), f.Width / 2, f.Height / 2);
        return (c.R > 128 ? "R" : "") + (c.G > 128 ? "G" : "") + (c.B > 128 ? "B" : "");
    }

    [Fact]
    public void WasUebrigBleibt()
    {
        string Kept(double from, double to, params Cut[] cuts) => string.Join(" ", Cut.Kept(from, to, cuts).Select(p => FormattableString.Invariant($"{p.From}-{p.To}")));
        Assert.Equal("1-9", Kept(1, 9));
        Assert.Equal("0-2 4-10", Kept(0, 10, new Cut(2, 4)));
        Assert.Equal("0-2 6-10", Kept(0, 10, new(3, 6), new(2, 4))); // überlappt und verkehrt herum
        Assert.Equal("0-1 9-10", Kept(0, 10, new(1, 9), new(3, 4)));
        Assert.Equal("4-6", Kept(1, 6, new(0, 4), new(6, 8))); // am Rand: nur ein Stück
        Assert.Equal("", Kept(2, 4, new Cut(1, 5)));
        Assert.Equal("5-10", Kept(0, 10, new Cut(0.01, 5)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MittelstueckFaelltWeg(bool gif) => With(async dir =>
    {
        var f = await Colors4(dir);
        var got = await Film.Open(await f.Save(Path.Combine(dir, gif ? "b.gif" : "b.mp4"), new(gif, 0.5, 4, "normal", 320, 15, Cuts: [new(1, 2), new(2.5, 3)])));
        Assert.InRange(got.Length, 1.95, 2.15);
        Assert.Equal(["R", "B", "RGB"], [await Seen(got, 0.25), await Seen(got, 0.75), await Seen(got, 1.5)]);
        if (gif) return;
        // Der Ton rückt mit: 0,5 bis 1 mit Ton, dann Stille, obwohl er im Original bis 2 reicht
        async Task<double> Loud(double at)
        {
            var pcm = await Ffmpeg.Pipe(["-ss", Ffmpeg.N(at), "-t", "0.2", "-i", got.File, "-ac", "1", "-f", "f32le", "pipe:1"], default);
            return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(pcm).ToArray().Select(Math.Abs).DefaultIfEmpty().Max();
        }
        Assert.True(await Loud(0.15) > 0.05 && await Loud(0.75) < 0.01 && await Loud(1.6) < 0.01, $"{await Loud(0.15)} {await Loud(0.75)} {await Loud(1.6)}");
        Assert.Empty(Directory.GetFiles(dir, ".*"));
    });

    /// <summary>Verpixeltes bleibt es in jedem Stück, und nur dort und dann, wo es soll.</summary>
    [Theory]
    [InlineData("b.mp4")]
    [InlineData("b.gif")]
    public Task VerpixeltUeberSchnitteHinweg(string name) => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", "color=black:s=640x400:r=30:d=6,geq=lum='if(mod(floor(X/2),2),235,16)':cb=128:cr=128", "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(null, "high"), src]);
        var f = await Film.Open(src);
        List<Veil> veils = [new(new(0, 0, 0.4, 0.4), 0, 6), new(new(0.6, 0.6, 0.4, 0.4), 2.5, 3.5)];
        var got = await Film.Open(await f.Save(Path.Combine(dir, name), new(name.EndsWith("gif"), 0, 6, "high", 640, 15, veils, [new(1, 2), new(4, 5)])));
        Assert.InRange(got.Length, 3.95, 4.15);
        async Task<bool> Clear(double at, int x, int y)
        {
            var b = await got.Frame(at);
            var v = Enumerable.Range(x, 24).Select(i => (int)Wpf.At(b, i, y).G).ToList();
            return v.Max() - v.Min() > 60;
        }
        foreach (var at in new[] { 0.5, 1.2, 1.95, 2.8, 3.5 })
        {
            var second = at + (at >= 3 ? 2 : at >= 1 ? 1 : 0); // Zeit im Original
            Assert.False(await Clear(at, 60, 60), $"erste Stelle bei {at}");
            Assert.True(await Clear(at, 400, 60), $"daneben bei {at}");
            Assert.True(await Clear(at, 500, 320) == second is < 2.4 or > 3.6, $"zweite Stelle bei {at}");
        }
    });

    [Fact]
    public Task AllesAusgeschnitten() => With(async dir =>
    {
        var f = await Colors4(dir);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Save(Path.Combine(dir, "b.mp4"), new(false, 0, 4, "normal", Cuts: [new(0, 4)])));
        Assert.Single(Directory.GetFiles(dir));
    });

    [Fact]
    public void ZoomBleibtImBild()
    {
        var random = new Random(5);
        for (var n = 0; n < 200; n++)
        {
            var clicks = Enumerable.Range(0, 8).Select(_ => new Click(random.NextDouble() * 12, random.NextDouble(), random.NextDouble())).ToList();
            var z = new Zoom(clicks, new[] { 1.5, 2, 3 }[n % 3]);
            var last = z.At(0);
            for (var t = 0.0; t < 16; t += 0.02)
            {
                var r = z.At(t);
                Assert.True(r.Left > -1e-9 && r.Top > -1e-9 && r.Right < 1 + 1e-9 && r.Bottom < 1 + 1e-9 && r.Width > 1 / z.Factor - 1e-9, $"{t}: {r}");
                Assert.True(Math.Abs(r.Left - last.Left) + Math.Abs(r.Width - last.Width) < 0.2, $"Sprung bei {t}");
                last = r;
            }
            foreach (var c in clicks) Assert.True(z.At(c.At).Contains(new Point(c.X, c.Y)) || clicks.Any(o => o != c && Math.Abs(o.At - c.At) < Zoom.In), "Klick nicht im Bild");
            var end = z.At(16);
            Assert.True(Math.Abs(end.X) + Math.Abs(end.Y) + Math.Abs(end.Width - 1) < 1e-9, $"{end}");
        }
    }

    [Fact]
    public void KlicksHinUndZurueck()
    {
        List<Click> all = [new(1.5, 0.25, 0.75), new(1.7, 0.255, 0.75), new(3, 0.1, 0.2)];
        Assert.Equal([all[0], all[2]], Click.Read(Click.Write(all))); // Doppelklick zählt einmal
        Assert.Empty(Click.Read("kaputt\n1;2;3\n;;\n-1;0;0"));
        Assert.Empty(Click.Read(null));
    }

    /// <summary>Grau mit einem roten Punkt bei 3/4 und 1/4.</summary>
    private static async Task<Film> Dot(string dir, double length = 4)
    {
        var file = Path.Combine(dir, "punkt.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", $"color=gray:s=640x400:r=30:d={Ffmpeg.N(length)},drawbox=x=470:y=90:w=20:h=20:c=red:t=fill,format=yuv420p", "-c:v", "libx264", file]);
        return await Film.Open(file);
    }

    private static async Task<Rect> Red(Film f, double at)
    {
        var b = await f.Frame(at);
        var px = Editor.Filters.Pixels(Output.ImageFiles.Normal(b));
        var r = Rect.Empty;
        for (var y = 0; y < b.PixelHeight; y++)
            for (var x = 0; x < b.PixelWidth; x++)
                if (px[(y * b.PixelWidth + x) * 4 + 2] > 190 && px[(y * b.PixelWidth + x) * 4 + 1] < 80) r.Union(new Rect(x, y, 1, 1));
        return r;
    }

    [Fact]
    public Task FertigesVideoFaehrtHeran() => With(async dir =>
    {
        var f = await Dot(dir);
        var zoom = new Zoom([new(1.5, 0.75, 0.25)], 2);
        foreach (var (name, from, cuts) in new[] { ("b", 0.0, (Cut[])[]), ("c", 0.5, []), ("d", 0, [new(0.2, 0.7)]) })
        {
            var got = await Film.Open(await f.Save(Path.Combine(dir, name + ".mp4"), new(false, from, 4, "high", Cuts: cuts, Zoom: zoom)));
            Assert.Equal((640, 400), (got.Width, got.Height));
            foreach (var t in new[] { 0.8, 1.2, 1.3, 1.5, 2.5, 3.3, 3.8 }) // vorher, unterwegs, da, zurück
            {
                var w = zoom.At(Math.Round(t * 30) / 30);
                var want = new Rect((470 / 640.0 - w.X) / w.Width * 640, (90 / 400.0 - w.Y) / w.Height * 400, 20 / w.Width, 20 / w.Height);
                var red = await Red(got, t - (cuts.Length > 0 ? 0.5 : from) + 0.005);
                Assert.True(Math.Abs(red.X - want.X) < 4 && Math.Abs(red.Y - want.Y) < 4 && Math.Abs(red.Width - want.Width) < 5, $"{name} bei {t}: {red} statt {want}");
            }
        }
    });

    [Fact]
    public Task SehrVieleKlicks() => With(async dir =>
    {
        var f = await Dot(dir, 3);
        // Alle in den ersten Sekunden: zu lang für eine Befehlszeile, der letzte ist trotzdem genau im Bild
        var zoom = new Zoom([.. Enumerable.Range(0, 300).Select(i => new Click(i * 0.006, i % 2, i % 2)), new(2.4, 0.75, 0.25)], 3);
        Assert.True(zoom.Chain(0, 3, 30).Length > 33000);
        var got = await Film.Open(await f.Save(Path.Combine(dir, "b.mp4"), new(false, 0, 3, "high", Zoom: zoom)));
        var red = await Red(got, 2.6);
        Assert.InRange(red.Width, 55, 65);
        Assert.InRange(red.X + red.Width / 2, 315, 325);
        await f.Save(Path.Combine(dir, "b.gif"), new(true, 0, 3, "high", 320, 8, Zoom: zoom));
    });

    [Fact]
    public Task AbspielerUeberspringtAusgeschnittenes() => With(async dir =>
    {
        var f = await Colors4(dir);
        Wpf.Do(() =>
        {
            using var p = new Player(f);
            var seen = new List<(double At, Color Color)>();
            var ended = false;
            p.Shown += (b, t) => seen.Add((t, Wpf.At((System.Windows.Media.Imaging.BitmapSource)b, 160, 100)));
            p.Ended += () => ended = true;
            _ = p.Play(Cut.Kept(0.5, 3.5, [new(1, 3)]));
            LiveTests.Pump(() => ended, 15000);
            Assert.True(ended && seen.Count > 12, $"{ended} {seen.Count}");
            Assert.All(seen, s => Assert.True(s.At is >= 0.49 and < 1.01 && s.Color is { R: > 200, G: < 60 } || s.At is >= 2.99 and < 3.55 && s.Color is { R: > 200, G: > 200 }, $"{s}"));
            Assert.Contains(seen, s => s.At < 1);
            Assert.Contains(seen, s => s.At > 3);
        });
    });

    /// <summary>Ab Sekunde 30 springt es anders in die Datei; auch dort darf ein Stück ganz ohne Ton nichts abbrechen oder verschieben.</summary>
    [Fact]
    public Task SpaeteStueckeOhneTon() => With(async dir =>
    {
        var src = Path.Combine(dir, "a.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", "color=gray:s=160x100:r=10:d=38", "-f", "lavfi", "-i", "sine=f=440:d=33", "-c:v", "libx264", "-c:a", "aac", src]);
        var f = await Film.Open(src);
        var got = await Film.Open(await f.Save(Path.Combine(dir, "b.mp4"), new(false, 31, 38, "normal", Cuts: [new(32, 34), new(35, 36)])));
        Assert.InRange(got.Length, 3.95, 4.15);
        Assert.True(got.HasSound);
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
            LiveTests.Pump(() => !w.Veils.Shown.IsEmpty);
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

    private static Film Save(VideoWindow w, string to)
    {
        var run = w.Write(to, to.EndsWith("gif"), false, true);
        LiveTests.Pump(() => run.IsCompleted, 60000);
        Assert.True(run.Result);
        return Task.Run(() => Film.Open(to)).Result;
    }

    [Fact]
    public Task FensterSchneidetStueckeAus() => With(async dir =>
    {
        var f = await Colors4(dir);
        Window(f, dir, null, w =>
        {
            Assert.False(w.Unsaved);
            w.Seek(1);
            w.CutHere();
            Assert.Single(w.Cuts);
            Assert.True(w.Unsaved);
            Assert.Contains("fällt weg", w.Row);
            w.Seek(2);
            w.CutTime(false);
            Assert.Equal(new Cut(1, 2), w.Cuts[0]);
            Assert.Contains("0:03", w.Note);
            // Noch einmal an derselben Stelle: ausgewählt, nicht doppelt
            w.Seek(1.5);
            w.CutHere();
            Assert.Single(w.Cuts);
            // Verkehrt herum: das Stück wandert
            w.Seek(3);
            w.CutTime(true);
            Assert.Equal(new Cut(3, 4), w.Cuts[0]);
            w.Seek(1);
            w.CutTime(false);
            Assert.Equal(new Cut(0, 1), w.Cuts[0]);
            // Ganz am Rand bleibt es ein Stück, statt unbemerkt zu verschwinden
            w.Seek(4);
            w.CutTime(true);
            Assert.Equal(new Cut(3, 4), w.Cuts[0]);
            w.Seek(0);
            w.CutTime(false);
            Assert.Equal(new Cut(0, 1), w.Cuts[0]);
            w.PlayForTest();
            Assert.True(w.Playing);
            w.Whole(); // sonst liefe es ohne das alte Stück weiter
            Assert.False(w.Playing);
            Assert.Empty(w.Cuts);
            Assert.False(w.Unsaved);
            w.Seek(1);
            w.PlayForTest();
            Assert.True(w.Playing);
            w.EndHere(); // sonst liefe es über das neue Ende hinaus
            Assert.False(w.Playing);
            Assert.InRange(w.Bar.To, 1, 1.5);
            w.Whole();
            // Auf der Zeitleiste anklicken und am Rand ziehen
            w.Seek(1);
            w.CutHere();
            var wide = w.Bar.ActualWidth - 24;
            double X(double t) => 12 + t / 4 * wide;
            w.Bar.Press(new(X(w.Cuts[0].To), 30));
            w.Bar.Drag(X(2.5));
            w.Bar.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.LostMouseCaptureEvent });
            Assert.InRange(w.Cuts[0].To, 2.45, 2.55);
            Assert.InRange(w.Cuts[0].From, 0.99, 1.01);
            // Verpixeltes auswählen hebt die andere Auswahl auf
            w.Veils.Add(new(0.1, 0.1, 0.2, 0.2));
            Assert.DoesNotContain("fällt weg", w.Row);
            w.Bar.Press(new(X(1.5), 30));
            Assert.Null(w.Veils.Chosen);
            Assert.Contains("fällt weg", w.Row);
            var got = Save(w, Path.Combine(dir, "b.mp4"));
            Assert.InRange(got.Length, 2.4, 2.7);
            Assert.False(w.Unsaved);
        });
        Assert.Equal(4, (await Film.Open(f.File)).Length, 0.1); // das Original bleibt
    });

    [Fact]
    public Task FensterHoltKlicksHeran() => With(async dir =>
    {
        var f = await Dot(dir);
        Window(f, dir, null, w =>
        {
            w.ZoomOn(2); // zu alten Videos sind keine Klicks bekannt
            Assert.False(w.ZoomActive);
            Assert.False(w.Unsaved);
        });
        var take = Directory.CreateDirectory(Path.Combine(dir, "aufnahme")).FullName;
        Click.Keep(take, [new(0.6, 0.1, 0.9), new(2.5, 0.75, 0.25), new(99, 0.5, 0.5)]);
        Window(f, dir, take, w =>
        {
            w.ZoomOn(2);
            Assert.True(w.ZoomActive);
            Assert.Equal(2, w.Clicks.Count); // was hinter dem Ende liegt, zählt nicht
            Assert.Contains("2 Klicks herangeholt", w.Row);
            Assert.True(w.Moved.Value.IsIdentity || w.Bar.At > 0.1);
            w.Seek(3);
            // Die Vorschau zeigt dieselbe Stelle groß: der Punkt liegt in der Mitte, die Rahmen passen dazu
            var m = w.Moved.Value;
            Assert.Equal(2, m.M11, 3);
            var shown = w.Veils.Shown;
            var stage = new Point(w.Veils.ActualWidth / 2, w.Veils.ActualHeight / 2);
            Assert.Equal(stage.X, shown.X + 0.75 * shown.Width, 1.0);
            Assert.Equal(stage.Y, shown.Y + 0.25 * shown.Height, 1.0);
            // Einzeln weg, aus und wieder ein holt alle zurück
            var wide = w.Bar.ActualWidth - 24;
            w.Bar.Press(new(12 + 0.6 / 4 * wide, 10));
            Assert.Contains("Klick bei", w.Row);
            w.RemoveChosen();
            Assert.Contains("1 Klick herangeholt", w.Row);
            w.ZoomOn(null);
            Assert.True(w.Moved.Value.IsIdentity);
            w.ZoomOn(3);
            Assert.Equal(2, w.Clicks.Count);
            Assert.Equal(3, App.Settings.VideoZoom);
            var got = Save(w, Path.Combine(dir, "z.mp4"));
            var red = Task.Run(() => Red(got, 2.8)).Result;
            Assert.InRange(red.Width, 55, 65);
            Assert.InRange(red.X + red.Width / 2, 314, 326);
        });
    });
}
