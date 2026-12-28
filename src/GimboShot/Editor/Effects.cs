using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace GimboShot.Editor;

/// <summary>Effekte aufs ganze Bild. Wächst das Bild, sagt der Versatz, wohin das alte gerückt ist.</summary>
public static class Effects
{
    public const int ShadowMargin = 22;

    private static BitmapSource Render(int w, int h, Action<DrawingContext> draw, Effect? effect = null)
    {
        var v = new DrawingVisual { Effect = effect };
        using (var dc = v.RenderOpen()) draw(dc);
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        b.Freeze();
        return b;
    }

    public static BitmapSource Border(BitmapSource img, Color c, int width) =>
        Render(img.PixelWidth + 2 * width, img.PixelHeight + 2 * width, dc =>
        {
            dc.DrawRectangle(new SolidColorBrush(c), null, new(0, 0, img.PixelWidth + 2 * width, img.PixelHeight + 2 * width));
            dc.DrawImage(img, new(width, width, img.PixelWidth, img.PixelHeight));
        });

    public static BitmapSource Shadow(BitmapSource img) =>
        Render(img.PixelWidth + 2 * ShadowMargin, img.PixelHeight + 2 * ShadowMargin,
            dc => dc.DrawImage(img, new(ShadowMargin, ShadowMargin, img.PixelWidth, img.PixelHeight)),
            new DropShadowEffect { BlurRadius = 20, ShadowDepth = 5, Direction = 270, Opacity = 0.55, Color = Colors.Black, RenderingBias = RenderingBias.Quality });

    /// <summary>Ränder wie aus Papier gerissen.</summary>
    public static BitmapSource Torn(BitmapSource img)
    {
        int w = img.PixelWidth, h = img.PixelHeight;
        double depth = Math.Clamp(Math.Min(w, h) / 25.0, 3, 12);
        const double step = 14;
        var rnd = new Random(w * 31 + h); // gleiches Bild, gleicher Riss
        double Bite() => rnd.NextDouble() * depth;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(Bite(), Bite()), true, true);
            for (var x = step; x < w - step; x += step) c.LineTo(new(x, Bite()), true, true);
            for (var y = step / 2; y < h - step; y += step) c.LineTo(new(w - Bite(), y), true, true);
            for (var x = w - step / 2; x > step; x -= step) c.LineTo(new(x, h - Bite()), true, true);
            for (var y = h - step / 2; y > step; y -= step) c.LineTo(new(Bite(), y), true, true);
        }
        return Shadow(Render(w, h, dc =>
        {
            dc.PushClip(g);
            dc.DrawImage(img, new(0, 0, w, h));
        }));
    }

    public static BitmapSource Gray(BitmapSource img)
    {
        var px = Filters.Pixels(img);
        Filters.Gray(px);
        return Filters.Image(px, img.PixelWidth, img.PixelHeight);
    }

    public static BitmapSource Invert(BitmapSource img)
    {
        var px = Filters.Pixels(img);
        for (var i = 0; i < px.Length; i += 4)
            for (var j = 0; j < 3; j++) px[i + j] = (byte)(px[i + 3] - px[i + j]);
        return Filters.Image(px, img.PixelWidth, img.PixelHeight);
    }

    public static BitmapSource Scale(BitmapSource img, int w, int h) =>
        Render(w, h, dc =>
        {
            var g = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.HighQuality);
            g.Children.Add(new ImageDrawing(img, new(0, 0, w, h)));
            dc.DrawDrawing(g);
        });

    /// <summary>Ausschnitt ohne einfarbigen Rand (Farbe der Ecke oben links); null, wenn es nichts zu kürzen gibt.</summary>
    public static Int32Rect? AutoCrop(BitmapSource img, int tolerance = 10)
    {
        int w = img.PixelWidth, h = img.PixelHeight;
        var px = Filters.Pixels(img);
        bool Same(int x, int y)
        {
            var i = (y * w + x) * 4;
            for (var j = 0; j < 4; j++)
                if (Math.Abs(px[i + j] - px[j]) > tolerance) return false;
            return true;
        }
        bool Row(int y) => Enumerable.Range(0, w).All(x => Same(x, y));
        int top = 0, bottom = h - 1, left = 0, right = w - 1;
        while (top < h && Row(top)) top++;
        if (top == h) return null; // ganz einfarbig
        while (Row(bottom)) bottom--;
        bool Col(int x)
        {
            for (var y = top; y <= bottom; y++)
                if (!Same(x, y)) return false;
            return true;
        }
        while (Col(left)) left++;
        while (Col(right)) right--;
        var r = new Int32Rect(left, top, right - left + 1, bottom - top + 1);
        return r.Width == w && r.Height == h ? null : r;
    }
}
