using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using GimboShot.Output;
using GimboShot.Services;
using Microsoft.Win32;

namespace GimboShot;

/// <summary>Einstellungen: links die Themen, rechts Gruppenkästen mit Zeilen. Alles gilt sofort.</summary>
public sealed class SettingsWindow : Window
{
    private readonly ScrollViewer _view = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly Dictionary<string, RadioButton> _nav = [];
    private string _page = "capture";

    private static Settings S => App.Settings;

    private static (string Id, string Glyph, string Name, string Sub)[] Pages =>
    [
        ("capture", "\uE722", L.T("Aufnahme", "Capture"), L.T("Was auf das Bild kommt", "What ends up in the picture")),
        ("video", "\uE714", "Video", L.T("Bildschirm mit Ton aufnehmen", "Record the screen with sound")),
        ("after", "\uE72A", L.T("Danach", "Afterwards"), L.T("Wohin eine Aufnahme geht", "Where a capture goes")),
        ("save", "\uE74E", L.T("Speichern", "Saving"), L.T("Ordner, Name und Format", "Folder, name and format")),
        ("history", "\uE81C", L.T("Verlauf", "History"), L.T("Alte Aufnahmen, Fristen und Papierkorb", "Old captures, time limits and recycle bin")),
        ("presets", "\uE734", L.T("Vorlagen", "Presets"), L.T("Aufnahme, Effekt und Ziel auf einer Taste", "Capture, effect and target on one key")),
        ("keys", "\uE765", L.T("Tasten", "Keys"), L.T("Gelten in allen Programmen", "Work in every program")),
        ("editor", "\uE70F", L.T("Editor", "Editor"), L.T("Verhalten beim Bearbeiten", "How editing behaves")),
        ("look", "\uE790", L.T("Darstellung", "Appearance"), L.T("Farben, Sprache und Start", "Colours, language and startup")),
        ("info", "\uE946", L.T("Updates und Info", "Updates and info"), L.T("Version, Neuerungen und Lizenz", "Version, what's new and licence")),
    ];

    public SettingsWindow(string? page = null)
    {
        Title = L.T("Gimbo Shot · Einstellungen", "Gimbo Shot · Settings");
        Icon = new BitmapImage(new Uri("pack://application:,,,/GimboShot;component/Assets/icon-32.png"));
        Width = Math.Min(960, SystemParameters.WorkArea.Width - 40);
        Height = Math.Min(720, SystemParameters.WorkArea.Height - 40);
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Design.Dress(this);

        var head = Ui.Across(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/GimboShot;component/Assets/icon-256.png")), Width = 34, Height = 34, Margin = new(0, 0, 11, 0) },
            Ui.Down(Ui.Text("Gimbo Shot", "Title"), Ui.Text("Version " + Version)));
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(head.Children[0], System.Windows.Media.BitmapScalingMode.HighQuality);
        head.Margin = new(6, 4, 0, 18);
        var nav = Ui.Down(head);
        nav.Margin = new(12, 12, 12, 12);
        foreach (var p in Pages)
        {
            var g = Ui.Glyph(p.Glyph, 15, "Link1");
            g.Width = 28;
            g.HorizontalAlignment = HorizontalAlignment.Left;
            var b = new RadioButton { Style = Ui.Style("Nav"), GroupName = "nav", Content = Ui.Across(g, new TextBlock { Text = p.Name, VerticalAlignment = VerticalAlignment.Center }) };
            System.Windows.Automation.AutomationProperties.SetName(b, p.Name);
            b.Checked += (_, _) => Open(p.Id);
            _nav[p.Id] = b;
            nav.Children.Add(b);
        }
        var root = new DockPanel();
        root.Children.Add(new Border { Width = 214, BorderThickness = new(0, 0, 1, 0), Child = new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } }
            .Res(Border.BackgroundProperty, "Side1").Res(Border.BorderBrushProperty, "Line1").At(Dock.Left));
        root.Children.Add(_view);
        Content = root;
        App.UpdateChanged += OnUpdate;
        Video.FfmpegUpdate.Changed += OnUpdate;
        Video.FfmpegUpdate.Moved += OnMoved;
        Activated += OnActivated;
        Closed += (_, _) =>
        {
            App.UpdateChanged -= OnUpdate;
            Video.FfmpegUpdate.Changed -= OnUpdate;
            Video.FfmpegUpdate.Moved -= OnMoved;
            S.Save();
        };
        Go(page ?? "capture");
    }

    public static string Version => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";

    private void OnUpdate() => Dispatcher.Invoke(() =>
    {
        if (_page == "info") Open("info");
    });

    private TextBlock? _moves;

    private void OnMoved()
    {
        if (_moves != null) _moves.Text = FfmpegState().Text;
    }

    // Anderes Programm beendet oder Windows-Einstellung geändert: die Tasten beim Zurückkommen neu versuchen
    private void OnActivated(object? sender, EventArgs e)
    {
        if (App.Keys is not { Taken.Count: > 0 }) return;
        App.BindKeys();
        if (_page == "keys" && App.KeyWarning == null) Open("keys");
    }

    public void Go(string page)
    {
        if (_nav[page].IsChecked == true) Open(page);
        else _nav[page].IsChecked = true;
    }

    private void Open(string id)
    {
        var keep = id == _page ? _view.VerticalOffset : 0;
        _page = id;
        var p = Pages.First(x => x.Id == id);
        var title = Ui.Text(p.Name, "Title");
        title.FontSize = 22;
        var page = Ui.Down(title, Ui.Text(p.Sub));
        foreach (var g in id switch
                 {
                     "capture" => Capture(),
                     "video" => VideoPage(),
                     "after" => After(),
                     "save" => Saving(),
                     "history" => HistoryPage(),
                     "presets" => PresetsPage(),
                     "keys" => KeysPage(),
                     "editor" => EditorPage(),
                     "look" => Look(),
                     _ => Info(),
                 }) page.Children.Add(g);
        page.MaxWidth = 1000;
        page.Margin = new(28, 14, 28, 28);
        _view.Content = page;
        _view.ScrollToVerticalOffset(keep);
    }

    private static CheckBox Sw(bool on, Action<bool> set) => Ui.Switch(on, v =>
    {
        set(v);
        S.Save();
    });

    private static Action<T> Save<T>(Action<T> set) => v =>
    {
        set(v);
        S.Save();
    };

    // ---- Aufnahme

    private static IEnumerable<UIElement> Capture()
    {
        yield return Ui.Group(L.T("Auf dem Bild", "In the picture"),
            Ui.Row("\uE8B0", L.T("Mauszeiger mit aufnehmen", "Include the mouse pointer"), null, Sw(S.Cursor, v => S.Cursor = v)),
            Ui.Row("\uE737", L.T("Runde Ecken freistellen", "Cut out rounded corners"), L.T("Ecken von Fenstern und Elementen durchsichtig statt mit Hintergrund (PNG)", "Corners of windows and elements transparent instead of showing the background (PNG)"), Sw(S.RoundCorners, v => S.RoundCorners = v)));
        yield return Ui.Group(L.T("Ablauf", "How it works"),
            Ui.Row("\uE916", L.T("Verzögerung", "Delay"), L.T("Zeit, um z. B. ein Menü zu öffnen", "Time to open a menu, for example"),
                Ui.Segments(new[] { 0, 1, 3, 5, 10 }.Append(S.DelaySeconds).Distinct().Order().Select(n => (n, n == 0 ? L.T("Aus", "Off") : n + " s")), S.DelaySeconds, Save<int>(v => S.DelaySeconds = v))),
            Ui.Row("\uE7F4", L.T("Ganzer Bildschirm", "Full screen"), L.T("Bei mehreren Bildschirmen", "With more than one display"),
                Ui.Segments([(false, L.T("An der Maus", "At the mouse")), (true, L.T("Alle", "All"))], S.AllScreens, Save<bool>(v => S.AllScreens = v))),
            Ui.Row("\uE737", L.T("Fenster-Taste", "Window key"), L.T("Nimmt gleich das aktive Fenster oder lässt eines aussuchen", "Captures the active window right away or lets you pick one"),
                Ui.Segments([(false, L.T("Aktives", "Active")), (true, L.T("Aussuchen", "Pick"))], S.PickWindow, Save<bool>(v => S.PickWindow = v))),
            Ui.Row("\uE71E", L.T("Lupe beim Auswählen", "Magnifier while selecting"), L.T("Zeigt die Pixel unter der Maus, M schaltet sie um", "Shows the pixels under the mouse, M toggles it"), Sw(S.Magnifier, v => S.Magnifier = v)),
            Ui.Row("\uE799", L.T("Feste Größen beim Auswählen", "Fixed sizes while selecting"), L.T("Seitenverhältnisse mit Doppelpunkt, Pixel mit x; leer blendet sie aus", "Ratios with a colon, pixels with x; empty hides them"), null, FormatsBox()),
            Ui.Row("\uE767", L.T("Auslösergeräusch", "Shutter sound"), null, Sw(S.Sound, v =>
            {
                S.Sound = v;
                if (v) App.Click();
            })));
        yield return Ui.Group(L.T("Anleitung", "Guide"),
            Ui.Row("\uE7F4", L.T("Bild je Klick", "Image per click"), L.T("Das Fenster, in das geklickt wird, oder der ganze Bildschirm", "The window that is clicked or the full screen"),
                Ui.Segments([(false, L.T("Fenster", "Window")), (true, L.T("Bildschirm", "Screen"))], S.GuideScreen, Save<bool>(v => S.GuideScreen = v))),
            Ui.Row("\uE8B0", L.T("Klickstelle markieren", "Mark the click"), L.T("Roter Ring dort, wo geklickt wurde", "Red ring where the click happened"), Sw(S.GuideMark, v => S.GuideMark = v)));
    }

    // ---- Video

    private static IEnumerable<UIElement> VideoPage()
    {
        yield return Ui.Group(L.T("Bild", "Picture"),
            Ui.Row("\uE916", L.T("Bilder pro Sekunde", "Frames per second"), L.T("60 für Spiele und schnelle Bewegung, sonst reichen 30", "60 for games and fast motion, otherwise 30 is enough"),
                Ui.Segments([(15, "15"), (30, "30"), (60, "60")], S.VideoFps, Save<int>(v => S.VideoFps = v))),
            Ui.Row("\uE9E9", L.T("Qualität", "Quality"), L.T("Höher heißt schärfer, aber größere Dateien", "Higher means sharper but larger files"),
                Ui.Segments([("small", L.T("Klein", "Small")), ("normal", L.T("Normal", "Normal")), ("high", L.T("Hoch", "High"))], S.VideoQuality, Save<string>(v => S.VideoQuality = v))),
            Ui.Row("\uE8B0", L.T("Mauszeiger mit aufnehmen", "Include the mouse pointer"), null, Sw(S.VideoCursor, v => S.VideoCursor = v)),
            Ui.Row("\uE815", L.T("Klicks zeigen", "Show clicks"), L.T("Ein Kreis an der Maus, links kupfern und rechts blau", "A circle at the mouse, left in copper and right in blue"), Sw(S.VideoClicks, v => S.VideoClicks = v)),
            Ui.Row("\uE765", L.T("Tastenkürzel zeigen", "Show keyboard shortcuts"), L.T("Unten im Bild, z. B. Strg + S. Getippter Text erscheint nie", "At the bottom, e.g. Ctrl + S. Typed text never appears"), Sw(S.VideoKeys, v => S.VideoKeys = v)));
        yield return Ui.Group(L.T("Ton", "Sound"),
            Ui.Row("\uE767", L.T("Ton vom PC", "PC sound"), L.T("Alles, was gerade aus den Lautsprechern kommt", "Everything the speakers are playing"), Sw(S.VideoSound, v => S.VideoSound = v)),
            Ui.Row("\uE720", L.T("Mikrofon", "Microphone"), L.T("Das Standardgerät für Gespräche in Windows", "The Windows default device for calls"), Sw(S.VideoMicrophone, v => S.VideoMicrophone = v)));
        yield return Ui.Group(L.T("Ablauf", "How it works"),
            Ui.Row("\uE823", "Countdown", L.T("Zählt im gewählten Bereich herunter", "Counts down inside the chosen region"),
                Ui.Segments(new[] { 0, 3, 5, 10 }.Append(S.VideoCountdown).Distinct().Order().Select(n => (n, n == 0 ? L.T("Aus", "Off") : n + " s")), S.VideoCountdown, Save<int>(v => S.VideoCountdown = v))),
            Ui.Row("\uE72A", L.T("Danach", "Afterwards"), L.T("Ansehen, kürzen und als MP4 oder GIF speichern, oder gleich als MP4 ablegen", "View, trim and save as MP4 or GIF, or store it as MP4 right away"),
                Ui.Segments([("view", L.T("Ansehen", "View")), ("save", L.T("Gleich speichern", "Save at once"))], S.VideoThen, Save<string>(v => S.VideoThen = v))));
    }

    // ---- Danach

    private IEnumerable<UIElement> After()
    {
        var rows = new List<FrameworkElement>
        {
            Ui.Row("\uE8FD", L.T("Jedes Mal fragen", "Ask every time"), L.T("Eine kleine Auswahl an der Maus", "A small menu at the mouse"), Target("picker")),
        };
        foreach (var t in Targets.All()) rows.Add(Ui.Row(t.Glyph, t.Name, null, Target(t.Id)));
        yield return Ui.Group(L.T("Aufnahme geht an", "Send the capture to"), [.. rows]);

        var apps = S.Apps.Select(a =>
        {
            var edit = Ui.Button("\uE70F", null, () => EditApp(a), "Ghost");
            Ui.Tip(edit, L.T("Ändern", "Edit"));
            var del = Ui.Button("\uE74D", null, () =>
            {
                S.Apps.Remove(a);
                Retarget(S, "app:" + a.Name, null);
                S.Save();
                Open("after");
            }, "Ghost");
            Ui.Tip(del, L.T("Entfernen", "Remove"));
            return (FrameworkElement?)Ui.Row("\uE8A7", a.Name, a.Exe, Ui.Across(edit, del));
        }).ToList();
        apps.Add(Ui.Row("\uE710", L.T("Programm hinzufügen", "Add a program"), L.T("Bekommt das Bild als Datei, z. B. Paint.NET oder GIMP", "Receives the image as a file, e.g. Paint.NET or GIMP"), Ui.Button(null, L.T("Auswählen …", "Choose …"), () => EditApp(null))));
        yield return Ui.Group(L.T("Eigene Programme", "Your programs"), [.. apps]);

        yield return Ui.Group(L.T("Schutz", "Protection"),
            Ui.Row("\uE72E", L.T("Vor dem Weitergeben warnen", "Warn before sharing"), Reader.Available ? L.T("Bei IBAN oder Kartennummer auf dem Bild. Gelesen wird nur auf deinem PC", "When an IBAN or card number is in the picture. Read on your PC only") : L.T("In Windows ist keine Texterkennung installiert", "Windows has no text recognition installed"),
                Ui.Segments([("off", L.T("Aus", "Off")), ("mail", L.T("Nur E-Mail", "Email only")), ("all", L.T("Auch Kopieren", "Copying too"))], S.WarnBefore, Save<string>(v => S.WarnBefore = v))));
        yield return Ui.Group(L.T("Rückmeldung", "Feedback"),
            Ui.Row("\uE7E7", L.T("Meldung nach dem Speichern", "Notify after saving"), L.T("Unten rechts, mit Vorschau. Fehler erscheinen immer", "Bottom right, with preview. Errors always show"), Sw(S.Notify, v => S.Notify = v)));
    }

    private CheckBox Target(string id) => Sw(S.Targets.Contains(id), on =>
    {
        S.Targets.Remove(id);
        if (on && id == "picker") S.Targets.Clear(); // „fragen“ und feste Ziele schließen sich aus
        if (on && id != "picker") S.Targets.Remove("picker");
        if (on) S.Targets.Add(id);
        if (S.Targets.Count == 0) S.Targets.Add("picker"); // sonst wäre die Aufnahme einfach weg
        Dispatcher.BeginInvoke(() => Open("after"));
    });

    private void EditApp(ExternalApp? app)
    {
        var a = app ?? new ExternalApp();
        TextBox name = new() { Text = a.Name }, exe = new() { Text = a.Exe }, args = new() { Text = a.Args };
        void Browse()
        {
            var dlg = new OpenFileDialog { Filter = L.T("Programme", "Programs") + "|*.exe;*.cmd;*.bat|" + L.T("Alle Dateien", "All files") + "|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            exe.Text = dlg.FileName;
            if (name.Text.Trim().Length > 0) return;
            var v = FileVersionInfo.GetVersionInfo(dlg.FileName).FileDescription;
            name.Text = string.IsNullOrWhiteSpace(v) ? Path.GetFileNameWithoutExtension(dlg.FileName) : v.Trim();
        }
        if (app == null) Browse();
        if (app == null && exe.Text.Length == 0) return;
        var browse = Ui.Button(null, "…", Browse);
        browse.Margin = new(6, 0, 0, 0);
        var line = new DockPanel { Children = { browse.At(Dock.Right), exe } };
        TextBlock Label(string t)
        {
            var l = Ui.Text(t);
            l.Margin = new(0, 10, 0, 4);
            return l;
        }
        var body = Ui.Down(Label(L.T("Name", "Name")), name, Label(L.T("Programm", "Program")), line, Label(L.T("Aufruf, {0} steht für die Bilddatei", "Arguments, {0} stands for the image file")), args);
        body.Width = 400;
        if (Ui.Dialog(this, app == null ? L.T("Programm hinzufügen", "Add a program") : L.T("Programm ändern", "Edit program"), body, L.T("Übernehmen", "Apply"), L.T("Abbrechen", "Cancel")) != 0) return;
        var n = name.Text.Trim();
        if (n.Length == 0 || exe.Text.Trim().Length == 0) return;
        for (var i = 2; S.Apps.Any(x => x != a && x.Name == n); i++) n = name.Text.Trim() + " " + i; // der Name ist zugleich die Kennung des Ziels
        if (app != null) Retarget(S, "app:" + a.Name, "app:" + n);
        (a.Name, a.Exe, a.Args) = (n, exe.Text.Trim().Trim('"'), args.Text.Trim());
        if (app == null) S.Apps.Add(a);
        S.Save();
        Open("after");
    }

    /// <summary>Ein eigenes Programm heißt anders oder ist weg: überall nachziehen, auch in den Vorlagen.</summary>
    internal static void Retarget(Settings s, string old, string? now)
    {
        foreach (var list in s.Presets.Select(p => p.Targets).Append(s.Targets))
            if (list.IndexOf(old) is >= 0 and var at)
                if (now != null) list[at] = now;
                else list.RemoveAt(at);
    }

    // ---- Speichern

    private IEnumerable<UIElement> Saving()
    {
        var folder = Ui.Across(Ui.Button(null, L.T("Ändern …", "Change …"), () =>
        {
            var dlg = new OpenFolderDialog { InitialDirectory = Directory.Exists(S.Folder) ? S.Folder : "" };
            if (dlg.ShowDialog(this) != true) return;
            S.Folder = dlg.FolderName;
            S.Save();
            Open("save");
        }), Ui.Button("\uE838", null, App.OpenFolder, "Ghost"));
        Ui.Tip((FrameworkElement)folder.Children[1], L.T("Ordner öffnen", "Open folder"));

        var example = Ui.Text("");
        var pattern = new TextBox { Text = S.Pattern };
        void Show() => example.Text = L.T("Beispiel: ", "Example: ") + ImageFiles.Name(S.Pattern, L.T("Unbenannt - Editor", "Untitled - Notepad"), DateTime.Now, S.Counter) + "." + S.Format;
        pattern.TextChanged += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(pattern.Text)) return;
            S.Pattern = pattern.Text;
            Show();
        };
        pattern.LostFocus += (_, _) => S.Save();
        var chips = new WrapPanel { Margin = new(0, 7, 0, 5) };
        foreach (var (code, name) in new[]
                 {
                     ("${YYYY}", L.T("Jahr", "Year")), ("${MM}", L.T("Monat", "Month")), ("${DD}", L.T("Tag", "Day")), ("${hh}", L.T("Stunde", "Hour")), ("${mm}", L.T("Minute", "Minute")), ("${ss}", L.T("Sekunde", "Second")),
                     ("${title}", L.T("Fenstertitel", "Window title")), ("${NUM}", L.T("Zähler", "Counter")), ("\\", L.T("Unterordner", "Subfolder")),
                 })
        {
            var b = Ui.Button(null, name, () =>
            {
                pattern.SelectedText = code;
                pattern.CaretIndex = pattern.SelectionStart + code.Length;
                pattern.Focus();
            });
            b.Padding = new(9, 3, 9, 3);
            b.FontSize = 12;
            b.Margin = new(0, 0, 5, 5);
            Ui.Tip(b, code);
            chips.Children.Add(b);
        }
        Show();

        yield return Ui.Group(L.T("Ort und Name", "Place and name"),
            Ui.Row("\uE8B7", L.T("Ordner", "Folder"), S.Folder, folder),
            Ui.Row("\uE8AC", L.T("Dateiname", "File name"), null, null, Ui.Down(pattern, chips, example)));
        yield return Ui.Group("Format",
            Ui.Row("\uEB9F", L.T("Dateiformat", "File format"), L.T("PNG bleibt scharf und kann durchsichtig sein, JPG ist bei Fotos kleiner", "PNG stays sharp and can be transparent, JPG is smaller for photos"),
                Ui.Segments(ImageFiles.Formats.Select(f => (f, f.ToUpperInvariant())), S.Format, v =>
                {
                    S.Format = v;
                    S.Save();
                    Dispatcher.BeginInvoke(() => Open("save"));
                })),
            S.Format is "jpg" or "webp" ? Ui.Row(null, S.Format == "jpg" ? L.T("JPG-Qualität", "JPG quality") : L.T("WebP-Qualität", "WebP quality"), S.Format == "webp" ? L.T("Mit 100 % ohne Verlust", "Lossless at 100 %") : null, Ui.Range(30, 100, Math.Max(30, S.Quality), v => $"{v:0} %", v => S.Quality = (int)v)) : null);
        yield return Ui.Group(L.T("Nach dem Speichern", "After saving"),
            Ui.Row("\uE71B", L.T("Pfad kopieren", "Copy the path"), L.T("Der Dateipfad liegt danach in der Zwischenablage", "The file path is then on the clipboard"), Sw(S.CopyPath, v => S.CopyPath = v)));
    }

    // ---- Verlauf

    private bool _tidyOff;

    private void Again(string page) => Dispatcher.BeginInvoke(() =>
    {
        if (_page == page) Open(page);
    });

    private IEnumerable<UIElement> HistoryPage()
    {
        var lib = App.Library;
        FrameworkElement Days(int now, int fresh, string always, Func<int, Task> set)
        {
            var p = Ui.Across(Ui.Segments([(false, always), (true, L.T("Nach Tagen", "After days"))], now > 0, async v =>
            {
                await set(v ? fresh : 0);
                S.Save();
                Again("history");
            }));
            if (now == 0) return p;
            var n = Ui.Number(1, 3650, now, L.T("Tage", "days"), async v =>
            {
                await set(v);
                S.Save();
                Again("history");
            });
            n.Margin = new(12, 0, 0, 0);
            p.Children.Add(n);
            return p;
        }
        var open = Ui.Button(null, L.T("Anzeigen", "Show"), () => App.ShowHistory());
        yield return Ui.Group(L.T("Verlauf", "History"),
            Ui.Row("\uE81C", L.T("Verlauf führen", "Keep a history"), S.KeepHistory ? (lib.Entries.Count == 1 ? L.T("1 Aufnahme", "1 capture") : L.T($"{lib.Entries.Count} Aufnahmen", $"{lib.Entries.Count} captures")) : L.T("Aus: Gimbo Shot merkt sich keine Aufnahmen", "Off: Gimbo Shot doesn't remember captures"), Sw(S.KeepHistory, v =>
            {
                var own = lib.Entries.Count(e => e.Own);
                if (!v && lib.Entries.Count > 0 && Ui.Ask(this, L.T("Verlauf abschalten und leeren?", "Turn off and clear the history?"), ClearText(own), L.T("Abschalten", "Turn off"), L.T("Abbrechen", "Cancel")) != 0) v = true;
                else if (!v) lib.Forget(lib.Entries);
                S.KeepHistory = v;
                Again("history");
            })),
            !S.KeepHistory ? null : Ui.Row("\uE787", L.T("Einträge behalten", "Keep entries"), L.T("Danach verschwinden sie aus dem Verlauf, gespeicherte Bilder bleiben im Ordner. Favoriten bleiben immer", "After that they leave the history, saved images stay in their folder. Favourites always stay"), Days(S.HistoryDays, 90, L.T("Immer", "Forever"), async v =>
            {
                // Das Ja galt für die alte Frist: trifft die neue mehr Dateien, schaltet sich das Löschen ab und fragt beim Einschalten neu
                var more = v > 0 && S.DeleteOldFiles ? (await lib.Expired(v, DateTime.Now)).Count - (await lib.Expired(S.HistoryDays, DateTime.Now)).Count : 0;
                _tidyOff = more > 0;
                if (v == 0 || more > 0) S.DeleteOldFiles = false;
                S.HistoryDays = v;
            })),
            !S.KeepHistory ? null : Ui.Row("\uE8FD", L.T("Höchstens", "At most"), L.T("Die ältesten Einträge fallen heraus, Favoriten zählen nicht mit", "The oldest entries drop out, favourites don't count"), Ui.Number(10, 5000, S.HistoryMax, L.T("Einträge", "entries"), v => S.HistoryMax = v)),
            !S.KeepHistory ? null : Ui.Row("\uE721", L.T("Text im Bild durchsuchbar", "Search text in images"), lib.NoReader ? L.T("In Windows ist keine Texterkennung installiert", "Windows has no text recognition installed") : L.T("Gelesen wird nur auf deinem PC. Aus löscht den gelesenen Text", "Read on your PC only. Turning it off deletes the text"), Sw(S.SearchText, v =>
            {
                S.SearchText = v;
                if (v) App.ReadSoon();
                else lib.ForgetTexts();
            })),
            !S.KeepHistory ? null : Ui.Row("\uE7C3", L.T("Auch nicht Gespeichertes aufheben", "Keep unsaved captures too"), L.T("Legt eine Kopie an, etwa wenn du nur kopierst. Sie verschwindet mit dem Eintrag", "Stores a copy, for example when you only copy. It goes away with the entry"), Sw(S.KeepUnsaved, v => S.KeepUnsaved = v)),
            Ui.Row(null, L.T("Alle Aufnahmen", "All captures"), null, Ui.Across(open, Clear())));

        Button Clear()
        {
            var b = Ui.Button(null, L.T("Leeren …", "Clear …"), () =>
            {
                if (Ui.Ask(this, L.T("Verlauf leeren?", "Clear the history?"), ClearText(lib.Entries.Count(e => e.Own)), L.T("Leeren", "Clear"), L.T("Abbrechen", "Cancel")) != 0) return;
                lib.Forget(lib.Entries);
                Open("history");
            });
            b.Margin = new(8, 0, 0, 0);
            b.IsEnabled = lib.Entries.Count > 0;
            return b;
        }

        if (S.KeepHistory && S.HistoryDays > 0)
            yield return Ui.Group(L.T("Aufräumen", "Tidying up"),
                Ui.Row("\uEA99", L.T("Alte Dateien auch löschen", "Delete old files too"), _tidyOff && !S.DeleteOldFiles ? L.T("Abgeschaltet, weil die neue Frist weitere Dateien löschen würde. Zum Bestätigen wieder einschalten", "Turned off because the new limit would delete more files. Turn it on again to confirm") : L.T($"Nach {S.HistoryDays} Tagen auch die gespeicherte Datei, sofern sie seither nicht geändert wurde", $"After {S.HistoryDays} days the saved file goes too, unless it changed since"), Sw(S.DeleteOldFiles, async v =>
                {
                    var n = v ? (await lib.Expired(S.HistoryDays, DateTime.Now)).Count : 0;
                    var where = S.TrashMode == "own" ? L.T("in den Papierkorb", "to the recycle bin") : S.TrashMode == "windows" ? L.T("in den Papierkorb von Windows", "to the Windows recycle bin") : L.T("endgültig gelöscht, der Papierkorb ist abgeschaltet", "deleted permanently, the recycle bin is off");
                    if (v && Ui.Ask(this, L.T("Alte Dateien von selbst löschen?", "Delete old files automatically?"), L.T($"Aufnahmen aus dem Verlauf, die älter als {S.HistoryDays} Tage sind, kommen {where}. Gerade wären das {n}.", $"Captures in the history older than {S.HistoryDays} days go {where}. Right now that would be {n}."),
                            L.T("Einschalten", "Turn on"), L.T("Abbrechen", "Cancel")) != 0) v = false;
                    S.DeleteOldFiles = v;
                    S.Save();
                    Again("history");
                })));

        var bin = lib.Trash.Count;
        yield return Ui.Group(L.T("Papierkorb", "Recycle bin"),
            Ui.Row("\uE74D", L.T("Gelöschte Aufnahmen", "Deleted captures"), S.TrashMode == "own" ? L.T("Bleiben eine Zeit lang im Verlauf unter „Papierkorb“", "Stay in the history under “Recycle bin” for a while") : S.TrashMode == "windows" ? L.T("Kommen in den Papierkorb von Windows", "Go to the Windows recycle bin") : L.T("Sind sofort endgültig weg", "Are gone for good at once"),
                Ui.Segments([("own", "Gimbo Shot"), ("windows", "Windows"), ("none", L.T("Aus", "Off"))], S.TrashMode, v =>
                {
                    // Aufräumen ohne Papierkorb hieße: Bilder verschwinden von selbst für immer
                    if (v == "none" && S.DeleteOldFiles && Ui.Ask(this, L.T("Papierkorb abschalten?", "Turn off the recycle bin?"), L.T("„Alte Dateien auch löschen“ ist an. Solche Aufnahmen wären dann sofort endgültig weg.", "“Delete old files too” is on. Such captures would then be gone for good at once."), L.T("Abschalten", "Turn off"), L.T("Abbrechen", "Cancel")) != 0) v = S.TrashMode;
                    S.TrashMode = v;
                    S.Save();
                    Again("history");
                })),
            S.TrashMode == "own" || bin > 0 ? Ui.Row("\uE787", L.T("Endgültig löschen", "Delete permanently"), L.T("Leert den Papierkorb von selbst", "Empties the bin automatically"), Days(S.TrashDays, 30, L.T("Nie", "Never"), v =>
            {
                S.TrashDays = v;
                return Task.CompletedTask;
            })) : null,
            bin > 0 ? Ui.Row(null, bin == 1 ? L.T("1 Aufnahme im Papierkorb", "1 capture in the bin") : L.T($"{bin} Aufnahmen im Papierkorb", $"{bin} captures in the bin"), null, Ui.Button(null, L.T("Anzeigen", "Show"), () => App.ShowHistory(trash: true))) : null);
    }

    internal static string ClearText(int own) => L.T("Gespeicherte Bilder bleiben, wo sie sind.", "Saved images stay where they are.")
        + (own > 0 ? own == 1 ? L.T(" 1 Aufnahme, die nirgends gespeichert ist, wird gelöscht.", " 1 capture that isn't saved anywhere will be deleted.") : L.T($" {own} Aufnahmen, die nirgends gespeichert sind, werden gelöscht.", $" {own} captures that aren't saved anywhere will be deleted.") : "");

    // ---- Vorlagen

    private IEnumerable<UIElement> PresetsPage()
    {
        var rows = S.Presets.Select(p =>
        {
            var key = Ui.Text(p.Key.Length > 0 ? Hotkeys.Show(p.Key) : "");
            key.VerticalAlignment = VerticalAlignment.Center;
            key.Margin = new(0, 0, 10, 0);
            Button Do(string g, string n, Action run)
            {
                var b = Ui.Button(g, null, run, "Ghost");
                Ui.Tip(b, n);
                return b;
            }
            return (FrameworkElement?)Ui.Row("\uE734", p.Name, p.Summary, Ui.Across(key,
                Do("\uE768", L.T("Jetzt aufnehmen", "Capture now"), () => Shooter.Take(p.Mode, p)),
                Do("\uE70F", L.T("Ändern", "Edit"), () => EditPreset(p)),
                Do("\uE74D", L.T("Entfernen", "Remove"), () =>
                {
                    if (Ui.Ask(this, L.T($"Vorlage „{p.Name}“ entfernen?", $"Remove the preset “{p.Name}”?"), L.T("Deine Bilder bleiben.", "Your images stay."), L.T("Entfernen", "Remove"), L.T("Abbrechen", "Cancel")) != 0) return;
                    S.Presets.Remove(p);
                    S.Save();
                    App.BindKeys();
                    Open("presets");
                })));
        }).ToList();
        rows.Add(Ui.Row("\uE710", L.T("Neue Vorlage", "New preset"), L.T("Zum Beispiel: Bereich, mit Schatten, als PNG in einen eigenen Ordner", "For example: region, with shadow, as PNG into its own folder"), Ui.Button(null, L.T("Anlegen …", "Create …"), () => EditPreset(null))));
        yield return Ui.Group(L.T("Deine Vorlagen", "Your presets"), [.. rows]);
        var hint = Ui.Text(L.T("Vorlagen stehen auch im Menü am Symbol im Infobereich.", "Presets are also in the menu on the tray icon."));
        hint.Margin = new(4, 12, 0, 0);
        yield return hint;
    }

    internal static (FrameworkElement Body, Func<Preset> Read) PresetForm(Preset p, Func<string?>? pick = null)
    {
        var n = new Preset { Name = p.Name, Mode = p.Mode, Key = p.Key, Effect = p.Effect, Targets = [.. p.Targets], Folder = p.Folder, Format = p.Format, Delay = p.Delay };
        var grid = new Grid { Width = 470 };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new());
        void Line(string label, FrameworkElement e, bool top = false)
        {
            var r = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var t = Ui.Text(label);
            t.Margin = new(0, top ? 12 : 5, 18, 5);
            t.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Center;
            e.Margin = new(0, 5, 0, 5);
            System.Windows.Automation.AutomationProperties.SetName(e, label);
            Grid.SetRow(t, r);
            Grid.SetRow(e, r);
            Grid.SetColumn(e, 1);
            grid.Children.Add(t);
            grid.Children.Add(e);
        }
        var name = new TextBox { Text = n.Name };
        name.TextChanged += (_, _) => n.Name = name.Text.Trim();
        Line(L.T("Name", "Name"), name);
        ComboBox Pick<T>(IEnumerable<(T, string)> items, T now, Action<T> set)
        {
            var c = Ui.Choice(items, now, set, 240);
            c.HorizontalAlignment = HorizontalAlignment.Left;
            return c;
        }
        Line(L.T("Aufnehmen", "Capture"), Pick(Preset.Modes.Select(m => (m, Preset.NameOf(m))), n.Mode, v => n.Mode = v));
        Line(L.T("Verzögerung", "Delay"), Pick(new[] { -1, 0, 1, 3, 5, 10 }.Append(n.Delay ?? -1).Distinct().Order().Select(d => (d, d < 0 ? L.T("Wie eingestellt", "As in settings") : d == 0 ? L.T("Keine", "None") : d + " s")), n.Delay ?? -1, v => n.Delay = v < 0 ? null : v));
        Line(L.T("Effekt", "Effect"), Pick(Preset.Effects.Select(e => (e, Preset.NameOf(e))), n.Effect, v => n.Effect = v));
        var targets = new WrapPanel();
        foreach (var t in Targets.All())
        {
            var c = new CheckBox { Content = t.Name.TrimEnd('…', ' '), IsChecked = n.Targets.Contains(t.Id), Width = 172, Margin = new(0, 1, 0, 1) };
            c.Click += (_, _) =>
            {
                n.Targets.Remove(t.Id);
                if (c.IsChecked == true) n.Targets.Add(t.Id);
            };
            targets.Children.Add(c);
        }
        Line(L.T("Danach", "Afterwards"), targets, top: true);
        Line(L.T("Format", "Format"), Pick(ImageFiles.Formats.Select(f => (f, f.ToUpperInvariant())).Prepend(("", L.T("Wie eingestellt", "As in settings"))), n.Format ?? "", v => n.Format = v.Length > 0 ? v : null));
        var where = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12.5 };
        var reset = Ui.Button("\uE711", null, () => { }, "Ghost");
        void Show()
        {
            where.Text = n.Folder ?? L.T("Wie eingestellt", "As in settings");
            where.ToolTip = n.Folder;
            reset.Visibility = n.Folder == null ? Visibility.Collapsed : Visibility.Visible;
        }
        reset.Click += (_, _) =>
        {
            n.Folder = null;
            Show();
        };
        Ui.Tip(reset, L.T("Wie eingestellt", "As in settings"));
        var choose = Ui.Button(null, L.T("Ändern …", "Change …"), () =>
        {
            if (pick?.Invoke() is { } f) n.Folder = f;
            Show();
        });
        choose.Margin = new(8, 0, 0, 0);
        Show();
        Line(L.T("Ordner", "Folder"), new DockPanel { Children = { choose.At(Dock.Right), reset.At(Dock.Right), where } });
        var key = new KeyField(n.Key, L.T("Taste", "Key"), v => n.Key = v) { HorizontalAlignment = HorizontalAlignment.Left };
        Line(L.T("Taste", "Key"), key);
        return (grid, () => n);
    }

    private void EditPreset(Preset? p)
    {
        var (body, read) = PresetForm(p ?? new(), () =>
        {
            var dlg = new OpenFolderDialog { InitialDirectory = Directory.Exists(S.Folder) ? S.Folder : "" };
            return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
        });
        if (Ui.Dialog(this, p == null ? L.T("Neue Vorlage", "New preset") : L.T("Vorlage ändern", "Edit preset"), body, L.T("Übernehmen", "Apply"), L.T("Abbrechen", "Cancel")) != 0) return;
        var n = read();
        if (n.Name.Length == 0) n.Name = Preset.NameOf(n.Mode);
        if (p == null) S.Presets.Add(n);
        else S.Presets[S.Presets.IndexOf(p)] = n;
        S.Save();
        App.BindKeys();
        Open("presets");
        if (App.KeyWarning != null && n.Key.Length > 0 && (App.Keys?.Taken.Contains(n.Key) == true || App.Keys?.Twice.Contains(n.Key) == true)) Ui.Ask(this, L.T("Taste geht so nicht", "That key won't work"), App.KeyWarning, "OK");
    }

    // ---- Tasten

    private IEnumerable<UIElement> KeysPage()
    {
        if (App.KeyWarning is { } w)
        {
            var twice = App.Keys?.Twice.Count > 0;
            var links = new WrapPanel { Margin = new(0, 8, 0, 0) };
            links.Children.Add(Ui.Button("\uE72C", L.T("Erneut versuchen", "Try again"), () =>
            {
                App.BindKeys();
                Open("keys");
            }));
            if (!twice && App.Keys?.Taken.Contains("PrintScreen") == true && Hotkeys.SnippingTool)
            {
                var b = Ui.Button(null, L.T("Windows-Tastatureinstellungen", "Windows keyboard settings"), () => Start("ms-settings:easeofaccess-keyboard"));
                b.Margin = new(8, 0, 0, 0);
                links.Children.Add(b);
            }
            var what = Ui.Down(Ui.Text(w, "Title"), Ui.Text(twice ? L.T("Zwei Aktionen haben dieselbe Taste. Wähle unten für eine davon eine andere.", "Two actions share the same key. Choose another one for either of them below.")
                : L.T("Ein anderes Programm oder Windows nutzt sie. Dort abschalten oder unten andere wählen.", "Another program or Windows is using them. Turn them off there or choose others below.")), links);
            var g = Ui.Glyph("\uE7BA", 20, "Link1");
            g.Margin = new(0, 0, 14, 0);
            yield return new Border { Style = Ui.Style("Card"), Margin = new(0, 16, 0, 0), Padding = new(16, 13, 16, 14), Child = new DockPanel { Children = { g, what } } }.Res(Border.BorderBrushProperty, "Accent1");
        }
        FrameworkElement Key(string glyph, string name, string? sub, string value, Action<string> set) => Ui.Row(glyph, name, sub, new KeyField(value, name, v =>
        {
            set(v);
            S.Save();
            Dispatcher.BeginInvoke(() => Open("keys"));
        }));
        yield return Ui.Group(L.T("Überall", "Everywhere"),
            Key("\uEF20", L.T("Bereich", "Region"), L.T("Leertaste wechselt dort zu Fenstern", "Space switches to windows there"), S.KeyRegion, v => S.KeyRegion = v),
            Key("\uE81C", L.T("Letzter Bereich", "Last region"), L.T("Noch einmal dieselbe Stelle", "The same spot again"), S.KeyLast, v => S.KeyLast = v),
            Key("\uE737", L.T("Fenster", "Window"), null, S.KeyWindow, v => S.KeyWindow = v),
            Key("\uE8B0", L.T("Elemente", "Elements"), L.T("Einzelne Knöpfe, Felder oder Bilder, mit Strg mehrere", "Single buttons, fields or images, several with Ctrl"), S.KeyElement, v => S.KeyElement = v),
            Key("\uE74B", L.T("Scrollend", "Scrolling"), L.T("Lange Seiten und Chats in einem Bild, Esc ist fertig", "Long pages and chats in one image, Esc finishes"), S.KeyScroll, v => S.KeyScroll = v),
            Key("\uE7F4", L.T("Ganzer Bildschirm", "Full screen"), null, S.KeyScreen, v => S.KeyScreen = v),
            Key("\uE8D2", L.T("Text vom Bildschirm holen", "Grab text from screen"), L.T("Bereich wählen, der Text landet in der Zwischenablage", "Pick a region, the text goes to the clipboard"), S.KeyText, v => S.KeyText = v),
            Key("\uED14", L.T("QR-Code lesen", "Read QR code"), L.T("Bereich wählen, der Inhalt landet in der Zwischenablage", "Pick a region, the content goes to the clipboard"), S.KeyCode, v => S.KeyCode = v),
            Key("\uE714", "Video", L.T("Bereich wählen und aufnehmen, noch einmal drücken ist fertig", "Pick a region and record, press again to finish"), S.KeyVideo, v => S.KeyVideo = v),
            Key("\uE8FD", L.T("Anleitung aufzeichnen", "Record a guide"), L.T("Jeder Klick wird ein Schritt, noch einmal drücken ist fertig", "Every click becomes a step, press again to finish"), S.KeyGuide, v => S.KeyGuide = v),
            Key("\uE8AB", L.T("Vorher/Nachher", "Before/after"), L.T("Zweimal drücken, dazwischen etwas ändern", "Press twice, change something in between"), S.KeyCompare, v => S.KeyCompare = v),
            Key("\uE81C", L.T("Verlauf öffnen", "Open history"), null, S.KeyHistory, v => S.KeyHistory = v));
        FrameworkElement Fix(string keys, string what)
        {
            var k = Ui.Text(keys, "Title");
            k.TextWrapping = TextWrapping.NoWrap;
            var r = (DockPanel)Ui.Row(null, what, null, k);
            r.MinHeight = 0;
            r.Margin = new(16, 7, 16, 7);
            return r;
        }
        yield return Ui.Group(L.T("Beim Auswählen", "While selecting"),
            Fix(L.T("Leertaste", "Space"), L.T("Bereich, Fenster oder Elemente", "Region, window or elements")),
            Fix("E", L.T("Elemente, mit Strg+Klick mehrere, Enter ist fertig", "Elements, several with Ctrl+click, Enter finishes")),
            Fix(L.T("Bild auf / ab", "Page up / down"), L.T("Teile eines Fensters, größeres oder kleineres Element", "Parts of a window, larger or smaller element")),
            Fix(L.T("Umschalt", "Shift"), L.T("Quadrat", "Square")),
            Fix(L.T("Pfeiltasten", "Arrow keys"), L.T("Pixelgenau rücken", "Move pixel by pixel")),
            Fix("A", L.T("Bei Elementen: alle gleichartigen dazunehmen", "With elements: add all alike")),
            Fix("C", L.T("Farbe unter der Maus kopieren", "Copy the colour under the mouse")),
            Fix("F", L.T("Ganzer Bildschirm", "Full screen")),
            Fix("M", L.T("Lupe an oder aus", "Magnifier on or off")),
            Fix("G", L.T("Nächste feste Größe, mit Umschalt zurück", "Next fixed size, with Shift back")),
            Fix(L.T("Esc, Rechtsklick", "Esc, right-click"), L.T("Abbrechen", "Cancel")));
    }

    private static TextBox FormatsBox()
    {
        var t = new TextBox { Text = S.Formats };
        System.Windows.Automation.AutomationProperties.SetName(t, L.T("Feste Größen", "Fixed sizes"));
        t.LostFocus += (_, _) =>
        {
            // So, wie es verstanden wurde: ein Tippfehler fällt gleich auf
            t.Text = S.Formats = string.Join(", ", GimboShot.Capture.Format.Read(t.Text).Select(f => f.Name));
            S.Save();
        };
        return t;
    }

    // ---- Editor

    private IEnumerable<UIElement> EditorPage()
    {
        yield return Ui.Group(L.T("Schließen", "Closing"),
            Ui.Row("\uE9CE", L.T("Vor dem Schließen fragen", "Ask before closing"), L.T("Wenn die Aufnahme noch nicht gespeichert ist", "When the capture hasn't been saved"), Sw(S.AskOnClose, v => S.AskOnClose = v)),
            Ui.Row("\uE8BB", L.T("Nach dem Ausgeben schließen", "Close after exporting"), L.T("Sobald gespeichert oder kopiert ist", "As soon as it is saved or copied"), Sw(S.CloseAfterExport, v => S.CloseAfterExport = v)));
        yield return Ui.Group(L.T("Werkzeuge", "Tools"),
            Ui.Row("\uE80A", L.T("Hilfslinien", "Guides"), L.T("Elemente rasten an Kanten und Mitten ein, Alt setzt es aus", "Elements snap to edges and centres, Alt suspends it"), Sw(S.SnapLines, v => S.SnapLines = v)),
            Ui.Row("\uE777", L.T("Farben und Stärken zurücksetzen", "Reset colours and widths"), L.T("Der Editor merkt sich je Werkzeug, was du zuletzt eingestellt hast", "The editor remembers your last choice for each tool"), Ui.Button(null, L.T("Zurücksetzen", "Reset"), () =>
            {
                S.Styles.Clear();
                S.RecentColors.Clear();
                S.Save();
            })),
            Ui.Row("\uE8E5", L.T("Bild bearbeiten", "Edit an image"), L.T("Eine vorhandene Datei oder ein Projekt öffnen", "Open an existing file or project"), Ui.Button(null, L.T("Öffnen …", "Open …"), App.OpenImage)));
    }

    // ---- Darstellung

    private IEnumerable<UIElement> Look()
    {
        yield return Ui.Group(L.T("Aussehen", "Look"),
            Ui.Row("\uE790", L.T("Farben", "Colours"), L.T("System folgt der Einstellung von Windows", "System follows the Windows setting"),
                Ui.Segments([("auto", "System"), ("light", L.T("Hell", "Light")), ("warm", "Warm"), ("dark", L.T("Dunkel", "Dark"))], S.Theme, v =>
                {
                    S.Theme = v;
                    S.Save();
                    Design.Apply(v);
                })),
            Ui.Row("\uE774", L.T("Sprache", "Language"), null,
                Ui.Segments([("", "System"), ("de", "Deutsch"), ("en", "English")], S.Language, v =>
                {
                    S.Language = v;
                    S.Save();
                    L.Use(v);
                    App.BindKeys();
                    Dispatcher.BeginInvoke(() => App.Me.RebuildSettings("look"));
                })));
        yield return Ui.Group("Start",
            Ui.Row("\uE7E8", L.T("Mit Windows starten", "Start with Windows"), L.T("Still im Infobereich, damit die Tasten immer gehen", "Quietly in the tray, so the keys always work"), Ui.Switch(Autostart.IsOn, v => Autostart.Set(v, minimized: true))));
        yield return Ui.Group(L.T("Einstellungen", "Settings"),
            Ui.Row("\uE792", L.T("Einstellungen sichern", "Back up settings"), L.T("Tasten, Ziele, Vorlagen und mehr in einer Datei. Aufnahmen, Verlauf, Papierkorb und Updates gehören nicht dazu", "Keys, targets, presets and more in one file. Captures, history, recycle bin and updates are not included"), Ui.Button(null, L.T("Sichern …", "Back up …"), BackUp)),
            Ui.Row("\uE8E5", L.T("Einstellungen laden", "Load settings"), L.T("Aus einer gesicherten Datei, auch von einem anderen PC", "From a backup file, also from another PC"), Ui.Button(null, L.T("Laden …", "Load …"), LoadBackup)),
            Ui.Row("\uE72C", L.T("Auf Standard zurücksetzen", "Reset to defaults"), L.T("Aufnahmen bleiben, wo sie sind", "Your captures stay where they are"), Ui.Button(null, L.T("Zurücksetzen …", "Reset …"), Reset)));
    }

    internal void Reset()
    {
        if (S.Unread)
        {
            Ui.Ask(this, L.T("Nicht zurückgesetzt", "Not reset"), Settings.Locked, "OK");
            return;
        }
        if (Ui.Ask(this, L.T("Alles zurücksetzen?", "Reset everything?"), L.T("Tasten, Ziele, Ordner, Vorlagen und eigene Programme gehen auf den Anfangszustand. Verlauf und Papierkorb bleiben samt ihren Fristen, wie sie sind.", "Keys, targets, folder, presets and your programs return to their initial state. History and recycle bin stay as they are, including their limits."), L.T("Zurücksetzen", "Reset"), L.T("Abbrechen", "Cancel")) != 0) return;
        Take(Settings.Fresh(S));
    }

    /// <summary>Alle Einstellungen auf einmal austauschen.</summary>
    private void Take(Settings s)
    {
        App.Settings = s;
        S.Save();
        L.Use(S.Language);
        Design.Apply(S.Theme);
        App.BindKeys();
        Dispatcher.BeginInvoke(() => App.Me.RebuildSettings("look"));
    }

    private void BackUp()
    {
        var d = new Microsoft.Win32.SaveFileDialog { Title = L.T("Einstellungen sichern", "Back up settings"), Filter = "JSON|*.json", DefaultExt = ".json", FileName = L.T("Gimbo-Shot-Einstellungen", "Gimbo-Shot-settings") + $"-{DateTime.Now:yyyy-MM-dd}.json" };
        if (d.ShowDialog(this) != true) return;
        try
        {
            S.Export(d.FileName);
            Toast.Show(null, L.T("Einstellungen gesichert", "Settings backed up"), Path.GetFileName(d.FileName), null, actions: [(L.T("Im Ordner zeigen", "Show in folder"), () => App.Reveal(d.FileName))]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
            Ui.Ask(this, L.T("Nicht gesichert", "Not backed up"), e.Message, "OK");
        }
    }

    private void LoadBackup()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("Einstellungen laden", "Load settings"), Filter = "JSON|*.json" };
        if (d.ShowDialog(this) == true) LoadBackup(d.FileName);
    }

    private bool? Really(List<string> foreign)
    {
        string load = L.T("Laden", "Load"), stop = L.T("Abbrechen", "Cancel"), title = L.T("Diese Einstellungen laden?", "Load these settings?");
        var text = L.T("Sie ersetzen die jetzigen; der Stand von jetzt bleibt als Datei im Programmordner. Verlauf, Papierkorb und Updates bleiben so eingestellt wie hier.", "They replace the current ones; the current state is kept as a file in the program folder. History, recycle bin and updates stay as set here.");
        if (foreign.Count == 0) return Ui.Ask(this, title, text, load, stop) == 0 ? true : null;
        return Ui.Dialog(this, title, Listed(text, foreign), L.T("Ohne diese laden", "Load without them"), L.T("Mit allem laden", "Load everything"), stop) switch { 0 => false, 1 => true, _ => null };
    }

    /// <summary>Eine fremde Datei könnte sonst ein Programm unterschieben, das bei jeder Aufnahme startet.</summary>
    internal static FrameworkElement Listed(string text, List<string> foreign)
    {
        var list = Ui.Text(string.Join("\n", foreign));
        list.Margin = new(10, 8, 10, 8);
        return Ui.Down(Ui.Text(text), Ui.Text(L.T("\nDarin stehen Programme oder Ordner im Netz, die hier noch nicht eingerichtet sind. Übernimm sie nur, wenn du sie kennst:", "\nIt contains programs or network folders that aren't set up here yet. Only accept them if you know them:")),
            new Border { CornerRadius = new(8), Margin = new(0, 8, 0, 0), Child = new ScrollViewer { MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list } }.Res(Border.BackgroundProperty, "Field1"));
    }

    internal void LoadBackup(string file)
    {
        try
        {
            if (Settings.Restore(file, S, Settings.Dir, Really) is { } s) Take(s);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            App.Log(e);
            Ui.Ask(this, L.T("Nicht geladen", "Not loaded"), e.Message, "OK");
        }
    }

    // ---- Updates und Info

    private IEnumerable<UIElement> Info()
    {

        var (state, text) = App.UpdateWaits ? (true, Video.FfmpegUpdate.Working ? L.T("wartet auf das FFmpeg-Update", "waiting for the FFmpeg update") : L.T("wartet, bis Editoren und angeheftete Bilder zu sind", "waiting for editors and pinned images to close"))
            : App.Updating ? (true, L.T("wird installiert …", "installing …"))
            : App.UpdateError != null ? (false, App.UpdateError)
            : App.Update is { } u ? (true, L.T($"{u.VersionText} ist da", $"{u.VersionText} is available"))
            : App.UpdateChecked is { } t ? (false, L.T($"aktuell, geprüft {t:HH:mm}", $"up to date, checked {t:HH:mm}")) : (false, L.T("noch nicht geprüft", "not checked yet"));
        var act = App.Update != null
            ? Ui.Button("\uE896", L.T("Installieren", "Install"), () => _ = App.Me.InstallUpdate(), "Primary")
            : Ui.Button(null, L.T("Jetzt prüfen", "Check now"), () => _ = App.Me.CheckUpdate());
        act.IsEnabled = !App.Updating;
        yield return Ui.Group(L.T("Programm-Update", "Program update"),
            Ui.Row("\uE895", "Version " + Version, null, Ui.Across(Badge(text, state), act)),
            Ui.Row("\uE777", L.T("Automatisch aktualisieren", "Update automatically"), L.T("Prüft alle 6 Stunden bei GitHub und wartet, bis kein Bild offen ist", "Checks GitHub every 6 hours and waits until no image is open"), Sw(S.AutoUpdate, v => S.AutoUpdate = v)));
        yield return FfmpegGroup();

        var notes = ChangelogNotes.Load();
        if (notes.Count > 0)
        {
            var all = Ui.Button(null, L.T($"Alle {notes.Count} Versionen anzeigen …", $"Show all {notes.Count} versions …"), () => new ChangelogWindow(notes) { Owner = this }.ShowDialog(), "Link");
            all.HorizontalAlignment = HorizontalAlignment.Left;
            all.Margin = new(-5, 6, 0, 0);
            var body = ChangelogWindow.Notes(notes[0]);
            if (notes.Count > 1) body.Children.Add(all);
            yield return Ui.Group(L.T("Was ist neu", "What's new"), Ui.Row("\uE8F1", "Version " + notes[0].Version, null, null, body));
        }
        yield return Ui.Group(L.T("Über", "About"),
            Ui.Row("\uE72E", L.T("Bleibt auf deinem PC", "Stays on your PC"), L.T("Kein Konto, keine Werbung, kein Hochladen. Ins Internet geht nur die Update-Suche.", "No account, no ads, no uploads. Only the update check goes online.")),
            Ui.Row("\uE943", L.T("Quellcode", "Source code"), "GPL-3.0 · Hiarni", Ui.Button(null, "GitHub", () => Start("https://github.com/" + AppUpdate.Repo))),
            Ui.Row("\uE9D9", L.T("Fehlerprotokoll", "Error log"), L.T("Hilft, wenn etwas nicht geht", "Helps when something goes wrong"), Ui.Button(null, L.T("Ordner öffnen", "Open folder"), () =>
            {
                Directory.CreateDirectory(Settings.Dir);
                Start(Settings.Dir);
            })));
    }

    private static TextBlock Badge(string text, bool strong) => new TextBlock
    {
        Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 230, Margin = new(0, 0, 12, 0),
    }.Res(TextBlock.ForegroundProperty, strong ? "Link1" : "Text2");

    private static (bool Strong, string Text) FfmpegState() =>
        Video.FfmpegUpdate.Waiting ? (true, L.T("wartet, bis kein Video mehr offen ist", "waiting until no video is open"))
        : Video.FfmpegUpdate.Working ? (true, Video.FfmpegUpdate.Progress < 0.9 ? L.T($"wird geladen … {Video.FfmpegUpdate.Progress / 0.9:P0}", $"downloading … {Video.FfmpegUpdate.Progress / 0.9:P0}") : L.T("wird ausprobiert …", "trying it out …"))
        : Video.FfmpegUpdate.Checking ? (false, L.T("sieht nach …", "checking …"))
        : Video.FfmpegUpdate.Error is { } e ? (false, e)
        : Video.FfmpegUpdate.Offer is { } o ? (true, L.T($"{o.Version} ist da", $"{o.Version} is available"))
        : Video.FfmpegUpdate.Checked is { } t ? (false, L.T($"aktuell, geprüft {t:HH:mm}", $"up to date, checked {t:HH:mm}")) : (false, L.T("noch nicht geprüft", "not checked yet"));

    /// <summary>Das eingebaute FFmpeg: Fassung, Update und Rückweg.</summary>
    private FrameworkElement FfmpegGroup()
    {
        _ = Video.FfmpegUpdate.Look();
        var (strong, text) = FfmpegState();
        _moves = Badge(text, strong);
        var act = Video.FfmpegUpdate.Working ? Ui.Button(null, L.T("Abbrechen", "Cancel"), () => _ = Video.FfmpegUpdate.Stop())
            : Video.FfmpegUpdate.Offer != null ? Ui.Button("\uE896", L.T("Installieren", "Install"), () => Video.FfmpegUpdate.Ask(this), "Primary")
            : Ui.Button(null, L.T("Jetzt prüfen", "Check now"), () => _ = Video.FfmpegUpdate.Check());
        act.IsEnabled = !Video.FfmpegUpdate.Checking;
        var built = Video.FfmpegUpdate.Number(Video.Ffmpeg.BuiltVersion);
        var from = Video.Ffmpeg.Refused ? L.T("Die nachgeladene Fassung startet nicht, es gilt die eingebaute", "The downloaded version does not start, the built-in one is used")
            : Video.FfmpegUpdate.Active == null ? built == null ? L.T("Vom PC, macht die Videos", "From this PC, makes the videos") : L.T("Eingebaut, macht die Videos", "Built in, makes the videos")
            : L.T("Nachgeladen, macht die Videos", "Downloaded, makes the videos") + (built == null ? "" : L.T($". Eingebaut ist {built}", $". Built in: {built}"));
        return Ui.Group(L.T("FFmpeg-Update", "FFmpeg update"),
            Ui.Row("\uE714", ("FFmpeg " + Video.FfmpegUpdate.Current).Trim(), from, Ui.Across(_moves, act)),
            Video.FfmpegUpdate.CanGoBack ? Ui.Row("\uE7A7", L.T("Zurück zur vorigen Fassung", "Back to the previous version"), L.T("Falls Videos seit dem Update nicht mehr gelingen", "If videos no longer work since the update"), Ui.Button(null, L.T("Zurückstellen", "Switch back"), () =>
            {
                if (Video.FfmpegUpdate.InUse()) Ui.Ask(this, L.T("Gerade ist ein Video offen", "A video is open right now"), L.T("Schließe es zuerst, es braucht noch die jetzige Fassung.", "Close it first, it still needs the current version."), "OK");
                else Video.FfmpegUpdate.GoBack();
            })) : null,
            Ui.Row("\uE777", L.T("Täglich nach neuem FFmpeg sehen", "Look for a new FFmpeg every day"), L.T("Installiert wird nur, wenn du zustimmst", "It is only installed if you agree"), Sw(S.FfmpegCheck, v => S.FfmpegCheck = v)));
    }

    private static void Start(string what)
    {
        try
        {
            Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            App.Log(e);
        }
    }
}
