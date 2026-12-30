using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using GimboShot.Output;

namespace GimboShot.Editor;

public enum Secret { Mail, Phone, Iban, Card, Address }

public sealed record Finding(Secret Kind, string Text, Rect Box);

/// <summary>
/// Sucht im erkannten Text nach dem, was selten auf ein geteiltes Bild gehört.
/// Lieber zu viel als zu wenig: Der Nutzer wählt ab, was bleiben soll. Darum auch keine Prüfsummen, ein falsch gelesenes Zeichen würde sie kippen.
/// </summary>
public static partial class Secrets
{
    // Die Erkennung macht aus @ gern © und setzt Leerzeichen um den Punkt
    [GeneratedRegex(@"[\w.+-]+\s?[@©®]\s?[\w-]+(?:\.[A-Za-z0-9-]+|\s?\.\s?[a-z0-9-]+)+")]
    private static partial Regex Mail();

    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Z]{2}\s?[0-9OIl]{2}(?:\s?[A-Z0-9]{1,4}){3,8}(?![A-Za-z0-9])")]
    private static partial Regex Iban();

    [GeneratedRegex(@"(?<![\d.,-])\d{4}[ -]?\d{4,6}[ -]?\d{4,5}(?:[ -]?\d{1,4})?(?![\d-]|,\d)")]
    private static partial Regex Card();

    [GeneratedRegex(@"(?<![\d.])\d{1,3}(?:\s?\.\s?\d{1,3}){3}(?![\d]|\.\d)|(?<![\w:])(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4}){0,6})?::(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4}){0,6})?(?![\w:])|(?<![\w:])(?:[0-9A-Fa-f]{0,4}:){3,7}[0-9A-Fa-f]{1,4}(?![\w:])|(?<![\w-])(?:[0-9A-Fa-f]{2}-){5}[0-9A-Fa-f]{2}(?![\w-])")]
    private static partial Regex Address();

    [GeneratedRegex(@"(?<![\w.,-])(?<!\d:)(?:\+\s?\d|\(?0)[\d\s()/.–-]{5,}\d(?![\w:])")]
    private static partial Regex Phone();

    // Nur Datum, auch „von bis“ und mit Stunde dahinter; bleibt etwas übrig, ist es eine Nummer
    [GeneratedRegex(@"^\(?\d{1,2}\s?[.\-/]\s?\d{1,2}\s?[.\-/]\s?(?:\d{4}|\d{2})(?:[\s–-]+\d{1,2}\s?[.\-/]\s?\d{1,2}\s?[.\-/]\s?(?:\d{4}|\d{2}))*(?:\s+\d{1,2})?\)?$")]
    private static partial Regex Date();

    private static int Digits(string s) => s.Count(char.IsDigit);

    public static List<Finding> In(IEnumerable<Word[]> lines)
    {
        var found = new List<Finding>();
        foreach (var words in lines)
        {
            var text = new StringBuilder();
            var at = new int[words.Length];
            for (var i = 0; i < words.Length; i++)
            {
                if (i > 0) text.Append(' ');
                at[i] = text.Length;
                text.Append(words[i].Text);
            }
            var line = text.ToString();
            var taken = new bool[line.Length];
            // Reihenfolge zählt: eine IBAN enthält auch etwas, das wie eine Telefonnummer aussieht
            void Look(Secret kind, Regex r, Func<string, bool> ok)
            {
                foreach (Match m in r.Matches(line))
                {
                    if (!ok(m.Value) || taken.AsSpan(m.Index, m.Length).Contains(true)) continue;
                    taken.AsSpan(m.Index, m.Length).Fill(true);
                    var box = Rect.Empty;
                    for (var i = 0; i < words.Length; i++)
                        if (at[i] < m.Index + m.Length && at[i] + words[i].Text.Length > m.Index) box.Union(words[i].Box);
                    if (box.IsEmpty) continue;
                    box.Inflate(4, 3);
                    found.Add(new(kind, m.Value.Trim(), box));
                }
            }
            Look(Secret.Mail, Mail(), _ => true);
            Look(Secret.Iban, Iban(), v => Digits(v) >= 10 && v.Count(char.IsLetterOrDigit) is >= 15 and <= 34);
            Look(Secret.Card, Card(), v => Digits(v) is >= 13 and <= 19);
            Look(Secret.Address, Address(), v => v.Contains("::") ? Digits(v) > 0 : v.Contains(':') || v.Contains('-') || v.Split('.').All(p => int.Parse(p) < 256));
            Look(Secret.Phone, Phone(), v => Digits(v) >= 7 && !Date().IsMatch(v));
        }
        return found;
    }

    /// <summary>Schwer genug, um vor dem Weitergeben zu fragen. Hier zählt auch die Prüfziffer, sonst fragte es bei jeder Artikelnummer.</summary>
    public static bool Grave(Finding f) => f.Kind == Secret.Iban || f.Kind == Secret.Card && (Digits(f.Text) == 16 && f.Text.AsSpan().ContainsAny(' ', '-') || Luhn(f.Text)); // in Gruppen geschrieben ist es eine Karte, auch wenn eine Ziffer falsch gelesen ist

    private static bool Luhn(string s)
    {
        var sum = 0;
        var n = 0;
        foreach (var c in s.Where(char.IsDigit).Reverse())
        {
            var d = (c - '0') * (n++ % 2 + 1);
            sum += d > 9 ? d - 9 : d;
        }
        return n is >= 15 and <= 19 && sum % 10 == 0 && s.Any(c => c is > '0' and <= '9');
    }

    public static string Name(Secret s) => s switch
    {
        Secret.Mail => L.T("E-Mail", "Email"),
        Secret.Phone => L.T("Telefon", "Phone"),
        Secret.Iban => "IBAN",
        Secret.Card => L.T("Kartennummer", "Card number"),
        _ => L.T("Netzwerkadresse", "Network address"),
    };

    /// <summary>Deckende Fläche oder Kästchen über einer Stelle.</summary>
    public static Shape Cover(Rect box, bool solid, Doc doc)
    {
        box.Intersect(new Rect(0, 0, doc.Width, doc.Height));
        return new Shape
        {
            Kind = solid ? Kind.Rect : Kind.Obscure, Filter = Filter.Pixelate, Amount = Math.Clamp(Math.Round(box.Height / 2), 8, 40),
            Stroke = "#FF000000", Fill = solid ? "#FF000000" : "#00FFFFFF", Thick = 0, Shadow = false, X = Math.Floor(box.X), Y = Math.Floor(box.Y), W = Math.Ceiling(box.Width) + 1, H = Math.Ceiling(box.Height) + 1,
        };
    }
}
