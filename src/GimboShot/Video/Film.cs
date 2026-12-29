using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GimboShot.Video;

/// <summary>Wie ein Video weitergegeben wird.</summary>
public sealed record Export(bool Gif, double From, double To, string Quality, int GifWidth = 960, int GifFps = 15, IReadOnlyList<Veil>? Veils = null);

/// <summary>Fertiges Video: Maße, Länge, Kürzen, GIF.</summary>
public sealed partial record Film(string File, double Length, int Width, int Height, double Fps, bool HasSound)
{
    public static readonly string[] Extensions = [".mp4", ".mkv", ".webm", ".mov", ".m4v"];

    public static bool Is(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    [GeneratedRegex(@"Duration: (\d+):(\d\d):(\d\d\.\d+)")] private static partial Regex LengthLine();
    [GeneratedRegex(@"Stream #.*Video:.*?, (\d+)x(\d+)")] private static partial Regex SizeLine();
    [GeneratedRegex(@"rotation of (-?[\d.]+) degrees")] private static partial Regex TurnLine();
    [GeneratedRegex(@"([\d.]+) fps")] private static partial Regex FpsLine();

    public static async Task<Film> Open(string file)
    {
        // „ffmpeg -i“ ohne Ziel zeigt alles Nötige und endet absichtlich mit einem Fehler
        using var p = Ffmpeg.Launch(Ffmpeg.Start(await Ffmpeg.Ready(), ["-hide_banner", "-nostdin", "-i", file]))!;
        _ = p.StandardOutput.ReadToEndAsync();
        var info = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (info.Contains(NoLength) && SizeLine().IsMatch(info))
        {
            // Im Browser aufgenommen oder abgebrochen: die Länge steht nicht drin, also einmal durchzählen
            var length = 0.0;
            await Ffmpeg.Run(["-i", file, "-map", "0:v:0", "-c", "copy", "-f", "null", "-"], s => length = s);
            info = info.Replace(NoLength, "Duration: " + TimeSpan.FromSeconds(length).ToString(@"hh\:mm\:ss\.ff", CultureInfo.InvariantCulture));
        }
        return Parse(file, info) ?? throw new InvalidOperationException(L.T("Das ist kein Video, das sich lesen lässt.", "This isn't a readable video."));
    }

    private const string NoLength = "Duration: N/A";

    internal static Film? Parse(string file, string info)
    {
        static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        if (LengthLine().Match(info) is not { Success: true } l || SizeLine().Match(info) is not { Success: true } s) return null;
        int w = int.Parse(s.Groups[1].Value), h = int.Parse(s.Groups[2].Value);
        if (TurnLine().Match(info) is { Success: true } t && Math.Abs(D(t.Groups[1].Value)) is > 45 and < 135) (w, h) = (h, w); // vom Handy: hochkant gespeichert als gedrehtes Querformat
        return new(file, int.Parse(l.Groups[1].Value) * 3600 + int.Parse(l.Groups[2].Value) * 60 + D(l.Groups[3].Value), w, h,
            FpsLine().Match(info) is { Success: true } f ? D(f.Groups[1].Value) : 30, info.Contains("Audio:"));
    }

    /// <summary>Filter für gleichmäßig viele Bilder, mindestens 29 je Sekunde: auch wo eines lange steht, gibt es dann an jeder Stelle eines.</summary>
    internal string Steady => $"fps={Ffmpeg.N(Math.Max(Fps, 0.5) * Math.Ceiling(29 / Math.Max(Fps, 0.5)))},";

    /// <summary>Ein Stück des Bildes: Angaben zur Quelle und Anfang der Filterkette. Beginnt mit dem, was dort zu sehen ist; FFmpegs eigenes „-ss“ nähme erst das nächste Bild.</summary>
    internal (string[] Source, string Filter) Piece(double from, double length) =>
        (["-noaccurate_seek", "-ss", Ffmpeg.N(from), "-i", File], $"{Steady}tpad=stop=-1:stop_mode=clone,trim=start=0:end={Ffmpeg.N(length)},");

    private bool Whole(Export e) => e.From <= 0.001 && e.To >= Length - 0.001;

    /// <summary>In die Datei schreiben; ungekürzt und als MP4 ist es eine einfache Kopie.</summary>
    /// <param name="replace">false: ist der Name inzwischen vergeben, bekommt das Video „ (2)“.</param>
    /// <returns>Wo es wirklich liegt.</returns>
    public async Task<string> Save(string to, Export e, Action<double>? progress = null, CancellationToken stop = default, bool replace = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        var part = Path.Combine(Path.GetDirectoryName(to)!, "." + Guid.NewGuid().ToString("N")[..8] + (e.Gif ? ".gif" : ".mp4"));
        var length = Math.Max(0.05, e.To - e.From);
        try
        {
            var veil = Veil.Chain(e.Veils, this, e.From, e.From + length);
            if (!e.Gif && Whole(e) && veil.Length == 0 && Path.GetExtension(File).Equals(".mp4", StringComparison.OrdinalIgnoreCase)) await Copy(part, progress, stop);
            else
            {
                // Läuft der Ton länger als das Bild, bleibt dessen letztes stehen: auch das muss dann noch verpixelt werden
                var whole = Whole(e) && !e.Gif && veil.Length == 0;
                var (source, piece) = whole ? (["-i", File], "") : Piece(e.From, length);
                veil = piece + veil;
                string[] cut = ["-y", .. source], sound = whole ? [] : ["-ss", Ffmpeg.N(e.From), "-t", Ffmpeg.N(length), "-i", File];
                void Tell(double s) => progress?.Invoke(Math.Clamp(s / length, 0, 1));
                if (e.Gif) await Gif(cut, veil, e, part, Tell, stop);
                else
                {
                    // Der Encoder der Grafikkarte kann nicht jede Größe und ist manchmal gerade vergeben: dann rechnet der Prozessor
                    Task Mp4(string? hardware) => Ffmpeg.Run([.. cut, .. sound, "-map", "0:v:0", "-map", whole ? "0:a:0?" : "1:a:0?", "-vf", veil + "crop=trunc(iw/2)*2:trunc(ih/2)*2", "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(hardware, e.Quality), "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", part], Tell, stop);
                    var card = Recorder.Fits(Width, Height) ? await Ffmpeg.Hardware() : null;
                    try
                    {
                        await Mp4(card);
                    }
                    catch (InvalidOperationException x) when (card != null)
                    {
                        App.Log(x);
                        await Mp4(null);
                    }
                }
            }
            stop.ThrowIfCancellationRequested();
            while (true)
                try
                {
                    System.IO.File.Move(part, to, replace);
                    return to;
                }
                catch (IOException) when (!replace && System.IO.File.Exists(to))
                {
                    to = Output.ImageFiles.Free(to); // ein zweites Video war schneller
                }
        }
        finally
        {
            System.IO.File.Delete(part);
        }
    }

    /// <summary>In zwei Durchgängen: in einem hielte FFmpeg alle Bilder im Speicher, bis die Farben feststehen.</summary>
    private static async Task Gif(string[] cut, string veil, Export e, string to, Action<double> tell, CancellationToken stop)
    {
        var colors = Path.Combine(Path.GetTempPath(), "gimboshot-" + Guid.NewGuid().ToString("N") + ".png");
        var shape = veil + $"fps={e.GifFps},scale='min({e.GifWidth},iw)':-1:flags=lanczos";
        try
        {
            await Ffmpeg.Run([.. cut, "-an", "-vf", shape + ",palettegen=stats_mode=full", "-frames:v", "1", "-update", "1", colors], stop: stop);
            await Ffmpeg.Run([.. cut, "-i", colors, "-an", "-filter_complex", $"[0:v]{shape}[v];[v][1:v]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle", to], tell, stop);
        }
        finally
        {
            System.IO.File.Delete(colors);
        }
    }

    private async Task Copy(string to, Action<double>? progress, CancellationToken stop)
    {
        await using var from = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, true);
        await using var into = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, true);
        var part = new byte[1 << 22];
        long done = 0, all = Math.Max(1, from.Length);
        while (await from.ReadAsync(part, stop).ConfigureAwait(false) is > 0 and var n)
        {
            await into.WriteAsync(part.AsMemory(0, n), stop).ConfigureAwait(false);
            progress?.Invoke((double)(done += n) / all);
        }
    }

    public static string Time(double s) => TimeSpan.FromSeconds(Math.Max(0, s)) is var t && t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
}
