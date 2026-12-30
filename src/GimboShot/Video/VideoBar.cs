using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GimboShot.Capture;
using GimboShot.Output;
using GimboShot.Services;

namespace GimboShot.Video;

/// <summary>Kleine Leiste, solange ein Video aufgenommen wird: Zeit, Pause, fertig, verwerfen. Auf dem Video ist sie nicht zu sehen.</summary>
public sealed class VideoBar : TrayPane
{
    private enum State { Preparing, Counting, Running, Paused, Busy, Over }

    private readonly string _title;
    private readonly Take _take;
    private readonly string _dir;
    private readonly Recorder _rec;
    private readonly TextBlock _time = Ui.Text("", "Title"), _info = Ui.Text("");
    private readonly System.Windows.Shapes.Ellipse _dot;
    private readonly Button _pen, _pause, _done, _drop;
    private readonly StackPanel _tools = new() { Orientation = Orientation.Horizontal, Margin = new(12, 0, 8, 10), Visibility = Visibility.Collapsed };
    private Sketch? _sketch;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Frame? _frame;
    private Marks? _marks;
    private InputWatch? _watch;
    private readonly List<Click> _clicks = [];
    private State _state;

    public VideoBar(Int32Rect area, string title) : base(432)
    {
        var s = App.Settings;
        _title = title;
        _take = new(Recorder.Even(area), s.VideoFps, s.VideoQuality, s.VideoCursor, s.VideoSound, s.VideoMicrophone);
        _dir = Path.Combine(Recorder.Root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..4]);
        _rec = new(_take, _dir);
        CloseOnDeactivate = false;
        ShowActivated = false;
        _dot = new() { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(0xE5, 0x38, 0x3B)), Margin = new(2, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        _pen = new() { Style = Ui.Style("Ghost"), Content = Ui.Line(Icons.Free, 20, null) };
        _pen.Click += (_, _) => Draw(_sketch?.On != true);
        _pause = Ui.Button("\uE769", null, () => _step = PauseOrGoOn(), "Ghost");
        _done = Ui.Button("\uE73E", L.T("Fertig", "Done"), () => _ = Finish(), "Primary");
        _done.Margin = new(6, 0, 4, 0);
        _drop = Ui.Button("\uE711", null, () => Discard(), "Ghost");
        Ui.Tip(_drop, L.T("Verwerfen", "Discard"));
        var d = new DockPanel { Margin = new(14, 10, 8, 10) };
        d.Children.Add(_dot);
        d.Children.Add(Ui.Across(_pen, _pause, _done, _drop).At(Dock.Right));
        _info.TextWrapping = TextWrapping.NoWrap;
        _info.TextTrimming = TextTrimming.CharacterEllipsis;
        var text = Ui.Down(_time, _info);
        text.VerticalAlignment = VerticalAlignment.Center;
        d.Children.Add(text);
        Body = Ui.Down(Ui.BrandLine(), d, _tools);
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000 | 0x80 /* NOACTIVATE, TOOLWINDOW */);
            Native.SetWindowDisplayAffinity(h, 0x11);
        };
        Loaded += (_, _) => Settle();
        _tick.Tick += (_, _) => ShowState();
        _rec.Broken += why => Dispatcher.BeginInvoke(() => Broke(why));
        Closed += (_, _) =>
        {
            _state = State.Over;
            _tick.Stop();
            _frame?.Close();
            _marks?.Close();
            _sketch?.Close();
            Notice(false);
        };
        ShowState();
    }

    private void Settle() => Place(_take.Area.X + _take.Area.Width / 2, _take.Area.Y + _take.Area.Height / 2, above: true, corner: true);

    // ---- Zeichnen

    /// <summary>Stift an oder aus. Aus heißt: Klicks gehen wieder an die Programme darunter, Gezeichnetes bleibt stehen.</summary>
    internal void Draw(bool on)
    {
        if (on && _state is not (State.Running or State.Paused)) return;
        if (_sketch == null)
        {
            if (!on) return;
            _sketch = new(_take.Area);
            _sketch.Changed += Tools;
            _sketch.Show();
        }
        _sketch.On = on;
        if (_marks != null) _marks.Quiet = on;
        _tools.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Tools();
        ShowState();
        if (!IsLoaded) return;
        UpdateLayout();
        Settle(); // unten verankert: die zweite Zeile wächst nach oben
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // über die Zeichenfläche, sonst käme niemand mehr an die Knöpfe
    }

    private void Tools()
    {
        if (_sketch is not { } s) return;
        _tools.Children.Clear();
        void Add(UIElement content, string name, bool chosen, Action run)
        {
            var b = new Button { Style = Ui.Style("Ghost"), Content = content, Margin = new(0, 0, 3, 0), Padding = new(7) };
            if (chosen) b.Res(BackgroundProperty, "Hover1").Res(BorderBrushProperty, "Accent1");
            Ui.Tip(b, name);
            b.Click += (_, _) =>
            {
                run();
                Tools();
            };
            _tools.Children.Add(b);
        }
        foreach (var (kind, icon, name) in new[] { (Editor.Kind.Free, Icons.Free, L.T("Stift", "Pen")), (Editor.Kind.Arrow, Icons.Arrow, L.T("Pfeil", "Arrow")), (Editor.Kind.Rect, Icons.Rect, L.T("Rahmen", "Frame")) })
            Add(Ui.Line(icon, 20, null), name, s.Tool == kind, () => s.Tool = kind);
        _tools.Children.Add(new Border { Width = 1, Margin = new(5, 5, 8, 5) }.Res(Border.BackgroundProperty, "Line1"));
        foreach (var (color, name) in new[] { ("#FFE5383B", L.T("Rot", "Red")), ("#FFF2C230", L.T("Gelb", "Yellow")), ("#FF4FA3D8", L.T("Blau", "Blue")) })
            Add(new Border { Width = 18, Height = 18, Margin = new(1), CornerRadius = new(9), Background = new SolidColorBrush(Editor.Painter.Color(color)) }, name, s.Color == color, () => s.Color = color);
        _tools.Children.Add(new Border { Width = 1, Margin = new(5, 5, 8, 5) }.Res(Border.BackgroundProperty, "Line1"));
        var undo = Ui.Button("\uE7A7", null, s.Undo, "Ghost");
        Ui.Tip(undo, L.T("Letzten Strich zurücknehmen", "Undo the last stroke"));
        var clear = Ui.Button(null, L.T("Alles weg", "Clear all"), s.Clear, "Ghost");
        undo.IsEnabled = clear.IsEnabled = s.Count > 0;
        _tools.Children.Add(undo);
        _tools.Children.Add(clear);
    }

    /// <summary>Merkt sich, wo geklickt wird: daran kann der Zoom später heranfahren. Es steht nur neben der Aufnahme und verschwindet mit ihr.</summary>
    private void Notice(bool on)
    {
        _watch?.Dispose();
        _watch = null;
        if (!on || Over || App.Settings.VideoThen == "save") return; // ohne Fenster danach gibt es keinen Zoom
        try
        {
            _watch = new((x, y, _) =>
            {
                var at = _rec.Time.TotalSeconds; // jetzt, nicht erst wenn die Oberfläche Zeit hat
                Dispatcher.BeginInvoke(() => Clicked(x, y, at));
            }, null);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            App.Log(e); // das Video selbst läuft trotzdem
        }
    }

    internal void Clicked(int x, int y, double at)
    {
        var a = _take.Area;
        if (Over || _sketch?.On == true || x < a.X || y < a.Y || x >= a.X + a.Width || y >= a.Y + a.Height) return;
        _clicks.Add(new(at, (x - a.X) / (double)a.Width, (y - a.Y) / (double)a.Height));
        Click.Keep(_dir, _clicks); // gleich: auch nach einem Absturz ist es noch da
    }

    private bool _leave;
    private Task _run = Task.CompletedTask, _step = Task.CompletedTask, _throw = Task.CompletedTask;

    /// <summary>Esc oder Alt+F4 heißt Verwerfen; ohne Leiste ließe sich die Aufnahme nicht mehr anhalten.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_leave && !App.Ending && !Over)
        {
            e.Cancel = true;
            Dispatcher.BeginInvoke(Discard);
            return;
        }
        base.OnClosing(e);
    }

    /// <summary>Nach dem Verwerfen: FFmpeg ist zu Ende und der Ordner weg.</summary>
    public async Task Gone()
    {
        try
        {
            await Task.WhenAll(_run, _step, _throw).WaitAsync(TimeSpan.FromSeconds(20));
        }
        catch (TimeoutException e)
        {
            App.Log(e);
        }
    }

    private static VideoBar? Open => Application.Current.Windows.OfType<VideoBar>().FirstOrDefault();

    public static bool Running => Open != null;

    /// <summary>Taste oder Menü: Bereich wählen, beim zweiten Mal fertig.</summary>
    public static void Toggle()
    {
        if (Open is { } b) _ = b.Finish();
        else Shooter.Take(Mode.Video);
    }

    public static VideoBar Begin(Int32Rect area, string title)
    {
        var b = new VideoBar(area, title);
        b.Show();
        b._run = b.Run();
        return b;
    }

    private bool Over => _state == State.Over;

    private async Task Run()
    {
        try
        {
            _frame = new Frame(_take.Area);
            _frame.Show();
            await Ffmpeg.Ready();
            await Ffmpeg.Hardware();
            if (Over) return; // schon verworfen
            _state = State.Counting;
            for (var n = App.Settings.VideoCountdown; n > 0 && !Over; n--)
            {
                _frame.Say($"{n}");
                ShowState();
                await Task.Delay(1000);
            }
            if (Over) return;
            _frame.Say(null);
            if (App.Settings is { VideoClicks: true } or { VideoKeys: true })
            {
                _marks = new(_take.Area, App.Settings.VideoClicks, App.Settings.VideoKeys);
                _marks.Show();
            }
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); // die Zahl erst wirklich weg
            await Task.Delay(60);
            if (!Over) await Go();
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    private async Task Go()
    {
        _state = State.Preparing;
        ShowState();
        await _rec.Start();
        if (Over)
        {
            await Throw();
            return;
        }
        if (_state != State.Preparing) return; // schon wieder zu Ende, es wird fertiggestellt
        _state = State.Running;
        _marks?.Watch(true);
        Notice(true);
        _tick.Start();
        ShowState();
        if (_rec.Missing is { } m) Toast.Show(null, L.T($"{m} fehlt auf dem Video", $"No {m} in the video"), L.T("Windows gibt es gerade nicht frei. Das Bild wird aufgenommen.", "Windows isn't providing it right now. The picture is being recorded."), null, error: true);
    }

    private void Fail(Exception e)
    {
        App.Log(e);
        Toast.Show(null, L.T("Video lässt sich nicht aufnehmen", "Can't record a video"), e.Message, null, error: true);
        _leave = true;
        CloseOnce();
        Recorder.Drop(_dir);
    }

    private void ShowState()
    {
        var size = 0L;
        try
        {
            if (Directory.Exists(_dir)) size = new DirectoryInfo(_dir).EnumerateFiles().Sum(f => { f.Refresh(); return f.Length; });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var key = App.Settings.KeyVideo;
        _time.Text = _state switch
        {
            State.Preparing or State.Counting when _rec.Time == default => _state == State.Counting ? L.T("Gleich geht es los", "About to start") : L.T("Video wird vorbereitet …", "Preparing the video …"),
            State.Busy => L.T("Wird fertiggestellt …", "Finishing …"),
            _ => Film.Time(_rec.Time.TotalSeconds),
        };
        var sound = _take is { PcSound: true, Microphone: true } ? L.T("mit Ton und Mikrofon", "with sound and microphone") : _take.PcSound ? L.T("mit Ton", "with sound") : _take.Microphone ? L.T("mit Mikrofon", "with microphone") : L.T("ohne Ton", "no sound");
        _info.Text = _state == State.Paused ? L.T("Pause", "Paused")
            : _state == State.Running ? $"{size / 1e6:0.0} MB" + (key.Length > 0 ? L.T($"  ·  {Hotkeys.Show(key)}: fertig", $"  ·  {Hotkeys.Show(key)}: done") : "  ·  " + sound)
            : $"{_take.Area.Width} × {_take.Area.Height}  ·  {sound}";
        _dot.Opacity = _state == State.Running && DateTime.Now.Millisecond < 500 ? 1 : 0.35;
        _pause.IsEnabled = _pen.IsEnabled = _state is State.Running or State.Paused;
        if (_sketch?.On == true) _pen.Res(BackgroundProperty, "Accent1");
        else _pen.ClearValue(BackgroundProperty);
        Ui.Tip(_pen, _sketch?.On == true ? L.T("Nicht mehr zeichnen, Klicks gehen wieder durch", "Stop drawing, clicks go through again") : L.T("Auf dem Video zeichnen", "Draw on the video"));
        _done.IsEnabled = _state is State.Running or State.Paused;
        _drop.IsEnabled = _state != State.Busy;
        ((TextBlock)_pause.Content).Text = _state == State.Paused ? "\uE768" : "\uE769";
        Ui.Tip(_pause, _state == State.Paused ? L.T("Weiter", "Resume") : L.T("Pause", "Pause"));
    }

    private async Task PauseOrGoOn()
    {
        try
        {
            if (_state == State.Running)
            {
                _state = State.Preparing;
                _tick.Stop();
                _marks?.Watch(false);
                Notice(false);
                ShowState();
                await _rec.Pause();
                if (Over)
                {
                    await Throw();
                    return;
                }
                _state = State.Paused;
                ShowState();
            }
            else if (_state == State.Paused) await Go();
        }
        catch (Exception e)
        {
            // Bis hierher ist alles da: damit weitermachen statt es zu verlieren
            App.Log(e);
            if (Over) await Throw(); // inzwischen verworfen
            else Broke(e.Message);
        }
    }

    private void Broke(string why)
    {
        if (_state is State.Over or State.Busy) return;
        Toast.Show(null, L.T("Aufnahme hat von selbst aufgehört", "The recording stopped by itself"), why, null, error: true);
        _state = State.Paused;
        _ = Finish();
    }

    private async Task Finish()
    {
        if (_state is not (State.Running or State.Paused)) return;
        _state = State.Busy;
        _tick.Stop();
        ShowState();
        _frame?.Hide();
        _marks?.Close();
        _sketch?.Close();
        Notice(false);
        try
        {
            var clip = await Film.Open(await _rec.Finish());
            if (App.Settings.VideoThen == "save")
            {
                var path = await clip.Save(Deliver.Name(_title, DateTime.Now, "mp4"), new(false, 0, clip.Length, App.Settings.VideoQuality));
                await Deliver.Saved(clip, path, _title, DateTime.Now);
                Recorder.Drop(_dir);
            }
            else new VideoWindow(clip, _title, _dir).Show();
        }
        catch (Exception e)
        {
            // Der Ordner bleibt: beim nächsten Start wird die Aufnahme noch einmal angeboten
            App.Log(e);
            if (Recorder.Holds(_dir)) Toast.Show(null, L.T("Video nicht fertig geworden", "The video couldn't be finished"), L.T("Die Aufnahme ist noch da: Platz schaffen und hier klicken, oder Gimbo Shot neu starten. ", "The recording is still there: free some space and click here, or restart Gimbo Shot. ") + e.Message, null, error: true, click: () => _ = Reopen(_dir));
            else Toast.Show(null, L.T("Video nicht fertig geworden", "The video couldn't be finished"), e.Message, null, error: true);
        }
        _leave = true;
        CloseOnce();
    }

    /// <summary>Gerade wird das fertige Video zusammengesetzt.</summary>
    public bool Finishing => _state == State.Busy;

    /// <returns>false, wenn der Nutzer es sich anders überlegt hat.</returns>

    public bool Discard()
    {
        if (_state == State.Busy) return false;
        if (Over) return true;
        if (_rec.Time.TotalSeconds > 3 && !Over)
        {
            if (Ui.Ask(this, L.T("Video verwerfen?", "Discard the video?"), L.T($"{Film.Time(_rec.Time.TotalSeconds)} gehen verloren. Die Aufnahme läuft, bis du dich entscheidest.", $"{Film.Time(_rec.Time.TotalSeconds)} will be lost. Recording goes on until you decide."),
                    L.T("Verwerfen", "Discard"), L.T("Weiter aufnehmen", "Keep recording")) != 0) return false;
            if (_state is State.Busy or State.Over) return Over; // inzwischen von selbst fertig geworden
        }
        var starting = _state == State.Preparing;
        _state = State.Over;
        CloseOnce();
        if (!starting) _throw = Throw(); // sonst räumt auf, was gerade startet oder anhält
        return true;
    }

    private async Task Throw()
    {
        try
        {
            await _rec.Pause();
        }
        catch (Exception e)
        {
            App.Log(e);
        }
        if (!App.Ending) Recorder.Drop(_dir);
    }

    /// <summary>Beim Start: was ein Absturz oder Stromausfall unterbrochen hat, wieder anbieten.</summary>
    public static void OfferInterrupted()
    {
        var all = Recorder.Interrupted();
        if (all.Count == 0) return;
        Toast.Show(null, L.T("Unterbrochene Videoaufnahme gefunden", "Interrupted recording found"), L.T("Hier klicken, um sie zu öffnen", "Click here to open it"), null, click: async () =>
        {
            foreach (var dir in all) await Reopen(dir);
        });
    }

    private static async Task Reopen(string dir)
    {
        try
        {
            var time = Directory.GetCreationTime(dir);
            new VideoWindow(await Film.Open(await Recorder.Join(dir)), "", dir, time).Show();
        }
        catch (Exception e)
        {
            App.Log(e);
            // „Behalten“ steht vorn: vielleicht war nur die Platte voll
            if (Ui.Ask(null, L.T("Diese Aufnahme lässt sich gerade nicht öffnen", "This recording can't be opened right now"), e.Message, L.T("Behalten", "Keep"), L.T("Löschen", "Delete")) == 1) Recorder.Drop(dir);
        }
    }

    internal Sketch? Sketched => _sketch;
    internal int ClicksSeen => _clicks.Count;
    internal void PauseForTest() => _step = PauseOrGoOn();

    internal void ShowForPicture(TimeSpan time, bool pen = false)
    {
        _leave = true;
        _state = State.Running;
        if (pen) Draw(true);
        ShowState();
        _time.Text = Film.Time(time.TotalSeconds);
        _info.Text = L.T("4,2 MB  ·  mit Ton", "4.2 MB  ·  with sound");
        _dot.Opacity = 1;
    }

    /// <summary>Dünner Rahmen um den Bereich und die Zahlen davor. Klicks gehen hindurch, auf dem Video ist er nicht.</summary>
    private sealed class Frame : Window
    {
        private readonly Int32Rect _r;
        private readonly TextBlock _n = new() { FontSize = 72, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _back;

        public Frame(Int32Rect area)
        {
            _r = new(area.X - 3, area.Y - 3, area.Width + 6, area.Height + 6);
            Title = "Gimbo Shot";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            IsHitTestVisible = false;
            _back = new() { Width = 132, Height = 132, CornerRadius = new(66), Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x1C, 0x1C, 0x20)), Child = _n, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            var line = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x38, 0x3B)) };
            Content = new Grid { Children = { line, _back } };
            SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000 | 0x80 | 0x20 /* NOACTIVATE, TOOLWINDOW, TRANSPARENT */);
                Native.SetWindowDisplayAffinity(h, 0x11);
                Fit();
            };
            Loaded += (_, _) => Fit();
            void Fit()
            {
                Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, _r.X, _r.Y, _r.Width, _r.Height, 0x0010 | 0x0040);
                line.BorderThickness = new(2 / (PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1));
            }
        }

        public void Say(string? n)
        {
            _n.Text = n;
            _back.Visibility = n == null ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}

/// <summary>Gespeichertes Video in Verlauf und Meldung bringen.</summary>
internal static class Deliver
{
    public static string Name(string title, DateTime time, string ext)
    {
        var s = App.Settings;
        var path = ImageFiles.Free(Path.Combine(s.Folder, ImageFiles.Name(s.Pattern, title, time, s.Counter) + "." + ext));
        if (s.Pattern.Contains("${NUM}")) s.Counter++;
        return path;
    }

    public static async Task Saved(Film clip, string path, string title, DateTime time, bool copy = false)
    {
        var s = App.Settings;
        if (s.KeepHistory)
        {
            App.Library.Add(path, title, time, clip.Width, clip.Height);
            App.ReadSoon();
        }
        s.Save();
        var busy = false; // gespeichert ist es trotzdem
        try
        {
            if (copy) await Targets.SetClipboard(Files(path));
            else if (s.CopyPath) await Targets.SetClipboard(new DataObject(DataFormats.UnicodeText, path));
        }
        catch (System.Runtime.InteropServices.ExternalException e)
        {
            App.Log(e);
            busy = true;
        }
        var pic = await Task.Run(() => HistoryWindow.Thumb(path));
        Toast.Show(pic, busy ? L.T("Gespeichert, die Zwischenablage ist aber belegt", "Saved, but the clipboard is busy") : copy ? L.T("Gespeichert und kopiert", "Saved and copied") : L.T("Gespeichert", "Saved"), Path.GetFileName(path), path, routine: !busy);
    }

    /// <summary>Die Datei selbst, wie im Explorer kopiert: so nehmen sie Mail und Chats an.</summary>
    public static DataObject Files(string path) => new(DataFormats.FileDrop, new[] { path });
}
