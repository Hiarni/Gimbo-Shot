using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GimboShot.Video;

/// <summary>Wie ein Video weitergegeben wird.</summary>
public sealed record Export(bool Gif, double From, double To, string Quality, int GifWidth = 960, int GifFps = 15, IReadOnlyList<Veil>? Veils = null, IReadOnlyList<Cut>? Cuts = null, Zoom? Zoom = null);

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
    [GeneratedRegex(@"#tb 0: (\d+)/(\d+)")] private static partial Regex TickLine();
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
            FpsLine().Match(info) is { Success: true } f ? D(f.Groups[1].Value) : 30, SoundLine().IsMatch(info));
    }

    /// <summary>Schon gelesen: der Beginn aller Bilder von „Low“ bis „High“, zu bekommen mit einem Sprung nach „Seek“.</summary>
    private sealed record Span(double Low, double High, double Seek, double[] Starts);

    private static readonly ConditionalWeakTable<Film, ConcurrentBag<Span>> Known = [];

    /// <summary>Wann das Bild beginnt, das an dieser Stelle zu sehen ist (bei wechselnder Bildrate vielleicht Sekunden vorher), und wohin FFmpeg springen muss, um es zu bekommen.</summary>
    internal async Task<(double Start, double Seek)> Shown(double at, CancellationToken stop = default)
    {
        at = Math.Max(0, Math.Round(at, 3));
        var known = Known.GetOrCreateValue(this);
        // FFmpeg springt nach der Zeit des Dekodierens. Das nächste Schlüsselbild kann davor liegen und doch erst nach der Stelle zu sehen sein: dann weiter vorn ansetzen
        for (var back = 0.0; known.FirstOrDefault(k => k.Low <= at && at <= k.High) == null; back = back * 2 + 1)
        {
            var seek = Math.Max(0, Math.Round(at - back, 3));
            var starts = await Read(seek, at + 1, stop).ConfigureAwait(false); // etwas weiter: beim Ziehen am Filmstreifen kommt gleich die nächste Stelle
            if (starts.Any(x => x <= at + 0.001)) known.Add(new(Math.Min(at, starts.Min()), at + 1, seek, starts));
            else if (seek <= 0) known.Add(new(0, at, 0, [])); // davor kein Bild: der Ton beginnt früher
        }
        var had = known.First(k => k.Low <= at && at <= k.High);
        return (had.Starts.Where(x => x <= at + 0.001).DefaultIfEmpty(at).Max(), had.Seek);
    }

    private async Task<double[]> Read(double seek, double to, CancellationToken stop)
    {
        using var p = Ffmpeg.Launch(Ffmpeg.Start(await Ffmpeg.Ready().ConfigureAwait(false), ["-hide_banner", "-nostdin", "-noaccurate_seek", "-ss", Ffmpeg.N(seek), "-i", File, "-map", "0:v:0", "-vf", $"showinfo=checksum=0,trim=end={Ffmpeg.N(to - seek + 0.01)}", "-f", "null", "-"]));
        _ = p.StandardOutput.ReadToEndAsync(CancellationToken.None);
        List<double> starts = [];
        try
        {
            while (await p.StandardError.ReadLineAsync(stop).ConfigureAwait(false) is { } line)
                if (StartLine().Match(line) is { Success: true } m) starts.Add(seek + double.Parse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture));
            await p.WaitForExitAsync(stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Ffmpeg.Kill(p);
            throw;
        }
        if (p.ExitCode != 0) throw new InvalidOperationException(L.T("Das Video lässt sich an dieser Stelle nicht lesen.", "The video can't be read at this position.")); // sonst bliebe vielleicht etwas lesbar
        return [.. starts];
    }

    private static string N(double d) => d.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>Das Bild, das an dieser Stelle zu sehen ist, mit allem Verpixelten.</summary>
    internal async Task<BitmapSource> Frame(double at, int width = 0, IEnumerable<Veil>? veils = null, CancellationToken stop = default)
    {
        var fit = await Veil.Fit(veils, this, stop).ConfigureAwait(false);
        var (start, seek) = await Shown(at, stop).ConfigureAwait(false);
        return await Ffmpeg.Frame(File, seek, width, stop, $"select='gte(t,{N(start - seek - 0.002)})'," + Veil.Chain(fit, this, start, Math.Max(Length, at), seek) + "setpts=0,").ConfigureAwait(false); // Zeit 0: FFmpeg ließe ein Bild vor dem Sprung sonst manchmal aus
    }

    /// <summary>So viele Bilder je Sekunde, dass in diesem Stück keines wegfällt. Gemessen, denn FFmpegs Angabe ist bei wechselnder Bildrate nur ein Durchschnitt oder gilt für den Anfang.</summary>
    private async Task<double> Pace(double seek, double from, double to, CancellationToken stop)
    {
        var own = Math.Max(Fps, 0.5);
        seek = Math.Min(seek, from); // die gemerkte Sprungstelle kann weit hinter dem Schnitt liegen
        // Nur die Pakete, ohne sie zu dekodieren: „Spur, dts, pts, Dauer, Größe, Prüfsumme“
        string text;
        try { text = Encoding.ASCII.GetString(await Ffmpeg.Pipe(["-noaccurate_seek", "-ss", Ffmpeg.N(seek), "-i", File, "-map", "0:v:0", "-c", "copy", "-copyinkf", "-t", Ffmpeg.N(to - seek + 0.5), "-f", "framecrc", "pipe:1"], default, stop).ConfigureAwait(false)); }
        catch (InvalidOperationException e)
        {
            App.Log(e); // am Messen soll das Speichern nicht scheitern
            return Math.Max(own, 30);
        }
        var tick = TickLine().Match(text) is { Success: true } m ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) / double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        double[] at = [.. text.Split('\n').Where(l => l.StartsWith("0,")).Select(l => l.Split(',')[2].Trim()).Where(t => long.TryParse(t, out _)).Select(t => seek + long.Parse(t) * tick).Where(t => t >= from - 0.2 && t <= to + 0.2).Order()];
        double[] gaps = [.. at.Zip(at.Skip(1), (a, b) => b - a).Where(g => g > 0.004)];
        if (gaps.Length == 0) return own;
        var need = 1 / (gaps.Min() + 0.0011); // MKV rundet auf Millisekunden
        return new[] { own, 24, 25, 30, 50, 60 }.Where(r => r >= need).DefaultIfEmpty(Math.Max(own, 60)).Min();
    }

    /// <summary>Ein Stück des Bildes, schon verpixelt: Angaben zur Quelle und Filterkette. Beginnt mit dem, was dort zu sehen ist; FFmpegs eigenes „-ss“ nähme erst das nächste Bild.</summary>
    /// <param name="rate">Bilder je Sekunde, wenn es auf jedes einzelne nicht ankommt.</param>
    /// <returns>„From“: da beginnt es wirklich, höchstens ein Bild früher als gewünscht. Der Ton muss dieselbe Stelle nehmen.</returns>
    internal async Task<(string[] Source, string Filter, double From)> Piece(double from, double length, IEnumerable<Veil>? veils, CancellationToken stop = default, double? rate = null, Zoom? zoom = null)
    {
        var fit = await Veil.Fit(veils, this, stop).ConfigureAwait(false);
        var (first, seek) = await Shown(from, stop).ConfigureAwait(false);
        // Gleichmäßiger Takt: es fällt kein Bild weg, und auch ein stehendes reicht genau bis zum Schnitt
        var beat = rate ?? await Pace(seek, from, from + length, stop).ConfigureAwait(false);
        if (beat < 14.5) beat *= Math.Ceiling(29 / beat);
        // Er beginnt mit dem Bild, das hier steht, sonst lägen alle auf der Kippe zwischen zwei Plätzen
        var skip = Math.Max(0, Math.Floor((from - first) * beat + 0.02)) / beat; // so lange steht es am Schnitt schon
        // Erst den Vorlauf weg, dann verpixeln, und zwar die ursprünglichen Bilder: ob eines dran ist, entscheidet sich so für seine ganze Dauer
        var filter = $"select='gte(t,{N(first - seek - 0.002)})',{Veil.Chain(fit, this, first, from + length, seek)}setpts='PTS-{N(first - seek)}/TB',fps={N(beat)},tpad=stop=-1:stop_mode=clone,trim=start={N(Math.Max(0, skip - 0.5 / beat))}:end={N(skip + length)},setpts='PTS-{N(skip)}/TB'," + zoom?.Chain(first + skip, first + skip + length, beat);
        return (["-noaccurate_seek", "-ss", Ffmpeg.N(seek), "-i", File], filter, first + skip);
    }

    /// <summary>Der Ton dazu. Am Anfang ohne „-ss“: das spränge zum ersten Bild, und beginnt das erst nach dem Ton, fehlte der bis dahin.</summary>
    internal (string[] Source, string Filter) Sound(double from, double length) => from < 30
        ? (["-i", File], $"atrim=start={Ffmpeg.N(from)}:end={Ffmpeg.N(from + length)},asetpts=PTS-{Ffmpeg.N(from)}/TB")
        : (["-ss", Ffmpeg.N(from), "-t", Ffmpeg.N(length), "-i", File], "anull");

    /// <summary>Mehrere Stücke hintereinander: Angaben zu den Quellen, ihre Zahl und der Filter, der mit „;“ endet und [v] und [a] liefert.</summary>
    internal async Task<(string[] Source, int Count, string Graph, double[] Starts)> Joined(IReadOnlyList<(double From, double To)> pieces, IEnumerable<Veil>? veils, Zoom? zoom, bool picture, bool sound, CancellationToken stop = default, double? rate = null)
    {
        List<string> source = [];
        List<double> starts = [];
        StringBuilder graph = new(), ends = new();
        var n = 0;
        for (var k = 0; k < pieces.Count; k++)
        {
            var (from, length) = (pieces[k].From, Math.Max(0.04, pieces[k].To - pieces[k].From));
            if (picture)
            {
                var p = await Piece(from, length, veils, stop, rate, zoom).ConfigureAwait(false);
                source.AddRange(p.Source);
                graph.Append($"[{n++}:v:0]{p.Filter.Replace("[veil", $"[p{k}veil")}setsar=1[v{k}];"); // Namen dürfen sich nicht wiederholen, sonst deckte die Verpixelung eines Stücks ein anderes
                ends.Append($"[v{k}]");
                from = p.From;
            }
            starts.Add(from);
            if (!sound) continue;
            var (heard, trim) = Sound(from, length);
            source.AddRange(heard);
            // Über Stille gelegt: endet der Ton früher, rückte sonst alles dahinter vor, und ohne ein einziges Tonbild bräche FFmpeg ab
            graph.Append($"[{n++}:a:0]{trim}[t{k}];anullsrc=r=48000:cl=stereo,atrim=end={N(length)}[s{k}];[s{k}][t{k}]amix=inputs=2:duration=first:normalize=0[a{k}];");
            ends.Append($"[a{k}]");
        }
        graph.Append($"{ends}concat=n={pieces.Count}:v={(picture ? 1 : 0)}:a={(sound ? 1 : 0)}{(picture ? "[v]" : "")}{(sound ? "[a]" : "")};");
        return ([.. source], n, graph.ToString(), [.. starts]);
    }

    private bool Whole(Export e) => e.From <= 0.001 && e.To >= Length - 0.001;

    /// <summary>In die Datei schreiben; ungekürzt und als MP4 ist es eine einfache Kopie.</summary>
    /// <param name="replace">false: ist der Name inzwischen vergeben, bekommt das Video „ (2)“.</param>
    /// <returns>Wo es wirklich liegt.</returns>
    public async Task<string> Save(string to, Export e, Action<double>? progress = null, CancellationToken stop = default, bool replace = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        var part = Path.Combine(Path.GetDirectoryName(to)!, "." + Guid.NewGuid().ToString("N")[..8] + (e.Gif ? ".gif" : ".mp4"));
        var pieces = Cut.Kept(e.From, e.To, e.Cuts);
        if (pieces.Count == 0) throw new InvalidOperationException(L.T("Es ist alles ausgeschnitten, vom Video bliebe nichts übrig.", "Everything is cut out, nothing of the video would be left."));
        if (pieces.Count == 1) e = e with { From = pieces[0].From, To = pieces[0].To };
        var length = Math.Max(0.05, pieces.Sum(p => p.To - p.From));
        List<string> scripts = [];
        void Tell(double s) => progress?.Invoke(Math.Clamp(s / length, 0, 1));
        try
        {
            if (pieces.Count > 1)
            {
                var (from, count, graph, _) = await Joined(pieces, e.Veils, e.Zoom, true, HasSound && !e.Gif, stop);
                if (e.Gif) await Gif(["-y", .. from], graph + "[v]", count, e, part, Tell, scripts, stop);
                else await Encode(["-y", .. from, .. Ffmpeg.Graph("filter_complex", graph + "[v]" + Even + "[o]", scripts), "-map", "[o]", .. HasSound ? new[] { "-map", "[a]" } : []]);
                goto done;
            }
            var zoomed = e.Zoom?.Within(e.From, e.To) == true;
            var veiled = Veil.Chain(await Veil.Fit(e.Veils, this, stop), this, e.From, e.From + length, 0).Length > 0;
            if (!e.Gif && Whole(e) && !veiled && !zoomed && Path.GetExtension(File).Equals(".mp4", StringComparison.OrdinalIgnoreCase)) await Copy(part, progress, stop);
            else
            {
                var whole = Whole(e) && !e.Gif && !veiled && !zoomed;
                var (source, filter, from) = whole ? (["-i", File], "", 0) : await Piece(e.From, length, e.Veils, stop, zoom: e.Zoom);
                var (heard, trim) = Sound(from, length);
                string[] cut = ["-y", .. source], sound = whole || !HasSound ? ["-map", "0:v:0", "-map", "0:a:0?"] : [.. heard, "-map", "0:v:0", "-map", "1:a:0", "-af", trim];
                if (e.Gif) await Gif(cut, "[0:v:0]" + filter, 1, e, part, Tell, scripts, stop);
                else await Encode([.. cut, .. sound, .. Ffmpeg.Graph("vf", filter + Even, scripts)], !whole);
            }
        done:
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
            foreach (var s in scripts) System.IO.File.Delete(s);
        }

        // Der Encoder der Grafikkarte kann nicht jede Größe und ist manchmal gerade vergeben: dann rechnet der Prozessor
        async Task Encode(string[] made, bool fine = true)
        {
            // Feiner Takt: sonst rundete der Encoder auf die durchschnittliche Bildrate, und in schnellen Stellen fielen Bilder weg
            string[] beat = fine ? ["-enc_time_base:v", "1:90000"] : [];
            Task Mp4(string? hardware) => Ffmpeg.Run([.. made, .. beat, "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(hardware, e.Quality), "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", part], Tell, stop);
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

    private const string Even = "crop=trunc(iw/2)*2:trunc(ih/2)*2";

    /// <summary>In zwei Durchgängen: in einem hielte FFmpeg alle Bilder im Speicher, bis die Farben feststehen.</summary>
    private static async Task Gif(string[] cut, string made, int inputs, Export e, string to, Action<double> tell, List<string> scripts, CancellationToken stop)
    {
        var colors = Path.Combine(Path.GetTempPath(), "gimboshot-" + Guid.NewGuid().ToString("N") + ".png");
        var shape = made + $"fps={e.GifFps},scale='min({e.GifWidth},iw)':-1:flags=lanczos";
        try
        {
            await Ffmpeg.Run([.. cut, "-an", .. Ffmpeg.Graph("filter_complex", shape + ",palettegen=stats_mode=full[o]", scripts), "-map", "[o]", "-frames:v", "1", "-update", "1", colors], stop: stop);
            await Ffmpeg.Run([.. cut, "-i", colors, "-an", .. Ffmpeg.Graph("filter_complex", $"{shape}[x];[x][{inputs}:v]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle[o]", scripts), "-map", "[o]", to], tell, stop);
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
