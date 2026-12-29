using System.Text;
using System.Windows;

namespace GimboShot.Video;

/// <summary>Verpixelte Stelle im Video.</summary>
/// <param name="Area">Anteile von Breite und Höhe, 0 bis 1.</param>
public sealed record Veil(Rect Area, double From, double To)
{
    public bool At(double t) => t >= From - 0.001 && t <= To + 0.001;

    /// <summary>In Pixeln, nach außen auf gerade Zahlen gerundet: sonst verschöbe FFmpeg die Stelle um einen Pixel und am Rand bliebe etwas lesbar.</summary>
    internal (int X, int Y, int W, int H) Pixels(int width, int height)
    {
        int l = (int)Math.Floor(Math.Clamp(Area.Left, 0, 1) * width) & ~1, t = (int)Math.Floor(Math.Clamp(Area.Top, 0, 1) * height) & ~1;
        int r = Math.Min(width, (int)Math.Ceiling(Math.Clamp(Area.Right, 0, 1) * width) + 1 & ~1), b = Math.Min(height, (int)Math.Ceiling(Math.Clamp(Area.Bottom, 0, 1) * height) + 1 & ~1);
        // Ganz am Rand rückt der Anfang herein, damit zwei Pixel übrig bleiben; eine ungerade letzte Spalte gehört dazu
        l = Math.Min(l, Math.Max(0, (width & ~1) - 2));
        t = Math.Min(t, Math.Max(0, (height & ~1) - 2));
        return (l, t, Math.Max(2, r - l), Math.Max(2, b - t));
    }

    /// <summary>Kästchen, so grob, dass Schrift nicht mehr zu lesen ist.</summary>
    internal static int Block(int width, int height) => Math.Clamp(Math.Max(width, height) / 64, 16, 48);

    /// <summary>Kette für FFmpeg, mit Komma am Ende; leer, wenn nichts zu tun ist. Vorschau, Standbild und fertige Datei nehmen dieselbe.</summary>
    /// <param name="from">Ab hier läuft das Video, die Zeit im Filter beginnt dort bei 0.</param>
    /// <param name="to">Bis hierher.</param>
    internal static string Chain(IEnumerable<Veil>? all, Film f, double from, double to)
    {
        var chain = new StringBuilder();
        var n = 0;
        var timed = false;
        // Gut ein Bild Zugabe auf beiden Seiten: lieber eines zu viel verdeckt. Bei sehr wenigen Bildern je Sekunde ist die Zahl nur ein Durchschnitt
        var more = Math.Clamp(1.5 / Math.Max(1, f.Fps), 0.055, 0.3);
        foreach (var v in all ?? [])
        {
            if (v.To + more < from || v.From - more > to) continue;
            var (x, y, w, h) = v.Pixels(f.Width, f.Height);
            var k = Block(f.Width, f.Height);
            var when = v.From - more <= from && v.To + more >= to ? "" : $":enable='between(t,{Ffmpeg.N(Math.Max(0, v.From - more - from))},{Ffmpeg.N(v.To + more - from)})'";
            chain.Append($"split[veil{n}a][veil{n}b];[veil{n}b]crop={w}:{h}:{x}:{y},scale={Math.Max(1, (int)Math.Round((double)w / k))}:{Math.Max(1, (int)Math.Round((double)h / k))}:flags=area,scale={w}:{h}:flags=neighbor[veil{n}c];[veil{n}a][veil{n}c]overlay={x}:{y}:format=auto{when},");
            n++;
            timed |= when.Length > 0;
        }
        // Mit wechselnder Bildrate steht ein Bild vielleicht sekundenlang: ohne eigene Bilder dazwischen bliebe es bis zum nächsten lesbar
        if (timed) chain.Insert(0, f.Steady);
        return chain.ToString();
    }

    /// <summary>Dasselbe für das eine Bild, das <see cref="Ffmpeg.Frame"/> an dieser Stelle holt.</summary>
    internal static string Still(IEnumerable<Veil>? all, Film f, double at) => Chain(all, f, at, Math.Max(at + 0.02, f.Length)); // bis zum Ende: beginnt das Bild erst nach dem Ton, kommt hier ein späteres
}
