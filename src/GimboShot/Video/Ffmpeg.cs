using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;
using GimboShot.Output;

namespace GimboShot.Video;

/// <summary>Das eingebaute FFmpeg: beim ersten Video entpackt, immer als eigenes Programm gestartet (wie Gimbo Audioman und Converter).</summary>
public static class Ffmpeg
{
    private const string Bundle = "ffmpeg-bundle.zip";

    /// <summary>Große Dateien gehören nicht ins mitwandernde Benutzerprofil.</summary>
    public static string LocalDir => Environment.GetEnvironmentVariable("GIMBO_SHOT_HOME") is { Length: > 0 } home
        ? Path.Combine(home, "lokal")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gimbo Shot");

    internal static readonly SemaphoreSlim One = new(1);
    private static string? _exe, _hardware;
    private static bool _tested;
    private static volatile int _turn;

    /// <summary>Die nachgeladene Fassung ist da, startet aber nicht.</summary>
    internal static bool Refused { get; private set; }

    public static bool Built => typeof(Ffmpeg).Assembly.GetManifestResourceInfo(Bundle) != null;

    /// <summary>Pfad zu ffmpeg.exe; entpackt beim ersten Mal, das dauert einige Sekunden.</summary>
    public static async Task<string> Ready()
    {
        if (_exe != null && File.Exists(_exe)) return _exe;
        await One.WaitAsync().ConfigureAwait(false); // wer im Oberflächen-Thread auf ein WebP wartet, darf das hier nicht aufhalten
        try
        {
            var turn = _turn;
            var exe = await Updated().ConfigureAwait(false) ?? await Task.Run(() =>
            {
                using var s = typeof(Ffmpeg).Assembly.GetManifestResourceStream(Bundle);
                return s != null ? Path.Combine(Unpack(s, Path.Combine(LocalDir, "ffmpeg")), "ffmpeg.exe") : Installed();
            }).ConfigureAwait(false) ?? throw new InvalidOperationException(L.T("In dieser selbst gebauten Fassung fehlt FFmpeg, und auf dem PC ist keines installiert.", "This self-built version lacks FFmpeg, and none is installed on this PC."));
            if (turn == _turn) _exe = exe; // sonst wurde inzwischen umgestellt
            return exe;
        }
        finally
        {
            One.Release();
        }
    }

    private static readonly Lazy<string?> InBundle = new(() =>
    {
        using var s = typeof(Ffmpeg).Assembly.GetManifestResourceStream(Bundle);
        if (s == null) return null;
        using var zip = new ZipArchive(s, ZipArchiveMode.Read);
        return Named(zip);
    });

    /// <summary>Fassung des eingebauten Pakets, z. B. „8.0.1-full_build-shared“; null bei einer selbst gebauten Fassung.</summary>
    public static string? BuiltVersion { get => field ?? InBundle.Value; internal set; }

    /// <summary>Das nachgeladene neuere, solange es startet; sonst gilt das eingebaute.</summary>
    private static async Task<string?> Updated()
    {
        if (FfmpegUpdate.Active is not { } name) return null;
        var exe = Path.Combine(FfmpegUpdate.Root, name, "ffmpeg.exe");
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            if ((await Text(exe, "-version", limit.Token).ConfigureAwait(false)).StartsWith("ffmpeg version ")) return exe;
            App.Log($"FFmpeg {name} startet nicht, es gilt das eingebaute");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or OperationCanceledException)
        {
            App.Log(e);
        }
        Refused = true;
        return null;
    }

    /// <summary>Nach einem Wechsel der Fassung: beim nächsten Mal neu suchen und die Grafikkarte neu probieren.</summary>
    internal static void Forget()
    {
        _turn++;
        Refused = false;
        _exe = null;
        _tested = false;
        _hardware = null;
    }

    /// <summary>Nur für selbst gebaute Fassungen ohne eingebautes Paket.</summary>
    private static string? Installed() =>
        new[] { Environment.GetEnvironmentVariable("FFMPEG_DIR") }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            .Where(d => !string.IsNullOrWhiteSpace(d) && Path.IsPathFullyQualified(d.Trim('"'))).Select(d => Path.Combine(d!.Trim('"'), "ffmpeg.exe")).FirstOrDefault(File.Exists);

    /// <summary>In einen Ordner je Fassung; fehlt eine Datei oder stimmt ihre Größe nicht, noch einmal. Andere Fassungen fallen weg.</summary>
    internal static string Unpack(Stream bundle, string root)
    {
        using var zip = new ZipArchive(bundle, ZipArchiveMode.Read);
        var target = Path.Combine(root, Named(zip));
        var files = zip.Entries.Where(e => e.Name.Length > 0).ToList();
        bool Whole() => files.All(e => new FileInfo(Path.Combine(target, e.Name)) is { Exists: true } f && f.Length == e.Length);
        if (Whole()) return target;
        var temp = target + ".tmp-" + Guid.NewGuid().ToString("N")[..6];
        Directory.CreateDirectory(temp);
        try
        {
            foreach (var e in files) e.ExtractToFile(Path.Combine(temp, e.Name));
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Move(temp, target, Whole);
        }
        catch
        {
            try { Directory.Delete(temp, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (Whole()) return target; // ein zweites Gimbo Shot war schneller
            throw;
        }
        foreach (var d in Directory.GetDirectories(root).Where(d => !d.Equals(target, StringComparison.OrdinalIgnoreCase)))
            try { Directory.Delete(d, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return target;
    }

    /// <summary>Name der Fassung aus version.txt, zugleich ihr Ordner.</summary>
    private static string Named(ZipArchive zip)
    {
        var version = "";
        if (zip.GetEntry("version.txt") is { } v)
            using (var r = new StreamReader(v.Open())) version = r.ReadToEnd().Trim();
        var name = string.Concat(version.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_')).Trim('.');
        return name.Length > 0 ? name : "ffmpeg";
    }

    /// <summary>Der Virenscanner sieht sich frisch entpackte Dateien noch an: bis zu fünf Sekunden lang wieder versuchen.</summary>
    internal static void Move(string from, string to, Func<bool>? done = null)
    {
        for (var i = 0; ; i++)
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception e) when (i < 25 && e is IOException or UnauthorizedAccessException && done?.Invoke() != true)
            {
                Thread.Sleep(200);
            }
    }

    public static ProcessStartInfo Start(string exe, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return psi;
    }

    /// <summary>Filter als Argument; ein sehr langer kommt über eine Datei, denn Windows nimmt höchstens 32767 Zeichen.</summary>
    /// <param name="files">Angelegte Dateien, danach zu löschen.</param>
    internal static string[] Graph(string option, string filter, List<string> files)
    {
        if (filter.Length < 8000) return ["-" + option, filter];
        var file = Path.Combine(Path.GetTempPath(), "gimboshot-" + Guid.NewGuid().ToString("N") + ".txt");
        files.Add(file);
        File.WriteAllText(file, filter);
        return ["-/" + option, file];
    }

    /// <summary>Endet Gimbo Shot, auch durch einen Absturz, endet FFmpeg mit: sonst nähme es unbemerkt weiter auf.</summary>
    internal static Process Launch(ProcessStartInfo psi)
    {
        var p = Process.Start(psi)!;
        try
        {
            if (_job == 0)
            {
                _job = CreateJobObject(0, null);
                var info = new byte[144]; // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, 64 Bit
                BitConverter.TryWriteBytes(info.AsSpan(16), 0x2000); // KILL_ON_JOB_CLOSE
                SetInformationJobObject(_job, 9, info, info.Length);
            }
            AssignProcessToJobObject(_job, p.Handle);
        }
        catch (InvalidOperationException) { } // schon wieder zu Ende
        return p;
    }

    private static nint _job;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateJobObject(nint security, string? name);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(nint job, int kind, byte[] info, int size);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(nint job, nint process);

    /// <summary>Lässt FFmpeg laufen; Fortschritt in Sekunden des Ergebnisses. Ein Fehler wird zur Ausnahme mit den letzten Zeilen.</summary>
    public static async Task Run(IEnumerable<string> args, Action<double>? progress = null, CancellationToken stop = default) => await Run(await Ready(), args, progress, stop);

    internal static async Task Run(string exe, IEnumerable<string> args, Action<double>? progress = null, CancellationToken stop = default)
    {
        using var p = Launch(Start(exe, ["-hide_banner", "-loglevel", "error", "-nostdin", "-progress", "pipe:1", .. args]))!;
        var errors = p.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            while (await p.StandardOutput.ReadLineAsync(stop) is { } line)
                if (Seconds(line) is { } s) progress?.Invoke(s);
            await p.WaitForExitAsync(stop);
        }
        catch (OperationCanceledException)
        {
            Kill(p);
            throw;
        }
        if (p.ExitCode != 0) throw new InvalidOperationException(Last(await errors) + (p.ExitCode is > 0 and < 256 ? "" : $" (0x{p.ExitCode:X8})")); // sonst von außen beendet oder abgestürzt
    }

    /// <summary>Daten hinein, Daten heraus, ohne Zwischendatei.</summary>
    internal static async Task<byte[]> Pipe(IEnumerable<string> args, ReadOnlyMemory<byte> input, CancellationToken stop = default)
    {
        using var p = Launch(Start(await Ready().ConfigureAwait(false), ["-hide_banner", "-loglevel", "error", .. args]));
        var errors = p.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            var feed = Feed();
            using var ms = new MemoryStream();
            await p.StandardOutput.BaseStream.CopyToAsync(ms, stop).ConfigureAwait(false);
            await feed.ConfigureAwait(false);
            await p.WaitForExitAsync(stop).ConfigureAwait(false);
            if (p.ExitCode != 0) throw new InvalidOperationException(Last(await errors.ConfigureAwait(false)));
            return ms.ToArray();
        }
        catch
        {
            Kill(p);
            throw;
        }
        async Task Feed()
        {
            try
            {
                await p.StandardInput.BaseStream.WriteAsync(input, stop).ConfigureAwait(false);
                p.StandardInput.Close();
            }
            catch (IOException) { } // FFmpeg hat schon genug oder ist gescheitert; das sagt der Ende-Code
        }
    }

    /// <summary>Was FFmpeg über sich selbst sagt, z. B. „-filters“.</summary>
    internal static async Task<string> Text(string exe, string question, CancellationToken stop = default)
    {
        using var p = Launch(Start(exe, ["-hide_banner", question]));
        _ = p.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            // Ready hält dabei die Sperre: ohne ConfigureAwait käme es nicht weiter, solange der Oberflächen-Thread auf ein WebP wartet
            var t = await p.StandardOutput.ReadToEndAsync(stop).ConfigureAwait(false);
            await p.WaitForExitAsync(stop).ConfigureAwait(false);
            return t;
        }
        catch (OperationCanceledException)
        {
            Kill(p);
            throw;
        }
    }

    internal static double? Seconds(string line) =>
        line.StartsWith("out_time_us=") && long.TryParse(line.AsSpan(12), out var us) && us >= 0 ? us / 1e6 : null;

    internal static string Last(string errors)
    {
        var lines = errors.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length > 0 ? "FFmpeg: " + string.Join(" · ", lines.TakeLast(2)) : L.T("FFmpeg hat ohne Angabe von Gründen aufgehört", "FFmpeg stopped without giving a reason");
    }

    internal static void Kill(Process p)
    {
        try
        {
            p.Kill();
            p.WaitForExit(5000); // vorher ist seine Datei noch gesperrt
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>Encoder der Grafikkarte, der auf diesem PC wirklich läuft; null heißt: der Prozessor rechnet.</summary>
    public static async Task<string?> Hardware()
    {
        if (_tested) return _hardware;
        var turn = _turn;
        string? found = null;
        foreach (var e in new[] { "h264_nvenc", "h264_qsv", "h264_amf" })
            try
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                await Run(["-f", "lavfi", "-i", "color=s=640x360:r=30:d=0.3", "-pix_fmt", "yuv420p", .. Encoder(e, "normal"), "-f", "null", "-"], stop: limit.Token);
                found = e;
                break;
            }
            catch (Exception x) when (x is InvalidOperationException or OperationCanceledException) { }
        if (turn == _turn) (_hardware, _tested) = (found, true);
        return found;
    }

    /// <param name="quality">small, normal oder high.</param>
    public static string[] Encoder(string? hardware, string quality)
    {
        var q = quality switch { "small" => 30, "high" => 18, _ => 24 };
        string[] codec = hardware switch
        {
            "h264_nvenc" => ["-c:v", "h264_nvenc", "-preset", "p4", "-rc", "vbr", "-cq", $"{q}", "-b:v", "0"],
            "h264_qsv" => ["-c:v", "h264_qsv", "-preset", "faster", "-global_quality", $"{q}"],
            "h264_amf" => ["-c:v", "h264_amf", "-usage", "transcoding", "-rc", "cqp", "-qp_i", $"{q}", "-qp_p", $"{q + 2}"],
            _ => ["-c:v", "libx264", "-preset", "veryfast", "-crf", $"{q - 2}"],
        };
        return [.. codec, "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-color_range", "tv"];
    }

    // Von selbst nähme FFmpeg das nächste Bild, das erst nach dieser Stelle beginnt, und am Ende gar keines
    private const string Showing = "fps=60,tpad=stop=-1:stop_mode=clone,select='gte(t,-0.001)',";

    /// <summary>Das Bild, das in einem Video an dieser Stelle zu sehen ist.</summary>
    public static async Task<BitmapSource> Frame(string file, double at, int width = 0, CancellationToken stop = default, string filter = Showing)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "gimboshot-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            await Run(["-y", "-noaccurate_seek", "-ss", N(at), "-i", file, "-frames:v", "1", "-vf", filter + (width > 0 ? $"scale='min({width},iw)':-2:" : "scale=") + "out_range=pc,format=rgb24", tmp], stop: stop).ConfigureAwait(false);
            return ImageFiles.Read(new MemoryStream(File.ReadAllBytes(tmp)));
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    internal static string N(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);
}
