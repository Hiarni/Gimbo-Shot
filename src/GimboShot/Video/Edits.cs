using System.Globalization;
using System.Windows;

namespace GimboShot.Video;

/// <summary>Stück, das wegfällt.</summary>
public sealed record Cut(double From, double To)
{
    /// <summary>Was von einem Ausschnitt übrig bleibt, der Reihe nach. Schnitte dürfen sich überlappen.</summary>
    public static List<(double From, double To)> Kept(double from, double to, IEnumerable<Cut>? cuts)
    {
        const double least = 0.04; // weniger als ein Bild lohnt kein eigenes Stück
        var kept = new List<(double, double)>();
        foreach (var c in (cuts ?? []).Where(c => c.To > from && c.From < to).OrderBy(c => c.From))
        {
            if (c.From - from >= least) kept.Add((from, c.From));
            from = Math.Max(from, c.To);
        }
        if (to - from >= least || kept.Count == 0 && to > from) kept.Add((from, to));
        return kept;
    }
}

/// <summary>Mausklick während der Aufnahme, als Anteil von Breite und Höhe.</summary>
public sealed record Click(double At, double X, double Y)
{
    public static string Write(IEnumerable<Click> all) => string.Join('\n', all.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.At:0.###};{c.X:0.####};{c.Y:0.####}")));

    /// <summary>Liegt neben den Stücken der Aufnahme und verschwindet mit ihnen.</summary>
    private const string File = "klicks.txt";

    public static void Keep(string dir, IReadOnlyList<Click> all)
    {
        try
        {
            System.IO.File.WriteAllText(Path.Combine(dir, File), Write(all));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e); // nur der Zoom fehlt dann
        }
    }

    public static List<Click> Load(string dir)
    {
        try
        {
            var f = Path.Combine(dir, File);
            return System.IO.File.Exists(f) ? Read(System.IO.File.ReadAllText(f)) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
            return [];
        }
    }

    /// <summary>Doppelklicks zählen einmal; Unlesbares fällt weg.</summary>
    public static List<Click> Read(string? text)
    {
        var all = new List<Click>();
        foreach (var line in (text ?? "").Split('\n'))
        {
            double[] n = [.. line.Trim().Split(';').Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN)];
            if (n.Length == 3 && n[0] >= 0 && n[1] is >= 0 and <= 1 && n[2] is >= 0 and <= 1) all.Add(new(n[0], n[1], n[2]));
        }
        all.Sort((a, b) => a.At.CompareTo(b.At));
        for (var i = all.Count - 1; i > 0; i--)
            if (all[i].At - all[i - 1].At < 0.5 && Math.Abs(all[i].X - all[i - 1].X) + Math.Abs(all[i].Y - all[i - 1].Y) < 0.03) all.RemoveAt(i);
        return all;
    }
}

/// <summary>Fährt an Klickstellen heran. Vorschau und fertige Datei rechnen mit denselben Bewegungen.</summary>
public sealed class Zoom
{
    /// <summary>Beim Klick ist das Bild schon da; danach bleibt es, bis zu sehen war, was passiert.</summary>
    internal const double In = 0.45, Hold = 1.5, Out = 0.6;

    private readonly List<(double At, double Takes, Rect From, Rect To)> _moves = [];
    private static readonly Rect Full = new(0, 0, 1, 1);

    public Zoom(IEnumerable<Click> clicks, double factor)
    {
        Factor = factor;
        var all = clicks.OrderBy(c => c.At).ToList();
        var now = Full;
        for (var i = 0; i < all.Count; i++)
        {
            var size = 1 / factor;
            // Am Rand rückt der Ausschnitt nur so weit, dass nichts außerhalb zu sehen wäre
            var to = new Rect(Math.Clamp(all[i].X - size / 2, 0, 1 - size), Math.Clamp(all[i].Y - size / 2, 0, 1 - size), size, size);
            _moves.Add((all[i].At - In, In, now, to));
            now = to;
            var back = all[i].At + Hold;
            if (i + 1 < all.Count && all[i + 1].At - In < back + Out) continue; // gleich der nächste: hinüberschwenken statt erst zurück
            _moves.Add((back, Out, now, Full));
            now = Full;
        }
    }

    public double Factor { get; }

    /// <summary>Ist in diesem Stück überhaupt etwas herangeholt?</summary>
    public bool Within(double from, double to) => _moves.Any(m => m.To != Full && m.At < to) && _moves.Where(m => m.To == Full).Any(m => m.At + m.Takes > from);

    private static double Ease(double t, double at, double takes) => (1 - Math.Cos(Math.PI * Math.Clamp((t - at) / takes, 0, 1))) / 2;

    /// <summary>Der sichtbare Ausschnitt an dieser Stelle, in Anteilen.</summary>
    public Rect At(double t)
    {
        double x = 0, y = 0, s = 1;
        foreach (var m in _moves)
        {
            var e = Ease(t, m.At, m.Takes);
            x += e * (m.To.X - m.From.X);
            y += e * (m.To.Y - m.From.Y);
            s += e * (m.To.Width - m.From.Width);
        }
        return new(x, y, s, s);
    }

    /// <summary>Wie lange ein Klick auf der Zeitleiste gilt.</summary>
    public static (double From, double To) Span(Click c, Click? next) => (Math.Max(0, c.At - In), Math.Min(c.At + Hold + Out, next is { } n ? Math.Max(c.At, n.At - In) : double.MaxValue));

    /// <summary>Filter für FFmpeg, mit Komma am Ende. Er zählt Bilder, darum erst hinter dem gleichmäßigen Takt.</summary>
    /// <param name="from">Zeit des ersten Bildes.</param>
    internal string Chain(double from, double to, double beat)
    {
        if (!Within(from, to)) return "";
        static string N(double d) => d.ToString("0.#####", CultureInfo.InvariantCulture);
        string Sum(double start, Func<Rect, double> part)
        {
            var s = new List<string>();
            foreach (var m in _moves)
            {
                var d = part(m.To) - part(m.From);
                if (Math.Abs(d) < 0.00001 || m.At >= to) continue;
                if (m.At + m.Takes <= from) start += d; // schon vorbei
                else s.Add($"{N(d / 2)}*(1-cos(PI*clip(((in-1)/{N(beat)}-({N(m.At - from)}))/{N(m.Takes)},0,1)))");
            }
            return s.Count == 0 ? N(start) : N(start) + "+" + Tree(s, 0, s.Count);
        }
        // FFmpeg verträgt nur rund hundert Glieder hintereinander, in Klammern gepaart dagegen beliebig viele
        static string Tree(List<string> s, int from, int n) => n == 1 ? s[from] : $"({Tree(s, from, n / 2)}+{Tree(s, from + n / 2, n - n / 2)})";
        string l = $"W*({Sum(0, r => r.Left)})", t = $"H*({Sum(0, r => r.Top)})", rt = $"W*({Sum(1, r => r.Right)})", b = $"H*({Sum(1, r => r.Bottom)})";
        return $"perspective=x0='{l}':y0='{t}':x1='{rt}':y1='{t}':x2='{l}':y2='{b}':x3='{rt}':y3='{b}':interpolation=cubic:sense=source:eval=frame,";
    }
}
