using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;

namespace GimboShot.Editor;

/// <summary>Zeichnet Bild und Elemente, auf dem Bildschirm und fürs fertige Bild gleich.</summary>
public static class Painter
{
    public static Color Color(string hex)
    {
        if (hex?.Contains(' ') == true) return Colors.Transparent; // „ContextColor“ mit Adresse: WPF lüde dazu ein Farbprofil, auch aus dem Netz
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (Exception e) when (e is FormatException or NullReferenceException or NotSupportedException or InvalidOperationException or ArgumentException or OverflowException)
        {
            return Colors.Transparent;
        }
    }

    private static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static void Draw(DrawingContext dc, Doc doc, Shape? skipText = null)
    {
        var full = new Rect(0, 0, doc.Width, doc.Height);
        dc.PushClip(new RectangleGeometry(full));
        dc.DrawImage(doc.Image, full);
        for (var i = 0; i < doc.Shapes.Count; i++) DrawShape(dc, doc, i, skipText);
        dc.Pop();
    }

    private static void DrawShape(DrawingContext dc, Doc doc, int index, Shape? skipText = null)
    {
        var s = doc.Shapes[index];
        if (s.IsFilter)
        {
            DrawFilter(dc, doc, index);
            return;
        }
        if (s.Kind == Kind.Image)
        {
            if (s.Picture != null && Doc.Pictures.TryGetValue(s.Picture, out var pic)) dc.DrawImage(pic, s.Box);
            return;
        }
        Shaded(dc, doc, s, s == skipText);
    }

    /// <summary>Ein Element ohne Bild darunter, etwa beim Zeichnen während einer Aufnahme.</summary>
    internal static void Alone(DrawingContext dc, Shape s) => Shaded(dc, null, s, false);

    private static void Shaded(DrawingContext dc, Doc? doc, Shape s, bool noText)
    {
        if (s.Shadow) // weicher Schatten aus drei versetzten, blassen Lagen
            for (var i = 3; i > 0; i--)
            {
                dc.PushTransform(new TranslateTransform(i, i));
                Body(dc, doc, s, Brush(System.Windows.Media.Color.FromArgb((byte)(56 / i), 0, 0, 0)), noText);
                dc.Pop();
            }
        Body(dc, doc, s, null, noText);
    }

    /// <param name="shade">Farbe des Schattens oder null für die echten Farben.</param>
    private static void Body(DrawingContext dc, Doc? doc, Shape s, Brush? shade, bool noText)
    {
        var r = s.Box;
        var stroke = shade ?? Brush(Color(s.Stroke));
        var fillColor = Color(s.Fill);
        var fill = fillColor.A == 0 ? null : shade ?? Brush(fillColor);
        var pen = s.Thick > 0 ? new Pen(stroke, s.Thick) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round } : null;
        switch (s.Kind)
        {
            case Kind.Rect:
                if (pen != null) pen.LineJoin = PenLineJoin.Miter;
                dc.DrawRectangle(fill, pen, r);
                break;
            case Kind.Ellipse:
                dc.DrawEllipse(fill, pen, new(r.X + r.Width / 2, r.Y + r.Height / 2), r.Width / 2, r.Height / 2);
                break;
            case Kind.Line or Kind.Arrow:
                Line(dc, s, stroke, pen);
                break;
            case Kind.Free when s.Points is { Count: > 0 } pts && pen != null:
                dc.DrawGeometry(null, pen, Smooth([.. pts.Select(p => new Point(r.X + p.X * r.Width, r.Y + p.Y * r.Height))]));
                break;
            case Kind.Text:
                if (fill != null || pen != null) dc.DrawRectangle(fill, pen, r);
                if (!noText && (shade == null || fill == null)) Text(dc, s, r, stroke);
                break;
            case Kind.Bubble:
                dc.DrawGeometry(fill, pen, Bubble(s, r));
                if (!noText && (shade == null || fill == null)) Text(dc, s, Rect.Inflate(r, -Math.Min(8, r.Width / 4), -Math.Min(6, r.Height / 4)), stroke, middle: true);
                break;
            case Kind.Counter:
                dc.DrawEllipse(fill, pen, new(r.X + r.Width / 2, r.Y + r.Height / 2), r.Width / 2, r.Height / 2);
                if (shade != null && fill != null) break;
                var t = Format(s, (doc?.NumberOf(s) ?? 1).ToString(CultureInfo.InvariantCulture), stroke, r.Height * 0.55);
                dc.DrawText(t, new(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
                break;
        }
    }

    private static void Line(DrawingContext dc, Shape s, Brush brush, Pen? pen)
    {
        if (pen == null) return;
        Point a = new(s.X, s.Y), b = new(s.X + s.W, s.Y + s.H);
        var d = b - a;
        if (d.Length < 0.5) return;
        d.Normalize();
        double len = Math.Min(s.Thick * 3 + 8, (b - a).Length * 0.9), wide = len * 0.42;
        void Head(Point tip, Vector dir)
        {
            var n = new Vector(-dir.Y, dir.X);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(tip, true, true);
                c.LineTo(tip - dir * len + n * wide, true, true);
                c.LineTo(tip - dir * len * 0.78, true, true);
                c.LineTo(tip - dir * len - n * wide, true, true);
            }
            g.Freeze();
            dc.DrawGeometry(brush, null, g);
        }
        // Der Strich endet in der Spitze, sonst schaut er vorn stumpf heraus
        dc.DrawLine(pen, s.StartHead ? a + d * len * 0.7 : a, s.EndHead ? b - d * len * 0.7 : b);
        if (s.EndHead) Head(b, d);
        if (s.StartHead) Head(a, -d);
    }

    /// <summary>Kurve durch die Mitten der Punkte: Freihandlinien ohne Ecken.</summary>
    private static StreamGeometry Smooth(Point[] p)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(p[0], false, false);
            for (var i = 1; i < p.Length - 1; i++) c.QuadraticBezierTo(p[i], new((p[i].X + p[i + 1].X) / 2, (p[i].Y + p[i + 1].Y) / 2), true, true);
            c.LineTo(p[^1], true, true);
        }
        g.Freeze();
        return g;
    }

    private static Geometry Bubble(Shape s, Rect r)
    {
        var body = new RectangleGeometry(r, Math.Min(12, r.Width / 2), Math.Min(12, r.Height / 2));
        Point tip = new(s.X + s.TailX, s.Y + s.TailY), mid = new(r.X + r.Width / 2, r.Y + r.Height / 2);
        if (r.Contains(tip)) return body;
        var d = tip - mid;
        d.Normalize();
        var n = new Vector(-d.Y, d.X) * Math.Min(16, Math.Min(r.Width, r.Height) / 4);
        var tail = new StreamGeometry();
        using (var c = tail.Open())
        {
            c.BeginFigure(mid + n, true, true);
            c.LineTo(tip, true, true);
            c.LineTo(mid - n, true, true);
        }
        var g = Geometry.Combine(body, tail, GeometryCombineMode.Union, null);
        g.Freeze();
        return g;
    }

    private static FormattedText Format(Shape s, string text, Brush brush, double size) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(s.Font), s.Italic ? FontStyles.Italic : FontStyles.Normal, s.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), Math.Max(1, size), brush, 1);

    private static void Text(DrawingContext dc, Shape s, Rect r, Brush brush, bool middle = false)
    {
        if (string.IsNullOrEmpty(s.Text) || r.Width < 1 || r.Height < 1) return;
        var f = Format(s, s.Text, brush, s.Size);
        f.MaxTextWidth = r.Width;
        f.TextAlignment = (TextAlignment)(s.Align == 1 ? 2 : s.Align == 2 ? 1 : 0);
        dc.DrawText(f, new(r.X, middle ? r.Y + Math.Max(0, (r.Height - f.Height) / 2) : r.Y));
    }

    /// <summary>Größe, die der Text braucht; Breite 0 = so breit wie die längste Zeile.</summary>
    public static Size Measure(Shape s, double width = 0)
    {
        var f = Format(s, string.IsNullOrEmpty(s.Text) ? " " : s.Text, Brushes.Black, s.Size);
        if (width > 0) f.MaxTextWidth = width;
        return new(Math.Ceiling(f.WidthIncludingTrailingWhitespace) + 2, Math.Ceiling(f.Height));
    }

    // ---- Filter: rechnen auf den Pixeln dessen, was darunter liegt (auch auf anderen Elementen)

    private sealed class Cached { public object? Key; public BitmapSource? Result; }
    private static readonly ConditionalWeakTable<Shape, Cached> Cache = [];

    private static void DrawFilter(DrawingContext dc, Doc doc, int index)
    {
        var s = doc.Shapes[index];
        var b = s.Box;
        var r = Grab.Intersect(new((int)Math.Floor(b.X), (int)Math.Floor(b.Y), (int)(Math.Ceiling(b.Right) - Math.Floor(b.X)), (int)(Math.Ceiling(b.Bottom) - Math.Floor(b.Y))), new(0, 0, doc.Width, doc.Height));
        if (r.Width < 1) return;
        var area = new Rect(r.X, r.Y, r.Width, r.Height);
        var below = doc.Shapes.Take(index).Where(x => x.Bounds.IntersectsWith(area)).ToList();
        object key = (doc.Image, r, s.Filter, s.Amount, s.Fill, JsonSerializer.Serialize(below), below.Any(x => x.Kind == Kind.Counter) ? index : 0);
        var c = Cache.GetOrCreateValue(s);
        if (!key.Equals(c.Key))
        {
            c.Result = Filters.Apply(Below(doc, index, r), s);
            // Halb durchsichtige Kästchen ließen das Original darunter durchscheinen
            if (s.Kind == Kind.Obscure) c.Result = Output.ImageFiles.Opaque(c.Result);
            c.Key = key;
        }
        dc.DrawImage(c.Result!, area);
    }

    private static BitmapSource Below(Doc doc, int index, Int32Rect r)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            var area = new Rect(r.X, r.Y, r.Width, r.Height);
            dc.PushTransform(new TranslateTransform(-r.X, -r.Y));
            dc.DrawImage(new CroppedBitmap(doc.Image, r), area);
            for (var i = 0; i < index; i++)
                if (doc.Shapes[i].Bounds.IntersectsWith(area)) DrawShape(dc, doc, i);
        }
        var b = new RenderTargetBitmap(r.Width, r.Height, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        return b;
    }
}
