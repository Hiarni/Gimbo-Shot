using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using GimboShot.Services;

namespace GimboShot.Video;

/// <summary>Voller Windows-Bau mit DLLs vom GitHub-Spiegel von gyan.dev, Prüfsumme aus der GitHub-API.</summary>
public sealed record FfmpegRelease(string Version, Uri ZipUrl, string Sha256, long Size = 0)
{
    /// <summary>Zugleich der Ordnername, wie beim eingebauten.</summary>
    public string Build => Version + "-" + FfmpegUpdate.Variant;
}

/// <summary>
/// Neueres FFmpeg als das eingebaute, wie bei Gimbo Converter und Audioman: täglich nachsehen, fragen, laden, prüfen und erst dann umstellen.
/// Es liegt neben dem eingebauten; das bleibt der Rückweg.
/// </summary>
public static partial class FfmpegUpdate
{
    public const string Variant = "full_build-shared";
    public static readonly Uri LatestUrl = new("https://api.github.com/repos/GyanD/codexffmpeg/releases/latest");
    public static readonly TimeSpan LaterFor = TimeSpan.FromDays(7);

    /// <summary>Was die Videoaufnahme braucht; dieselbe Liste prüft der Bau (.github/scripts/ffmpeg.ps1).</summary>
    internal static readonly string[] Needed = ["libx264", "h264_nvenc", "h264_qsv", "h264_amf", "aac", "gif", "gfxcapture", "hwdownload", "palettegen", "paletteuse", "tile", "libwebp", "gdigrab"];

    public static string Root => Path.Combine(Ffmpeg.LocalDir, "ffmpeg-update");
    internal static HttpClient Http { get; set; } = AppUpdate.CreateClient();

    // ---- Suchen und Laden

    [GeneratedRegex(@"(?:^|version\s+)n?(\d+\.\d+(?:\.\d+)?)")]
    private static partial Regex VersionRx();

    /// <summary>„8.0.1-full_build“ oder „ffmpeg version 7.1-essentials“ → „8.0.1“; tägliche Bauten ohne Nummer: null.</summary>
    public static string? Number(string? text) => VersionRx().Match((text ?? "").Trim()) is { Success: true } m ? m.Groups[1].Value : null;

    private static Version? Parsed(string? text) => Number(text) is { } n && Version.TryParse(n, out var v) ? AppUpdate.Norm(v) : null;

    public static bool IsNewer(string? offered, string? current) => Parsed(offered) is { } o && (Parsed(current) is not { } c || o > c);

    /// <summary>Genau „ffmpeg-&lt;Version&gt;-full_build-shared.zip“, nur über https und mit SHA256; Entwürfe und Vorabversionen nicht.</summary>
    public static FfmpegRelease? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        static bool Yes(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        if (root.ValueKind != JsonValueKind.Object || Yes(root, "draft") || Yes(root, "prerelease")) return null;
        var tag = Text(root, "tag_name").Trim();
        if (tag.Length > 40 || !IsName(tag) || Number(tag) == null || !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var a in assets.EnumerateArray().Where(a => Text(a, "name").Equals($"ffmpeg-{tag}-{Variant}.zip", StringComparison.OrdinalIgnoreCase)))
        {
            var sha = Regex.Match(Text(a, "digest"), "^sha256:([0-9a-fA-F]{64})$");
            if (sha.Success && Uri.TryCreate(Text(a, "browser_download_url"), UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps)
                return new(tag, url, sha.Groups[1].Value.ToLowerInvariant(), a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0);
        }
        return null;
    }

    /// <summary>Reiner Ordnername: aus den Einstellungen darf kein anderer Ort kommen.</summary>
    internal static bool IsName(string s) => s.Length > 0 && s[0] != '.' && s[^1] != '.' && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    /// <summary>Laden, Prüfsumme, entpacken, Probelauf; erst danach gibt es den Ordner. Geht etwas schief, bleibt alles, wie es war.</summary>
    internal static async Task<string> Fetch(HttpClient http, FfmpegRelease r, string root, IProgress<double>? progress = null, CancellationToken stop = default, TimeSpan? patience = null, Func<string, CancellationToken, Task>? probe = null)
    {
        Directory.CreateDirectory(root);
        var stamp = Guid.NewGuid().ToString("N")[..6];
        var file = Path.Combine(root, $"download-{stamp}.zip");
        var temp = Path.Combine(root, $"{r.Build}.tmp-{stamp}");
        try
        {
            await AppUpdate.Download(http, r.ZipUrl, file, r.Sha256, progress, stop, patience).ConfigureAwait(false);
            Directory.CreateDirectory(temp);
            using (var zip = ZipFile.OpenRead(file))
            {
                static string Folder(ZipArchiveEntry e) => e.FullName[..^e.Name.Length];
                var exe = zip.Entries.FirstOrDefault(e => e.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException(L.T("Im Paket fehlt FFmpeg. Es wurde nichts geändert.", "The package lacks FFmpeg. Nothing was changed."));
                foreach (var e in zip.Entries.Where(e => e == exe || Folder(e) == Folder(exe) && e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                {
                    stop.ThrowIfCancellationRequested();
                    e.ExtractToFile(Path.Combine(temp, e.Name));
                }
            }
            await (probe ?? Probe)(Path.Combine(temp, "ffmpeg.exe"), stop).ConfigureAwait(false);
            var target = Path.Combine(root, r.Build);
            if (!Remove(target)) target += "-" + stamp;
            Ffmpeg.Move(temp, target);
            progress?.Report(1);
            return target;
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            throw new InvalidOperationException(L.T("Das neue FFmpeg antwortet nicht. Es bleibt das bisherige.", "The new FFmpeg does not respond. The current one stays."));
        }
        finally
        {
            try { File.Delete(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Remove(temp);
        }
    }

    private static bool Remove(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Kann es alles, was Gimbo Shot braucht? Sonst eine Ausnahme mit dem Grund.</summary>
    internal static async Task Probe(string exe, CancellationToken stop = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(90)); // beim ersten Start liest der Virenscanner mit
        try
        {
            var says = await Ffmpeg.Text(exe, "-encoders", limit.Token) + await Ffmpeg.Text(exe, "-filters", limit.Token) + await Ffmpeg.Text(exe, "-devices", limit.Token);
            var missing = Missing(says);
            if (missing.Length > 0)
                throw new InvalidOperationException(L.T($"Dem neuen FFmpeg fehlt, was Gimbo Shot braucht: {string.Join(", ", missing)}. Es bleibt das bisherige.", $"The new FFmpeg lacks what Gimbo Shot needs: {string.Join(", ", missing)}. The current one stays."));
            // Einmal wirklich rechnen: auch umbenannte oder gestrichene Angaben fallen so auf
            await Ffmpeg.Run(exe, ["-f", "lavfi", "-i", "testsrc=s=320x200:r=30:d=0.5", "-f", "lavfi", "-i", "sine=d=0.5", "-pix_fmt", "yuv420p", .. Ffmpeg.Encoder(null, "normal"), "-c:a", "aac", "-f", "null", "-"], stop: limit.Token);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new InvalidOperationException(L.T("Das neue FFmpeg startet nicht. Es bleibt das bisherige.", "The new FFmpeg does not start. The current one stays."), e);
        }
    }

    internal static string[] Missing(string says) => [.. Needed.Where(n => !Regex.IsMatch(says, $@"^\s*\S+\s+{n}\s", RegexOptions.Multiline))];

    /// <summary>Alles weg außer den genannten Fassungen, auch Reste abgebrochener Downloads.</summary>
    internal static void Prune(string root, params string[] keep)
    {
        if (!Directory.Exists(root)) return;
        foreach (var d in Directory.GetDirectories(root).Where(d => !keep.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)))
            for (var i = 0; !Remove(d) && i < 8; i++) Thread.Sleep(250); // eben beendet oder vom Virenschutz geprüft: Windows hält die Datei noch kurz fest
        foreach (var f in Directory.GetFiles(root, "download-*.zip"))
            try { File.Delete(f); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ---- Stand und Ablauf (nur vom Oberflächen-Faden aus)

    private static Settings S => App.Settings;
    private static CancellationTokenSource? _stop;
    private static Task _work = Task.CompletedTask;
    private static string? _own;

    public static FfmpegRelease? Offer { get; private set; }
    public static DateTime? Checked { get; private set; }
    public static string? Error { get; private set; }
    public static bool Checking { get; private set; }
    public static bool Working { get; private set; }
    /// <summary>Geladen und geprüft, aber gerade ist noch ein Video offen.</summary>
    public static bool Waiting { get; private set; }
    public static double Progress { get; private set; }

    public static event Action? Changed;
    /// <summary>Nur der Fortschritt hat sich bewegt.</summary>
    public static event Action? Moved;

    /// <summary>Nachgeladene Fassung, die gerade gilt; startet sie nicht, gilt das eingebaute, und sie wird wieder angeboten.</summary>
    internal static string? Active => !Ffmpeg.Refused && S.FfmpegUpdate.Length > 0 && IsNewer(S.FfmpegUpdate, Ffmpeg.BuiltVersion) && File.Exists(Path.Combine(Root, S.FfmpegUpdate, "ffmpeg.exe")) ? S.FfmpegUpdate : null;

    /// <summary>Nummer der Fassung in Gebrauch; null, solange eine selbst gebaute Fassung sie noch nicht erfragt hat.</summary>
    public static string? Current => Number(Active ?? Ffmpeg.BuiltVersion ?? _own);

    /// <summary>Selbst gebaute Fassung ohne eingebautes FFmpeg: das installierte fragen.</summary>
    public static async Task Look()
    {
        if (Current != null || _own != null) return;
        _own = "";
        try
        {
            _own = (await Ffmpeg.Text(await Ffmpeg.Ready(), "-version")).Split('\n')[0];
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // keines da
        if (Current != null) Changed?.Invoke();
    }

    /// <summary>Nach diesem Update von selbst fragen? Nicht nach einem übersprungenen oder zurückgestellten (erst nach einem neueren) und nicht vor Ablauf von „Später“.</summary>
    internal static bool ShouldAsk(string offered, Settings s, DateTime now)
    {
        bool Declined(string v) => v.Length > 0 && !IsNewer(offered, v);
        // Stand die Uhr einmal in der Zukunft, liegt das Ende weiter weg, als „Später“ je reicht: dann doch fragen
        return !Declined(s.FfmpegSkipped) && !Declined(s.FfmpegRolledBack) && (s.FfmpegLaterUntil <= now || s.FfmpegLaterUntil - now > LaterFor);
    }

    /// <summary>Wartet ein Update, das im Menü stehen soll?</summary>
    public static bool Asks => Offer is { } o && !Working && ShouldAsk(o.Version, S, DateTime.UtcNow);

    /// <summary>Beim Start: Reste und überholte Fassungen weg. Bringt Gimbo Shot inzwischen selbst eine mindestens so neue mit, gilt wieder die eingebaute.</summary>
    public static void Tidy()
    {
        if (S.FfmpegUpdate.Length > 0 && Ffmpeg.BuiltVersion is { } built && !IsNewer(S.FfmpegUpdate, built))
        {
            S.FfmpegUpdate = S.FfmpegPrevious = "";
            S.Save();
        }
        if (S.Unread) return; // was gilt, ist nicht bekannt
        var keep = new[] { S.FfmpegUpdate, S.FfmpegPrevious };
        _work = Task.Run(() => Prune(Root, keep));
    }

    /// <summary>Bei GitHub nachsehen. Von selbst höchstens einmal am Tag, und gefragt wird nur, wer schon Videos gemacht hat.</summary>
    public static async Task Check(bool automatic = false)
    {
        if (Checking || Working || automatic && (!S.FfmpegCheck || DateTime.Now - Checked < TimeSpan.FromHours(20))) return;
        Checking = true;
        Changed?.Invoke();
        try
        {
            await _work;
            await Look();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var answer = await Http.GetAsync(LatestUrl, limit.Token);
            answer.EnsureSuccessStatusCode();
            var r = Parse(await answer.Content.ReadAsStringAsync(limit.Token));
            Offer = r != null && IsNewer(r.Version, Current) ? r : null;
            Error = r == null ? L.T("Bei GitHub liegt gerade kein passendes Paket", "GitHub has no suitable package right now") : null;
            Checked = DateTime.Now;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            App.Log(e); // ein schon gefundenes Update bleibt stehen
            if (!automatic) Error = L.T("Keine Verbindung zu GitHub", "Can't reach GitHub");
        }
        finally
        {
            Checking = false;
            Changed?.Invoke();
        }
        // Unbeantwortet verschwunden heißt nicht nein, aber mehr als einmal am Tag muss es nicht sein, auch nach einem Neustart
        var since = DateTime.UtcNow - S.FfmpegTold;
        if (!automatic || !Asks || Offer is not { } o || since >= TimeSpan.Zero && since < TimeSpan.FromHours(20) || !Directory.Exists(Path.Combine(Ffmpeg.LocalDir, "ffmpeg")) && Active == null) return;
        S.FfmpegTold = DateTime.UtcNow;
        S.Save();
        Toast.Show(null, L.T($"FFmpeg {o.Version} ist da", $"FFmpeg {o.Version} is available"), Have() + L.T("Jetzt laden und einsetzen?", "Download and use it now?"), null,
            actions: [(L.T("Installieren", "Install"), () => _ = Install()), (L.T("Später", "Later"), Later)]);
    }

    private static string Have() => Current is { } c ? L.T($"In Gebrauch ist {c}. ", $"Currently in use: {c}. ") : "";

    /// <summary>Vor jedem FFmpeg-Update fragen: installieren, später oder überspringen.</summary>
    public static void Ask(Window? owner)
    {
        if (Offer is not { } o || Working) return;
        var size = o.Size > 0 ? L.T($"Geladen werden etwa {o.Size / 1e6:0} MB", $"About {o.Size / 1e6:0} MB are downloaded") : L.T("Geladen wird", "It is downloaded");
        switch (Ui.Ask(owner, L.T($"FFmpeg {o.Version} installieren?", $"Install FFmpeg {o.Version}?"),
                    Have() + size + L.T(" von GitHub (voller Windows-Bau von gyan.dev). Gimbo Shot prüft die Datei und probiert sie aus, bevor es umstellt. Die bisherige Fassung bleibt als Rückweg.",
                        " from GitHub (full Windows build by gyan.dev). Gimbo Shot verifies the file and tries it out before switching. The current version is kept as a way back."),
                    L.T("Installieren", "Install"), L.T("Später", "Later"), L.T("Diese Version überspringen", "Skip this version")))
        {
            case 0:
                _ = Install();
                break;
            case 2:
                S.FfmpegSkipped = o.Version;
                S.Save();
                Changed?.Invoke();
                break;
            default:
                Later();
                break;
        }
    }

    private static void Later()
    {
        S.FfmpegLaterUntil = DateTime.UtcNow + LaterFor;
        S.Save();
        Changed?.Invoke();
    }

    public static Task Install()
    {
        if (Offer is not { } o || Working) return Task.CompletedTask;
        if (S.Unread) // was gilt, ist nicht bekannt, und merken ließe sich die neue Fassung auch nicht
        {
            Error = L.T("Die Einstellungen sind gerade nicht lesbar. Starte Gimbo Shot neu", "The settings can't be read right now. Restart Gimbo Shot");
            Changed?.Invoke();
            return Task.CompletedTask;
        }
        Working = true;
        Progress = 0;
        Error = null;
        return _work = Install(o);
    }

    private static async Task Install(FfmpegRelease o)
    {
        using var stop = _stop = new CancellationTokenSource();
        Changed?.Invoke();
        string? bad = null;
        try
        {
            var progress = new Progress<double>(p =>
            {
                if ((int)(p * 100) == (int)(Progress * 100)) return;
                Progress = p;
                Moved?.Invoke();
            });
            var dir = await Task.Run(() => Fetch(Http, o, Root, progress, stop.Token));
            // Eine Aufnahme oder ein offenes Video behält sein FFmpeg bis zum Schluss
            while (InUse())
            {
                if (!Waiting)
                {
                    Waiting = true;
                    Changed?.Invoke();
                }
                await Task.Delay(500, stop.Token);
            }
            var name = Path.GetFileName(dir);
            Use(name, name == S.FfmpegUpdate ? S.FfmpegPrevious : S.FfmpegUpdate); // dieselbe noch einmal, weil sie beschädigt war
            S.FfmpegRolledBack = "";
            S.Save();
            Offer = null;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e)
        {
            App.Log(e);
            bad = Error = e is InvalidOperationException ? e.Message : L.T("FFmpeg-Update fehlgeschlagen: ", "FFmpeg update failed: ") + e.Message;
        }
        finally
        {
            _stop = null;
            Working = Waiting = false;
            var keep = new[] { S.FfmpegUpdate, S.FfmpegPrevious };
            await Task.Run(() => Prune(Root, keep));
            Changed?.Invoke();
        }
        if (bad != null) Toast.Show(null, L.T("FFmpeg nicht aktualisiert", "FFmpeg not updated"), bad, null, error: true);
        else if (Offer == null) Toast.Show(null, L.T($"FFmpeg {o.Version} ist eingesetzt", $"FFmpeg {o.Version} is in use"), L.T("Das nächste Video nimmt schon die neue Fassung", "The next video uses the new version"), null);
    }

    /// <summary>Läuft gerade etwas mit FFmpeg?</summary>
    internal static bool InUse() => Application.Current.Windows.OfType<Window>().Any(w => w is VideoBar or VideoWindow) || !VideoWindow.Settled().IsCompleted;

    private static void Use(string update, string previous)
    {
        (S.FfmpegUpdate, S.FfmpegPrevious) = (update, previous);
        Ffmpeg.Forget();
    }

    public static bool CanGoBack => Active != null && !Working;

    /// <summary>Zurück zur Fassung vor dem letzten Update, sonst zur eingebauten. Nach der verlassenen wird nicht mehr gefragt.</summary>
    public static void GoBack()
    {
        if (!CanGoBack || InUse()) return;
        S.FfmpegRolledBack = Number(S.FfmpegUpdate) ?? "";
        Use(S.FfmpegPrevious, "");
        S.Save();
        Offer = null;
        Checked = null;
        var keep = S.FfmpegUpdate;
        _work = Task.Run(() => Prune(Root, keep));
        Changed?.Invoke();
    }

    /// <summary>Laden abbrechen, auch beim Beenden; danach liegt nichts Halbes herum.</summary>
    public static Task Stop()
    {
        _stop?.Cancel();
        return _work;
    }
}
