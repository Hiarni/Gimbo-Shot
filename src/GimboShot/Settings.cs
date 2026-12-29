using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GimboShot.Editor;

namespace GimboShot;

/// <summary>Eigenes Programm als Ziel; {0} steht für die Bilddatei.</summary>
public sealed class ExternalApp
{
    public string Name { get; set; } = "";
    public string Exe { get; set; } = "";
    public string Args { get; set; } = "\"{0}\"";
}

/// <summary>Einstellungen als JSON unter %APPDATA%\Gimbo Shot.</summary>
public sealed class Settings
{
    /// <summary>GIMBO_SHOT_HOME setzt einen eigenen Ordner (Tests und Bilder neben dem installierten Programm).</summary>
    public static readonly string Dir = Environment.GetEnvironmentVariable("GIMBO_SHOT_HOME") is { Length: > 0 } home
        ? home
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gimbo Shot");
    private static readonly string FileName = Path.Combine(Dir, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    // Darstellung
    public string Language { get; set; } = "";
    public string Theme { get; set; } = "auto"; // auto, light, warm, dark

    // Tasten
    public string KeyRegion { get; set; } = "PrintScreen";
    public string KeyLast { get; set; } = "Shift+PrintScreen";
    public string KeyWindow { get; set; } = "Alt+PrintScreen";
    public string KeyScreen { get; set; } = "Ctrl+PrintScreen";
    public string KeyText { get; set; } = "";
    public string KeyCode { get; set; } = "";
    public string KeyScroll { get; set; } = "";
    public string KeyElement { get; set; } = "";
    public string KeyGuide { get; set; } = "";
    public string KeyCompare { get; set; } = "";
    public string KeyHistory { get; set; } = "";
    public string KeyVideo { get; set; } = "";
    public List<Preset> Presets { get; set; } = [];

    // Aufnahme
    public bool Cursor { get; set; } = true;
    public int DelaySeconds { get; set; }
    public bool AllScreens { get; set; }
    public bool PickWindow { get; set; }
    public bool RoundCorners { get; set; } = true;
    public bool Magnifier { get; set; } = true;
    /// <summary>Feste Größen und Seitenverhältnisse zur Auswahl; leer blendet sie aus.</summary>
    public string Formats { get; set; } = Capture.Format.Usual;
    public bool Sound { get; set; }
    public int[]? LastRegion { get; set; }

    // Danach
    public List<string> Targets { get; set; } = ["picker"];
    public List<ExternalApp> Apps { get; set; } = [new() { Name = "Paint", Exe = "mspaint.exe" }];
    public bool Notify { get; set; } = true;

    // Verlauf und Papierkorb; 0 Tage heißt: ohne Frist
    public bool KeepHistory { get; set; } = true;
    public int HistoryDays { get; set; } = 90;
    public int HistoryMax { get; set; } = 1000;
    /// <summary>Text auf den Bildern lesen, damit die Suche ihn findet.</summary>
    public bool SearchText { get; set; } = true;
    /// <summary>Auch Aufnahmen aufheben, die nirgends gespeichert werden.</summary>
    public bool KeepUnsaved { get; set; }
    /// <summary>Nach der Frist nicht nur den Eintrag, sondern auch das gespeicherte Bild löschen.</summary>
    public bool DeleteOldFiles { get; set; }
    public string TrashMode { get; set; } = "own"; // own, windows, none
    public int TrashDays { get; set; } = 30;
    /// <summary>Liste der Fassung 1.0; wird beim ersten Start in den neuen Verlauf übernommen.</summary>
    public List<string>? History { get; set; }

    // Anleitung
    public bool GuideScreen { get; set; }
    public bool GuideMark { get; set; } = true;

    // Video
    public int VideoFps { get; set; } = 30;
    public string VideoQuality { get; set; } = "normal"; // small, normal, high
    public bool VideoSound { get; set; } = true;
    public bool VideoMicrophone { get; set; }
    public bool VideoCursor { get; set; } = true;
    /// <summary>Klicks bekommen einen Kreis.</summary>
    public bool VideoClicks { get; set; } = true;
    /// <summary>Tastenkürzel einblenden, nie getippten Text.</summary>
    public bool VideoKeys { get; set; }
    public int VideoCountdown { get; set; } = 3;
    public string VideoThen { get; set; } = "view"; // view, save
    public bool VideoGif { get; set; }
    public int GifWidth { get; set; } = 960;
    public int GifFps { get; set; } = 15;

    public int CompareTolerance { get; set; } = 24;

    // Speichern
    public string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Gimbo Shot");
    public string Pattern { get; set; } = "${YYYY}-${MM}-${DD} ${hh}_${mm}_${ss} ${title}";
    public string Format { get; set; } = "png";
    public int Quality { get; set; } = 90;
    public bool CopyPath { get; set; }
    public int Counter { get; set; } = 1;

    // Editor
    public bool AskOnClose { get; set; } = true;
    /// <summary>Elemente rasten an Kanten und Mitten ein.</summary>
    public bool SnapLines { get; set; } = true;
    public bool CloseAfterExport { get; set; }
    public double EditorWidth { get; set; } = 1180;
    public double EditorHeight { get; set; } = 780;
    public bool EditorMaximized { get; set; }
    /// <summary>Zuletzt benutzte Farben, Stärken und Schriften je Werkzeug.</summary>
    public Dictionary<string, Shape> Styles { get; set; } = [];
    public string BackLook { get; set; } = "copper";
    public int BackMargin { get; set; } = 60;
    public int BackRadius { get; set; } = 12;
    public List<string> RecentColors { get; set; } = [];

    public bool AutoUpdate { get; set; } = true;

    /// <summary>Täglich nach neuem FFmpeg sehen; installiert wird nur nach Rückfrage.</summary>
    public bool FfmpegCheck { get; set; } = true;
    /// <summary>Ordnername des nachgeladenen FFmpeg; leer: das eingebaute.</summary>
    public string FfmpegUpdate { get; set; } = "";
    public string FfmpegPrevious { get; set; } = "";
    public string FfmpegSkipped { get; set; } = "";
    public string FfmpegRolledBack { get; set; } = "";
    public DateTime FfmpegLaterUntil { get; set; }
    /// <summary>Wann zuletzt eine Meldung kam.</summary>
    public DateTime FfmpegTold { get; set; }

    public static bool FirstStart => !File.Exists(FileName);

    public static Settings Load() => Load(FileName);

    internal static Settings Load(string file)
    {
        for (var i = 0; ; i++)
            try
            {
                return (JsonSerializer.Deserialize<Settings>(File.ReadAllText(file)) ?? new()).Checked();
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                return new(); // erster Start: Standardwerte
            }
            catch (Exception e) when (i < 20 && e is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(100); // gerade gesperrt (Sicherung, Virenscanner)
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                App.Log(e);
                return Careful(new() { Unread = true, AutoUpdate = false, FfmpegCheck = false }); // die Datei ist gesund, nur nicht zu lesen: Standardwerte für jetzt, aber nie darüberschreiben
            }
            catch
            {
                // Kaputte Datei: Standardwerte, die alte zum Nachsehen aufheben
                try { File.Copy(file, file + ".kaputt", true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                return Careful(new());
            }
    }

    /// <summary>Die Wünsche des Nutzers sind nicht bekannt: dann löscht das Aufräumen nichts und liest keinen Text aus Bildern, bis er es neu setzt.</summary>
    private static Settings Careful(Settings s)
    {
        (s.HistoryDays, s.HistoryMax, s.TrashDays, s.SearchText) = (0, 5000, 0, false);
        return s;
    }

    /// <summary>Von Hand geänderte oder ältere Datei: fehlende Listen und unmögliche Werte auf Brauchbares setzen.</summary>
    internal Settings Checked()
    {
        var d = new Settings();
        Targets = Targets == null ? d.Targets : [.. Targets.OfType<string>()];
        Apps = [.. (Apps ?? []).OfType<ExternalApp>().Where(a => a is { Name: not null, Exe: not null, Args: not null })];
        Presets = [.. (Presets ?? []).OfType<Preset>().Select(p => p.Checked())];
        HistoryDays = Math.Clamp(HistoryDays, 0, 3650);
        HistoryMax = Math.Clamp(HistoryMax, 10, 5000);
        TrashDays = Math.Clamp(TrashDays, 0, 3650);
        if (TrashMode is not ("own" or "windows" or "none")) TrashMode = d.TrashMode;
        CompareTolerance = Math.Clamp(CompareTolerance, 0, 120);
        if (VideoFps is not (15 or 30 or 60)) VideoFps = d.VideoFps;
        if (VideoQuality is not ("small" or "normal" or "high")) VideoQuality = d.VideoQuality;
        if (VideoThen is not ("view" or "save")) VideoThen = d.VideoThen;
        VideoCountdown = Math.Clamp(VideoCountdown, 0, 10);
        GifWidth = Math.Clamp(GifWidth, 100, 9999);
        GifFps = Math.Clamp(GifFps, 1, 50);
        FfmpegUpdate = Name(FfmpegUpdate);
        FfmpegPrevious = Name(FfmpegPrevious);
        FfmpegSkipped ??= "";
        FfmpegRolledBack ??= "";
        static string Name(string? s) => s != null && Video.FfmpegUpdate.IsName(s) ? s : "";
        Formats ??= d.Formats;
        Styles ??= [];
        RecentColors ??= [];
        if (string.IsNullOrWhiteSpace(Folder)) Folder = d.Folder;
        if (string.IsNullOrWhiteSpace(Pattern)) Pattern = d.Pattern;
        if (!Output.ImageFiles.Formats.Contains(Format)) Format = d.Format;
        Quality = Math.Clamp(Quality, 1, 100);
        DelaySeconds = Math.Clamp(DelaySeconds, 0, 30);
        if (LastRegion is { Length: not 4 }) LastRegion = null;
        return this;
    }

    /// <summary>Selbsttest und Bildermodus fassen die echten Einstellungen nie an.</summary>
    internal static bool ReadOnly { get; set; }

    /// <summary>Die Datei war beim Start gesperrt; dann wird sie bis zum nächsten Start nicht angefasst.</summary>
    [JsonIgnore] public bool Unread { get; private init; }

    public void Save()
    {
        if (ReadOnly || Unread) return;
        try
        {
            Directory.CreateDirectory(Dir);
            var tmp = FileName + ".tmp"; // erst komplett schreiben, dann tauschen: ein Absturz hinterlässt nie eine halbe Datei
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FileName, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e); // eine Aufnahme darf nicht daran scheitern, dass die Einstellungen gerade gesperrt sind
        }
    }

    // ---- Sichern und laden

    private const string Mark = "Gimbo Shot";

    /// <summary>Alle Einstellungen als Datei, auch für einen anderen PC: Ordner im eigenen Benutzerprofil stehen darin als %USERPROFILE%.</summary>
    public void Export(string file)
    {
        var o = JsonSerializer.SerializeToNode(this, Json)!.AsObject();
        foreach (var n in OnlyHere) o.Remove(n);
        Paths(o, p => p.StartsWith(Home + "\\", StringComparison.OrdinalIgnoreCase) ? "%USERPROFILE%" + p[Home.Length..] : p);
        o.Insert(0, "App", Mark);
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, o.ToJsonString(Json));
        File.Move(tmp, file, true);
    }

    /// <summary>Gesicherte Einstellungen, geprüft und vollständig; eine fremde oder kaputte Datei wird zur Ausnahme, geändert wird hier nichts.</summary>
    /// <param name="now">Was nur zu diesem PC gehört, bleibt von hier.</param>
    public static Settings Import(string file, Settings now)
    {
        InvalidOperationException Wrong() => new(L.T("Das ist keine Sicherung von Gimbo Shot. Es wurde nichts geändert.", "This is not a Gimbo Shot backup. Nothing was changed."));
        try
        {
            if (new FileInfo(file).Length > 20 << 20 || JsonNode.Parse(File.ReadAllText(file)) is not JsonObject o || o["App"] is not JsonValue v || !v.TryGetValue<string>(out var app) || app != Mark) throw Wrong();
            var mine = JsonSerializer.SerializeToNode(now, Json)!.AsObject();
            foreach (var n in OnlyHere)
            {
                o.Remove(n);
                if (mine[n] is { } own) o[n] = own.DeepClone();
            }
            Paths(o, p => p.StartsWith("%USERPROFILE%", StringComparison.OrdinalIgnoreCase) ? Home + p["%USERPROFILE%".Length..] : p);
            var s = (o.Deserialize<Settings>(Json) ?? throw Wrong()).Checked();
            // Laufwerk des anderen PCs gibt es hier nicht: dann der gewohnte Ordner
            if (Path.GetPathRoot(s.Folder) is not { Length: > 0 } root || !Directory.Exists(root)) s.Folder = new Settings().Folder;
            return s;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or FormatException)
        {
            throw Wrong();
        }
    }

    /// <summary>Stand vor dem Laden, falls es ein Fehlgriff war.</summary>
    public static string BeforeImport => Path.Combine(Dir, "settings.vor-wiederherstellung.json");

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static readonly string[] OnlyHere =
        [nameof(LastRegion), nameof(History), nameof(Counter), nameof(EditorWidth), nameof(EditorHeight), nameof(EditorMaximized), nameof(FfmpegUpdate), nameof(FfmpegPrevious), nameof(FfmpegSkipped), nameof(FfmpegRolledBack), nameof(FfmpegLaterUntil), nameof(FfmpegTold)];

    private static void Paths(JsonObject o, Func<string, string> turn)
    {
        void One(JsonNode? n, string key)
        {
            if (n is JsonObject x && x[key] is JsonValue v && v.TryGetValue<string>(out var p)) x[key] = turn(p);
        }
        One(o, nameof(Folder));
        if (o[nameof(Presets)] is JsonArray presets)
            foreach (var p in presets) One(p, nameof(Preset.Folder));
        if (o[nameof(Apps)] is JsonArray apps)
            foreach (var a in apps) One(a, nameof(ExternalApp.Exe));
    }

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
