using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GimboShot.Output;
using GimboShot.Services;

namespace GimboShot;

/// <summary>Alle Aufnahmen mit Suche über den Text im Bild, daneben der Papierkorb.</summary>
public sealed class HistoryWindow : Window
{
    private readonly TextBox _search = new() { VerticalAlignment = VerticalAlignment.Center, Padding = new(34, 7, 10, 7), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ListBox _list = new() { SelectionMode = SelectionMode.Extended, BorderThickness = new(0), Background = Brushes.Transparent, Padding = new(14, 6, 6, 14) };
    private readonly Border _tabs = new();
    private readonly StackPanel _empty = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 420 };
    private readonly WrapPanel _actions = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock _info = Ui.Text("");
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private List<object> _all = [];
    private bool _trash;
    private Kind _kind;
    private readonly Border _kinds = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new(20, 0, 16, 10) };

    private enum Kind { All, Pictures, Films, Favorites }

    private static Library Lib => App.Library;

    public HistoryWindow() : this(false) { }

    public HistoryWindow(bool trash)
    {
        _trash = trash;
        Title = L.T("Gimbo Shot · Verlauf", "Gimbo Shot · History");
        Icon = new BitmapImage(new Uri("pack://application:,,,/GimboShot;component/Assets/icon-32.png"));
        Width = Math.Min(1080, SystemParameters.WorkArea.Width - 40);
        Height = Math.Min(740, SystemParameters.WorkArea.Height - 40);
        MinWidth = 620;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Design.Dress(this);

        var lens = Ui.Glyph("\uE721", 14, "Text2");
        lens.HorizontalAlignment = HorizontalAlignment.Left;
        lens.Margin = new(12, 0, 0, 0);
        lens.IsHitTestVisible = false;
        var hint = Ui.Text(L.T("Suchen: Text im Bild, Titel oder Datum", "Search: text in the image, title or date"));
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.Margin = new(36, 0, 0, 0);
        hint.IsHitTestVisible = false;
        _search.TextChanged += (_, _) =>
        {
            hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _typing.Stop();
            _typing.Start();
        };
        System.Windows.Automation.AutomationProperties.SetName(_search, L.T("Suchen", "Search"));
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            Fill();
        };
        var settings = Ui.Button("\uE713", null, () => App.Me.ShowSettings("history"), "Ghost");
        Ui.Tip(settings, L.T("Fristen und Papierkorb einstellen", "Set time limits and recycle bin"));
        settings.Margin = new(8, 0, 0, 0);
        _tabs.Margin = new(0, 0, 14, 0);
        var top = new DockPanel { Margin = new(20, 12, 16, 10) };
        top.Children.Add(_tabs);
        top.Children.Add(settings.At(Dock.Right));
        top.Children.Add(new Grid { Children = { _search, hint, lens } });

        _list.ItemsPanel = new(new FrameworkElementFactory(typeof(TilePanel)));
        ScrollViewer.SetCanContentScroll(_list, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        System.Windows.Automation.AutomationProperties.SetName(_list, L.T("Aufnahmen", "Captures"));
        _list.SelectionChanged += (_, _) => ShowActions();
        _list.MouseDoubleClick += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left && (e.OriginalSource as DependencyObject) is { } o && ItemsControl.ContainerFromElement(_list, o) is ListBoxItem) OpenChosen();
        };
        _list.KeyDown += (_, e) =>
        {
            e.Handled = true;
            if (e.Key == Key.Enter) OpenChosen();
            else if (e.Key == Key.Delete) DeleteChosen();
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && !_trash) CopyChosen();
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.None && !_trash) StarChosen();
            else e.Handled = false;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control || e.Key == Key.F3) _search.Focus();
            else if (e.Key == Key.Escape && _search.Text.Length > 0) _search.Clear();
            else if (e.Key == Key.Escape) Close();
            else return;
            e.Handled = true;
        };

        _info.VerticalAlignment = VerticalAlignment.Center;
        _info.TextWrapping = TextWrapping.NoWrap;
        _info.TextTrimming = TextTrimming.CharacterEllipsis;
        var foot = new DockPanel { Margin = new(20, 8, 14, 8), MinHeight = 34 };
        foot.Children.Add(_actions.At(Dock.Right));
        foot.Children.Add(_info);
        var root = new DockPanel();
        root.Children.Add(Ui.Down(top, _kinds).At(Dock.Top));
        root.Children.Add(new Border { BorderThickness = new(0, 1, 0, 0), Child = foot }.Res(Border.BorderBrushProperty, "Line1").At(Dock.Bottom));
        root.Children.Add(new Border { BorderThickness = new(0, 1, 0, 0), Child = new Grid { Children = { _list, _empty } } }.Res(Border.BorderBrushProperty, "Line1").Res(Border.BackgroundProperty, "Side1"));
        Content = root;

        Lib.Changed += OnChanged;
        Closed += (_, _) =>
        {
            Lib.Changed -= OnChanged;
            _typing.Stop();
            ClearCards(); // liest ein anderes Programm die Bedienelemente mit, hält Windows das geschlossene Fenster fest: dann wenigstens ohne Bilder
        };
        Loaded += (_, _) =>
        {
            _search.Focus();
            if (!Settings.ReadOnly) _ = Lib.ReadTexts(); // Texte, die noch fehlen
        };
        Go(trash);
    }

    private bool _quiet;

    private void OnChanged()
    {
        if (_quiet) return;
        _quiet = true; // mehrere Änderungen hintereinander nur einmal zeigen
        Dispatcher.BeginInvoke(() =>
        {
            _quiet = false;
            if (IsLoaded) Fill(keep: true);
        }, DispatcherPriority.Background);
    }

    public void Go(bool trash)
    {
        _trash = trash;
        Tabs();
        Fill();
    }

    private void Tabs()
    {
        var n = Lib.Trash.Count;
        _tabs.Child = n > 0 || _trash || App.Settings.TrashMode == "own"
            ? Ui.Segments([(false, L.T("Aufnahmen", "Captures")), (true, L.T("Papierkorb", "Recycle bin") + (n > 0 ? $" ({n})" : ""))], _trash, v => Dispatcher.BeginInvoke(() => Go(v)))
            : null;
        var stars = Lib.Entries.Count(e => e.Favorite);
        _kinds.Visibility = _trash ? Visibility.Collapsed : Visibility.Visible;
        _kinds.Child = Ui.Segments([(Kind.All, L.T("Alle", "All")), (Kind.Pictures, L.T("Bilder", "Images")), (Kind.Films, "Videos"), (Kind.Favorites, L.T("Favoriten", "Favourites") + (stars > 0 ? $" ({stars})" : ""))], _kind, v => Dispatcher.BeginInvoke(() =>
        {
            _kind = v;
            Fill();
        }));
    }

    private void Fill(bool keep = false)
    {
        var chosen = keep ? _list.SelectedItems.OfType<ListBoxItem>().Select(i => i.Tag).ToHashSet() : [];
        var offset = keep && Scroller is { } s ? s.VerticalOffset : 0;
        if (keep) Tabs();
        var q = _search.Text.Trim();
        var before = _all;
        if (_trash)
        {
            var hit = Library.Search(Lib.Trash.Select(t => t.Entry), q).ToHashSet();
            _all = [.. Lib.Trash.Where(t => hit.Contains(t.Entry)).OrderByDescending(t => t.Deleted)];
        }
        else _all = [.. Library.Search(Lib.Entries, q).Where(e => _kind switch { Kind.Pictures => !Video.Film.Is(e.Path), Kind.Films => Video.Film.Is(e.Path), Kind.Favorites => e.Favorite, _ => true })];
        if (keep && _all.SequenceEqual(before))
        {
            ShowActions(); // nur Text oder ein Stern dazugekommen: die Bilder nicht neu laden
            foreach (TileItem i in _list.Items) Mark(i);
            return;
        }
        var focus = keep && _list.IsKeyboardFocusWithin ? Math.Max(0, _list.SelectedIndex) : -1;
        ClearCards();
        foreach (var x in _all) _list.Items.Add(Card(x, q));
        if (chosen.Count > 0)
            foreach (ListBoxItem i in _list.Items)
                if (chosen.Contains(i.Tag)) _list.SelectedItems.Add(i);
        if (keep) Scroller?.ScrollToVerticalOffset(offset);
        else Scroller?.ScrollToTop();
        // Nach dem Löschen geht es mit den Pfeiltasten an derselben Stelle weiter
        if (focus >= 0 && _list.Items.Count > 0) Dispatcher.BeginInvoke(() =>
        {
            if (_list.Items.Count == 0) return;
            var i = (UIElement)_list.Items[Math.Min(focus, _list.Items.Count - 1)]!;
            _list.ScrollIntoView(i);
            i.Focus();
        }, DispatcherPriority.Loaded);
        Empty(q);
        ShowActions();
    }

    private ScrollViewer? Scroller => VisualTreeHelper.GetChildrenCount(_list) > 0 ? Find(_list) : null;

    private static ScrollViewer? Find(DependencyObject d)
    {
        if (d is ScrollViewer s) return s;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            if (Find(VisualTreeHelper.GetChild(d, i)) is { } r) return r;
        return null;
    }

    private void Empty(string q)
    {
        _empty.Children.Clear();
        _empty.Visibility = _all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_all.Count > 0) return;
        var (glyph, title, text) = q.Length > 0 ? ("\uE721", L.T("Nichts gefunden", "Nothing found"), L.T("Probier ein kürzeres oder anderes Wort.", "Try a shorter or different word."))
            : !_trash && _kind == Kind.Favorites ? ("\uE734", L.T("Noch keine Favoriten", "No favourites yet"), L.T("Aufnahme anklicken und F drücken. Das Aufräumen löscht sie dann nie.", "Click a capture and press F. Automatic cleanup then never deletes it."))
            : !_trash && _kind != Kind.All && Lib.Entries.Count > 0 ? (_kind == Kind.Films ? "\uE714" : "\uE91B", _kind == Kind.Films ? L.T("Keine Videos im Verlauf", "No videos in the history") : L.T("Keine Bilder im Verlauf", "No images in the history"), "")
            : _trash ? ("\uE74D", L.T("Der Papierkorb ist leer", "The recycle bin is empty"), "")
            : !App.Settings.KeepHistory ? ("\uE81C", L.T("Der Verlauf ist abgeschaltet", "History is turned off"), L.T("Einschalten kannst du ihn unter Einstellungen › Verlauf.", "Turn it on under Settings › History."))
            : ("\uE81C", L.T("Noch keine Aufnahmen", "No captures yet"), L.T("Was du speicherst, erscheint hier.", "Whatever you save appears here."));
        var g = Ui.Glyph(glyph, 34, "Text2");
        g.Margin = new(0, 0, 0, 12);
        var t = Ui.Text(title, "Title");
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var b = Ui.Text(text);
        b.TextAlignment = TextAlignment.Center;
        b.Margin = new(0, 4, 0, 0);
        _empty.Children.Add(g);
        _empty.Children.Add(t);
        _empty.Children.Add(b);
    }

    // ---- Karten

    private void ClearCards()
    {
        foreach (TileItem i in _list.Items) i.Empty();
        _list.Items.Clear();
    }

    /// <summary>Zieht die Aufnahme hinaus, oder alle gewählten, wenn sie dazugehört.</summary>
    private void Draggable(ListBoxItem i)
    {
        // Ein Druck auf eine von mehreren gewählten höbe die Auswahl sonst schon vor dem Ziehen auf
        var wait = false;
        i.PreviewMouseLeftButtonDown += (_, a) =>
        {
            wait = i.IsSelected && _list.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None && a.ClickCount == 1;
            a.Handled = wait;
        };
        i.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (!wait) return;
            wait = false;
            _list.UnselectAll();
            i.IsSelected = true;
            i.Focus();
        };
        DragOut.From(i, () =>
        {
            wait = false;
            return i.IsSelected ? [.. Chosen<Entry>().Select(e => e.Path)] : [((Entry)i.Tag).Path];
        });
    }

    private ListBoxItem Card(object x, string query)
    {
        var e = x as Entry ?? ((Trashed)x).Entry;
        var i = new TileItem(gone => Body(x, e, query, gone)) { Tag = x, Style = Ui.Style("Tile"), Width = 214, Margin = new(4), Padding = new(9), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top };
        if (x is Entry) Draggable(i);
        Mark(i);
        i.PreviewMouseRightButtonDown += (_, _) =>
        {
            if (!i.IsSelected)
            {
                _list.UnselectAll();
                i.IsSelected = true;
            }
        };
        i.ContextMenuOpening += (_, _) => i.ContextMenu = MenuFor();
        i.ContextMenu = new();
        return i;
    }

    /// <summary>Stern auf der Karte und im Namen für Bildschirmleser.</summary>
    private static void Mark(TileItem i)
    {
        var on = i.Tag is Entry { Favorite: true };
        System.Windows.Automation.AutomationProperties.SetName(i, (i.Tag as Entry ?? ((Trashed)i.Tag).Entry).Name + ", " + When(i.Tag) + (on ? L.T(", Favorit", ", favourite") : ""));
        if (i.Content is StackPanel { Children: [Grid { Children: [_, _, var star] }, ..] }) star.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string When(object x) => x is Trashed d ? Rest(d) : Day(((Entry)x).Time) + (((Entry)x).Own ? L.T("  ·  nicht gespeichert", "  ·  not saved") : "");

    private StackPanel Body(object x, Entry e, string query, CancellationToken gone)
    {
        var file = x is Trashed t ? Lib.FileOf(t) : e.Path;
        var pic = new Border { Height = 124, CornerRadius = new(7), ClipToBounds = true }.Res(Border.BackgroundProperty, "Field1");
        var name = new TextBlock { Text = e.Name, Style = Ui.Style("Title"), FontSize = 12.5, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 8, 0, 0) };
        var badge = new Border();
        var star = new Border { Width = 26, Height = 26, CornerRadius = new(13), Child = Ui.Glyph("\uE735", 12).With(g => g.Foreground = Brushes.White), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(6), Visibility = x is Entry { Favorite: true } ? Visibility.Visible : Visibility.Collapsed }.Res(Border.BackgroundProperty, "Accent1");
        var body = Ui.Down(new Grid { Children = { pic, badge, star } }, name, One(When(x)));
        if (query.Length > 0 && Library.Snippet(e, query) is { } s) body.Children.Add(One(L.T($"„{s}“", $"“{s}”")));
        if (Video.Film.Is(file))
        {
            var mark = Ui.Glyph("\uE768", 11, "Text1");
            mark.Foreground = Brushes.White;
            badge.Child = new Border { Width = 26, Height = 26, CornerRadius = new(13), Background = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)), Child = mark, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(6) };
        }
        Load(pic, file, 400, Stretch.Uniform, () => !gone.IsCancellationRequested);
        return body;
    }

    private static TextBlock One(string s) => new() { Text = s, Style = Ui.Style("Sub"), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };

    private static string Day(DateTime t)
    {
        var days = (DateTime.Today - t.Date).Days;
        return (days == 0 ? L.T("Heute", "Today") : days == 1 ? L.T("Gestern", "Yesterday") : t.ToString("d")) + " · " + t.ToString("t");
    }

    private static string Rest(Trashed t)
    {
        if (App.Settings.TrashDays == 0) return L.T("gelöscht ", "deleted ") + t.Deleted.ToString("d");
        var n = Math.Max(0, (int)Math.Ceiling((t.Deleted.AddDays(App.Settings.TrashDays) - DateTime.Now).TotalDays));
        return n <= 1 ? L.T("noch bis morgen", "until tomorrow") : L.T($"noch {n} Tage", $"{n} days left");
    }

    internal static async void Load(Border pic, string file, int width, Stretch stretch, Func<bool>? still = null)
    {
        var b = await Task.Run(async () =>
        {
            if (Video.Film.Is(file)) return still?.Invoke() == false ? null : await Film(file, width);
            await Few.WaitAsync(); // beim schnellen Scrollen kämen sonst Dutzende große Bilder zugleich in den Speicher
            try { return still?.Invoke() == false ? null : Thumb(file, width); }
            finally { Few.Release(); }
        });
        if (still?.Invoke() == false) return;
        if (b == null)
        {
            var there = File.Exists(file);
            var g = Ui.Glyph(there && Video.Film.Is(file) ? "\uE714" : "\uEB90", Math.Min(22, pic.Height / 2), "Text2");
            if (!there) Ui.Tip(pic, L.T("Die Datei ist nicht (mehr) da", "The file isn't there (any more)"));
            pic.Child = g;
            return;
        }
        // Immer das ganze Bild; Kleines nicht aufblasen
        var small = b.PixelWidth < 196 && b.PixelHeight < 124;
        pic.Background = new ImageBrush(b) { Stretch = small && stretch == Stretch.Uniform ? Stretch.None : stretch };
        RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
    }

    internal static BitmapSource? Thumb(string file, int width = 400)
    {
        if (Video.Film.Is(file)) return Film(file, width).GetAwaiter().GetResult();
        try
        {
            // Datei ganz lesen und gleich wieder loslassen: sonst ließe sie sich nicht löschen
            using var ms = new MemoryStream(ImageFiles.Readable(File.ReadAllBytes(file)));
            var real = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
            ms.Position = 0;
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            if (real > width) b.DecodePixelWidth = width;
            b.StreamSource = ms;
            b.EndInit();
            // Nur die Pixel behalten: BitmapImage hielte über StreamSource die ganze Datei fest, bei 1000 Aufnahmen über 1 GB
            var stride = (b.PixelWidth * b.Format.BitsPerPixel + 7) / 8;
            var px = new byte[stride * b.PixelHeight];
            b.CopyPixels(px, stride, 0);
            var own = BitmapSource.Create(b.PixelWidth, b.PixelHeight, b.DpiX, b.DpiY, b.Format, b.Palette, px, stride);
            own.Freeze();
            return own;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or FileFormatException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static readonly SemaphoreSlim Few = new(4);
    private static readonly SemaphoreSlim FilmOne = new(2);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, DateTime, int), BitmapSource> Films = new();

    /// <summary>Vorschaubild aus dem Video selbst; einmal gerechnet, bleibt es für diese Sitzung.</summary>
    private static async Task<BitmapSource?> Film(string file, int width)
    {
        if (!File.Exists(file)) return null;
        var key = (file, File.GetLastWriteTimeUtc(file), width);
        if (Films.TryGetValue(key, out var known)) return known;
        await FilmOne.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Films.TryGetValue(key, out known)) return known;
            BitmapSource b;
            try { b = await Video.Ffmpeg.Frame(file, 0.7, width).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or InvalidOperationException) { b = await Video.Ffmpeg.Frame(file, 0, width).ConfigureAwait(false); } // kürzer als das
            if (Films.Count > 300) Films.Clear();
            return Films[key] = b;
        }
        catch (Exception e)
        {
            App.Log(e);
            return null;
        }
        finally
        {
            FilmOne.Release();
        }
    }

    // ---- Befehle

    private List<T> Chosen<T>() => [.. _list.SelectedItems.OfType<ListBoxItem>().Select(i => i.Tag).OfType<T>()];

    private (string Glyph, string Name, string? Key, Action Run)[] Commands()
    {
        if (_trash)
            return
            [
                ("\uE7A7", L.T("Wiederherstellen", "Restore"), "Enter", OpenChosen),
                ("\uE74D", L.T("Endgültig löschen", "Delete permanently"), L.T("Entf", "Del"), DeleteChosen),
            ];
        var one = _list.SelectedItems.Count == 1;
        List<(string, string, string?, Action)> list = [("\uE70F", L.T("Öffnen", "Open"), "Enter", OpenChosen)];
        if (one)
        {
            list.Add(("\uE8C8", L.T("Kopieren", "Copy"), L.T("Strg+C", "Ctrl+C"), CopyChosen));
            if (Chosen<Entry>() is [{ Text.Length: > 0 } e]) list.Add(("\uE8D2", L.T("Text kopieren", "Copy text"), null, async () => await Targets.SetClipboard(new DataObject(DataFormats.UnicodeText, e.Text.ReplaceLineEndings()))));
            if (Chosen<Entry>() is [{ Own: false } f]) list.Add(("\uE838", L.T("Im Ordner zeigen", "Show in folder"), null, () => App.Reveal(f.Path)));
        }
        list.Add(Chosen<Entry>().All(e => e.Favorite) ? ("\uE8D9", L.T("Kein Favorit mehr", "Remove favourite"), "F", StarChosen) : ("\uE734", L.T("Favorit", "Favourite"), "F", StarChosen));
        list.Add(("\uE711", L.T("Nur aus dem Verlauf", "Only from history"), null, ForgetChosen));
        list.Add(("\uE74D", L.T("Löschen", "Delete"), L.T("Entf", "Del"), DeleteChosen));
        return [.. list];
    }

    private void StarChosen()
    {
        var list = Chosen<Entry>();
        if (list.Count > 0) Lib.Star(list, !list.All(e => e.Favorite));
    }

    private void ForgetChosen()
    {
        var list = Chosen<Entry>();
        var own = list.Count(e => e.Own);
        if (own > 0 && Ui.Ask(this, L.T("Aus dem Verlauf nehmen?", "Remove from history?"), SettingsWindow.ClearText(own), L.T("Entfernen", "Remove"), L.T("Abbrechen", "Cancel")) != 0) return;
        Lib.Forget(list);
    }

    private ContextMenu MenuFor() => Ui.Menu([.. Commands().Select(c => ((string?)c.Glyph, c.Name, c.Key, (Action?)c.Run))]);

    private void ShowActions()
    {
        _actions.Children.Clear();
        var n = _list.SelectedItems.Count;
        if (n > 0)
            foreach (var c in Commands())
            {
                var b = Ui.Button(c.Glyph, c.Name, c.Run, "Ghost");
                b.Margin = new(4, 0, 0, 0);
                _actions.Children.Add(b);
            }
        else if (_trash && Lib.Trash.Count > 0) _actions.Children.Add(Ui.Button("\uE74D", L.T("Papierkorb leeren …", "Empty recycle bin …"), () => Purge([.. Lib.Trash]), "Ghost"));
        var unread = !_trash && App.Settings.SearchText && !Lib.NoReader ? Lib.Entries.Count(e => e.Text == null) : 0;
        _info.Text = n > 0 ? L.T($"{n} ausgewählt", $"{n} selected")
            : (_all.Count == 1 ? L.T("1 Aufnahme", "1 capture") : L.T($"{_all.Count} Aufnahmen", $"{_all.Count} captures"))
            + (Lib.NoReader && !_trash ? L.T("  ·  Windows hat keine Texterkennung installiert", "  ·  Windows has no text recognition installed") : unread > 0 ? L.T($"  ·  Text wird gelesen, noch {unread}", $"  ·  reading text, {unread} left") : "");
    }

    private async void OpenChosen()
    {
        if (_trash)
        {
            var list = Chosen<Trashed>();
            var bad = 0;
            Cursor = Cursors.AppStarting; // von einem anderen Laufwerk dauert es bei großen Videos
            foreach (var t in list)
                if (!await Lib.Restore(t)) bad++;
            Cursor = null;
            if (!IsLoaded) return;
            if (bad > 0) Ui.Ask(this, L.T("Nicht alles wiederhergestellt", "Not everything was restored"), L.T($"{bad} Aufnahme(n) sind noch im Papierkorb. Ist der alte Ordner erreichbar?", $"{bad} capture(s) are still in the bin. Is the old folder reachable?"), "OK");
            return;
        }
        foreach (var e in Chosen<Entry>().Take(8)) App.View(e.Path);
    }

    private async void CopyChosen()
    {
        if (Chosen<Entry>() is not [{ } e]) return;
        try
        {
            await Targets.CopyFile(e.Path, this);
        }
        catch (Exception x)
        {
            App.Log(x);
            Ui.Ask(this, L.T("Das lässt sich nicht kopieren", "Can't copy this"), e.Name + ": " + x.Message, "OK");
        }
    }

    private async void DeleteChosen()
    {
        if (_trash)
        {
            Purge(Chosen<Trashed>());
            return;
        }
        var list = Chosen<Entry>();
        if (list.Count == 0) return;
        var mode = App.Settings.TrashMode;
        if (mode == "none" && Ui.Ask(this, list.Count == 1 ? L.T("Aufnahme endgültig löschen?", "Delete the capture permanently?") : L.T($"{list.Count} Aufnahmen endgültig löschen?", $"Delete {list.Count} captures permanently?"),
                L.T("Der Papierkorb ist abgeschaltet, das lässt sich nicht rückgängig machen.", "The recycle bin is turned off, this can't be undone."), L.T("Löschen", "Delete"), L.T("Abbrechen", "Cancel")) != 0) return;
        Cursor = Cursors.AppStarting;
        var failed = await Lib.Delete(list, mode);
        Cursor = null;
        if (failed.Count > 0 && IsLoaded) Ui.Ask(this, L.T("Nicht alles gelöscht", "Not everything was deleted"), L.T("Noch in Benutzung, geschützt oder nicht erreichbar: ", "Still in use, protected or out of reach: ") + string.Join(", ", failed.Take(5).Select(f => f.Name)), "OK");
    }

    private void Purge(List<Trashed> list)
    {
        if (list.Count == 0) return;
        if (Ui.Ask(this, list.Count == 1 ? L.T("Aufnahme endgültig löschen?", "Delete the capture permanently?") : L.T($"{list.Count} Aufnahmen endgültig löschen?", $"Delete {list.Count} captures permanently?"),
                L.T("Das lässt sich nicht rückgängig machen.", "This can't be undone."), L.T("Löschen", "Delete"), L.T("Abbrechen", "Cancel")) != 0) return;
        var failed = Lib.Purge(list);
        if (failed.Count > 0) Ui.Ask(this, L.T("Nicht alles gelöscht", "Not everything was deleted"), L.T("Noch in Benutzung oder geschützt: ", "Still in use or protected: ") + string.Join(", ", failed.Take(5).Select(f => f.Entry.Name)), "OK");
    }

    /// <summary>Für Bilder und Tests.</summary>
    internal ListBox List => _list;
    internal void Show(string kind)
    {
        _kind = Enum.Parse<Kind>(kind);
        Go(false);
    }
    internal void Find(string text)
    {
        _search.Text = text;
        _typing.Stop();
        Fill();
    }
}
