using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;

namespace GimboShot.Editor;

/// <summary>Findet, was sich zwischen zwei Bildern derselben Stelle geändert hat.</summary>
public static class Differ
{
    private const int Cell = 8;

    /// <param name="tolerance">Ab diesem Farbunterschied (0 bis 255) zählt ein Pixel als geändert.</param>
    /// <returns>Rechtecke um zusammenhängende Änderungen, von oben nach unten.</returns>
    public static List<Int32Rect> Find(BitmapSource a, BitmapSource b, int tolerance)
    {
        int w = Math.Min(a.PixelWidth, b.PixelWidth), h = Math.Min(a.PixelHeight, b.PixelHeight);
        byte[] p = Filters.Pixels(a), q = Filters.Pixels(b);
        int sa = a.PixelWidth * 4, sb = b.PixelWidth * 4, cols = (w + Cell - 1) / Cell, rows = (h + Cell - 1) / Cell;
        // Je Kästchen die genauen Grenzen der geänderten Pixel
        var box = new (int L, int T, int R, int B)[cols * rows];
        Parallel.For(0, rows, cy =>
        {
            for (var cx = 0; cx < cols; cx++)
            {
                int l = int.MaxValue, t = int.MaxValue, r = -1, m = -1;
                for (var y = cy * Cell; y < Math.Min(h, (cy + 1) * Cell); y++)
                    for (var x = cx * Cell; x < Math.Min(w, (cx + 1) * Cell); x++)
                    {
                        int i = y * sa + x * 4, j = y * sb + x * 4;
                        if (Math.Abs(p[i] - q[j]) <= tolerance && Math.Abs(p[i + 1] - q[j + 1]) <= tolerance && Math.Abs(p[i + 2] - q[j + 2]) <= tolerance && Math.Abs(p[i + 3] - q[j + 3]) <= tolerance) continue;
                        l = Math.Min(l, x);
                        t = Math.Min(t, y);
                        r = Math.Max(r, x);
                        m = Math.Max(m, y);
                    }
                box[cy * cols + cx] = (l, t, r, m);
            }
        });
        // Benachbartes, auch mit bis zu zwei leeren Kästchen dazwischen, gehört zusammen: ein geändertes Wort ist eine Änderung
        const int reach = 3;
        var seen = new bool[box.Length];
        var found = new List<Int32Rect>();
        var todo = new Stack<int>();
        for (var start = 0; start < box.Length; start++)
        {
            if (seen[start] || box[start].R < 0) continue;
            int l = int.MaxValue, t = int.MaxValue, r = -1, m = -1;
            seen[start] = true;
            todo.Push(start);
            while (todo.TryPop(out var i))
            {
                var c = box[i];
                (l, t, r, m) = (Math.Min(l, c.L), Math.Min(t, c.T), Math.Max(r, c.R), Math.Max(m, c.B));
                int cx = i % cols, cy = i / cols;
                for (var y = Math.Max(0, cy - reach); y <= Math.Min(rows - 1, cy + reach); y++)
                    for (var x = Math.Max(0, cx - reach); x <= Math.Min(cols - 1, cx + reach); x++)
                    {
                        var n = y * cols + x;
                        if (seen[n] || box[n].R < 0) continue;
                        seen[n] = true;
                        todo.Push(n);
                    }
            }
            found.Add(new(l, t, r - l + 1, m - t + 1));
        }
        return Merge(found);
    }

    /// <summary>Überlappende Rechtecke zu einem machen.</summary>
    private static List<Int32Rect> Merge(List<Int32Rect> list)
    {
        for (var again = true; again;)
        {
            again = false;
            for (var i = 0; i < list.Count && !again; i++)
                for (var j = i + 1; j < list.Count; j++)
                {
                    if (Grab.Intersect(list[i], list[j]).Width == 0) continue;
                    Int32Rect a = list[i], b = list[j];
                    int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
                    list[i] = new(x, y, Math.Max(a.X + a.Width, b.X + b.Width) - x, Math.Max(a.Y + a.Height, b.Y + b.Height) - y);
                    list.RemoveAt(j);
                    again = true;
                    break;
                }
        }
        return [.. list.OrderBy(r => r.Y).ThenBy(r => r.X)];
    }

    /// <summary>Das neue Bild mit Rahmen um jede Änderung, der Rest etwas zurückgenommen.</summary>
    public static BitmapSource Marked(BitmapSource after, List<Int32Rect> changes) => Draw(after.PixelWidth, after.PixelHeight, dc =>
    {
        var full = new Rect(0, 0, after.PixelWidth, after.PixelHeight);
        dc.DrawImage(after, full);
        if (changes.Count == 0) return;
        var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
        var boxes = changes.Select(c =>
        {
            var r = new Rect(c.X, c.Y, c.Width, c.Height);
            r.Inflate(5, 5);
            r.Intersect(full);
            return r;
        }).ToList();
        foreach (var r in boxes) holes.Children.Add(new RectangleGeometry(r, 4, 4));
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), holes));
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xE5, 0x38, 0x3B)), 3);
        foreach (var r in boxes) dc.DrawRoundedRectangle(null, pen, r, 4, 4);
    });

    public static BitmapSource Beside(BitmapSource before, BitmapSource after, string a, string b)
    {
        const int gap = 16, head = 34;
        int w = before.PixelWidth, h = Math.Max(before.PixelHeight, after.PixelHeight);
        return Draw(w + gap + after.PixelWidth, h + head, dc =>
        {
            dc.DrawRectangle(Brushes.White, null, new(0, 0, w + gap + after.PixelWidth, h + head));
            void Head(string t, double x, double max) => dc.DrawText(new FormattedText(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 16, Brushes.Black, 1) { MaxTextWidth = Math.Max(20, max - 8), MaxLineCount = 1 }, new(x + 6, 6));
            Head(a, 0, w);
            Head(b, w + gap, after.PixelWidth);
            dc.DrawImage(before, new(0, head, w, before.PixelHeight));
            dc.DrawImage(after, new(w + gap, head, after.PixelWidth, after.PixelHeight));
        });
    }

    internal static BitmapSource Draw(int w, int h, Action<DrawingContext> draw)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) draw(dc);
        var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        r.Render(v);
        r.Freeze();
        return r;
    }
}
