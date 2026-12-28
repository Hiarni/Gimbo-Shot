using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Capture;

/// <summary>Weiter unten, unverändert, wieder weiter oben, oder ohne erkennbaren Anschluss.</summary>
public enum Step { Moved, Same, Back, Lost }

/// <summary>
/// Setzt Aufnahmen desselben Ausschnitts nach jedem Scrollschritt zu einem langen Bild zusammen.
/// Feste Kopf- und Fußzeilen und feste Spalten erkennt er daran, dass sie stehen bleiben, während sich der Rest bewegt.
/// </summary>
public sealed class Stitcher(int width, int height)
{
    private const int Blocks = 48, Tolerance = 8;
    private readonly List<(byte[] Rows, int Count)> _parts = [];
    private byte[]? _last;
    private float[] _lastRows = [];
    private int _foot = -1;
    private bool _fine;

    /// <summary>Um wie viele Pixel es zuletzt weiterging.</summary>
    public int Moved { get; private set; }
    public int Height { get; private set; }

    /// <param name="px">Ausschnitt als BGRA oder BGR32, Zeile für Zeile.</param>
    public Step Add(byte[] px)
    {
        var rows = Features(px);
        if (_last == null)
        {
            (_last, _lastRows, Height) = (px, rows, height);
            return Step.Moved;
        }
        // Zeilen und Spalten, die sich seit dem letzten Bild nicht verändert haben
        int head = 0, foot = 0, limit = height * 2 / 5;
        // Protokolle, deren Zeilen sich nur in einer Nummer unterscheiden, sehen verschoben fast aus wie vorher: dann genau hinsehen
        _fine = Enumerable.Range(0, height).Count(y => Different(rows, y, _lastRows, y, Blocks - 3) is 1 or 2) > height / 6;
        // Sonst dürfen zwei Stellen abweichen: eine Bildlaufleiste läuft oft über Kopf- und Fußzeile
        bool Fixed(int y) => _fine ? Different(rows, y, _lastRows, y, Blocks - 3) == 0 : Different(rows, y, _lastRows, y) <= 2;
        if (Enumerable.Range(0, height).All(y => Different(rows, y, _lastRows, y, Blocks - 3) == 0)) return Refresh(px, rows); // höchstens die Leiste blendet sich aus
        var still = Enumerable.Range(0, height).All(y => Different(rows, y, _lastRows, y) <= 2); // höchstens etwas Schmales hat sich geändert
        while (head < limit && Fixed(head)) head++;
        while (foot < limit && Fixed(height - 1 - foot)) foot++;
        if (_foot >= 0) foot = _foot; // muss für alle Nähte gleich bleiben
        var active = new bool[Blocks];
        for (var b = 0; b < Blocks; b++)
        {
            var changed = 0;
            for (var y = head; y < height - foot; y++)
                if (Math.Abs(rows[y * Blocks + b] - _lastRows[y * Blocks + b]) > Tolerance) changed++;
            active[b] = _fine || changed > 0;
        }
        // Am rechten Rand läuft die Bildlaufleiste gegen den Inhalt: beim Vergleichen weglassen
        if (active.AsSpan(0, Blocks - 2).Contains(true)) active.AsSpan(Blocks - 2).Clear();
        var (d, fit) = Shift(rows, _lastRows, head, foot, active);
        // Auch die Gegenrichtung prüfen: sonst fände sich nach dem Zurückdrehen eine zufällig ähnliche Zeile weiter unten
        var (up, fitUp) = Shift(_lastRows, rows, head, foot, active);
        var margin = _fine ? 0.002 : 0.02;
        if (!_fine && active.Count(a => a) < Blocks / 3)
        {
            // Bei fast gleichen Zeilen ändern sich nur wenige Spalten, und die allein sagen zu wenig: gilt eine Verschiebung für die ganze Fläche, zählt sie.
            // Auch Kopf- und Fußzeile sind dann keine, sondern gleich aussehende Zeilen
            var low = Math.Max(0, _foot);
            var all = new bool[Blocks];
            all.AsSpan(0, Blocks - 2).Fill(true);
            var (dAll, fitAll) = Shift(rows, _lastRows, 0, low, all);
            var (upAll, fitUpAll) = Shift(_lastRows, rows, 0, low, all);
            // Ein blinkender Cursor oder ein drehendes Rädchen auf stehender Seite
            if (still && dAll == 0 && fitAll >= Math.Max(0.7, fitUpAll)) return Refresh(px, rows);
            if (fitAll >= fitUpAll ? dAll > 0 && fitAll >= 0.98 : upAll > 0 && fitUpAll >= 0.98)
                (d, fit, up, fitUp, margin, foot) = (dAll, fitAll, upAll, fitUpAll, 0.002, low);
        }
        if (Math.Max(fit, fitUp) < 0.7)
        {
            if (still) return Refresh(px, rows);
            // Steht der größte Teil, läuft dort nur ein kleines Video. Ändern sich Zeilen in ganzer Breite, war es ein zu weiter Sprung
            if (Enumerable.Range(0, height).Any(y => Different(rows, y, _lastRows, y) > Blocks / 3)) return Step.Lost;
            var whole = new bool[Blocks];
            whole.AsSpan(0, Blocks - 2).Fill(true);
            var (stay, share) = Shift(rows, _lastRows, 0, Math.Max(0, _foot), whole);
            return stay == 0 && share >= 0.5 ? Refresh(px, rows) : Step.Lost;
        }
        if (d == 0 && fit >= fitUp) return Refresh(px, rows); // nur etwas Bewegtes im Bild
        if (fitUp > fit + margin && up > 0) return Step.Back;
        if (d == 0) return Refresh(px, rows);
        if (_foot < 0)
        {
            _foot = foot;
            Part(_last, 0, height - foot);
        }
        Part(px, height - _foot - d, d);
        (_last, _lastRows, Moved) = (px, rows, d);
        Height += d;
        return Step.Moved;
    }

    /// <summary>Gleiche Stelle, neueres Bild: Browser zeigen beim Scrollen kurz halb Gezeichnetes, das spätere ist das fertige.</summary>
    private Step Refresh(byte[] px, float[] rows)
    {
        (_last, _lastRows) = (px, rows);
        if (_parts.Count > 1)
        {
            var count = _parts[^1].Count;
            _parts.RemoveAt(_parts.Count - 1);
            Part(px, height - _foot - count, count);
        }
        return Step.Same;
    }

    private void Part(byte[] px, int from, int count) => _parts.Add((px.AsSpan(from * width * 4, count * width * 4).ToArray(), count));

    /// <summary>Beste Verschiebung nach oben und welcher Anteil der Zeilen dabei passt.</summary>
    private (int D, double Fit) Shift(float[] now, float[] before, int head, int foot, bool[] active)
    {
        int end = height - foot, least = Math.Max(12, (end - head) / 12);
        bool[] ink = Ink(now), inkBefore = Ink(before);
        var half = active.Count(a => a) / 2;
        // Nur Zeilen mit Inhalt sagen etwas aus, leere passen überall
        var telling = new bool[height];
        var count = 0;
        for (var y = head; y < end; y++)
        {
            var n = 0;
            for (var b = 0; b < Blocks; b++)
                if (active[b] && ink[y * Blocks + b]) n++;
            if (telling[y] = n > 1) count++;
        }
        // Nur waagrechte Streifen im Bild: dann zählen ihre Kanten
        var stripes = count < 6;
        if (stripes)
            for (var y = Math.Max(1, head); y < end; y++) telling[y] = Different(now, y, now, y - 1) > Blocks / 2;
        double Match(int y, int yb)
        {
            int bad = 0, all = 0, other = 0;
            for (var b = 0; b < Blocks; b++)
            {
                if (!active[b]) continue;
                int i = y * Blocks + b, j = yb * Blocks + b;
                // Ein breiter Balken gilt selbst als Grund und fiele beim Vergleich der Inhalte heraus
                if (Math.Abs(now[i] - before[j]) > Tolerance && ++other > half) return 0;
                // Leere Fläche zählt nicht mit, sonst wären alle kurzen Zeilen einander ähnlich
                if (!stripes && !ink[i] && !inkBefore[j]) continue;
                all++;
                if (Math.Abs(now[i] - before[j]) > (_fine ? 1 : Tolerance)) bad++;
            }
            return bad <= Math.Max(1, all / 4) ? 1 - (double)bad / Math.Max(1, all) : 0; // eine Bildlaufleiste oder ein kleines Bildchen darf abweichen
        }
        var score = new double[Math.Max(1, end - head - least)];
        Parallel.For(0, score.Length, d =>
        {
            double hit = 0;
            var all = 0;
            for (var y = head; y < end - d; y++)
            {
                if (!telling[y]) continue;
                all++;
                hit += Match(y, y + d);
            }
            score[d] = all >= 6 ? hit / all : 0;
        });
        var best = score.Max();
        // Bei gleichmäßigen Mustern (Tabellen) passen mehrere gleich gut: der Schritt wie zuletzt ist dann der wahrscheinlichste
        var near = Enumerable.Range(0, score.Length).Where(d => score[d] >= best - 0.002).ToArray();
        return (Moved > 0 ? near.MinBy(d => Math.Abs(d - Expected)) : near.MaxBy(d => score[d]), best);
    }

    /// <summary>Wie weit der nächste Schritt vermutlich geht; setzt, wer die Zahl der Radrasten ändert.</summary>
    public int Expected { get; set; }

    private float[] Features(byte[] px)
    {
        var f = new float[height * Blocks];
        Parallel.For(0, height, y =>
        {
            for (var b = 0; b < Blocks; b++)
            {
                int from = b * width / Blocks, to = Math.Max(from + 1, (b + 1) * width / Blocks), sum = 0;
                for (var i = (y * width + from) * 4; i < (y * width + to) * 4; i += 4) sum += px[i] + 2 * px[i + 1] + px[i + 2];
                f[y * Blocks + b] = sum / 4f / (to - from);
            }
        });
        return f;
    }

    private static int Different(float[] a, int ya, float[] b, int yb, int blocks = Blocks)
    {
        var n = 0;
        for (var i = 0; i < blocks; i++)
            if (Math.Abs(a[ya * Blocks + i] - b[yb * Blocks + i]) > 1) n++;
        return n;
    }

    /// <summary>Wo etwas anderes steht als der Grund der Zeile.</summary>
    private bool[] Ink(float[] rows)
    {
        var ink = new bool[rows.Length];
        Parallel.For(0, height, y =>
        {
            var row = rows.AsSpan(y * Blocks, Blocks);
            Span<float> sorted = stackalloc float[Blocks];
            row.CopyTo(sorted);
            sorted.Sort();
            for (var b = 0; b < Blocks; b++) ink[y * Blocks + b] = Math.Abs(row[b] - sorted[Blocks / 2]) > Tolerance;
        });
        return ink;
    }

    public BitmapSource Result()
    {
        if (_last == null) throw new InvalidOperationException("noch kein Bild");
        var b = new WriteableBitmap(width, Height, 96, 96, PixelFormats.Bgr32, null);
        void Put(byte[] rows, int offset, int y, int count) => b.WritePixels(new(0, y, width, count), rows, width * 4, offset);
        if (_parts.Count == 0) Put(_last, 0, 0, height);
        else
        {
            var y = 0;
            foreach (var (rows, count) in _parts)
            {
                Put(rows, 0, y, count);
                y += count;
            }
            if (_foot > 0) Put(_last, (height - _foot) * width * 4, y, _foot);
        }
        b.Freeze();
        return b;
    }
}
