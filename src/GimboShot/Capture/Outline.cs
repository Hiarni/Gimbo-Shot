using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Capture;

/// <summary>Element mit den Rundungen seiner Ecken (links oben, rechts oben, rechts unten, links unten).</summary>
public sealed record Outline(Int32Rect Rect, double[] Radii)
{
    private const int MaxTrim = 12;

    /// <summary>
    /// Liest die Rundung am Bild ab: von der Ecke aus alles, was eher Hintergrund als Rand ist, muss zu einem Viertelkreis passen.
    /// Windows meldet Elemente oft etwas größer als sichtbar, darum erst den leeren Rand abziehen.
    /// </summary>
    public static Outline Of(BitmapSource image, Int32Rect rect)
    {
        rect = Grab.Intersect(rect, new(0, 0, image.PixelWidth, image.PixelHeight));
        if (rect.Width < 4 || rect.Height < 4) return new(rect, new double[4]);
        var px = Pixels(image, rect);
        var (l, t, r, b) = Trim(px, rect.Width, rect.Height);
        if (l + t + r + b > 0)
        {
            rect = new(rect.X + l, rect.Y + t, rect.Width - l - r, rect.Height - t - b);
            px = Pixels(image, rect);
        }
        int w = rect.Width, h = rect.Height;
        return new(rect, [Corner(px, w, h, false, false), Corner(px, w, h, true, false), Corner(px, w, h, true, true), Corner(px, w, h, false, true)]);
    }

    private static byte[] Pixels(BitmapSource image, Int32Rect r)
    {
        var px = new byte[r.Width * r.Height * 4];
        BitmapSource src = image.Format == PixelFormats.Bgra32 || image.Format == PixelFormats.Bgr32 || image.Format == PixelFormats.Pbgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        src.CopyPixels(r, px, r.Width * 4, 0);
        return px;
    }

    private static int Diff(byte[] px, int a, int b) => Math.Abs(px[a] - px[b]) + Math.Abs(px[a + 1] - px[b + 1]) + Math.Abs(px[a + 2] - px[b + 2]);

    private static (int L, int T, int R, int B) Trim(byte[] px, int w, int h)
    {
        // Zeile oder Spalte: 0 leer, 1 ein zusammenhängendes Stück über die Mitte (Kante, auch bei Pille und Kreis), 2 anderes (Buchstaben)
        int Line(int x, int y, int dx, int dy, int n)
        {
            var runs = 0;
            bool last = false, middle = false;
            for (var i = 0; i < n; i++)
            {
                var hit = Diff(px, ((y + i * dy) * w + x + i * dx) * 4, 0) > 12;
                if (hit && !last) runs++;
                if (hit && Math.Abs(i - n / 2) <= MaxTrim) middle = true;
                last = hit;
            }
            return runs == 0 ? 0 : runs == 1 && middle ? 1 : 2;
        }
        int Side(Func<int, int> line, int size)
        {
            var max = Math.Min(MaxTrim, size / 4);
            for (var i = 0; i <= max; i++)
                if (line(i) is > 0 and var k) return k == 1 ? i : -1;
            return -1;
        }
        int t = Side(i => Line(0, i, 1, 0, w), h), b = Side(i => Line(0, h - 1 - i, 1, 0, w), h), l = Side(i => Line(i, 0, 0, 1, h), w), r = Side(i => Line(w - 1 - i, 0, 0, 1, h), w);
        return t < 0 || b < 0 || l < 0 || r < 0 ? (0, 0, 0, 0) : (l, t, r, b);
    }

    private static double Corner(byte[] px, int w, int h, bool right, bool bottom)
    {
        int At(int x, int y) => ((bottom ? h - 1 - y : y) * w + (right ? w - 1 - x : x)) * 4;
        int n = Math.Min(w, h) / 2, corner = At(0, 0), edge = At(w / 2, 0);
        if (n < 2 || Diff(px, corner, edge) < 18) return 0; // kein sichtbarer Rand
        int d0 = px[edge] - px[corner], d1 = px[edge + 1] - px[corner + 1], d2 = px[edge + 2] - px[corner + 2];
        double len = d0 * d0 + d1 * d1 + d2 * d2;
        bool Outside(int x, int y)
        {
            var i = At(x, y);
            int c0 = px[i] - px[corner], c1 = px[i + 1] - px[corner + 1], c2 = px[i + 2] - px[corner + 2];
            var t = (c0 * d0 + c1 * d1 + c2 * d2) / len;
            // Auch quer zur Richtung Hintergrund–Rand darf die Farbe nicht weit weg sein
            var off = c0 * c0 + c1 * c1 + c2 * c2 - t * t * len;
            return t < 0.5 && off < 900;
        }
        var seen = new bool[n * n];
        var todo = new Stack<(int X, int Y)>([(0, 0)]);
        seen[0] = true;
        var count = 0;
        while (todo.TryPop(out var p))
        {
            count++;
            Try(p.X + 1, p.Y);
            Try(p.X - 1, p.Y);
            Try(p.X, p.Y + 1);
            Try(p.X, p.Y - 1);
        }
        void Try(int x, int y)
        {
            if (x < 0 || y < 0 || x >= n || y >= n || seen[y * n + x] || !Outside(x, y)) return;
            seen[y * n + x] = true;
            todo.Push((x, y));
        }
        // Je Zeile mitzählen, wie viele Pixel links davon Hintergrund sind: so kostet ein Radius nur eine Rechnung je Zeile
        var left = new int[n * (n + 1)];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++) left[y * (n + 1) + x + 1] = left[y * (n + 1) + x] + (seen[y * n + x] ? 1 : 0);
        double best = 0;
        var cost = count;
        for (var r = 1.0; r <= Math.Min(w, h) / 2.0; r += 0.5)
        {
            var wrong = 0;
            for (var y = 0; y < n && wrong < cost; y++)
            {
                // Erste Spalte, die laut Kreis zum Element gehört; davor soll Hintergrund sein, danach keiner
                var dy = r - y - 0.5;
                var x = dy <= 0 ? 0 : Math.Clamp((int)(r - Math.Sqrt(Math.Max(0, r * r - dy * dy))), 0, n);
                while (x > 0 && Cover(x - 1, y, r) >= 0.5) x--;
                while (x < n && Cover(x, y, r) < 0.5) x++;
                var row = y * (n + 1);
                wrong += x - left[row + x] + left[row + n] - left[row + x];
            }
            if (wrong < cost) (best, cost) = (r, wrong);
        }
        return best > 0 && cost <= 1 + count * 0.25 ? best : 0;
    }

    /// <summary>Wie viel eines Pixels innerhalb einer Ecke mit Radius r liegt (0 bis 1), gezählt ab der Ecke.</summary>
    private static double Cover(int x, int y, double r)
    {
        if (x >= r || y >= r) return 1;
        var hit = 0;
        for (var j = 0; j < 4; j++)
            for (var i = 0; i < 4; i++)
            {
                double dx = r - x - (i + 0.5) / 4, dy = r - y - (j + 0.5) / 4;
                if (dx <= 0 || dy <= 0 || dx * dx + dy * dy <= r * r) hit++;
            }
        return hit / 16.0;
    }

    public Geometry Shape()
    {
        double l = Rect.X, t = Rect.Y, r = l + Rect.Width, b = t + Rect.Height;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            void Arc(double x, double y, double q)
            {
                if (q > 0) c.ArcTo(new(x, y), new(q, q), 0, false, SweepDirection.Clockwise, true, false);
            }
            c.BeginFigure(new(l + Radii[0], t), true, true);
            c.LineTo(new(r - Radii[1], t), true, false);
            Arc(r, t + Radii[1], Radii[1]);
            c.LineTo(new(r, b - Radii[2]), true, false);
            Arc(r - Radii[2], b, Radii[2]);
            c.LineTo(new(l + Radii[3], b), true, false);
            Arc(l, b - Radii[3], Radii[3]);
            c.LineTo(new(l, t + Radii[0]), true, false);
            Arc(l + Radii[0], t, Radii[0]);
        }
        g.Freeze();
        return g;
    }

    /// <summary>Alle Elemente an ihrem Platz auf einem Bild, alles andere durchsichtig.</summary>
    public static BitmapSource Cut(BitmapSource image, IReadOnlyList<Outline> parts)
    {
        int x0 = parts.Min(p => p.Rect.X), y0 = parts.Min(p => p.Rect.Y), w = parts.Max(p => p.Rect.X + p.Rect.Width) - x0, h = parts.Max(p => p.Rect.Y + p.Rect.Height) - y0;
        var to = new byte[w * h * 4];
        foreach (var p in parts)
        {
            var r = p.Rect;
            var px = Pixels(image, r);
            for (var y = 0; y < r.Height; y++)
                for (var x = 0; x < r.Width; x++)
                {
                    bool right = x >= r.Width / 2, bottom = y >= r.Height / 2;
                    var a = Cover(right ? r.Width - 1 - x : x, bottom ? r.Height - 1 - y : y, p.Radii[bottom ? right ? 2 : 3 : right ? 1 : 0]);
                    int i = (y * r.Width + x) * 4, o = ((r.Y - y0 + y) * w + r.X - x0 + x) * 4, alpha = (int)Math.Round(a * 255);
                    if (alpha <= to[o + 3]) continue; // schon durch ein anderes Element deckend
                    var corner = ((bottom ? r.Height - 1 : 0) * r.Width + (right ? r.Width - 1 : 0)) * 4;
                    // Randpixel enthalten noch Hintergrund: herausrechnen, sonst bliebe ein farbiger Saum
                    for (var c = 0; c < 3; c++) to[o + c] = a >= 1 ? px[i + c] : (byte)Math.Clamp(px[corner + c] + (px[i + c] - px[corner + c]) / a, 0, 255);
                    to[o + 3] = (byte)alpha;
                }
        }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, to, w * 4);
        b.Freeze();
        return b;
    }
}
