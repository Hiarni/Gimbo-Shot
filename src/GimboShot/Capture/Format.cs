using System.Text.RegularExpressions;

namespace GimboShot.Capture;

/// <summary>Vorgabe beim Auswählen: genaue Größe in Pixeln oder nur ein Seitenverhältnis.</summary>
public sealed partial record Format(int W, int H, bool Exact)
{
    public const string Usual = "16:9, 4:3, 1:1, 1920 × 1080, 1280 × 720";

    [GeneratedRegex(@"^\s*([0-9]{1,5})\s*([:xX×*])\s*([0-9]{1,5})\s*$")]
    private static partial Regex Form();

    [GeneratedRegex("(?<![0-9]),|,(?![0-9])|[;\n]")]
    private static partial Regex Gap();

    /// <summary>„16:9,4:3“ sind zwei, „2,35:1“ ist keines: die Teile zählen nur, wenn alle etwas heißen.</summary>
    private static string[] Parts(string text) => text.Split(',') is var parts && parts.All(p => Form().IsMatch(p)) ? parts : [];

    public string Name => Exact ? $"{W} × {H}" : $"{W}:{H}";

    /// <summary>„16:9, 1920 x 1080“; was sich nicht lesen lässt, fällt weg.</summary>
    public static List<Format> Read(string? text)
    {
        List<Format> list = [];
        foreach (var part in Gap().Split(text ?? "").SelectMany(Parts))
            if (Form().Match(part) is { Success: true } m && int.Parse(m.Groups[1].Value) is > 0 and var w && int.Parse(m.Groups[3].Value) is > 0 and var h
                && (m.Groups[2].Value != ":" ? w >= 3 && h >= 3 : Math.Max(w, h) <= 100 * Math.Min(w, h))
                && new Format(w, h, m.Groups[2].Value != ":") is var f && !list.Contains(f) && list.Count < 12) list.Add(f);
        return list;
    }

    /// <summary>Seiten im Verhältnis, so groß wie gezogen, aber nicht über den Platz hinaus.</summary>
    public (int W, int H) Fit(int w, int h, int roomW, int roomH)
    {
        var r = (double)W / H;
        var width = Math.Min(Math.Max(w, h * r), Math.Min(roomW, roomH * r));
        return (Math.Clamp((int)Math.Round(width), 1, roomW), Math.Clamp((int)Math.Round(width / r), 1, roomH));
    }
}
