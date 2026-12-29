using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Video;

namespace GimboShot.Tests;

/// <summary>Umrechnung von HDR-Bildschirmen; ein echter mit eingeschaltetem HDR kommt hier nicht vor.</summary>
public sealed class HdrTests
{
    private static byte[] Half(params double[] rgba) => MemoryMarshal.AsBytes(rgba.Select(v => (Half)v).ToArray().AsSpan()).ToArray();

    [Theory]
    [InlineData(1)] // Weiß bei 80 Nits
    [InlineData(2.5)] // 200 Nits
    [InlineData(6)]
    public void WeissBleibtWeissUndGrauGrau(double white)
    {
        var px = Hdr.ToScreen(Half(white, white, white, 1, white * 0.2140, white * 0.2140, white * 0.2140, 1, white * 40, 0, -1, 1, double.NaN, 0, white, 1), 4, 1, white);
        Assert.Equal([255, 255, 255, 255], px[..4]);
        Assert.InRange(px[4], 126, 128); // halbes Grau
        Assert.Equal([0, 0, 255, 255], px[8..12]); // strahlendes Rot: voll, nicht übergelaufen
        Assert.Equal([255, 0, 0, 255], px[12..16]);
    }

    [Fact]
    public async Task WartetNichtAufDasErsteEntpacken()
    {
        var usual = Hdr.Patience;
        await Ffmpeg.One.WaitAsync();
        try
        {
            Hdr.Patience = TimeSpan.FromMilliseconds(300);
            Ffmpeg.Forget();
            var got = Hdr.Picture(new(0, new(0, 0, 10, 10), 1));
            Assert.Same(got, await Task.WhenAny(got, Task.Delay(10000)));
            Assert.Null(await got);
        }
        finally
        {
            Hdr.Patience = usual;
            Ffmpeg.One.Release();
        }
    }

    [Fact]
    public async Task VideoRechnetGleich()
    {
        // 256 Stufen bis zum Dreifachen von Weiß, das ganze Bild gleich hoch
        const double white = 2.5;
        const int w = 256, h = 64;
        var line = Enumerable.Range(0, w).SelectMany(i => new[] { i / 255.0 * 7.5, i / 255.0 * 2.5, 0.5, 1 }).ToArray();
        var raw = Enumerable.Repeat(Half(line), h).SelectMany(b => b).ToArray();
        byte[] got;
        try
        {
            got = await Ffmpeg.Pipe(["-f", "rawvideo", "-pixel_format", "rgbaf16le", "-video_size", $"{w}x{h}", "-i", "pipe:0", "-vf", Hdr.Filter(white), "-frames:v", "1", "-pix_fmt", "bgra", "-f", "rawvideo", "pipe:1"], raw);
        }
        catch (InvalidOperationException) when (Environment.GetEnvironmentVariable("CI") != null)
        {
            // GitHubs Rechner haben keine Grafikkarte; das Programm nimmt dann den alten Weg. Liegt es wirklich daran, geht auch der einfachste Aufruf nicht
            await Assert.ThrowsAsync<InvalidOperationException>(() => Ffmpeg.Pipe(["-f", "lavfi", "-i", "color=red:s=64x64", "-vf", "libplacebo=format=bgra", "-frames:v", "1", "-f", "rawvideo", "pipe:1"], default));
            return;
        }
        var want = Hdr.ToScreen(raw, w, h, white);
        var worst = Enumerable.Range(0, w * h * 4).Where(i => i % 4 != 3).Max(i => Math.Abs(got[i] - want[i]));
        Assert.True(worst <= 6, $"größter Unterschied {worst}");
    }

    [Fact]
    public void OhneHdrBleibtDerGewohnteWeg()
    {
        var t = new Take(new(0, 0, 640, 480), 30, "normal", false, false, false);
        Assert.DoesNotContain("16bit", Recorder.Source(t, false));
        if (Recorder.Source(t, false).Length > 0) Assert.Contains("output_fmt=16bit,hwdownload,format=rgbaf16le,setparams", Recorder.Source(t, false, 2.5));
        Assert.Equal("", Recorder.Source(t, true, 2.5));
    }

    /// <summary>Auf einem gewöhnlichen Bildschirm muss der neue Weg dasselbe Bild liefern wie der alte.</summary>
    [LiveFact(Quiet = true)]
    public async Task GleichesBildAufGewoehnlichemBildschirm()
    {
        var r = Grab.MonitorAt(0, 0);
        if (Hdr.Screens().Count > 0) return;
        var before = Grab.Pixels(r, false);
        var b = await Hdr.Picture(new(Native.MonitorFromPoint(new() { X = 0, Y = 0 }, 2), r, 1));
        var old = Grab.Pixels(r, false);
        Assert.NotNull(b);
        byte[] x = Filters.Pixels(b), y = Filters.Pixels(old), z = Filters.Pixels(before);
        // Was sich inzwischen bewegt hat (Video, Uhr, blinkende Marke), sagt nichts über die Farben
        var still = Enumerable.Range(0, x.Length / 4).Where(i => y.AsSpan(i * 4, 3).SequenceEqual(z.AsSpan(i * 4, 3))).ToList();
        Assert.True(still.Count > x.Length / 4 / 4, "zu viel Bewegung auf dem Bildschirm");
        var same = still.Count(i => Math.Abs(x[i * 4] - y[i * 4]) <= 1 && Math.Abs(x[i * 4 + 1] - y[i * 4 + 1]) <= 1 && Math.Abs(x[i * 4 + 2] - y[i * 4 + 2]) <= 1);
        Assert.True(same > still.Count * 0.97, $"{100.0 * same / still.Count:0.0} % gleich, {100.0 * still.Count / (x.Length / 4):0.0} % unbewegt");
    }
}
