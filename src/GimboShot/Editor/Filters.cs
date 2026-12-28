using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Editor;

/// <summary>Pixelrechnungen auf BGRA mit vormultiplizierter Deckkraft.</summary>
public static class Filters
{
    public static byte[] Pixels(BitmapSource img)
    {
        var c = img.Format == PixelFormats.Pbgra32 ? img : new FormatConvertedBitmap(img, PixelFormats.Pbgra32, null, 0);
        var px = new byte[c.PixelWidth * 4 * c.PixelHeight];
        c.CopyPixels(px, c.PixelWidth * 4, 0);
        return px;
    }

    public static BitmapSource Image(byte[] px, int w, int h)
    {
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
        b.Freeze();
        return b;
    }

    public static BitmapSource Apply(BitmapSource img, Shape s)
    {
        int w = img.PixelWidth, h = img.PixelHeight;
        var px = Pixels(img);
        switch (s.Filter)
        {
            case Filter.Pixelate:
                Pixelate(px, w, h, (int)Math.Clamp(s.Amount, 2, 200));
                break;
            case Filter.Blur:
                // Drei Durchgänge Mittelwert kommen einer Gaußkurve sehr nahe
                for (var i = 0; i < 3; i++) Blur(px, w, h, (int)Math.Clamp(s.Amount, 1, 200));
                break;
            case Filter.Marker:
                var c = Painter.Color(s.Fill);
                Each(px, (b, g, r) => ((byte)(b * c.B / 255), (byte)(g * c.G / 255), (byte)(r * c.R / 255)));
                break;
            case Filter.Lighten:
                var k = Math.Clamp(s.Amount, 1, 100) / 100;
                for (var i = 0; i < px.Length; i += 4)
                    for (var j = 0; j < 3; j++) px[i + j] = (byte)(px[i + j] + (px[i + 3] - px[i + j]) * k);
                break;
            case Filter.Grayscale:
                Gray(px);
                break;
            case Filter.Magnify:
                return Magnify(px, w, h, Math.Clamp(s.Amount, 1.25, 10));
        }
        return Image(px, w, h);
    }

    public static void Each(byte[] px, Func<byte, byte, byte, (byte B, byte G, byte R)> f)
    {
        for (var i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2]) = f(px[i], px[i + 1], px[i + 2]);
    }

    public static void Gray(byte[] px) => Each(px, (b, g, r) =>
    {
        var y = (byte)((b * 29 + g * 150 + r * 77) >> 8);
        return (y, y, y);
    });

    public static void Pixelate(byte[] px, int w, int h, int n)
    {
        for (var y = 0; y < h; y += n)
            for (var x = 0; x < w; x += n)
            {
                int b = 0, g = 0, r = 0, a = 0, count = 0, x1 = Math.Min(w, x + n), y1 = Math.Min(h, y + n);
                for (var yy = y; yy < y1; yy++)
                    for (var i = (yy * w + x) * 4; i < (yy * w + x1) * 4; i += 4, count++)
                    {
                        b += px[i];
                        g += px[i + 1];
                        r += px[i + 2];
                        a += px[i + 3];
                    }
                for (var yy = y; yy < y1; yy++)
                    for (var i = (yy * w + x) * 4; i < (yy * w + x1) * 4; i += 4)
                        (px[i], px[i + 1], px[i + 2], px[i + 3]) = ((byte)(b / count), (byte)(g / count), (byte)(r / count), (byte)(a / count));
            }
    }

    public static void Blur(byte[] px, int w, int h, int radius)
    {
        var tmp = new byte[px.Length];
        Pass(px, tmp, w, h, 4, w * 4, radius);
        Pass(tmp, px, h, w, w * 4, 4, radius);
    }

    /// <summary>Gleitender Mittelwert entlang einer Achse; am Rand zählt der Randpunkt weiter.</summary>
    private static void Pass(byte[] src, byte[] dst, int n, int lines, int step, int next, int radius) =>
        Parallel.For(0, lines, line =>
        {
            int start = line * next, size = 2 * radius + 1;
            for (var c = 0; c < 4; c++)
            {
                var sum = 0;
                for (var i = -radius; i <= radius; i++) sum += src[start + Math.Clamp(i, 0, n - 1) * step + c];
                for (var i = 0; i < n; i++)
                {
                    dst[start + i * step + c] = (byte)(sum / size);
                    sum += src[start + Math.Min(n - 1, i + radius + 1) * step + c] - src[start + Math.Max(0, i - radius) * step + c];
                }
            }
        });

    private static BitmapSource Magnify(byte[] px, int w, int h, double k)
    {
        var o = new byte[px.Length];
        for (var y = 0; y < h; y++)
        {
            var sy = Math.Clamp((int)((y - h / 2.0) / k + h / 2.0), 0, h - 1);
            for (var x = 0; x < w; x++)
            {
                var sx = Math.Clamp((int)((x - w / 2.0) / k + w / 2.0), 0, w - 1);
                Buffer.BlockCopy(px, (sy * w + sx) * 4, o, (y * w + x) * 4, 4);
            }
        }
        return Image(o, w, h);
    }
}
