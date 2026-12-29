using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot.Tests;

/// <summary>WebP schreibt das eingebaute FFmpeg.</summary>
public sealed class WebpTests
{
    [Fact]
    public void OhneVerlustUndDurchsichtig() => Wpf.Do(() =>
    {
        var px = new byte[64 * 48 * 4];
        new Random(5).NextBytes(px);
        for (var i = 0; i < px.Length; i += 4) px[i + 3] = (byte)(i % 3 == 0 ? 255 : 0);
        var img = BitmapSource.Create(64, 48, 96, 96, PixelFormats.Bgra32, null, px, 256);
        var data = ImageFiles.Encode(img, "webp", 100);
        foreach (var windows in new bool?[] { null, false }) // mit dem Leser von Windows und ohne
        {
            ImageFiles.ReadsWebP = windows;
            try
            {
                var b = ImageFiles.Read(new MemoryStream(ImageFiles.Readable(data)));
                Assert.Equal((64, 48), (b.PixelWidth, b.PixelHeight));
                var got = new byte[px.Length];
                b.CopyPixels(got, 256, 0);
                for (var i = 0; i < px.Length; i += 4)
                {
                    Assert.Equal(px[i + 3], got[i + 3]);
                    if (px[i + 3] == 255) Assert.Equal((px[i], px[i + 1], px[i + 2]), (got[i], got[i + 1], got[i + 2]));
                }
            }
            finally
            {
                ImageFiles.ReadsWebP = null;
            }
        }
    });

    [Fact]
    public void QualitaetSpartPlatzUndDieFarbeStimmt() => Wpf.Do(() =>
    {
        var img = Wpf.Grid(256, 200);
        byte[] low = ImageFiles.Encode(img, "webp", 40), high = ImageFiles.Encode(img, "webp", 95);
        Assert.True(low.Length < high.Length);
        var c = Wpf.At(ImageFiles.Read(new MemoryStream(ImageFiles.Readable(high))), 120, 60);
        Assert.InRange(c.B, 112, 128);
        Assert.InRange(c.G, 52, 68);
        Assert.InRange(c.R, 92, 108);
    });

    [Fact]
    public void DateiUndVorschau() => Wpf.Do(() =>
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            var f = Path.Combine(dir, "a.webp");
            ImageFiles.Write(Wpf.Plain(40, 30, Colors.Teal), f, 100);
            Assert.Equal("WEBP"u8.ToArray(), File.ReadAllBytes(f)[8..12]);
            Assert.Equal(Colors.Teal, Wpf.At(ImageFiles.Read(f), 20, 10));
            ImageFiles.ReadsWebP = false;
            Assert.Equal(40, HistoryWindow.Thumb(f)!.PixelWidth);
        }
        finally
        {
            ImageFiles.ReadsWebP = null;
            Directory.Delete(dir, true);
        }
    });

    [Fact]
    public void ZuGrossSagtEsKlar() => Wpf.Do(() =>
        Assert.Contains("16383", Assert.Throws<InvalidOperationException>(() => ImageFiles.Encode(Wpf.Plain(2, 16384, Colors.Red), "webp", 90)).Message));

    [Fact]
    public void EndungBleibt()
    {
        Assert.Equal("webp", ImageFiles.FormatOf(@"C:\a.WEBP"));
        Assert.Equal("a.webp", ImageFiles.WithExtension("a.webp", ".png"));
        Assert.Equal("Main.cs.webp", ImageFiles.WithExtension("Main.cs", ".webp"));
    }
}
