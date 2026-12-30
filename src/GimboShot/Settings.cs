using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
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
    /// <summary>Vor welchem Weitergeben bei IBAN oder Kartennummer gefragt wird.</summary>
    public string WarnBefore { get; set; } = "all"; // off, mail, all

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
    public double VideoZoom { get; set; } = 2; // 1,5, 2 oder 3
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
        foreach (var p in typeof(Settings).GetProperties())
            if (p.PropertyType == typeof(string) && p.CanWrite && p.GetValue(this) == null) p.SetValue(this, p.GetValue(d));
        Targets = Targets == null ? d.Targets : [.. Targets.OfType<string>()];
        Apps = [.. (Apps ?? []).OfType<ExternalApp>().Where(a => a is { Name: not null, Exe: not null, Args: not null })];
        Presets = [.. (Presets ?? []).OfType<Preset>().Select(p => p.Checked())];
        HistoryDays = Math.Clamp(HistoryDays, 0, 3650);
        HistoryMax = Math.Clamp(HistoryMax, 10, 5000);
        TrashDays = Math.Clamp(TrashDays, 0, 3650);
        if (WarnBefore is not ("off" or "mail" or "all")) WarnBefore = d.WarnBefore;
        if (TrashMode is not ("own" or "windows" or "none")) TrashMode = d.TrashMode;
        CompareTolerance = Math.Clamp(CompareTolerance, 0, 120);
        if (VideoFps is not (15 or 30 or 60)) VideoFps = d.VideoFps;
        if (VideoQuality is not ("small" or "normal" or "high")) VideoQuality = d.VideoQuality;
        if (VideoThen is not ("view" or "save")) VideoThen = d.VideoThen;
        if (VideoZoom is not (1.5 or 2 or 3)) VideoZoom = d.VideoZoom;
        VideoCountdown = Math.Clamp(VideoCountdown, 0, 10);
        GifWidth = Math.Clamp(GifWidth, 100, 9999);
        GifFps = Math.Clamp(GifFps, 1, 50);
        FfmpegUpdate = Name(FfmpegUpdate);
        FfmpegPrevious = Name(FfmpegPrevious);
        static string Name(string? s) => s != null && Video.FfmpegUpdate.IsName(s) ? s : "";
        Styles = (Styles ?? []).Where(s => s.Value != null && Enum.IsDefined(s.Value.Kind)).ToDictionary(s => s.Key, s => s.Value.Checked());
        RecentColors = [.. (RecentColors ?? []).OfType<string>()];
        BackMargin = Math.Clamp(BackMargin, 0, 200);
        BackRadius = Math.Clamp(BackRadius, 0, 60);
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
        Texts(o, t => InHome.Replace(t, "%USERPROFILE%"));
        o.Insert(0, "App", Mark);
        var tmp = file + ".tmp";
        try
        {
            File.WriteAllText(tmp, o.ToJsonString(Json));
            File.Move(tmp, file, true);
        }
        catch
        {
            File.Delete(tmp);
            throw;
        }
    }

    /// <summary>Gesicherte Einstellungen, geprüft und vollständig; eine fremde oder kaputte Datei wird zur Ausnahme, geändert wird hier nichts.</summary>
    /// <param name="now">Was nur zu diesem PC gehört, bleibt von hier.</param>
    public static Settings Import(string file, Settings now)
    {
        if (now.Unread) throw new InvalidOperationException(Locked);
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
            Texts(o, t => t.Replace("%USERPROFILE%", Home, StringComparison.OrdinalIgnoreCase));
            var s = (o.Deserialize<Settings>(Json) ?? throw Wrong()).Checked();
            // Laufwerk des anderen PCs gibt es hier nicht: dann der gewohnte Ordner. Ist er hier schon so eingestellt, fehlt nur gerade der Stick. Ein Pfad ins Netz wird nicht angerührt, schon das Nachsehen meldete diesen PC dort an
            bool Gone(string p) => !Remote(p) && !now.Uses(p) && (Path.GetPathRoot(p) is not { Length: > 0 } root || !Directory.Exists(root));
            if (Gone(s.Folder)) s.Folder = new Settings().Folder;
            foreach (var p in s.Presets)
                if (p.Folder is { } f && Gone(f)) p.Folder = null;
            return s;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or FormatException)
        {
            throw Wrong();
        }
    }

    internal static string Locked => L.T("Die Einstellungen waren beim Start gesperrt und sind noch nicht gelesen. Starte Gimbo Shot neu und versuch es dann noch einmal.", "The settings were locked at startup and haven't been read yet. Restart Gimbo Shot, then try again.");

    // Auch \??\UNC\… und \\?\…: was nicht mit einem Laufwerk beginnt, könnte überall hinführen
    private static bool Remote(string path) => path.StartsWith('\\') || path.StartsWith('/');

    /// <summary>Den eigenen Benutzerordner immer gleich geschrieben: Sichern und Laden ändern sonst Groß und klein oder Schrägstriche.</summary>
    private static string Plainly(string t) => InHome.Replace(t.Replace("%USERPROFILE%", Home, StringComparison.OrdinalIgnoreCase), "%USERPROFILE%");

    private bool Knows(ExternalApp a) => Apps.Any(x => x.Name == a.Name && Plainly(x.Exe) == Plainly(a.Exe) && Plainly(x.Args) == Plainly(a.Args));

    /// <summary>Ordner im Netz, der hier noch nirgends eingestellt ist.</summary>
    private bool Unknown(string folder) => Remote(folder) && !Uses(folder);

    private bool Uses(string folder) => Presets.Select(p => p.Folder).Append(Folder).Any(f => folder.Equals(f, StringComparison.OrdinalIgnoreCase));

    /// <summary>Alles auf Anfang, nur Verlauf und Papierkorb nicht: engere Grenzen löschten sonst Aufnahmen, die nirgends anders liegen.</summary>
    internal static Settings Fresh(Settings now) => new()
    {
        KeepHistory = now.KeepHistory, KeepUnsaved = now.KeepUnsaved, SearchText = now.SearchText, HistoryDays = now.HistoryDays, HistoryMax = now.HistoryMax,
        DeleteOldFiles = now.DeleteOldFiles, TrashMode = now.TrashMode, TrashDays = now.TrashDays,
    };

    /// <summary>Was geladene Einstellungen starten oder wohin sie ins Netz schreiben würden, ohne dass es hier schon so eingestellt ist.</summary>
    internal List<string> Foreign(Settings now)
    {
        // Steuerzeichen könnten in der Rückfrage etwas verstecken
        static string Plain(string t) => string.Concat(t.Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ? '\uFFFD' : c));
        return
        [
            .. Apps.Where(a => !now.Knows(a)).Select(a => Plain($"{a.Name}: {a.Exe} {a.Args}")),
            .. Presets.Select(p => p.Folder).Append(Folder).OfType<string>().Where(now.Unknown).Distinct().Select(Plain),
        ];
    }

    /// <summary>Dasselbe weglassen, der Rest gilt.</summary>
    internal void Drop(Settings now)
    {
        Apps.RemoveAll(a => !now.Knows(a));
        bool Here(string target) => !target.StartsWith("app:") || Apps.Any(a => "app:" + a.Name == target);
        Targets.RemoveAll(t => !Here(t));
        if (now.Unknown(Folder)) Folder = now.Folder;
        foreach (var p in Presets)
        {
            p.Targets.RemoveAll(t => !Here(t));
            if (p.Folder is { } f && now.Unknown(f)) p.Folder = null;
        }
    }

    /// <summary>Gesicherte Einstellungen nach Rückfrage; null: abgebrochen, nichts ist geändert.</summary>
    /// <param name="dir">Dorthin kommt der jetzige Stand.</param>
    /// <param name="ask">Bekommt, was <see cref="Foreign"/> nennt. true: alles laden, false: ohne das Genannte, null: abbrechen.</param>
    internal static Settings? Restore(string file, Settings now, string dir, Func<List<string>, bool?> ask)
    {
        var s = Import(file, now);
        if (ask(s.Foreign(now)) is not { } all) return null;
        if (!all) s.Drop(now);
        now.Keep(dir, DateTime.Now);
        return s;
    }

    private const string Before = "settings.vor-wiederherstellung";

    /// <summary>Den jetzigen Stand aufheben, falls das Laden ein Fehlgriff ist; die letzten fünf bleiben.</summary>
    /// <returns>Die Datei.</returns>
    internal string Keep(string dir, DateTime time)
    {
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{Before}-{time:yyyy-MM-dd-HHmmss-fff}.json");
        Export(file);
        foreach (var old in Directory.GetFiles(dir, Before + "-*.json").Order().SkipLast(5)) File.Delete(old);
        return file;
    }

    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    // Auch mit Schrägstrichen und mitten in einem Aufruf, aber nicht „C:\Users\Eva“ in „C:\Users\Evas“
    private static readonly Regex InHome = new(Regex.Escape(Home).Replace(@"\\", @"[\\/]") + @"(?![\p{L}\p{N}._-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Auch Verlauf und Papierkorb: davor stehen sonst eigene Rückfragen mit Anzahl. Und wer nie ins Netz will, soll es nach dem Laden nicht wieder tun
    private static readonly string[] OnlyHere =
        [nameof(KeepHistory), nameof(KeepUnsaved), nameof(SearchText), nameof(AutoUpdate), nameof(FfmpegCheck), nameof(DeleteOldFiles), nameof(HistoryDays), nameof(HistoryMax), nameof(TrashMode), nameof(TrashDays), nameof(LastRegion), nameof(History), nameof(Counter), nameof(EditorWidth), nameof(EditorHeight), nameof(EditorMaximized), nameof(FfmpegUpdate), nameof(FfmpegPrevious), nameof(FfmpegSkipped), nameof(FfmpegRolledBack), nameof(FfmpegLaterUntil), nameof(FfmpegTold)];

    private static void Texts(JsonNode? n, Func<string, string> turn)
    {
        if (n is JsonObject o)
            foreach (var key in o.Select(x => x.Key).ToList())
                if (o[key] is JsonValue v && v.TryGetValue<string>(out var t)) o[key] = turn(t);
                else Texts(o[key], turn);
        if (n is JsonArray a)
            for (var i = 0; i < a.Count; i++)
                if (a[i] is JsonValue v && v.TryGetValue<string>(out var t)) a[i] = turn(t);
                else Texts(a[i], turn);
    }

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
