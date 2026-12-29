using System.Text.RegularExpressions;

namespace GimboShot.Capture;

/// <summary>Vorgabe beim Auswählen: genaue Größe in Pixeln oder nur ein Seitenverhältnis.</summary>
public sealed partial record Format(int W, int H, bool Exact)
{
    public const string Usual = "16:9, 4:3, 1:1, 1920 × 1080, 1280 × 720";

    [GeneratedRegex(@"^\s*([0-9]{1,5})\s*([:xX×*])\s*([0-9]{1,5})\s*$")]
    private static partial Regex Form();

    /// <summary>Am Komma getrennt; „2,35:1“ ist dabei kein 35:1 und „1:1,91“ kein 1:1, sondern gar nichts.</summary>
    private static IEnumerable<string> Parts(string text)
    {
        var all = text.Split(',');
        bool Number(int i) => all[i].Trim() is { Length: > 0 } t && t.All(char.IsAsciiDigit);
        bool Joined(int i) => i > 0 && i < all.Length && !all[i].StartsWith(' ');
        return all.Where((_, i) => !(Joined(i) && Number(i - 1)) && !(Joined(i + 1) && Number(i + 1) && !Joined(i + 2)));
    }

    public string Name => Exact ? $"{W} × {H}" : $"{W}:{H}";

    /// <summary>„16:9, 1920 x 1080“; was sich nicht lesen lässt, fällt weg.</summary>
    public static List<Format> Read(string? text)
    {
        List<Format> list = [];
        foreach (var part in (text ?? "").Split([';', '\n']).SelectMany(Parts))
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
