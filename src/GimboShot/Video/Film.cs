using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GimboShot.Video;

/// <summary>Wie ein Video weitergegeben wird.</summary>
public sealed record Export(bool Gif, double From, double To, string Quality, int GifWidth = 960, int GifFps = 15);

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
        return Parse(file, info) ?? throw new InvalidOperationException(L.T("Das ist kein Video, das sich lesen lässt.", "This isn't a readable video."));
    }

    internal static Film? Parse(string file, string info)
    {
        static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        if (LengthLine().Match(info) is not { Success: true } l || SizeLine().Match(info) is not { Success: true } s) return null;
        int w = int.Parse(s.Groups[1].Value), h = int.Parse(s.Groups[2].Value);
        if (TurnLine().Match(info) is { Success: true } t && Math.Abs(D(t.Groups[1].Value)) is > 45 and < 135) (w, h) = (h, w); // vom Handy: hochkant gespeichert als gedrehtes Querformat
        return new(file, int.Parse(l.Groups[1].Value) * 3600 + int.Parse(l.Groups[2].Value) * 60 + D(l.Groups[3].Value), w, h,
            FpsLine().Match(info) is { Success: true } f ? D(f.Groups[1].Value) : 30, info.Contains("Audio:"));
    }

    private bool Whole(Export e) => e.From <= 0.001 && e.To >= Length - 0.001;

    /// <summary>In die Datei schreiben; ungekürzt und als MP4 ist es eine einfache Kopie.</summary>
    public async Task Save(string to, Export e, Action<double>? progress = null, CancellationToken stop = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        var part = Path.Combine(Path.GetDirectoryName(to)!, "." + Guid.NewGuid().ToString("N")[..8] + (e.Gif ? ".gif" : ".mp4"));
        var length = Math.Max(0.05, e.To - e.From);
        try
        {
            if (!e.Gif && Whole(e) && Path.GetExtension(File).Equals(".mp4", StringComparison.OrdinalIgnoreCase)) await Task.Run(() => System.IO.File.Copy(File, part), stop);
            else
            {
                string[] cut = ["-y", "-ss", Ffmpeg.N(e.From), "-t", Ffmpeg.N(length), "-i", File];
                await Ffmpeg.Run(e.Gif
                    ? [.. cut, "-an", "-filter_complex", $"[0:v]fps={e.GifFps},scale='min({e.GifWidth},iw)':-1:flags=lanczos,split[a][b];[a]palettegen=stats_mode=full[p];[b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle", part]
                    : [.. cut, "-map", "0:v:0", "-map", "0:a:0?", "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(await Ffmpeg.Hardware(), e.Quality), "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", part],
                    s => progress?.Invoke(Math.Clamp(s / length, 0, 1)), stop);
            }
            System.IO.File.Move(part, to, true);
        }
        finally
        {
            System.IO.File.Delete(part);
        }
    }

    public static string Time(double s) => TimeSpan.FromSeconds(Math.Max(0, s)) is var t && t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
}
