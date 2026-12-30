using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.Wave;

namespace GimboShot.Video;

/// <summary>
/// Spielt ein Video mit dem eingebauten FFmpeg ab. Der Abspieler von WPF braucht den Windows Media Player, den viele PCs nicht mehr haben.
/// </summary>
internal sealed class Player(Film film) : IDisposable
{
    private readonly int _w = Size(film).W, _h = Size(film).H;
    private Process? _video, _audio;
    private WasapiPlayer? _speaker;
    private CancellationTokenSource? _run;
    private WriteableBitmap? _picture;

    /// <summary>Neues Bild an dieser Stelle, auf dem Faden der Oberfläche.</summary>
    public event Action<ImageSource, double>? Shown;
    public event Action? Ended;

    /// <summary>Verpixelte Stellen, so wie sie am Ende im Video sind.</summary>
    public IReadOnlyList<Veil> Veils { get; set; } = [];

    /// <summary>Für Tests: so viele Millisekunden braucht jedes Bild länger.</summary>
    internal int Slow { get; init; }

    private static (int W, int H) Size(Film f)
    {
        var k = Math.Min(1, 1280.0 / Math.Max(f.Width, f.Height * 16.0 / 9));
        return (Math.Max(2, (int)(f.Width * k) & ~1), Math.Max(2, (int)(f.Height * k) & ~1));
    }

    public Task Play(double from, double to) => Play([(from, to)]);

    /// <param name="pieces">Der Reihe nach; dazwischen Ausgeschnittenes fehlt wie später im Video.</param>
    public async Task Play(IReadOnlyList<(double From, double To)> pieces)
    {
        Stop();
        var run = _run = new();
        var exe = await Ffmpeg.Ready();
        if (run.IsCancellationRequested) return;
        var fps = Math.Clamp(film.Fps, 1, 30);
        string[] quiet = ["-hide_banner", "-loglevel", "error", "-nostdin"];
        var (source, _, graph, starts) = await film.Joined(pieces, Veils, null, true, false, rate: fps);
        var (heard, _, sounds, _) = film.HasSound ? await film.Joined([.. pieces.Select((p, i) => (starts[i], starts[i] + p.To - p.From))], null, null, false, true) : default;
        if (run.IsCancellationRequested) return;
        var video = _video = Ffmpeg.Launch(Ffmpeg.Start(exe, [.. quiet, .. source, "-an", .. Ffmpeg.Graph("filter_complex", graph + $"[v]fps={Ffmpeg.N(fps)},scale={_w}:{_h}:out_range=pc,format=bgra[o]", _files), "-map", "[o]", "-f", "rawvideo", "pipe:1"]));
        _ = video.StandardError.ReadToEndAsync();
        _picture ??= new(_w, _h, 96, 96, PixelFormats.Bgr32, null);
        BufferedWaveProvider? sound = null;
        if (film.HasSound)
            try
            {
                _speaker = new WasapiPlayerBuilder().Build();
                sound = new(WaveFormat.CreateIeeeFloatWaveFormat(Sound.Rate, 2), TimeSpan.FromSeconds(3)) { ReadFully = true };
                _speaker.Init(sound);
                var audio = _audio = Ffmpeg.Launch(Ffmpeg.Start(exe, [.. quiet, .. heard, "-vn", .. Ffmpeg.Graph("filter_complex", sounds + "[a]aresample=async=1:first_pts=0[o]", _files), "-map", "[o]", "-ac", "2", "-ar", $"{Sound.Rate}", "-f", "f32le", "pipe:1"]));
                _ = audio.StandardError.ReadToEndAsync();
                _ = Task.Run(() => Feed(audio, sound, run.Token));
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or NotSupportedException)
            {
                App.Log(e); // kein Lautsprecher: stumm
                sound = null;
            }
        try
        {
            var frame = new byte[_w * _h * 4];
            var from0 = video.StandardOutput.BaseStream;
            Stopwatch? clock = null;
            var shown = 0.0;
            for (var n = 0; ; n++)
            {
                if (await from0.ReadAtLeastAsync(frame, frame.Length, false, run.Token) < frame.Length) break;
                if (Slow > 0) await Task.Delay(Slow, run.Token);
                if (run.IsCancellationRequested) return; // inzwischen angehalten oder woanders
                if (clock == null)
                {
                    for (var i = 0; i < 40 && sound is { BufferedBytes: 0 }; i++) await Task.Delay(10, run.Token);
                    if (sound != null) _speaker?.Play();
                    clock = Stopwatch.StartNew();
                }
                var wait = n / fps - clock.Elapsed.TotalSeconds;
                if (wait < -0.15 && clock.Elapsed.TotalSeconds - shown < 0.5) continue; // zu langsam: Bilder auslassen statt dem Ton nachzulaufen, aber nie ganz stehen bleiben
                if (wait > 0.002) await Task.Delay(TimeSpan.FromSeconds(wait), run.Token);
                shown = clock.Elapsed.TotalSeconds;
                _picture.WritePixels(new(0, 0, _w, _h), frame, _w * 4, 0);
                Shown?.Invoke(_picture, Where(n / fps));
            }
            if (run.IsCancellationRequested) return;
            Stop();
            Ended?.Invoke();
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            // angehalten
        }

        // Stelle im ganzen Video
        double Where(double s)
        {
            for (var i = 0; ; i++)
            {
                var length = pieces[i].To - pieces[i].From;
                if (s < length - 0.001 || i == pieces.Count - 1) return starts[i] + s;
                s -= length;
            }
        }
    }

    private readonly List<string> _files = [];

    private static async Task Feed(Process p, BufferedWaveProvider to, CancellationToken stop)
    {
        try
        {
            var part = new byte[Sound.Rate / 10 * 8];
            while (await p.StandardOutput.BaseStream.ReadAtLeastAsync(part, part.Length, false, stop) is > 0 and var n)
            {
                while (to.BufferedDuration.TotalSeconds > 2) await Task.Delay(50, stop);
                to.AddSamples(part, 0, n);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    public void Stop()
    {
        _run?.Cancel();
        _run = null;
        foreach (var p in new[] { _video, _audio })
        {
            if (p == null) continue;
            Ffmpeg.Kill(p);
            p.Dispose();
        }
        _video = _audio = null;
        _speaker?.Dispose();
        _speaker = null;
        foreach (var f in _files)
            try { File.Delete(f); }
            catch (IOException) { } // FFmpeg endet gerade erst
        _files.Clear();
    }

    public void Dispose() => Stop();
}
