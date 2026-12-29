using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;

namespace GimboShot.Editor;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Kind { Rect, Ellipse, Line, Arrow, Free, Text, Bubble, Counter, Highlight, Obscure, Image }

/// <summary>Was ein Filter mit dem Bild darunter macht.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Filter { Pixelate, Blur, Marker, Lighten, Grayscale, Magnify }

/// <summary>
/// Ein Element auf dem Bild. Bewusst eine Klasse für alle Arten: so sind Rückgängig, Kopieren, Projektdatei und gemerkte Stile dasselbe JSON.
/// Linien laufen von (X, Y) nach (X+W, Y+H), W und H dürfen dort negativ sein.
/// </summary>
public sealed class Shape
{
    public Kind Kind { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }

    public string Stroke { get; set; } = "#FFE5383B";
    public string Fill { get; set; } = "#00FFFFFF";
    public double Thick { get; set; } = 3;
    public bool Shadow { get; set; } = true;
    public bool StartHead { get; set; }
    public bool EndHead { get; set; }

    /// <summary>Freihand: Punkte als Anteil von Breite und Höhe (0 bis 1), darum lässt sich die Zeichnung ziehen.</summary>
    public List<Point>? Points { get; set; }

    public string? Text { get; set; }
    public string Font { get; set; } = "Segoe UI";
    public double Size { get; set; } = 22;
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public int Align { get; set; } // 0 links, 1 Mitte, 2 rechts

    /// <summary>Spitze der Sprechblase, relativ zu (X, Y).</summary>
    public double TailX { get; set; }
    public double TailY { get; set; }

    public Filter Filter { get; set; }
    /// <summary>Stärke des Filters: Kästchengröße, Unschärfe, Aufhellung oder Vergrößerung.</summary>
    public double Amount { get; set; } = 10;

    /// <summary>Eingefügtes Bild, siehe <see cref="Doc.Pictures"/>.</summary>
    public string? Picture { get; set; }

    [JsonIgnore] public bool IsLine => Kind is Kind.Line or Kind.Arrow;
    [JsonIgnore] public bool IsFilter => Kind is Kind.Highlight or Kind.Obscure;
    [JsonIgnore] public bool HasText => Kind is Kind.Text or Kind.Bubble;
    [JsonIgnore] public Rect Box => new(Math.Min(X, X + W), Math.Min(Y, Y + H), Math.Abs(W), Math.Abs(H));

    /// <summary>Alles, was das Element berührt, samt Strich, Pfeilspitze, Schatten und Blasenspitze.</summary>
    [JsonIgnore]
    public Rect Bounds
    {
        get
        {
            var r = Box;
            if (Kind == Kind.Bubble) r.Union(new Point(X + TailX, Y + TailY));
            r.Inflate(Thick * (IsLine ? 5 : 1) + 6, Thick * (IsLine ? 5 : 1) + 6);
            return r;
        }
    }

    /// <summary>Elemente aus Projektdatei oder Zwischenablage: Unmögliches richten, nicht Zeichenbares weglassen.</summary>
    public static List<Shape> Usable(IEnumerable<Shape?> list)
    {
        var good = new List<Shape>();
        foreach (var s in list)
        {
            if (s == null || !Enum.IsDefined(s.Kind) || s.Kind == Kind.Image && (s.Picture == null || !Doc.Pictures.ContainsKey(s.Picture)) || s.Kind == Kind.Free && s.Points is not { Count: > 0 }) continue;
            good.Add(s.Checked());
        }
        return good;
    }

    /// <summary>Unmögliche Werte richten.</summary>
    internal Shape Checked()
    {
        const double far = 200000;
        (X, Y, W, H) = (Math.Clamp(X, -far, far), Math.Clamp(Y, -far, far), Math.Clamp(W, -far, far), Math.Clamp(H, -far, far));
        (TailX, TailY) = (Math.Clamp(TailX, -far, far), Math.Clamp(TailY, -far, far));
        // Eine Schrift mit Adresse holte WPF von dort, auch aus dem Netz
        if (string.IsNullOrWhiteSpace(Font) || Font.AsSpan().ContainsAny("#/\\:")) Font = "Segoe UI";
        Size = Math.Clamp(Size, 1, 2000);
        Thick = Math.Clamp(Thick, 0, 500);
        Amount = Math.Clamp(Amount, 1, 200);
        // Unbekannter Filter: im Zweifel verdecken
        if (!Enum.IsDefined(Filter) || Kind == Kind.Obscure && Filter is not (Filter.Pixelate or Filter.Blur)) Filter = Filter.Pixelate;
        Stroke ??= "#FFE5383B";
        Fill ??= "#00FFFFFF";
        return this;
    }

    public Shape Clone() => JsonSerializer.Deserialize<Shape>(JsonSerializer.Serialize(this))!;

    /// <summary>Nur das Aussehen, ohne Lage und Inhalt: als Vorlage für das nächste Element.</summary>
    public Shape Style()
    {
        var s = Clone();
        (s.X, s.Y, s.W, s.H, s.TailX, s.TailY) = (0, 0, 0, 0, 0, 0);
        (s.Points, s.Text, s.Picture) = (null, null, null);
        return s;
    }

    public static Shape Default(Kind k) => k switch
    {
        Kind.Arrow => new() { Kind = k, Thick = 4, EndHead = true },
        Kind.Free => new() { Kind = k, Thick = 4 },
        Kind.Text => new() { Kind = k, Thick = 0 },
        Kind.Bubble => new() { Kind = k, Thick = 2, Fill = "#FFFFFFFF", Align = 1, Stroke = "#FF2B2B30" },
        Kind.Counter => new() { Kind = k, Thick = 0, Fill = "#FFE5383B", Stroke = "#FFFFFFFF", Size = 20, Bold = true },
        Kind.Highlight => new() { Kind = k, Filter = Filter.Marker, Fill = "#FFFFE94A", Thick = 0, Shadow = false },
        Kind.Obscure => new() { Kind = k, Filter = Filter.Pixelate, Amount = 12, Thick = 0, Shadow = false },
        _ => new() { Kind = k },
    };

    public void Move(double dx, double dy)
    {
        X += dx;
        Y += dy;
    }

    public bool Hit(Point p, double slack)
    {
        if (IsLine) return Distance(p, new(X, Y), new(X + W, Y + H)) <= Thick / 2 + slack;
        var r = Box;
        if (Kind == Kind.Free && Points is { Count: > 1 } pts)
        {
            Point At(Point q) => new(r.X + q.X * r.Width, r.Y + q.Y * r.Height);
            for (var i = 1; i < pts.Count; i++)
                if (Distance(p, At(pts[i - 1]), At(pts[i])) <= Thick / 2 + slack) return true;
            return false;
        }
        var outer = Rect.Inflate(r, slack, slack);
        if (!outer.Contains(p)) return false;
        // Leere Rahmen nur am Strich anfassen, sonst kommt man an nichts darunter heran
        if (Kind is not (Kind.Rect or Kind.Ellipse) || Painter.Color(Fill).A > 0) return true;
        var m = Thick + slack;
        if (Kind == Kind.Rect) return r.Width <= 2 * m || r.Height <= 2 * m || !Rect.Inflate(r, -m, -m).Contains(p);
        double rx = r.Width / 2, ry = r.Height / 2;
        if (rx <= m || ry <= m) return true;
        double dx = p.X - r.X - rx, dy = p.Y - r.Y - ry;
        return dx * dx / ((rx - m) * (rx - m)) + dy * dy / ((ry - m) * (ry - m)) >= 1;
    }

    private static double Distance(Point p, Point a, Point b)
    {
        var d = b - a;
        var t = d.LengthSquared < 1e-9 ? 0 : Math.Clamp((p - a) * d / d.LengthSquared, 0, 1);
        return (p - (a + d * t)).Length;
    }
}
