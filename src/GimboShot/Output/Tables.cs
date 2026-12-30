using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace GimboShot.Output;

/// <summary>
/// Setzt aus den Stellen der erkannten Wörter Zeilen und Spalten zusammen. Eine Spaltengrenze ist ein senkrechter Streifen, in dem keine Zeile ein Wort hat:
/// so zählen weder gezeichnete Linien noch die Breite einzelner Zellen.
/// </summary>
public static class Tables
{
    /// <returns>Zeilen mit gleich vielen Zellen; null, wenn es keine Tabelle ist.</returns>
    public static string[][]? From(IEnumerable<Word[]> lines)
    {
        // Gezeichnete Linien liest Windows gern als Striche
        var words = lines.SelectMany(l => l).Where(w => w.Box is { Width: > 0, Height: > 0 } && w.Text.Trim('|', '¦', '_', '—', ' ').Length > 0).ToList();
        if (words.Count < 4) return null;
        var high = Middle(words.Select(w => w.Box.Height));
        var rows = Rows(words, high);

        // In größerer Schrift ist auch der gewöhnliche Wortabstand größer. Der untere Mittelwert: ein einzelnes höheres Wort macht noch keine Überschrift
        double Tall(List<Word> r) => Math.Max(high, r.Select(w => w.Box.Height).Order().ElementAt((r.Count - 1) / 2));

        // Überschriften ohne Lücke gehen über mehrere Spalten und sagen nichts über deren Grenzen
        var wide = rows.Where(r => r.Zip(r.Skip(1), (a, b) => b.Box.Left - a.Box.Right).Any(g => g > Tall(r))).ToList();
        if (wide.Count < 2) return null;
        var edges = Edges(wide, high * 0.6);
        if (edges.Count == 0) return null;
        var table = rows.Select(r =>
        {
            var cells = Enumerable.Range(0, edges.Count + 1).Select(_ => new StringBuilder()).ToArray();
            // Jede Zeile hat ihre Lücke woanders in dem freien Streifen: ein langer Name reicht weiter hinüber als ein kurzer
            var gaps = r.Zip(r.Skip(1), (a, b) => (From: a.Box.Right, To: b.Box.Left)).Where(g => g.To - g.From >= Tall(r) * 0.6).ToList();
            var mine = edges.Select(e => gaps.Where(g => g.From < e.To && g.To > e.From).OrderByDescending(g => g.To - g.From).Select(g => ((double, double)?)g).FirstOrDefault()).ToList();
            var title = mine.All(g => g == null); // durchgehender Text: ganz in die Spalte, in der er beginnt
            var split = edges.Select((e, i) => mine[i] is var (f, t) ? (f + t) / 2 : (e.From + e.To) / 2).ToList();
            foreach (var w in r)
            {
                var at = (title ? r[0] : w).Box;
                var c = cells[split.Count(x => x < at.Left + at.Width / 2)];
                if (c.Length > 0) c.Append(' ');
                c.Append(w.Text.Trim('|', '¦'));
            }
            return cells.Select(c => c.ToString()).ToArray();
        }).ToArray();
        return table;
    }

    private static double Middle(IEnumerable<double> all) => all.Order().ToArray() is var a ? a[a.Length / 2] : 0;

    /// <summary>Windows trennt weit auseinanderstehende Wörter in eigene Zeilen: nach der Höhe wieder zusammenlegen.</summary>
    private static List<List<Word>> Rows(List<Word> words, double high)
    {
        var rows = new List<List<Word>>();
        foreach (var w in words.OrderBy(Mid))
            if (rows.Count > 0 && Mid(w) - rows[^1].Average(Mid) < high * 0.6) rows[^1].Add(w);
            else rows.Add([w]);
        foreach (var r in rows) r.Sort((a, b) => a.Box.Left.CompareTo(b.Box.Left));
        return rows;

        static double Mid(Word w) => w.Box.Top + w.Box.Height / 2;
    }

    /// <summary>Die freien Streifen. Bei langen Tabellen darf jede zehnte Zeile hineinragen.</summary>
    private static List<(double From, double To)> Edges(List<List<Word>> rows, double least)
    {
        var steps = rows.SelectMany(r => r).SelectMany(w => new[] { (X: w.Box.Left, Step: 1), (X: w.Box.Right, Step: -1) }).OrderBy(s => s.X).ThenByDescending(s => s.Step).ToList();
        int over = 0, allowed = rows.Count / 10;
        var edges = new List<(double From, double To)>();
        double? free = null; // beginnt links erst nach dem ersten Wort
        foreach (var (x, step) in steps)
        {
            var before = over;
            over += step;
            if (before > allowed && over <= allowed) free = x;
            else if (before <= allowed && over > allowed)
            {
                if (free is { } f && x - f >= least) edges.Add((f, x));
                free = null;
            }
        }
        return edges;
    }

    /// <summary>Mit Tabs für Texteditoren, als HTML für Excel und Word.</summary>
    public static DataObject Data(string[][] table)
    {
        var d = new DataObject();
        d.SetData(DataFormats.UnicodeText, string.Join("\r\n", table.Select(r => string.Join('\t', r))));
        d.SetData(DataFormats.Html, Html(table));
        return d;
    }

    /// <param name="region">Wie Excel Zahlen liest; sonst die Einstellung von Windows.</param>
    internal static string Html(string[][] table, CultureInfo? region = null)
    {
        var number = Number((region ?? CultureInfo.CurrentCulture).NumberFormat);
        var body = new StringBuilder("<table>");
        foreach (var r in table)
        {
            body.Append("<tr>");
            foreach (var c in r) body.Append(Literal(c, number) ? "<td style=\"mso-number-format:'\\@'\">" : "<td>").Append(WebUtility.HtmlEncode(c)).Append("</td>");
            body.Append("</tr>");
        }
        body.Append("</table>");
        // Windows verlangt davor die Stellen in Byte
        const string head = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n", open = "<html><head><meta charset=\"utf-8\"></head><body><!--StartFragment-->", close = "<!--EndFragment--></body></html>";
        int start = string.Format(head, 0, 0, 0, 0).Length, from = start + open.Length, to = from + Encoding.UTF8.GetByteCount(body.ToString());
        return string.Format(head, start, to + close.Length, from, to) + open + body + close;
    }

    /// <summary>Eindeutig eine Zahl oder ein Betrag, so geschrieben wie hier üblich.</summary>
    private static Regex Number(NumberFormatInfo f)
    {
        string dot = Regex.Escape(f.NumberDecimalSeparator), group = string.IsNullOrWhiteSpace(f.NumberGroupSeparator) ? @"\s" : Regex.Escape(f.NumberGroupSeparator);
        return new($@"^[€$£]?\s?-?(?:0|[1-9]\d*|[1-9]\d{{0,2}}(?:{group}\d{{3}})+)(?:{dot}\d+)?\s?[€$£%]?$", RegexOptions.CultureInvariant);
    }

    /// <summary>Soll Text bleiben: Excel machte aus 0049 sonst 49, aus 1-2 ein Datum, aus 12E5 eine Million, aus langen Nummern 1,2E+15 und aus „=…“ eine Formel.</summary>
    private static bool Literal(string s, Regex number) => s.Length > 0 && (s[0] is '=' or '+' or '-' or '@' || s.Any(char.IsDigit)) && (!number.IsMatch(s) || s.Count(char.IsDigit) > 15);
}
