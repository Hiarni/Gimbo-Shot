using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Output;
using Microsoft.Win32;

namespace GimboShot;

/// <summary>Ein Schritt einer Anleitung. Das Bild liegt gepackt im Speicher, sonst wären viele Schritte zu groß.</summary>
public sealed class GuideStep(byte[] png, Point? at, string text)
{
    public byte[] Png { get; private set; } = png;
    public Point? At { get; private set; } = at;
    public string Text { get; set; } = text;

    internal GuideStep Copy() => new(Png, At, Text);

    /// <summary>Höhe in Pixeln, ohne das Bild zu entpacken (steht im Kopf jeder PNG-Datei).</summary>
    internal int High => Png.Length > 24 ? System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(Png.AsSpan(20)) : 0;

    /// <summary>Bild mit Ring um die Klickstelle.</summary>
    public BitmapSource Image(bool mark)
    {
        var b = ImageFiles.Read(new MemoryStream(Png));
        if (!mark || At is not { } p) return b;
        return Differ.Draw(b.PixelWidth, b.PixelHeight, dc =>
        {
            dc.DrawImage(b, new(0, 0, b.PixelWidth, b.PixelHeight));
            var red = Color.FromRgb(0xE5, 0x38, 0x3B);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x33, red.R, red.G, red.B)), new Pen(Brushes.White, 7), p, 22, 22);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(red), 4), p, 22, 22);
        });
    }

    public void Pack(BitmapSource image) => Png = ImageFiles.Encode(image, "png", 100);

    /// <summary>Im Editor bearbeitet: der Ring ist dann schon fest im Bild.</summary>
    public void Replace(BitmapSource image)
    {
        Pack(image);
        At = null;
    }

    public static string Describe(Click c)
    {
        var name = c.Name.ReplaceLineEndings(" ").Trim();
        if (name.Length > 60) name = name[..(char.IsHighSurrogate(name[58]) ? 58 : 59)] + "…";
        if (name.Length == 0) return c.Right ? L.T("Hier mit rechts klicken", "Right-click here") : c.Kind == "field" ? L.T("In das Feld klicken", "Click in the field") : L.T("Hier klicken", "Click here");
        if (c.Right) return L.T($"Rechtsklick auf „{name}“", $"Right-click “{name}”");
        return c.Kind switch
        {
            "menu" => L.T($"Im Menü „{name}“ wählen", $"Choose “{name}” in the menu"),
            "field" => L.T($"In das Feld „{name}“ klicken", $"Click in the “{name}” field"),
            "tab" => L.T($"Zum Reiter „{name}“ wechseln", $"Switch to the “{name}” tab"),
            "item" => L.T($"„{name}“ auswählen", $"Select “{name}”"),
            _ => L.T($"Auf „{name}“ klicken", $"Click “{name}”"),
        };
    }
}

/// <summary>Kleine Leiste, solange eine Anleitung aufgezeichnet wird. Auf den Bildern ist sie nicht zu sehen.</summary>
public sealed class GuideBar : TrayPane
{
    private const int Most = 200;

    private readonly List<GuideStep> _steps = [];
    private readonly TextBlock _count = Ui.Text("", "Title"), _state = Ui.Text("");
    private readonly Button _pause, _done;
    private ClickWatch? _watch;
    private Task _writing = Task.CompletedTask;
    private bool _over;

    public GuideBar() : base(392)
    {
        CloseOnDeactivate = false;
        ShowActivated = false;
        var dot = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(0xE5, 0x38, 0x3B)), Margin = new(2, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        _pause = Ui.Button("\uE769", null, Pause, "Ghost");
        _done = Ui.Button("\uE73E", L.T("Fertig", "Done"), Finish, "Primary");
        _done.Margin = new(6, 0, 4, 0);
        var x = Ui.Button("\uE711", null, () => Discard(), "Ghost");
        Ui.Tip(x, L.T("Verwerfen", "Discard"));
        var d = new DockPanel { Margin = new(14, 10, 8, 10) };
        d.Children.Add(dot);
        d.Children.Add(Ui.Across(_pause, _done, x).At(Dock.Right));
        var t = Ui.Down(_count, _state);
        t.VerticalAlignment = VerticalAlignment.Center;
        d.Children.Add(t);
        Body = Ui.Down(Ui.BrandLine(), d);
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000 | 0x80 /* NOACTIVATE, TOOLWINDOW */);
            Native.SetWindowDisplayAffinity(h, 0x11);
        };
        Loaded += (_, _) =>
        {
            var m = Native.Mouse;
            Place(m.X, m.Y, above: true, corner: true);
        };
        Closed += (_, _) => _watch?.Dispose();
        ShowState();
    }

    public static bool Running => Application.Current.Windows.OfType<GuideBar>().Any();

    /// <summary>Taste oder Menü: beginnen, beim zweiten Mal fertig.</summary>
    public static void Toggle()
    {
        if (Application.Current.Windows.OfType<GuideBar>().FirstOrDefault() is { } open)
        {
            open.Finish();
            return;
        }
        if (Shooter.Busy && Shooter.Before == null) return;
        CloseAll();
        var bar = new GuideBar();
        try
        {
            bar.Start();
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            App.Log(e);
            Toast.Show(null, L.T("Anleitung lässt sich nicht aufzeichnen", "Can't record a guide"), e.Message, null, error: true);
            bar.Close();
            return;
        }
        bar.Show();
    }

    private void Start() => _watch = new ClickWatch(App.Settings.GuideScreen, Add, () => Dispatcher.BeginInvoke(Twice));

    private GuideStep? _clicked; // der letzte Klick, wenn er ein Schritt wurde

    private void Add(Click c) => Dispatcher.BeginInvoke(() =>
    {
        _clicked = null;
        if (_over || _steps.Count >= Most) return;
        var step = new GuideStep([], c.At, GuideStep.Describe(c));
        _steps.Add(_clicked = step);
        // Packen kostet Zeit: der Reihe nach nebenher. Misslingt eines, fehlt nur dieser Schritt
        _writing = _writing.ContinueWith(_ =>
        {
            try
            {
                step.Pack(c.Image);
            }
            catch (Exception e)
            {
                App.Log(e);
            }
        }, TaskScheduler.Default);
        ShowState();
    });

    private void Twice()
    {
        if (_clicked is not { } s) return;
        s.Text += L.T(" (Doppelklick)", " (double-click)");
        _clicked = null;
    }

    private void ShowState()
    {
        var n = _steps.Count;
        var paused = _watch?.Paused == true;
        _count.Text = n == 0 ? L.T("Anleitung läuft", "Recording guide") : n == 1 ? L.T("1 Schritt", "1 step") : L.T($"{n} Schritte", $"{n} steps");
        _state.Text = n >= Most ? L.T("Mehr geht nicht in eine Anleitung", "A guide can't hold more") : paused ? L.T("Pause", "Paused") : L.T("Jeder Klick wird ein Bild", "Every click becomes an image");
        _done.IsEnabled = n > 0;
        ((TextBlock)_pause.Content).Text = paused ? "\uE768" : "\uE769";
        Ui.Tip(_pause, paused ? L.T("Weiter", "Resume") : L.T("Pause", "Pause"));
    }

    private void Pause()
    {
        if (_watch == null) return;
        _watch.Paused = !_watch.Paused;
        ShowState();
    }

    private async void Finish()
    {
        if (_over) return;
        if (_steps.Count == 0)
        {
            _over = true;
            CloseOnce();
            return;
        }
        _over = true;
        _watch?.Dispose();
        _watch = null;
        _pause.IsEnabled = _done.IsEnabled = false;
        try
        {
            await _writing;
            List<GuideStep> good = [.. _steps.Where(s => s.Png.Length > 0)];
            if (good.Count == 0) throw new InvalidOperationException(L.T("Kein Bild ließ sich speichern.", "Not a single image could be stored."));
            new GuideWindow(good).Show();
            if (_steps.Count - good.Count is > 0 and var lost) Toast.Show(null, L.T("Nicht alle Schritte sind da", "Some steps are missing"), L.T($"Bei {lost} fehlte der Speicher für das Bild", $"There was no memory for the image of {lost}"), null, error: true);
        }
        catch (Exception e)
        {
            App.Log(e);
            Toast.Show(null, L.T("Anleitung nicht fertig geworden", "The guide couldn't be finished"), e.Message, null, error: true);
            _over = false; // die Schritte bleiben: „Fertig“ noch einmal drücken oder verwerfen
            ShowState();
            _state.Text = L.T("Bitte noch einmal versuchen", "Please try again");
            return;
        }
        CloseOnce();
    }

    /// <summary>Esc oder Alt+F4 heißt Verwerfen, und das fragt erst.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_over && !App.Ending && _steps.Count > 0)
        {
            e.Cancel = true;
            Dispatcher.BeginInvoke(() => Discard());
            return;
        }
        base.OnClosing(e);
    }

    internal bool Unsaved => _steps.Count > 0;

    /// <returns>false, wenn der Nutzer es sich anders überlegt hat.</returns>
    public bool Discard()
    {
        if (_steps.Count > 0)
        {
            var was = _watch?.Paused == true;
            if (_watch != null) _watch.Paused = true;
            if (Ui.Ask(this, L.T("Aufzeichnung verwerfen?", "Discard the recording?"), _steps.Count == 1 ? L.T("Ein Schritt geht verloren.", "One step will be lost.") : L.T($"{_steps.Count} Schritte gehen verloren.", $"{_steps.Count} steps will be lost."),
                    L.T("Verwerfen", "Discard"), L.T("Weitermachen", "Keep going")) != 0)
            {
                if (_watch != null) _watch.Paused = was;
                return false;
            }
        }
        _over = true;
        CloseOnce();
        return true;
    }

    /// <summary>Für Bilder und Tests.</summary>
    internal void AddForTest(Click c) => Add(c);
    internal void TwiceForTest() => Twice();
    internal IReadOnlyList<GuideStep> Steps => _steps;
    internal void CloseFreely() => _over = true;
}

/// <summary>Fertige Anleitung: Texte ändern, Schritte ordnen, als PDF speichern.</summary>
public sealed class GuideWindow : Window
{
    private readonly List<GuideStep> _steps;
    private readonly StackPanel _list = new() { MaxWidth = 1000 };
    private readonly TextBox _title = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, Padding = new(10, 7, 10, 7) };
    private readonly Button _save;
    private bool _dirty = true, _busy, _later, _closed;
    private readonly SemaphoreSlim _two = new(2);

    internal bool Unsaved => _busy || _dirty && _steps.Count > 0;

    public GuideWindow(List<GuideStep> steps)
    {
        _steps = steps;
        Title = L.T("Gimbo Shot · Anleitung", "Gimbo Shot · Guide");
        Icon = new BitmapImage(new Uri("pack://application:,,,/GimboShot;component/Assets/icon-32.png"));
        Width = Math.Min(900, SystemParameters.WorkArea.Width - 40);
        Height = Math.Min(780, SystemParameters.WorkArea.Height - 40);
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Design.Dress(this);
        _title.Text = L.T("Anleitung", "Guide");
        System.Windows.Automation.AutomationProperties.SetName(_title, L.T("Überschrift", "Heading"));
        _title.TextChanged += (_, _) => _dirty = true;
        _save = Ui.Button("\uE74E", L.T("Als PDF speichern …", "Save as PDF …"), () => _ = SavePdf(), "Primary");
        var pics = Ui.Button("\uEB9F", L.T("Nur die Bilder …", "Images only …"), SaveImages);
        pics.Margin = new(0, 0, 8, 0);
        var top = new DockPanel { Margin = new(20, 12, 20, 12) };
        var right = Ui.Across(pics, _save);
        right.Margin = new(14, 0, 0, 0);
        top.Children.Add(right.At(Dock.Right));
        top.Children.Add(_title);
        var root = new DockPanel();
        root.Children.Add(top.At(Dock.Top));
        _list.Margin = new(20, 14, 20, 20);
        root.Children.Add(new Border { BorderThickness = new(0, 1, 0, 0), Child = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } }
            .Res(Border.BorderBrushProperty, "Line1").Res(Border.BackgroundProperty, "Side1"));
        Content = root;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control) return;
            e.Handled = true;
            _ = SavePdf();
        };
        Closing += (_, e) =>
        {
            if (App.Ending || !IsLoaded && !IsVisible) return;
            if (_busy)
            {
                e.Cancel = true;
                if (!_later) Going = CloseLater(); // erst fertig speichern
                return;
            }
            if (!EditorsDone(all: true)) // WPF schlösse die Editoren sonst, ohne auf „Abbrechen“ zu hören
            {
                e.Cancel = true;
                return;
            }
            if (!_dirty || _steps.Count == 0) return;
            Activate();
            var a = Ui.Ask(this, L.T("Anleitung speichern?", "Save the guide?"), L.T("Sonst gehen die Schritte verloren.", "Otherwise the steps are lost."), L.T("Als PDF speichern", "Save as PDF"), L.T("Nicht speichern", "Don't save"), L.T("Abbrechen", "Cancel"));
            if (a == 1) return;
            e.Cancel = true;
            if (a == 0) Going = SaveAndClose();
        };
        Closed += (_, _) => _closed = true;
        Loaded += (_, _) =>
        {
            Activate();
            _title.Focus();
            _title.SelectAll();
        };
        foreach (var s in _steps) _list.Children.Add(Row(s));
        Number();
    }

    private Border Row(GuideStep s)
    {
        var num = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var badge = new Border { Width = 28, Height = 28, CornerRadius = new(14), Child = num, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 2, 12, 0) }.Res(Border.BackgroundProperty, "Accent1");
        var pic = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxHeight = 210, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand };
        RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
        void Show() => Drawn = Task.WhenAll(Drawn, Draw(pic, s));
        Show();
        var text = new TextBox { Text = s.Text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 34, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 0, 0, 10) };
        System.Windows.Automation.AutomationProperties.SetName(text, L.T("Text zum Schritt", "Text for this step"));
        text.TextChanged += (_, _) =>
        {
            s.Text = text.Text;
            _dirty = true;
        };
        var row = new Border { Style = Ui.Style("Card"), Padding = new(14), Margin = new(0, 0, 0, 10), Tag = num };
        EditorWindow? editor = null;
        void Edit()
        {
            if (editor != null) // zwei zugleich: das spätere Übernehmen löschte das frühere
            {
                if (editor.WindowState == WindowState.Minimized) editor.WindowState = WindowState.Normal;
                editor.Activate();
                return;
            }
            editor = new(new Shot(s.Image(App.Settings.GuideMark), L.T("Schritt", "Step") + " " + (_steps.IndexOf(s) + 1)), back: b =>
            {
                s.Replace(b);
                Show();
                _dirty = true;
            }) { Owner = this };
            editor.Closed += (_, _) => editor = null;
            editor.Show();
        }
        pic.MouseLeftButtonUp += (_, _) => Edit();
        Ui.Tip(pic, L.T("Bearbeiten, z. B. schwärzen oder zuschneiden", "Edit, for example redact or crop"));
        Button Small1(string g, string n, Action run)
        {
            var b = Ui.Button(g, null, run, "Ghost");
            Ui.Tip(b, n);
            return b;
        }
        var side = Ui.Down(
            Small1("\uE70F", L.T("Bild bearbeiten", "Edit image"), Edit),
            Small1("\uE74A", L.T("Nach oben", "Move up"), () => Move(row, s, -1)),
            Small1("\uE74B", L.T("Nach unten", "Move down"), () => Move(row, s, 1)),
            Small1("\uE74D", L.T("Schritt entfernen", "Remove step"), () =>
            {
                _steps.Remove(s);
                _list.Children.Remove(row);
                _dirty = true;
                Number();
            }));
        side.Margin = new(10, 0, 0, 0);
        var d = new DockPanel();
        d.Children.Add(badge);
        d.Children.Add(side.At(Dock.Right));
        d.Children.Add(Ui.Down(text, pic));
        row.Child = d;
        return row;
    }

    /// <summary>Vorschau nebenher holen, höchstens zwei zugleich: lange Anleitungen hielten sonst das ganze Programm an.</summary>
    private async Task Draw(Image pic, GuideStep s)
    {
        var png = s.Png;
        var mark = App.Settings.GuideMark;
        if (pic.Source == null) pic.MinHeight = Math.Min(pic.MaxHeight, s.High);
        await _two.WaitAsync();
        try
        {
            if (_closed) return;
            var b = await Ui.Aside(() => Small(s.Image(mark)));
            if (s.Png == png) pic.Source = b; // sonst inzwischen bearbeitet
        }
        catch (Exception e)
        {
            App.Log(e); // Text und Nummer bleiben
        }
        finally
        {
            pic.MinHeight = 0;
            _two.Release();
        }
    }

    /// <summary>Offene Editoren abschließen, bevor gespeichert oder geschlossen wird.</summary>
    /// <returns>false: abgebrochen.</returns>
    private bool EditorsDone(bool all)
    {
        foreach (var w in OwnedWindows.OfType<EditorWindow>().Where(w => all || w.Unsaved).ToArray())
        {
            w.Close();
            if (w.IsVisible) return false;
        }
        return true;
    }

    private static BitmapSource Small(BitmapSource b)
    {
        var k = Math.Min(1, Math.Min(1000.0 / b.PixelWidth, 420.0 / b.PixelHeight));
        if (k == 1) return b;
        var s = new WriteableBitmap(new TransformedBitmap(b, new ScaleTransform(k, k))); // die große Fassung nicht im Speicher halten
        s.Freeze();
        return s;
    }

    private void Move(Border row, GuideStep s, int by)
    {
        int i = _steps.IndexOf(s), j = i + by;
        if (j < 0 || j >= _steps.Count) return;
        _steps.RemoveAt(i);
        _steps.Insert(j, s);
        _list.Children.RemoveAt(i);
        _list.Children.Insert(j, row);
        _dirty = true;
        Number();
        row.BringIntoView();
    }

    private void Number()
    {
        for (var i = 0; i < _list.Children.Count; i++) ((TextBlock)((Border)_list.Children[i]).Tag).Text = (i + 1).ToString();
        _save.IsEnabled = _steps.Count > 0 && !_busy;
    }

    private string FileName => ImageFiles.Name("${title}", _title.Text.Trim(), DateTime.Now, 0);

    /// <summary>Speichert noch und schließt dann: das Beenden wartet darauf.</summary>
    internal Task Going { get; private set; } = Task.CompletedTask;

    private async Task CloseLater()
    {
        _later = true;
        while (_busy) await Task.Delay(50);
        _later = false;
        Close();
    }

    private async Task SaveAndClose()
    {
        await System.Windows.Threading.Dispatcher.Yield(); // Close() geht erst, wenn dieses Schließen abgebrochen ist
        if (await SavePdf() && !_later) Close(); // was inzwischen geändert wurde, fragt noch einmal
    }

    private async Task<bool> SavePdf()
    {
        if (_busy || _steps.Count == 0 || !EditorsDone(all: false)) return false;
        if (Target != null) return await SaveTo(Target);
        var dlg = new SaveFileDialog { Filter = "PDF|*.pdf", FileName = FileName + ".pdf", AddExtension = true, DefaultExt = ".pdf", InitialDirectory = Directory.Exists(App.Settings.Folder) ? App.Settings.Folder : "" };
        if (dlg.ShowDialog(this) != true) return false;
        return await SaveTo(dlg.FileName);
    }

    internal async Task<bool> SaveTo(string file)
    {
        var (title, mark) = (_title.Text, App.Settings.GuideMark);
        List<GuideStep> steps = [.. _steps.Select(s => s.Copy())]; // währenddessen lässt sich weiter ändern
        _dirty = false;
        if (!await Try(() => Write(file, title, steps, mark), () => _dirty = true)) return false;
        Toast.Show(null, L.T("Anleitung gespeichert", "Guide saved"), Path.GetFileName(file), file);
        return true;
    }

    /// <summary>Für Bilder und Tests.</summary>
    internal string Heading { init => _title.Text = value; }
    internal void Saved() => _dirty = false;
    internal string? Target { get; set; }
    internal Task Drawn { get; private set; } = Task.CompletedTask;
    internal Border CardAt(int i) => (Border)_list.Children[i];
    internal void Write(string path) => Write(path, _title.Text, _steps, App.Settings.GuideMark);

    private static void Write(string path, string title, List<GuideStep> steps, bool mark)
    {
        var tmp = path + ".tmp";
        try
        {
            using (var f = File.Create(tmp)) Pdf.Guide(f, title, new Lazily(steps, mark));
            File.Move(tmp, path, true);
        }
        finally
        {
            File.Delete(tmp); // nur noch da, wenn etwas misslang
        }
    }

    /// <summary>Immer nur ein Bild zugleich entpackt.</summary>
    private sealed class Lazily(List<GuideStep> steps, bool mark) : IReadOnlyList<(string, BitmapSource)>
    {
        public (string, BitmapSource) this[int i] => (steps[i].Text, steps[i].Image(mark));
        public int Count => steps.Count;
        public IEnumerator<(string, BitmapSource)> GetEnumerator() => Enumerable.Range(0, Count).Select(i => this[i]).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private async void SaveImages()
    {
        if (_busy || _steps.Count == 0 || !EditorsDone(all: false)) return;
        var dlg = new OpenFolderDialog { InitialDirectory = Directory.Exists(App.Settings.Folder) ? App.Settings.Folder : "" };
        if (dlg.ShowDialog(this) != true) return;
        var (name, mark, first) = (FileName, App.Settings.GuideMark, "");
        List<GuideStep> steps = [.. _steps.Select(s => s.Copy())];
        if (await Try(() =>
            {
                for (var i = 0; i < steps.Count; i++)
                {
                    var f = ImageFiles.Free(Path.Combine(dlg.FolderName, $"{name} {i + 1:D2}.png"));
                    ImageFiles.Write(steps[i].Image(mark), f, 100);
                    if (i == 0) first = f;
                }
            })) Toast.Show(null, L.T($"{steps.Count} Bilder gespeichert", $"{steps.Count} images saved"), dlg.FolderName, first);
    }

    /// <param name="failed">Läuft, bevor das Fenster wieder schließen darf.</param>
    private async Task<bool> Try(Action a, Action? failed = null)
    {
        _busy = true;
        Number();
        Cursor = Cursors.AppStarting;
        try
        {
            await Ui.Aside(() =>
            {
                a();
                return true;
            });
            return true;
        }
        catch (Exception e) // auch was beim Zeichnen schiefgeht: sonst gälte die Anleitung still als gespeichert
        {
            App.Log(e);
            failed?.Invoke();
            Cursor = null;
            Ui.Ask(this, L.T("Nicht gespeichert", "Not saved"), e.Message, "OK");
            return false;
        }
        finally
        {
            Cursor = null;
            _busy = false;
            Number();
        }
    }
}
