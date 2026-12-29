using System.Diagnostics;
using System.Windows;
using GimboShot.Capture;

namespace GimboShot.Video;

/// <summary>Was und wie aufgenommen wird.</summary>
public sealed record Take(Int32Rect Area, int Fps, string Quality, bool Cursor, bool PcSound, bool Microphone);

/// <summary>
/// Nimmt einen Teil des Bildschirms auf. Jede Pause beginnt ein neues Stück, am Ende werden sie ohne neues Rechnen verbunden.
/// Die Stücke sind MKV: auch nach einem Absturz oder Stromausfall lassen sie sich noch abspielen.
/// </summary>
public sealed class Recorder(Take take, string dir) : IAsyncDisposable
{
    private readonly List<string> _parts = [];
    private readonly Stopwatch _time = new();
    private Process? _process;
    private Sound? _sound;
    private Task<string>? _errors;
    private Task _reading = Task.CompletedTask;
    private volatile bool _frames;
    private double _before, _reached; // fertige Stücke; wie weit FFmpeg beim ersten Lebenszeichen schon war, dann laufend
    private int _step; // 0 alles über die Grafikkarte, 1 der Prozessor rechnet, 2 auch die alte Aufnahme
    private bool _ending;
    private double _length;

    /// <summary>Kennzeichen im Dateinamen: ohne Grafikkarte gerechnet.</summary>
    internal const string Soft = "-cpu";

    public static string Root => Path.Combine(Ffmpeg.LocalDir, "Aufnahme");

    public TimeSpan Time => _time.Elapsed + TimeSpan.FromSeconds(_before);
    public bool Running => _time.IsRunning;
    public string? Missing { get; private set; }

    /// <summary>FFmpeg hat von selbst aufgehört (Platte voll, Bildschirm abgesteckt).</summary>
    public event Action<string>? Broken;

    /// <summary>Encoder brauchen gerade Seiten.</summary>
    public static Int32Rect Even(Int32Rect r) => new(r.X, r.Y, Math.Max(2, r.Width & ~1), Math.Max(2, r.Height & ~1));

    /// <summary>Kleiner oder größer kann H.264 auf vielen Grafikkarten nicht.</summary>
    internal static bool Fits(int width, int height) => width is >= 256 and <= 4096 && height is >= 128 and <= 4096;

    /// <param name="white">Helligkeit des Weiß bei eingeschaltetem HDR, sonst 0.</param>
    internal static string Source(Take t, bool plain, double white = 0)
    {
        var r = t.Area;
        var mid = new Native.POINT { X = r.X + r.Width / 2, Y = r.Y + r.Height / 2 };
        var m = Grab.MonitorAt(mid.X, mid.Y);
        // Über zwei Bildschirme hinweg kann es nur der alte Weg
        if (plain || !Grab.Intersect(m, r).Equals(r)) return "";
        return $"gfxcapture=hmonitor={(ulong)Native.MonitorFromPoint(mid, 2)}:capture_cursor={(t.Cursor ? 1 : 0)}:display_border=0:max_framerate={t.Fps}"
            + $":crop_left={r.X - m.X}:crop_top={r.Y - m.Y}:crop_right={m.X + m.Width - r.X - r.Width}:crop_bottom={m.Y + m.Height - r.Y - r.Height}" + (white > 0 ? ":output_fmt=16bit,hwdownload,format=rgbaf16le," + Hdr.Filter(white) : ",hwdownload,format=bgra");
    }

    private static double White(Int32Rect r) => Hdr.Screens().FirstOrDefault(s => Grab.Intersect(s.Rect, r).Equals(r))?.White ?? 0;

    internal static List<string> Arguments(Take t, bool plain, string? hardware, string? pipe, string file)
    {
        List<string> a = ["-hide_banner", "-loglevel", "error", "-y", "-progress", "pipe:1", "-stats_period", "0.2"];
        var r = t.Area;
        a.AddRange(Source(t, plain, plain ? 0 : White(t.Area)) is { Length: > 0 } s
            ? ["-probesize", "32", "-analyzeduration", "0", "-f", "lavfi", "-i", s]
            : ["-probesize", "32", "-analyzeduration", "0", "-f", "gdigrab", "-framerate", $"{t.Fps}", "-draw_mouse", t.Cursor ? "1" : "0", "-offset_x", $"{r.X}", "-offset_y", $"{r.Y}", "-video_size", $"{r.Width}x{r.Height}", "-i", "desktop"]);
        if (pipe != null) a.AddRange(["-probesize", "32", "-analyzeduration", "0", "-f", "f32le", "-ar", $"{Sound.Rate}", "-ac", "2", "-i", @"\\.\pipe\" + pipe, "-map", "0:v", "-map", "1:a", "-c:a", "aac", "-b:a", "160k"]);
        a.AddRange(["-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p", "-fps_mode", "cfr", "-r", $"{t.Fps}", .. Ffmpeg.Encoder(hardware, t.Quality), "-g", $"{t.Fps * 2}", "-f", "matroska", file]);
        return a;
    }

    /// <summary>Kehrt zurück, sobald die ersten Bilder da sind.</summary>
    public async Task Start()
    {
        var exe = await Ffmpeg.Ready();
        var hardware = await Ffmpeg.Hardware();
        Directory.CreateDirectory(dir);
        if (_step == 0 && (hardware == null || !Fits(take.Area.Width, take.Area.Height))) _step = 1;
        for (; ; _step++)
        {
            var file = Path.Combine(dir, $"{_parts.Count + 1:D3}{(_step == 0 ? "" : Soft)}.mkv");
            _frames = false;
            _reached = 0;
            _ending = false;
            _sound = take.PcSound || take.Microphone ? new Sound(take.PcSound, take.Microphone) : null;
            Missing = _sound?.Missing;
            var p = _process = Ffmpeg.Launch(Ffmpeg.Start(exe, Arguments(take, _step == 2, _step == 0 ? hardware : null, _sound?.Pipe, file)))!;
            _sound?.Begin();
            _errors = p.StandardError.ReadToEndAsync();
            _reading = Watch(p);
            var wait = Stopwatch.StartNew();
            while (!_frames && !p.HasExited && wait.Elapsed < TimeSpan.FromSeconds(8)) await Task.Delay(20);
            if (_frames)
            {
                _parts.Add(file);
                _length = _before;
                _before += _reached;
                _time.Restart();
                return;
            }
            _ending = true;
            Ffmpeg.Kill(p);
            _sound?.Dispose();
            var why = Ffmpeg.Last(await _errors);
            p.Dispose();
            _process = null;
            File.Delete(file);
            if (_step == 2) throw new InvalidOperationException(why);
            App.Log(why);
        }
    }

    private async Task Watch(Process p)
    {
        var pictures = false; // der Ton allein zählt nicht
        while (await p.StandardOutput.ReadLineAsync() is { } line)
            if (line.StartsWith("frame=")) pictures = int.TryParse(line.AsSpan(6), out var n) && n > 0;
            else if (pictures && Ffmpeg.Seconds(line) is { } s)
            {
                _reached = s;
                _frames = true;
            }
        await p.WaitForExitAsync();
        if (_ending || !_frames) return;
        _time.Stop();
        Broken?.Invoke(Ffmpeg.Last(await _errors!));
    }

    public async Task Pause()
    {
        _time.Stop();
        if (_process is not { } p) return;
        if (_sound != null) await Task.Delay(350); // der Ton ist noch unterwegs, sonst fehlte das letzte Stück
        _ending = true;
        try
        {
            await p.StandardInput.WriteAsync('q');
            await p.StandardInput.FlushAsync();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { } // schon zu Ende
        try
        {
            await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        }
        catch (TimeoutException)
        {
            Ffmpeg.Kill(p); // MKV: bis hierher ist trotzdem alles da
        }
        _sound?.Dispose();
        _sound = null;
        await _reading;
        _before = _length + _reached; // jetzt genau
        _time.Reset();
        p.Dispose();
        _process = null;
    }

    /// <summary>Aufhören und alles zu einer MP4-Datei verbinden.</summary>
    public async Task<string> Finish()
    {
        await Pause();
        return await Join(dir);
    }

    /// <summary>Stücke eines Ordners verbinden, auch die einer unterbrochenen Aufnahme.</summary>
    public static async Task<string> Join(string dir)
    {
        var parts = Directory.GetFiles(dir, "*.mkv").Where(f => new FileInfo(f).Length > 0).Order().ToList();
        if (parts.Count == 0) throw new InvalidOperationException(L.T("Es ist kein einziges Bild angekommen.", "Not a single image arrived."));
        var list = Path.Combine(dir, "stuecke.txt");
        File.WriteAllLines(list, parts.Select(p => $"file '{Path.GetFileName(p)}'"));
        var file = Path.Combine(dir, "video.mp4");
        try
        {
            await Join(parts, list, file);
            return file;
        }
        catch
        {
            try { File.Delete(file); } // auf einer vollen Platte zählt jeder Platz; die Stücke bleiben
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>Steht in dem Ordner noch etwas, das sich retten lässt?</summary>
    internal static bool Holds(string dir)
    {
        try
        {
            return Directory.Exists(dir) && Directory.GetFiles(dir, "*.mkv").Any(f => new FileInfo(f).Length > 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static async Task Join(List<string> parts, string list, string file)
    {
        if (parts.Select(p => p.EndsWith(Soft + ".mkv")).Distinct().Count() > 1)
        {
            // Nach einer Pause wollte die Grafikkarte nicht mehr: verschieden kodierte Stücke lassen sich nicht einfach aneinanderhängen
            var sound = (await Film.Open(parts[0])).HasSound ? 1 : 0;
            await Ffmpeg.Run(["-y", .. parts.SelectMany(p => new[] { "-i", p }), "-filter_complex", string.Concat(parts.Select((_, i) => $"[{i}:v]" + (sound == 1 ? $"[{i}:a]" : ""))) + $"concat=n={parts.Count}:v=1:a={sound}[v]" + (sound == 1 ? "[a]" : ""),
                "-map", "[v]", .. sound == 1 ? new[] { "-map", "[a]", "-c:a", "aac", "-b:a", "160k" } : [], "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(null, App.Settings.VideoQuality), "-movflags", "+faststart", file]);
            return;
        }
        await Ffmpeg.Run(["-y", "-f", "concat", "-safe", "0", "-i", list, "-c", "copy", "-movflags", "+faststart", file]);
    }

    /// <summary>Ordner von Aufnahmen, die ein Absturz unterbrochen hat.</summary>
    public static List<string> Interrupted()
    {
        try
        {
            if (!Directory.Exists(Root)) return [];
            // Leere Reste und nach 30 Tagen auch, was niemand wollte
            foreach (var d in Directory.GetDirectories(Root).Where(d => Directory.GetLastWriteTime(d) < DateTime.Now.AddDays(-30) || Directory.GetFiles(d, "*.mkv").All(f => new FileInfo(f).Length == 0))) Drop(d);
            return Directory.Exists(Root) ? [.. Directory.GetDirectories(Root).Where(d => Directory.GetFiles(d, "*.mkv").Any(f => new FileInfo(f).Length > 0))] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
            return [];
        }
    }

    public static void Drop(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
        }
    }

    public async ValueTask DisposeAsync() => await Pause();
}
