using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using GimboShot.Editor;
using GimboShot.Output;
using GimboShot.Services;
using Microsoft.Win32;

namespace GimboShot;

/// <summary>Läuft still im Infobereich und wartet auf die Tasten; Fenster gibt es nur bei Bedarf.</summary>
public partial class App : Application
{
    private SingleInstance? _single;
    private Tray? _tray;
    private SettingsWindow? _window;
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    private readonly DispatcherTimer _tidyTimer = new() { Interval = TimeSpan.FromHours(1) };
    private static readonly HttpClient Http = AppUpdate.CreateClient();
    private static System.Media.SoundPlayer? _click;

    // Entwickler-Fassung und Test-Instanzen (eigener Einstellungs-Ordner) tauschen nichts aus
#if DEBUG
    private static readonly bool Dev = true;
#else
    private static readonly bool Dev = Environment.GetEnvironmentVariable("GIMBO_SHOT_HOME") is { Length: > 0 };
#endif

    public static AppRelease? Update { get; private set; }
    public static DateTime? UpdateChecked { get; internal set; }
    public static string? UpdateError { get; private set; }
    public static bool Updating { get; private set; }
    public static event Action? UpdateChanged;

    public static Settings Settings { get; internal set; } = new();
    public static Library Library { get; internal set; } = new(null);
    public static Hotkeys? Keys { get; private set; }
    /// <summary>Kurzer Satz, wenn ein Kürzel nicht zu haben war, sonst null.</summary>
    public static string? KeyWarning { get; private set; }

    public static App Me => (App)Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Ein Fehler in einem Fenster darf das Hintergrundprogramm nicht beenden: festhalten und weiterlaufen
        DispatcherUnhandledException += (_, x) =>
        {
            Log(x.Exception);
            x.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => Log(x.ExceptionObject);
        System.Windows.Forms.Application.ThreadException += (_, x) => Log(x.Exception);
        // .NET entpackt die WPF-DLLs nach %TEMP%\.net; räumt Windows dort auf, fehlen sie beim ersten Klick. Geladen sind sie gesperrt
        foreach (var dll in new[] { "vcruntime140_cor3", "wpfgfx_cor3", "PresentationNative_cor3", "D3DCompiler_47_cor3", "PenImc_cor3" })
            System.Runtime.InteropServices.NativeLibrary.TryLoad(dll, typeof(App).Assembly, null, out _);

        if (e.Args.FirstOrDefault() is "--selfcheck" or "--bilder") // Bau bei GitHub bzw. Bilder fürs README
        {
            Settings.ReadOnly = true;
            try
            {
                if (e.Args[0] == "--selfcheck") SelfCheck.Run();
                else Pictures.Make(e.Args[1], e.Args.ElementAtOrDefault(2));
                Shutdown(0);
            }
            catch (Exception x)
            {
                Console.Error.WriteLine(x);
                Log(x);
                Shutdown(1);
            }
            return;
        }

        if (Settings.ReadOnly) return; // Tests: weder Tasten noch Infobereich noch Einzelinstanz, sie liefen sonst dem installierten Programm in die Quere

        var files = e.Args.Where(a => !a.StartsWith("--") && File.Exists(a)).Select(Path.GetFullPath).ToArray();
        _single = new SingleInstance(e.Args.Contains("--nach-update") ? TimeSpan.FromSeconds(20) : default);
        if (!_single.IsFirst)
        {
            HandOver(files);
            _single.SignalFirst();
            Shutdown();
            return;
        }
        _single.OnShow(() => Dispatcher.Invoke(() =>
        {
            if (!TakeOver()) ShowSettings();
        }));
        var first = Settings.FirstStart;
        Settings = Settings.Load();
        if (first) Settings.Save();
        L.Use(Settings.Language);
        Library = new Library(Settings.Dir);
        TakeOldHistory();
        Design.Apply(Settings.Theme);
        Design.Watch();
        _tray = new Tray();
        Keys = new Hotkeys();
        BindKeys();
        if (Settings.Unread) Toast.Show(null, L.T("Einstellungen gerade nicht lesbar", "Settings can't be read right now"), L.T("Ein anderes Programm sperrt sie. Starte Gimbo Shot neu, bis dahin gelten die Standardwerte.", "Another program is locking them. Restart Gimbo Shot; until then the defaults apply."), null, error: true);
        if (KeyWarning != null) Toast.Show(null, KeyWarning, L.T("Hier klicken, um die Tasten zu ändern", "Click here to change the keys"), null, error: true, click: () => ShowSettings("keys"));
        if (Environment.ProcessPath is { } exe && !Dev)
        {
            AppUpdate.CleanupOld(exe);
            InstallInfo.Refresh(exe, SettingsWindow.Version);
        }
        Task.Run(Targets.CleanTemp);
        if (Capture.Hdr.Screens().Count > 0) Task.Run(Video.Ffmpeg.Ready); // sonst wartete die erste Aufnahme aufs Entpacken
        _tidyTimer.Tick += (_, _) => Tidy();
        _tidyTimer.Start();
        Dispatcher.BeginInvoke(Tidy, DispatcherPriority.ApplicationIdle);
        if (!Dev)
        {
            _updateTimer.Tick += (_, _) => Look();
            _updateTimer.Start();
            Video.FfmpegUpdate.Tidy();
            Look();
            void Look()
            {
                _ = CheckUpdate(automatic: true);
                _ = Video.FfmpegUpdate.Check(automatic: true);
            }
        }
        Environment.CurrentDirectory = Environment.SystemDirectory; // nie Programme oder DLLs aus dem Ordner nehmen, aus dem gestartet wurde
        foreach (var f in files) Open(f);
        Video.VideoBar.OfferInterrupted();
        if (files.Length == 0 && !e.Args.Contains("--tray")) ShowSettings();
        // Das Update tauscht nur die EXE: ohne Bitte um Neuladen zeigen Startmenü und Taskleiste weiter das alte Symbol
        if (e.Args.Contains("--nach-update")) Task.Run(() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero));
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    // Ein zweiter Start mit Dateien (Doppelklick, „Öffnen mit“) legt die Pfade hin, das laufende Programm holt sie ab
    private static string Inbox => Path.Combine(Settings.Dir, "oeffnen");

    private static void HandOver(string[] files)
    {
        if (files.Length == 0) return;
        try
        {
            Directory.CreateDirectory(Inbox);
            File.WriteAllLines(Path.Combine(Inbox, Guid.NewGuid().ToString("N") + ".txt"), files);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Log(x);
        }
    }

    private static bool TakeOver()
    {
        var any = false;
        try
        {
            if (!Directory.Exists(Inbox)) return false;
            foreach (var f in Directory.GetFiles(Inbox, "*.txt"))
            {
                var paths = File.ReadAllLines(f);
                File.Delete(f);
                foreach (var p in paths.Where(File.Exists))
                {
                    Open(p);
                    any = true;
                }
            }
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Log(x);
        }
        return any;
    }

    public static void BindKeys()
    {
        if (Keys == null) return;
        var s = Settings;
        Keys.Set([
            (s.KeyRegion, () => Shooter.Take(Mode.Region)),
            (s.KeyLast, () => Shooter.Take(Mode.Last)),
            (s.KeyWindow, () => Shooter.Take(Mode.Window)),
            (s.KeyScreen, () => Shooter.Take(Mode.Screen)),
            (s.KeyText, () => Shooter.Take(Mode.Text)),
            (s.KeyCode, () => Shooter.Take(Mode.Code)),
            (s.KeyScroll, () => Shooter.Take(Mode.Scroll)),
            (s.KeyElement, () => Shooter.Take(Mode.Element)),
            (s.KeyGuide, GuideBar.Toggle),
            (s.KeyCompare, () => Shooter.Take(Mode.Compare)),
            (s.KeyHistory, () => ShowHistory()),
            (s.KeyVideo, Video.VideoBar.Toggle),
            .. s.Presets.Select(p => (p.Key, (Action)(() => Shooter.Take(p.Mode, p)))),
        ]);
        var rival = Keys.Taken.Count > 0 && Keys.Taken.Any(k => k.Contains("PrintScreen")) ? Hotkeys.Rival() ?? (Keys.Taken.Contains("PrintScreen") && Hotkeys.SnippingTool ? L.T("Snipping Tool von Windows", "Windows Snipping Tool") : null) : null;
        KeyWarning = Keys.Twice.Count > 0 ? L.T($"Doppelt vergeben: {string.Join(", ", Keys.Twice.Select(Hotkeys.Show))}", $"Used twice: {string.Join(", ", Keys.Twice.Select(Hotkeys.Show))}")
            : Keys.Taken.Count == 0 ? null
            : rival != null ? L.T($"{rival} hat die Druck-Taste belegt", $"{rival} is using the Print key")
            : L.T($"Schon belegt: {string.Join(", ", Keys.Taken.Select(Hotkeys.Show))}", $"Already in use: {string.Join(", ", Keys.Taken.Select(Hotkeys.Show))}");
        if (Me._tray is { } t) t.Tip = "Gimbo Shot" + (KeyWarning != null ? " · " + KeyWarning : "");
    }

    public void ShowSettings(string? page = null)
    {
        if (_window == null)
        {
            _window = new SettingsWindow(page);
            _window.Closed += (_, _) => _window = null;
        }
        else if (page != null) _window.Go(page);
        _window.Show();
        _window.Activate();
    }

    /// <summary>Sprache gewechselt: das Fenster an derselben Stelle neu aufbauen.</summary>
    public void RebuildSettings(string page)
    {
        if (_window is not { } old) return;
        var fresh = new SettingsWindow(page) { WindowStartupLocation = WindowStartupLocation.Manual, Left = old.Left, Top = old.Top, Width = old.Width, Height = old.Height };
        fresh.Closed += (_, _) =>
        {
            if (_window == fresh) _window = null;
        };
        _window = fresh;
        fresh.Show();
        old.Close();
    }

    public static void Remember(Shot shot, string path)
    {
        var s = Settings;
        _ = Library.Release(shot);
        if (s.KeepHistory)
        {
            Library.Add(path, shot.Title, shot.Time, shot.Image.PixelWidth, shot.Image.PixelHeight);
            ReadSoon();
        }
        s.Save();
    }

    private static DispatcherTimer? _readTimer;

    /// <summary>Text für die Suche lesen, aber erst wenn gerade nichts mehr aufgenommen wird.</summary>
    public static void ReadSoon()
    {
        if (Settings.ReadOnly || !Settings.SearchText) return;
        if (_readTimer == null)
        {
            _readTimer = new() { Interval = TimeSpan.FromSeconds(4) };
            _readTimer.Tick += (_, _) =>
            {
                if (Shooter.Busy) return;
                _readTimer.Stop();
                _ = Library.ReadTexts();
            };
        }
        _readTimer.Stop();
        _readTimer.Start();
    }

    /// <summary>Fristen für Verlauf und Papierkorb anwenden.</summary>
    private static async void Tidy()
    {
        try
        {
            await Library.Clean(Settings, DateTime.Now);
        }
        catch (Exception e)
        {
            Log(e);
        }
        ReadSoon();
    }

    private static void TakeOldHistory()
    {
        if (Settings.History is not { } old) return;
        foreach (var f in old.AsEnumerable().Reverse().Where(File.Exists))
            Library.Add(f, "", File.GetLastWriteTime(f), 0, 0);
        Settings.History = null;
        Settings.Save();
    }

    public static void ShowHistory(bool trash = false)
    {
        var w = Current.Windows.OfType<HistoryWindow>().FirstOrDefault();
        if (w == null) (w = new HistoryWindow(trash)).Show();
        else if (trash) w.Go(true);
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
    }

    public static void Open(string path)
    {
        try
        {
            if (Video.Film.Is(path)) OpenVideo(path);
            else if (path.EndsWith(Project.Extension, StringComparison.OrdinalIgnoreCase)) new EditorWindow(Project.Load(path), path).Show();
            else new EditorWindow(new Shot(ImageFiles.Read(path), Path.GetFileNameWithoutExtension(path)) { Path = path }).Show();
        }
        catch (Exception e)
        {
            Log(e);
            Toast.Show(null, L.T("Bild lässt sich nicht öffnen", "Can't open the image"), Path.GetFileName(path) + ": " + e.Message, null, error: true);
        }
    }

    private static async void OpenVideo(string path)
    {
        try
        {
            new Video.VideoWindow(await Video.Film.Open(path), Path.GetFileNameWithoutExtension(path), null).Show();
        }
        catch (Exception e)
        {
            Log(e);
            Toast.Show(null, L.T("Video lässt sich nicht öffnen", "Can't open the video"), Path.GetFileName(path) + ": " + e.Message, null, error: true);
        }
    }

    /// <summary>Aus Verlauf und Meldungen: bewegte GIFs abspielen lassen statt nur ihr erstes Bild zu bearbeiten.</summary>
    public static void View(string path)
    {
        try
        {
            if (path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) && Moves(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            else Open(path);
        }
        catch (Exception e)
        {
            Log(e);
            Open(path); // kein Programm dafür
        }
    }

    internal static bool Moves(string gif)
    {
        using var s = File.OpenRead(gif);
        return System.Windows.Media.Imaging.BitmapDecoder.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation, System.Windows.Media.Imaging.BitmapCacheOption.None).Frames.Count > 1;
    }

    public static string OpenFilter => L.T("Bilder, Videos und Projekte", "Images, videos and projects") + "|*.png;*.mp4;*.mkv;*.webm;*.mov;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.ico;*" + Project.Extension + "|" + L.T("Alle Dateien", "All files") + "|*.*";

    public static void OpenImage()
    {
        var dlg = new OpenFileDialog { Filter = OpenFilter, Multiselect = true, InitialDirectory = Directory.Exists(Settings.Folder) ? Settings.Folder : "" };
        if (dlg.ShowDialog() == true)
            foreach (var f in dlg.FileNames) Open(f);
    }

    public static void OpenClipboard()
    {
        if (EditorWindow.ClipboardImage() is { } b) new EditorWindow(new Shot(b, L.T("Zwischenablage", "Clipboard"))).Show();
        else Toast.Show(null, L.T("Kein Bild in der Zwischenablage", "No image on the clipboard"), L.T("Erst ein Bild kopieren", "Copy an image first"), null, error: true);
    }

    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            Process.Start(new ProcessStartInfo(Settings.Folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e)
        {
            Log(e);
            Toast.Show(null, L.T("Ordner nicht erreichbar", "Folder not reachable"), Settings.Folder, null, error: true);
        }
    }

    public static void Reveal(string path) => Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{path}\"")?.Dispose();

    public static void Click()
    {
        if (_click == null && GetResourceStream(new Uri("pack://application:,,,/GimboShot;component/Assets/klick.wav"))?.Stream is { } s) _click = new(s);
        _click?.Play();
    }

    /// <summary>Bei GitHub nachsehen; ist „automatisch“ an, gleich einspielen, solange kein Editor offen ist.</summary>
    public async Task CheckUpdate(bool automatic = false)
    {
        if (Updating || automatic && !Settings.AutoUpdate) return;
        try
        {
            var r = await AppUpdate.CheckAsync(Http);
            Update = r != null && Environment.ProcessPath is { } exe && AppUpdate.IsNewer(r.Version, exe) ? r : null;
            UpdateError = null;
        }
        catch (Exception ex)
        {
            Log(ex);
            UpdateError = ex is InvalidOperationException ? ex.Message : L.T("Keine Verbindung zu GitHub", "Can't reach GitHub");
        }
        UpdateChecked = DateTime.Now;
        UpdateChanged?.Invoke();
        if (!automatic || Update == null || !Settings.AutoUpdate || Dev) return;
        while (InUse(true)) await Task.Delay(TimeSpan.FromMinutes(1));
        if (Settings.AutoUpdate) await InstallUpdate(automatic: true); // inzwischen vielleicht abgeschaltet
    }

    /// <summary>Offene Editoren, angeheftete Bilder oder eine laufende Aufnahme gingen beim Neustart verloren: warten.</summary>
    private bool InUse(bool settings) => Shooter.Busy || Video.FfmpegUpdate.Working || Windows.OfType<Window>().Any(w => Holds(w, settings));

    internal static bool Holds(Window w, bool settings) => w is EditorWindow or TargetMenu or PinWindow or Capture.Overlay or GuideBar or GuideWindow or CompareWindow or Video.VideoBar or Video.VideoWindow || settings && w is SettingsWindow or HistoryWindow;

    /// <summary>Geladen, aber noch ist etwas offen.</summary>
    public static bool UpdateWaits { get; private set; }

    /// <summary>Warten, bis nichts mehr offen ist und nebenher nichts mehr läuft; was währenddessen aufgeht, zählt wieder.</summary>
    internal static async Task Free(Func<bool> inUse, Func<Task> settle, TimeSpan pause)
    {
        do
        {
            while (inUse()) await Task.Delay(pause);
            await settle();
        }
        while (inUse());
    }

    /// <summary>Laden, prüfen, EXE tauschen und neu starten. Schlägt etwas fehl, bleibt die laufende Fassung unverändert.</summary>
    public async Task InstallUpdate(bool automatic = false)
    {
        if (Update is not { } r || Environment.ProcessPath is not { } exe || Updating || Dev) return;
        Updating = true;
        UpdateChanged?.Invoke();
        try
        {
            var fresh = await AppUpdate.PrepareAsync(Http, r, exe);
            if (!automatic && InUse(settings: false))
            {
                UpdateWaits = true;
                UpdateChanged?.Invoke();
                Toast.Show(null, L.T("Update ist bereit", "Update is ready"), Video.FfmpegUpdate.Working ? L.T("Es wird installiert, sobald FFmpeg fertig aktualisiert ist", "It installs as soon as the FFmpeg update is done") : L.T("Es wird installiert, sobald Editoren und angeheftete Bilder geschlossen sind", "It installs as soon as editors and pinned images are closed"), null);
            }
            await Free(() => InUse(settings: automatic), () => Settle(stop: false), TimeSpan.FromSeconds(automatic ? 5 : 1)); // sonst wartet das neue Gimbo Shot auf dieses
            UpdateWaits = false;
            if (automatic && !Settings.AutoUpdate)
            {
                File.Delete(fresh);
                Updating = false;
                UpdateChanged?.Invoke();
                return;
            }
            AppUpdate.Swap(exe, fresh);
            try
            {
                Process.Start(new ProcessStartInfo(exe, "--tray --nach-update") { UseShellExecute = false })?.Dispose();
            }
            catch
            {
                AppUpdate.Undo(exe);
                throw;
            }
            Quit();
        }
        catch (Exception ex)
        {
            Log(ex);
            UpdateError = ex is InvalidOperationException ? ex.Message : L.T("Update fehlgeschlagen", "Update failed");
            Updating = false;
            UpdateChanged?.Invoke();
            if (!automatic) Toast.Show(null, L.T("Update nicht installiert", "Update not installed"), UpdateError, null, error: true);
        }
    }

    /// <summary>Unerwartete Fehler nach %APPDATA%\Gimbo Shot\fehler.log (höchstens etwa 1 MB, dann neu).</summary>
    public static void Log(object error)
    {
        try
        {
            var f = Path.Combine(Settings.Dir, "fehler.log");
            Directory.CreateDirectory(Settings.Dir);
            if (File.Exists(f) && new FileInfo(f).Length > 1 << 20) File.Delete(f);
            File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {error}\n\n");
        }
        catch
        {
            // Protokoll nicht schreibbar: nichts weiter tun
        }
    }

    /// <summary>Windows fährt herunter: nichts mehr fragen und keine Videoaufnahme wegräumen, der nächste Start bietet sie wieder an.</summary>
    internal static bool Ending { get; set; }

    /// <summary>Eine Videoaufnahme selbst liegt schon auf der Platte, ihre verpixelten Stellen nicht.</summary>
    internal static bool OnlyInMemory(Window w) =>
        w is EditorWindow { Unsaved: true } or GuideWindow { Unsaved: true } or GuideBar { Unsaved: true } or Video.VideoWindow { Unsaved: true, Veils.All.Count: > 0 };

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        // Diese Arbeit gibt es nur im Speicher. Windows zeigt dann, wer noch offen ist, und lässt die Wahl
        if (Windows.OfType<Window>().Any(OnlyInMemory)) e.Cancel = true;
        else Ending = true;
    }

    private bool _quitting;

    /// <summary>Was nebenher noch schreibt, verschiebt oder wegräumt, darf fertig werden.</summary>
    private static async Task Settle(bool stop)
    {
        await Video.VideoWindow.Settled();
        if (stop) await Video.FfmpegUpdate.Stop();
        await Library.Settled(stop);
    }

    /// <summary>Editoren, Anleitungen und Videos schließen; was dabei noch speichert, wird abgewartet.</summary>
    /// <returns>false: Der Nutzer hat abgebrochen.</returns>
    internal static async Task<bool> CloseAll()
    {
        static bool Open(Window w) => Current.Windows.OfType<Window>().Contains(w);
        static Task Going(Window w) => w is GuideWindow g ? g.Going : w is Video.VideoWindow v ? v.Going : Task.CompletedTask;

        // Jedes Mal neu nachsehen: Während eines langen Speicherns kann etwas dazugekommen sein. Editoren zuerst
        while (Current.Windows.OfType<Window>().Where(w => w is EditorWindow or GuideWindow or Video.VideoWindow).OrderBy(w => w is not EditorWindow).FirstOrDefault() is { } next)
        {
            next.Close();
            Task last;
            do await (last = Going(next));
            while (last != Going(next));
            if (Open(next)) return false;
        }
        return true;
    }

    public async void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        try
        {
            while (true)
            {
                if (!await CloseAll()) return;
                if (Windows.OfType<Video.VideoBar>().FirstOrDefault() is { } film)
                {
                    if (film.Finishing)
                    {
                        await Task.Delay(100);
                        continue; // gleich ist das Videofenster offen und fragt
                    }
                    if (!film.Discard()) return;
                    await film.Gone(); // sonst böte der nächste Start das Verworfene wieder an
                }
                if (Windows.OfType<GuideBar>().FirstOrDefault() is { } bar && !bar.Discard()) return;
                await Settle(stop: true);
                // Was inzwischen aufging, schlösse Shutdown, ohne auf „Abbrechen“ zu hören
                if (!Windows.OfType<Window>().Any(w => w is EditorWindow or GuideWindow or GuideBar or Video.VideoWindow or Video.VideoBar)) break;
            }
            _updateTimer.Stop();
            Keys?.Dispose();
            _tray?.Dispose();
            _single?.Dispose();
            Shutdown();
        }
        finally
        {
            _quitting = false;
        }
    }
}
