using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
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
    // Nur aus der Zeile des Bildes: in einem Titel könnte auch „240 fps“ stehen
    [GeneratedRegex(@"Stream #.*Video:.*?([\d.]+) fps")] private static partial Regex FpsLine();
    [GeneratedRegex(@"Stream #.*Video:.*?([\d.]+)(k?) tbr")] private static partial Regex PeakLine();
    [GeneratedRegex(@"Stream #.*Audio:")] private static partial Regex SoundLine();
    [GeneratedRegex(@"Input #0, matroska.*\s+(?:.*\n)*?\s*Duration: [\d:.]+, start: (\d+\.\d+)")] private static partial Regex LateLine();
    [GeneratedRegex(@" pts_time:(-?[\d.]+(?:e-?\d+)?)")] private static partial Regex StartLine();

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
        else if (LateLine().Match(info) is { Success: true } late && double.Parse(late.Groups[1].Value, CultureInfo.InvariantCulture) > 0.1)
        {
            // Beginnt eine MKV-Datei nicht bei 0, steht als Länge manchmal das Ende da
            var length = 0.0;
            await Ffmpeg.Run(["-i", file, "-map", "0:v:0", "-map", "0:a:0?", "-c", "copy", "-f", "null", "-"], s => length = s);
            if (length > 0) info = LengthLine().Replace(info, "Duration: " + TimeSpan.FromSeconds(length).ToString(@"hh\:mm\:ss\.ff", CultureInfo.InvariantCulture), 1);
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
            FpsLine().Match(info) is { Success: true } f ? D(f.Groups[1].Value) : 30, SoundLine().IsMatch(info))
        {
            // MKV und WebM nennen hier oft nur den Durchschnitt: dann lieber vom Schnellsten ausgehen
            Peak = info.Contains("Input #0, matroska") ? 60 : PeakLine().Match(info) is { Success: true } p ? D(p.Groups[1].Value) * (p.Groups[2].Length > 0 ? 1000 : 1) : 0,
        };
    }

    /// <summary>So dicht folgen die Bilder an den schnellsten Stellen; bei wechselnder Bildrate mehr als der Durchschnitt <see cref="Fps"/>.</summary>
    internal double Peak { get; init; }

    private static readonly ConditionalWeakTable<Film, ConcurrentDictionary<string, double>> Starts = [];

    /// <summary>Wann das Bild beginnt, das an dieser Stelle zu sehen ist: bei wechselnder Bildrate vielleicht Sekunden vorher.</summary>
    internal async Task<double> Shown(double at, CancellationToken stop = default)
    {
        if (at <= 0.001) return at;
        var known = Starts.GetOrCreateValue(this);
        var key = Ffmpeg.N(at);
        if (known.TryGetValue(key, out var start)) return start;
        using var p = Ffmpeg.Launch(Ffmpeg.Start(await Ffmpeg.Ready().ConfigureAwait(false), ["-hide_banner", "-nostdin", "-noaccurate_seek", "-ss", key, "-i", File, "-map", "0:v:0", "-vf", "showinfo=checksum=0,trim=end=0.01", "-f", "null", "-"]));
        _ = p.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var last = double.NegativeInfinity;
        try
        {
            while (await p.StandardError.ReadLineAsync(stop).ConfigureAwait(false) is { } line)
                if (StartLine().Match(line) is { Success: true } m && double.Parse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture) is <= 0.001 and var t) last = Math.Max(last, t);
            await p.WaitForExitAsync(stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Ffmpeg.Kill(p);
            throw;
        }
        if (p.ExitCode != 0) throw new InvalidOperationException(L.T("Das Video lässt sich an dieser Stelle nicht lesen.", "The video can't be read at this position.")); // sonst bliebe vielleicht etwas lesbar
        return known[key] = double.IsInfinity(last) ? at : at + last; // davor kein Bild: der Ton beginnt früher
    }

    /// <summary>Ein Stück des Bildes, schon verpixelt: Angaben zur Quelle und Filterkette. Beginnt mit dem, was dort zu sehen ist; FFmpegs eigenes „-ss“ nähme erst das nächste Bild.</summary>
    internal async Task<(string[] Source, string Filter)> Piece(double from, double length, IEnumerable<Veil>? veils, CancellationToken stop = default)
    {
        // Das Verpixeln zuerst, auf die ursprünglichen Bilder: ob eines dran ist, entscheidet sich so für seine ganze Dauer
        var filter = Veil.Chain(await Veil.Fit(veils, this, stop).ConfigureAwait(false), this, from, from + length);
        var end = Ffmpeg.N(length);
        if (Fps < 14.5)
        {
            // So wenige Bilder, dass Anfang und Ende nur grob träfen: gleichmäßig auffüllen, dicht genug für die schnellsten Stellen
            var rate = Math.Max(Fps, 0.5);
            if (Peak > rate * 1.1) rate = Math.Min(Peak, 60);
            filter += $"fps={Ffmpeg.N(rate * Math.Ceiling(29 / rate))},tpad=stop=-1:stop_mode=clone,trim=start=0:end={end},";
        }
        else
        {
            // Alle Bilder behalten ihre Zeit; das erste rückt auf den Anfang, das letzte bleibt bis zum Ende stehen
            var first = Ffmpeg.N(await Shown(from, stop).ConfigureAwait(false) - from - 0.002);
            filter += $"trim=end={end},tpad=stop=-1:stop_mode=clone,trim=end={end},select='gte(t,{first})*(isnan(prev_selected_t)+gt(t,0))',setpts='max(PTS,0)',";
        }
        return (["-noaccurate_seek", "-ss", Ffmpeg.N(from), "-i", File], filter);
    }

    /// <summary>Der Ton dazu. Am Anfang ohne „-ss“: das spränge zum ersten Bild, und beginnt das erst nach dem Ton, fehlte der bis dahin.</summary>
    internal (string[] Source, string Filter) Sound(double from, double length) => from < 30
        ? (["-i", File], $"atrim=start={Ffmpeg.N(from)}:end={Ffmpeg.N(from + length)},asetpts=PTS-{Ffmpeg.N(from)}/TB")
        : (["-ss", Ffmpeg.N(from), "-t", Ffmpeg.N(length), "-i", File], "anull");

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
            var veiled = Veil.Chain(await Veil.Fit(e.Veils, this, stop), this, e.From, e.From + length).Length > 0;
            if (!e.Gif && Whole(e) && !veiled && Path.GetExtension(File).Equals(".mp4", StringComparison.OrdinalIgnoreCase)) await Copy(part, progress, stop);
            else
            {
                var whole = Whole(e) && !e.Gif && !veiled;
                var (source, filter) = whole ? (["-i", File], "") : await Piece(e.From, length, e.Veils, stop);
                var (heard, trim) = Sound(e.From, length);
                string[] cut = ["-y", .. source], sound = whole || !HasSound ? ["-map", "0:v:0", "-map", "0:a:0?"] : [.. heard, "-map", "0:v:0", "-map", "1:a:0", "-af", trim];
                // Feiner Takt: sonst rundete der Encoder auf die durchschnittliche Bildrate, und in schnellen Stellen fielen Bilder weg
                string[] beat = whole ? [] : ["-enc_time_base:v", "1:90000"];
                void Tell(double s) => progress?.Invoke(Math.Clamp(s / length, 0, 1));
                if (e.Gif) await Gif(cut, filter, e, part, Tell, stop);
                else
                {
                    // Der Encoder der Grafikkarte kann nicht jede Größe und ist manchmal gerade vergeben: dann rechnet der Prozessor
                    Task Mp4(string? hardware) => Ffmpeg.Run([.. cut, .. sound, .. beat, "-vf", filter + "crop=trunc(iw/2)*2:trunc(ih/2)*2", "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(hardware, e.Quality), "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", part], Tell, stop);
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
