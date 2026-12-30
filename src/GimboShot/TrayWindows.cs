using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GimboShot.Capture;
using GimboShot.Output;
using GimboShot.Services;

namespace GimboShot;

/// <summary>Rechtsklick aufs Symbol im Infobereich.</summary>
public sealed class TrayMenu : TrayPane
{
    public TrayMenu() : base(296)
    {
        var s = App.Settings;
        var state = new TextBlock { Text = App.KeyWarning ?? L.T("bereit", "ready"), Style = Ui.Style("Sub"), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        var head = new DockPanel { Margin = new(14, 12, 14, 10) };
        var badge = Ui.Badge(30);
        badge.Margin = new(0, 0, 10, 0);
        head.Children.Add(badge);
        head.Children.Add(Ui.Down(Ui.Text("Gimbo Shot", "Title"), state));
        var p = Ui.Down(Ui.BrandLine(), head);
        p.Margin = new(0, 0, 0, 6);
        void Add(UIElement icon, string text, string? key, Action run) => p.Children.Add(MenuRow(icon, text, key, () =>
        {
            CloseOnce();
            run();
        }));
        void Glyph(string g, string text, Action run, string color = "Link1") => Add(Ui.Glyph(g, 15, color), text, null, run);
        void Rule() => p.Children.Add(Ui.Rule(new(12, 5, 12, 5)));
        string? Key(string k) => k.Length > 0 ? Hotkeys.Show(k) : null;

        Add(Small(Icons.Shot), L.T("Bereich aufnehmen", "Capture region"), Key(s.KeyRegion), () => Shooter.Take(Mode.Region));
        Add(Small(Icons.Again), L.T("Letzter Bereich", "Last region"), Key(s.KeyLast), () => Shooter.Take(Mode.Last));
        Add(Small(Icons.Window), L.T("Fenster aussuchen", "Pick a window"), null, () => Shooter.Take(Mode.PickWindow));
        Add(Small(Icons.Element), L.T("Elemente aussuchen", "Pick elements"), Key(s.KeyElement), () => Shooter.Take(Mode.Element));
        Add(Small(Icons.Screen), L.T("Ganzer Bildschirm", "Full screen"), Key(s.KeyScreen), () => Shooter.Take(Mode.Screen));
        Add(Small(Icons.Scroll), L.T("Scrollend aufnehmen", "Scrolling capture"), Key(s.KeyScroll), () => Shooter.Take(Mode.Scroll));
        Add(Small(Icons.Film), Video.VideoBar.Running ? L.T("Video beenden", "Finish video") : L.T("Video aufnehmen", "Record video"), Key(s.KeyVideo), Video.VideoBar.Toggle);
        Glyph("\uE8D2", L.T("Text vom Bildschirm holen", "Grab text from screen"), () => Shooter.Take(Mode.Text));
        Glyph("\uED14", L.T("QR-Code lesen", "Read QR code"), () => Shooter.Take(Mode.Code));
        if (s.Presets.Count > 0)
        {
            Rule();
            foreach (var preset in s.Presets.Take(6)) Add(Ui.Glyph("\uE734", 15, "Link1"), preset.Name, Key(preset.Key), () => Shooter.Take(preset.Mode, preset));
        }
        Rule();
        Add(Small(Icons.Steps), GuideBar.Running ? L.T("Anleitung fertigstellen", "Finish guide") : L.T("Anleitung aufzeichnen", "Record a guide"), Key(s.KeyGuide), GuideBar.Toggle);
        Add(Small(Icons.Compare), Shooter.Before != null ? L.T("Nachher aufnehmen", "Capture after") : L.T("Vorher/Nachher vergleichen", "Compare before/after"), Key(s.KeyCompare), () => Shooter.Take(Mode.Compare));
        if (Shooter.Before != null) Glyph("\uE711", L.T("Vergleich abbrechen", "Cancel comparison"), Shooter.ForgetBefore, "Text2");
        Add(Ui.Glyph("\uE81C", 15, "Link1"), L.T("Verlauf", "History"), Key(s.KeyHistory), () => App.ShowHistory());
        Rule();
        Glyph("\uE8E5", L.T("Bild oder Video öffnen …", "Open image or video …"), App.OpenImage);
        Glyph("\uE77F", L.T("Bild aus der Zwischenablage", "Image from clipboard"), App.OpenClipboard);
        Glyph("\uE8B7", L.T("Ordner öffnen", "Open folder"), App.OpenFolder);
        Rule();
        Glyph("\uE713", L.T("Einstellungen", "Settings"), () => App.Me.ShowSettings());
        if (App.Updating) Glyph("\uE896", L.T("Update wird installiert …", "Installing update …"), () => { });
        else if (App.Update is { } u) Glyph("\uE896", L.T($"Update {u.VersionText} installieren", $"Install update {u.VersionText}"), () => _ = App.Me.InstallUpdate());
        if (Video.FfmpegUpdate.Asks) Glyph("\uE896", L.T($"FFmpeg {Video.FfmpegUpdate.Offer!.Version} installieren …", $"Install FFmpeg {Video.FfmpegUpdate.Offer.Version} …"), () => Video.FfmpegUpdate.Ask(null));
        Glyph("\uE7E8", L.T("Beenden", "Quit"), App.Me.Quit);
        Body = new ScrollViewer { Content = p, MaxHeight = SystemParameters.WorkArea.Height - 24, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; // mit Vorlagen auf kleinen Bildschirmen
        Loaded += (_, _) =>
        {
            var m = Native.Mouse;
            Place(m.X, m.Y, above: true);
            MoveFocus(new(System.Windows.Input.FocusNavigationDirection.First)); // Pfeiltasten und Enter gehen sofort
        };
    }
}

/// <summary>Linksklick aufs Symbol: aufnehmen, letzte Aufnahmen, Ordner.</summary>
public sealed class Flyout : TrayPane
{
    public Flyout() : base(372)
    {
        var s = App.Settings;
        var head = new DockPanel { Margin = new(16, 14, 16, 14) };
        var badge = Ui.Badge(42);
        badge.Margin = new(0, 0, 12, 0);
        head.Children.Add(badge);
        var state = Ui.Down(Ui.Text("Gimbo Shot", "Title"), Ui.Text(App.KeyWarning ?? L.T($"{Hotkeys.Show(s.KeyRegion)} nimmt einen Bereich auf", $"{Hotkeys.Show(s.KeyRegion)} captures a region")));
        state.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(state);

        var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new(12, 0, 12, 7) };
        void Tile(string icon, string name, Mode mode, Action? run = null)
        {
            var c = Ui.Down(new Viewbox { Width = 24, Height = 24, Child = Ui.Line(icon, 20, (Brush)FindResource("Link1")) },
                new TextBlock { Text = name, FontSize = 11.5, Margin = new(0, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            var b = new Button { Style = Ui.Style("Btn"), Content = c, Padding = new(2, 10, 2, 9), Margin = new(3, 0, 3, 6), HorizontalAlignment = HorizontalAlignment.Stretch };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) =>
            {
                CloseOnce();
                if (run != null) run();
                else Shooter.Take(mode);
            };
            tiles.Children.Add(b);
        }
        Tile(Icons.Shot, L.T("Bereich", "Region"), Mode.Region);
        Tile(Icons.Again, L.T("Letzter", "Last"), Mode.Last);
        Tile(Icons.Window, L.T("Fenster", "Window"), Mode.PickWindow);
        Tile(Icons.Element, "Element", Mode.Element);
        Tile(Icons.Screen, L.T("Bildschirm", "Screen"), Mode.Screen);
        Tile(Icons.Film, Video.VideoBar.Running ? L.T("Video beenden", "Finish video") : "Video", Mode.Video, Video.VideoBar.Toggle);

        var p = Ui.Down(Ui.BrandLine(), head, tiles);
        // Ein Netzlaufwerk, das nicht antwortet, soll die Karte nicht aufhalten
        var latest = App.Library.Entries.Take(40).ToList();
        var look = Task.Run(() => latest.Where(e => File.Exists(e.Path)).Take(4).ToList());
        var recent = look.Wait(250) ? look.Result : [];
        if (recent.Count > 0)
        {
            var bar = new DockPanel { Margin = new(16, 2, 12, 4) };
            bar.Children.Add(Ui.Button(null, L.T("Alle anzeigen", "Show all"), () =>
            {
                CloseOnce();
                App.ShowHistory();
            }, "Link").At(Dock.Right));
            var t = Ui.Text(L.T("ZULETZT", "RECENT"), "Group");
            t.Margin = new(0);
            t.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(t);
            p.Children.Add(bar);
            foreach (var f in recent) p.Children.Add(Recent(f));
        }

        var folder = new DockPanel();
        folder.Children.Add(new Border { Width = 32, Margin = new(0, 0, 10, 0), Child = Ui.Glyph("\uE8B7", 18, "Link1") });
        folder.Children.Add(Ui.Button(null, L.T("Öffnen", "Open"), () =>
        {
            CloseOnce();
            App.OpenFolder();
        }).At(Dock.Right));
        var where = Ui.Down(Ui.Text(L.T("Ordner", "Folder"), "Title"), new TextBlock { Text = s.Folder, Style = Ui.Style("Sub"), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = s.Folder });
        where.Margin = new(0, 0, 10, 0);
        folder.Children.Add(where);
        p.Children.Add(new Border { Style = Ui.Style("Card"), Margin = new(12, 8, 12, 12), Padding = new(10), Child = folder });

        void Offer(string text, Action run)
        {
            var b = Ui.Button("\uE896", text, run, "Link");
            b.Margin = new(14, 0, 14, 10);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(b);
        }
        if (App.Update is { } u) Offer(L.T($"Update {u.VersionText} installieren", $"Install update {u.VersionText}"), () => _ = App.Me.InstallUpdate());
        if (Video.FfmpegUpdate.Asks)
            Offer(L.T($"FFmpeg {Video.FfmpegUpdate.Offer!.Version} installieren …", $"Install FFmpeg {Video.FfmpegUpdate.Offer.Version} …"), () =>
            {
                CloseOnce();
                Video.FfmpegUpdate.Ask(null);
            });

        var foot = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new(10) };
        void Foot(string g, string t, Thickness m, Action run)
        {
            var b = Ui.Button(g, t, () =>
            {
                CloseOnce();
                run();
            });
            b.Margin = m;
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            foot.Children.Add(b);
        }
        Foot("\uE713", L.T("Einstellungen", "Settings"), new(0, 0, 4, 0), () => App.Me.ShowSettings());
        Foot("\uE7E8", L.T("Beenden", "Quit"), new(4, 0, 0, 0), App.Me.Quit);
        p.Children.Add(new Border { BorderThickness = new(0, 1, 0, 0), Child = foot }.Res(Border.BorderBrushProperty, "Line1").Res(Border.BackgroundProperty, "Side1"));
        Body = p;
        Loaded += (_, _) =>
        {
            var m = Native.Mouse;
            Place(m.X, m.Y, above: true, corner: true);
        };
    }

    private Button Recent(Entry entry)
    {
        var file = entry.Path;
        var d = new DockPanel();
        d.Children.Add(new Border { Width = 52, Height = 34, CornerRadius = new(5), Margin = new(0, 0, 12, 0) }.With(b => HistoryWindow.Load(b, file, 160, Stretch.UniformToFill)));
        d.Children.Add(Ui.Down(new TextBlock { Text = entry.Name, Style = Ui.Style("Title"), FontSize = 12.5, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis },
            Ui.Text(entry.Time.ToString("g"))));
        var b = new Button { Style = Ui.Style("MenuRow"), Content = d, Padding = new(10, 5, 10, 5) };
        var film = Video.Film.Is(file);
        DragOut.From(b, () => [file]);
        Ui.Tip(b, L.T("Öffnen oder in ein anderes Programm ziehen; Rechtsklick für mehr", "Open or drag into another program; right-click for more"));
        b.Click += (_, _) =>
        {
            CloseOnce();
            App.View(file);
        };
        b.ContextMenu = Ui.Menu((film ? "\uE714" : "\uE70F", film ? L.T("Ansehen und kürzen", "View and trim") : L.T("Im Editor öffnen", "Open in editor"), null, () => App.Open(file)),
            ("\uE8C8", L.T("Kopieren", "Copy"), null, () => _ = CopyFile(file)),
            ("\uE71B", L.T("Pfad kopieren", "Copy path"), null, async () => await Targets.SetClipboard(new DataObject(DataFormats.UnicodeText, file))),
            ("\uE838", L.T("Im Ordner zeigen", "Show in folder"), null, () => App.Reveal(file)));
        return b;
    }

    private static async Task CopyFile(string file)
    {
        try
        {
            await Targets.CopyFile(file);
        }
        catch (Exception e)
        {
            App.Log(e);
            Toast.Show(null, L.T("Das lässt sich nicht kopieren", "Can't copy this"), System.IO.Path.GetFileName(file) + ": " + e.Message, null, error: true);
        }
    }
}

/// <summary>Nach der Aufnahme an der Maus: wohin damit? Bleibt offen, bis man sich entscheidet, sonst wäre die Aufnahme weg.</summary>
public sealed class TargetMenu : TrayPane
{
    private readonly Shot _shot;

    public TargetMenu(Shot shot) : base(290)
    {
        _shot = shot;
        CloseOnDeactivate = false;
        // Bleibt es offen, während die nächste Aufnahme läuft, soll es nicht mit aufs Bild
        SourceInitialized += (_, _) => Native.SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, 0x11);
        var img = new Border
        {
            Height = Math.Clamp(258.0 * shot.Image.PixelHeight / shot.Image.PixelWidth, 40, 140), Margin = new(12, 12, 12, 8), CornerRadius = new(7),
            Background = new ImageBrush(shot.Image) { Stretch = Stretch.Uniform },
        };
        var size = Ui.Text($"{shot.Image.PixelWidth} × {shot.Image.PixelHeight}");
        size.HorizontalAlignment = HorizontalAlignment.Center;
        size.Margin = new(0, 0, 0, 6);
        var p = Ui.Down(Ui.BrandLine(), img, size);
        p.Margin = new(0, 0, 0, 6);
        var n = 0;
        foreach (var t in Targets.All())
        {
            n++;
            var key = n < 10 ? n.ToString() : n == 10 ? "0" : null;
            p.Children.Add(MenuRow(Ui.Glyph(t.Glyph, 15, "Link1"), t.Name, key, () => Choose(t)));
        }
        p.Children.Add(Ui.Rule(new(12, 5, 12, 5)));
        p.Children.Add(MenuRow(Ui.Glyph("\uE711", 14, "Text2"), L.T("Verwerfen", "Discard"), "Esc", CloseOnce));
        Body = p;
        PreviewKeyDown += (_, e) =>
        {
            var i = e.Key is >= System.Windows.Input.Key.D1 and <= System.Windows.Input.Key.D9 ? e.Key - System.Windows.Input.Key.D1
                : e.Key is >= System.Windows.Input.Key.NumPad1 and <= System.Windows.Input.Key.NumPad9 ? e.Key - System.Windows.Input.Key.NumPad1 : -1;
            if (e.Key is System.Windows.Input.Key.D0 or System.Windows.Input.Key.NumPad0) i = 9;
            if (i < 0 || i >= Targets.All().Count) return;
            e.Handled = true;
            Choose(Targets.All()[i]);
        };
        Loaded += (_, _) => MoveFocus(new(System.Windows.Input.FocusNavigationDirection.First));
    }

    public void Open()
    {
        Show();
        var m = Native.Mouse;
        Place(m.X + 4, m.Y + 4, above: false);
        Activate();
    }

    private async void Choose(Target t)
    {
        if (IsClosing) return;
        Hide();
        // „Speichern unter“ abgebrochen oder kein Text gefunden: Auswahl wieder zeigen statt die Aufnahme zu verlieren
        if (await Targets.Run(t.Id, _shot) || _shot.Asked != Guard.Answer.Stop && t.Id is not ("saveas" or "text" or "table" or "code" or "print" or "mail")) CloseOnce();
        else
        {
            await Overlay.Gone();
            Show();
            Activate();
        }
    }
}

/// <summary>Eigene Meldung unten rechts: nimmt nie den Fokus und erscheint nie auf einer Aufnahme.</summary>
public sealed class Toast : TrayPane
{
    private static readonly List<Toast> Stack = [];
    private readonly DispatcherTimer _timer;

    private Toast(BitmapSource? image, string title, string text, string? path, bool error, Action? click, Uri? link, (string Name, Action Run)[]? actions) : base(364)
    {
        CloseOnDeactivate = false;
        ShowActivated = false;
        var d = new DockPanel { Margin = new(14, 13, 10, 13) };
        d.Children.Add(image != null
            ? new Border { Width = 72, Height = 50, CornerRadius = new(6), Margin = new(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center, Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill } }
            : new Border { Margin = new(0, 0, 13, 0), Child = Ui.Badge(40) });
        var x = Ui.Button("\uE711", null, CloseOnce, "Ghost").At(Dock.Right);
        x.VerticalAlignment = VerticalAlignment.Top;
        Ui.Tip(x, L.T("Schließen", "Close"));
        d.Children.Add(x);
        var info = new TextBlock { Text = text, Style = Ui.Style("Sub"), MaxHeight = 50, TextTrimming = TextTrimming.CharacterEllipsis };
        var t = Ui.Text(title, "Title");
        if (error) t.Foreground = new SolidColorBrush(Design.IsDark ? Color.FromRgb(0xFF, 0x8F, 0x8F) : Color.FromRgb(0xB3, 0x26, 0x1E));
        var body = Ui.Down(t, info);
        body.VerticalAlignment = VerticalAlignment.Center;
        if (path != null)
        {
            var links = Ui.Across(Ui.Button(null, L.T("Im Ordner zeigen", "Show in folder"), () => Go(() => App.Reveal(path)), "Link"),
                path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                    ? Ui.Button(null, L.T("Öffnen", "Open"), () => Go(() => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose()), "Link")
                    : Ui.Button(null, Video.Film.Is(path) || path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) ? L.T("Öffnen", "Open") : L.T("Bearbeiten", "Edit"), () => Go(() => App.View(path)), "Link"));
            links.Margin = new(-5, 3, 0, -3);
            body.Children.Add(links);
        }
        if (link != null)
        {
            // Die Adresse, zu der es wirklich geht: im Text darüber könnte sie abgeschnitten oder verkleidet sein
            var open = Ui.Button("\uE8A7", L.T($"{link.IdnHost} öffnen", $"Open {link.IdnHost}"), () => Go(() => Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true })?.Dispose()), "Link");
            open.Margin = new(-5, 3, 0, -3);
            open.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(open);
        }
        if (actions != null)
        {
            var row = Ui.Across([.. actions.Select(a => Ui.Button(null, a.Name, () => Go(a.Run), "Link"))]);
            row.Margin = new(-5, 3, 0, -3);
            body.Children.Add(row);
        }
        d.Children.Add(body);
        var p = Ui.Down(Ui.BrandLine(), d);
        if (click != null)
        {
            p.Cursor = System.Windows.Input.Cursors.Hand;
            p.Background = Brushes.Transparent;
            p.MouseLeftButtonUp += (_, _) => Go(click);
        }
        Body = p;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000 | 0x80 /* NOACTIVATE, TOOLWINDOW */);
            Native.SetWindowDisplayAffinity(h, 0x11 /* EXCLUDEFROMCAPTURE */);
        };
        _timer = new() { Interval = TimeSpan.FromSeconds(actions != null ? 20 : error || click != null || link != null ? 10 : 5) };
        _timer.Tick += (_, _) =>
        {
            if (!IsMouseOver) CloseOnce();
        };
        Loaded += (_, _) => _timer.Start();
        Closed += (_, _) =>
        {
            _timer.Stop();
            Stack.Remove(this);
            Arrange();
        };
    }

    private void Go(Action a)
    {
        CloseOnce();
        a();
    }

    private static void Arrange()
    {
        var up = 0;
        var m = Native.Mouse;
        foreach (var t in Stack.AsEnumerable().Reverse())
        {
            t.Place(m.X, m.Y, above: true, bottomOffset: up, corner: true);
            Native.GetWindowRect(new WindowInteropHelper(t).Handle, out var r);
            up += r.Bottom - r.Top + 8;
        }
    }

    public static void Show(BitmapSource? image, string title, string text, string? path, bool error = false, Action? click = null, Uri? link = null, bool routine = false, (string Name, Action Run)[]? actions = null)
    {
        // Abschalten lässt sich nur die Bestätigung nach dem Speichern oder Kopieren, nicht ein Ergebnis oder ein Problem
        if (routine && !App.Settings.Notify) return;
        var t = new Toast(image, title, text, path, error, click, link, actions);
        Stack.Add(t);
        t.Show();
        while (Stack.Count > 3) Stack[0].CloseOnce();
        Arrange();
    }
}
