using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;
using GimboShot.Output;
using Microsoft.Win32;

namespace GimboShot.Video;

/// <summary>Fertiges Video ansehen, kürzen, Stücke ausschneiden, verpixeln, an Klicks heranfahren, als MP4 oder GIF speichern.</summary>
public sealed class VideoWindow : Window
{
    private readonly Film _clip;
    private readonly string _title;
    private readonly string? _dir; // Ordner der Aufnahme, wenn sie noch nirgends gespeichert ist
    private readonly DateTime _time;
    private readonly Player _player;
    private readonly Image _still = new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
    private readonly TrimBar _bar;
    private readonly TextBlock _where = Ui.Text(""), _note = Ui.Text("");
    private readonly Button _play, _save;
    private readonly VeilLayer _veils;
    private readonly WrapPanel _veilRow = new() { Margin = new(14, 0, 14, 6) };
    private readonly Border _options = new();
    private readonly ProgressBar _progress = new() { Height = 4, Minimum = 0, Maximum = 1, BorderThickness = new(0), Visibility = Visibility.Hidden };
    private readonly List<FrameworkElement> _locks = [];
    private CancellationTokenSource? _working;
    private bool _playing, _dirty;
    private int _stillRun;
    private readonly List<Cut> _cuts = [];
    private readonly List<Click> _known, _clicks = []; // wo während der Aufnahme geklickt wurde, und wo davon herangeholt wird
    private Cut? _cut; // ausgewählt; höchstens eines von Schnitt, Klick und verpixelter Stelle
    private Click? _click;
    private Zoom? _zoom;
    private readonly MatrixTransform _moved = new(); // immer dieselbe: eine ausgetauschte gilt erst beim nächsten Zeichnen, die Rahmen hinkten nach

    /// <param name="dir">null: ein schon gespeichertes Video.</param>
    /// <param name="time">Wann es aufgenommen wurde, wenn nicht gerade eben.</param>
    public VideoWindow(Film clip, string title, string? dir, DateTime? time = null)
    {
        _time = time ?? DateTime.Now;
        _clip = clip;
        _player = new(clip);
        _title = title;
        _dir = dir;
        _dirty = dir != null;
        _known = dir != null ? [.. Click.Load(dir).Where(c => c.At < clip.Length)] : [];
        Title = dir != null ? L.T("Gimbo Shot · Neues Video", "Gimbo Shot · New video") : "Gimbo Shot · " + Path.GetFileName(clip.File);
        Icon = new BitmapImage(new Uri("pack://application:,,,/GimboShot;component/Assets/icon-32.png"));
        Width = Math.Min(1000, SystemParameters.WorkArea.Width - 40);
        Height = Math.Min(760, SystemParameters.WorkArea.Height - 40);
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Design.Dress(this);

        _bar = new(clip.Length);
        _bar.Seek += t => Seek(t);
        _bar.Changed += () =>
        {
            // Neues Video: solange das ganze nirgends liegt, ist jeder andere Ausschnitt wieder ungespeichert
            Touched();
            Options();
        };
        _still.RenderTransform = _moved;
        _still.SizeChanged += (_, _) => Where();
        _veils = new(_still, () => _bar.At, () => clip.Length);
        _veils.Changed += () =>
        {
            if (_veils.Chosen != null) (_cut, _click) = (null, null);
            Touched();
            VeilsChanged();
        };
        _veils.Picked += () =>
        {
            if (_veils.Chosen != null || _veils.Drawing) (_cut, _click) = (null, null);
            Tools();
        };
        _bar.CutPicked += i => Pick(_cuts[i], null);
        _bar.ClickPicked += i => Pick(null, _clicks[i]);
        _bar.CutMoved += (from, to) => Put(new(from, to));
        _veils.Tapped += Play;
        _play = Ui.Button("\uE768", null, Play, "Ghost");
        Button Small(string g, string name, string key, Action run)
        {
            var b = Ui.Button(g, null, run, "Ghost");
            Ui.Tip(b, name, key);
            _locks.Add(b);
            return b;
        }
        Ui.Tip(_play, L.T("Abspielen oder anhalten", "Play or pause"), L.T("Leertaste", "Space"));
        _where.VerticalAlignment = VerticalAlignment.Center;
        _where.Margin = new(8, 0, 12, 0);
        _note.VerticalAlignment = VerticalAlignment.Center;
        var controls = new DockPanel { Margin = new(14, 6, 14, 6) };
        controls.Children.Add(Ui.Across(_play, _where));
        controls.Children.Add(Ui.Across(
            Small("\uE892", L.T("Anfang hierher", "Start here"), "I", () => _bar.Set(from: _bar.At)),
            Small("\uE893", L.T("Ende hierher", "End here"), "O", EndHere),
            Small("\uE7A7", L.T("Wieder ganz", "Whole video"), "R", Whole),
            Small("\uE722", L.T("Dieses Bild in den Editor", "This frame to the editor"), "B", () => Watch(Still()))).At(Dock.Right));
        controls.Children.Add(_note);

        _save = Ui.Button("\uE74E", L.T("Speichern", "Save"), () => _ = Save(), "Primary");
        Ui.Tip(_save, L.T("In den Ordner für Aufnahmen", "To the captures folder"), L.T("Strg+S", "Ctrl+S"));
        var more = Ui.Button(null, L.T("Speichern unter …", "Save as …"), () => _ = SaveAs());
        more.Margin = new(0, 0, 8, 0);
        var copy = Ui.Button("\uE8C8", L.T("Kopieren", "Copy"), () => _ = Save(copy: true));
        copy.Margin = new(0, 0, 8, 0);
        Ui.Tip(copy, L.T("Speichert und legt die Datei in die Zwischenablage", "Saves and puts the file on the clipboard"), L.T("Strg+C", "Ctrl+C"));
        _locks.AddRange([more, copy, _options, _bar, _veilRow, _veils]);
        var foot = new DockPanel { Margin = new(18, 10, 18, 12) };
        foot.Children.Add(Ui.Across(copy, more, _save).At(Dock.Right));
        foot.Children.Add(_options);

        var root = new DockPanel();
        root.Children.Add(new Border { BorderThickness = new(0, 1, 0, 0), Child = Ui.Down(_progress, foot) }.Res(Border.BorderBrushProperty, "Line1").At(Dock.Bottom));
        _bar.Margin = new(18, 10, 18, 0);
        root.Children.Add(Ui.Down(_bar, controls, _veilRow).At(Dock.Bottom));
        _progress.Res(ForegroundProperty, "Accent1").Res(BackgroundProperty, "Field1");
        var seen = new Grid { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { _still } }; // herangeholt bleibt das Bild so groß, wie es ist
        var stage = new Grid { Margin = new(18, 14, 18, 0), ClipToBounds = true, Children = { seen, _veils } };
        root.Children.Add(new Border { Child = stage }.Res(Border.BackgroundProperty, "Side1"));
        Content = root;

        _player.Shown += (b, t) =>
        {
            _still.Source = b;
            _bar.At = t;
            Where();
        };
        _player.Ended += () => Stop(_bar.From);
        PreviewKeyDown += OnKey;
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            _gone.Cancel();
            _player.Dispose(); // gibt die Datei frei
            if (_dir != null && !App.Ending) _leaving = Task.WhenAll(_leaving, Leave());
        };
        Loaded += (_, _) =>
        {
            _strip = _bar.Fill(clip, _gone.Token);
            if (Settings.ReadOnly) return; // Bilder fürs README
            Watch(ShowStill(0));
            Activate();
        };
        Options();
        Where();
        Tools();
    }

    // ---- Verpixeln, Ausschneiden, Zoom

    private bool Changed => _bar.Trimmed || _veils.All.Count > 0 || _cuts.Count > 0 || Zooming;
    private bool Zooming => _zoom != null && _clicks.Count > 0;
    private void Touched() => _dirty = _dir != null && _whole == null || Changed;

    private void Pick(Cut? cut, Click? click)
    {
        if (_veils.Chosen != null || _veils.Drawing) _veils.Leave();
        (_cut, _click) = (cut, click);
        Tools();
    }

    /// <summary>Etwas an Schnitten oder Zoom ist anders.</summary>
    private void Edited()
    {
        if (_playing) Stop(null);
        Touched();
        Tools();
        Options();
        Where();
    }

    /// <summary>Neues Stück ab der Stelle, die zu sehen ist; steht sie schon in einem, wird das ausgewählt.</summary>
    internal void CutHere()
    {
        if (_cuts.Find(c => _bar.At >= c.From - 0.001 && _bar.At < c.To) is { } old)
        {
            Pick(old, null);
            return;
        }
        var length = Math.Min(Math.Clamp(_clip.Length * 0.15, 0.5, 3), (_bar.To - _bar.From) / 2);
        var from = Math.Clamp(_bar.At, _bar.From, _bar.To - length);
        _cuts.Add(new(from, from + length));
        Pick(_cuts[^1], null);
        Edited();
    }

    private void Put(Cut c)
    {
        if (_cut == null) return;
        _cuts[_cuts.IndexOf(_cut)] = c;
        _cut = c;
        Edited();
    }

    /// <summary>Rand auf jetzt; läge er verkehrt herum, wandert das ganze Stück.</summary>
    internal void CutTime(bool start)
    {
        if (_cut is not { } c) return;
        var (at, length) = (_bar.At, c.To - c.From);
        var last = Math.Max(0, _clip.Length - length); // am Rand bleibt es so lang, wie es war: ein leeres Stück höbe den Schnitt unbemerkt auf
        if (start) Put(c.To > at + 0.05 ? c with { From = at } : new(Math.Min(at, last), Math.Min(at, last) + length));
        else Put(c.From < at - 0.05 ? c with { To = at } : new(Math.Max(0, at - length), Math.Max(0, at - length) + length));
    }

    /// <summary>Das Ausgewählte wieder weg: der Schnitt oder der Zoom an dieser Stelle.</summary>
    internal void RemoveChosen()
    {
        if (_veils.Chosen != null)
        {
            _veils.Remove();
            return;
        }
        if (_cut != null) _cuts.Remove(_cut);
        else if (_click != null)
        {
            _clicks.Remove(_click);
            if (_clicks.Count > 0) _zoom = new(_clicks, S.VideoZoom);
            else _zoom = null;
        }
        else return;
        (_cut, _click) = (null, null);
        Edited();
    }

    internal void ZoomOn(double? factor)
    {
        if (factor is { } f && _known.Count > 0)
        {
            if (_zoom == null) // neu eingeschaltet: auch was vorher einzeln entfernt wurde
            {
                _clicks.Clear();
                _clicks.AddRange(_known);
            }
            S.VideoZoom = f;
            S.Save();
            _zoom = new(_clicks, f);
        }
        else _zoom = null;
        _click = null;
        Edited();
        Watch(ShowStill(_bar.At)); // herangeholt braucht es mehr Bildpunkte
    }

    internal void EndHere()
    {
        if (_playing) Stop(null); // liefe sonst über das neue Ende hinaus weiter
        _bar.Set(to: _bar.At);
    }

    internal void Whole()
    {
        if (_playing) Stop(null); // liefe sonst ohne die alten Stücke weiter
        _cuts.Clear();
        _cut = null;
        Tools();
        _bar.Set(0, _clip.Length);
    }

    private void VeilsChanged()
    {
        _player.Veils = [.. _veils.All];
        Tools();
        Options();
        if (_playing) Stop(null);
        Watch(ShowStill(_bar.At));
    }

    private void Tools()
    {
        _bar.Veils = [.. _veils.All.Select(v => (v.From, v.To, v == _veils.Chosen))];
        _bar.Cuts = [.. _cuts.Select(c => (c.From, c.To, c == _cut))];
        _bar.Clicks = _zoom == null ? [] : [.. _clicks.Select((c, i) =>
        {
            var (from, to) = Zoom.Span(c, i + 1 < _clicks.Count ? _clicks[i + 1] : null);
            return (from, to, c == _click);
        })];
        _veilRow.Children.Clear();
        void Add(string glyph, string name, string tip, string? key, Action run, string style = "Btn")
        {
            var b = Ui.Button(glyph, name, run, style);
            b.Margin = new(0, 0, 8, 0);
            Ui.Tip(b, tip, key);
            _veilRow.Children.Add(b);
            if (_known.Count == 0 && name == "Zoom")
            {
                b.IsEnabled = false;
                ToolTipService.SetShowOnDisabled(b, true);
            }
        }
        Add("\uE75A", L.T("Verpixeln", "Pixelate"), _veils.Drawing ? L.T("Bereich im Bild aufziehen; noch einmal klicken beendet es", "Drag an area in the picture; click again to stop") : L.T("Bereich im Bild unkenntlich machen", "Make an area of the picture unreadable"), "V", () => _veils.Drawing = !_veils.Drawing, _veils.Drawing ? "Primary" : "Btn");
        Add("\uE8C6", L.T("Ausschneiden", "Cut out"), L.T("Ein Stück aus der Mitte weglassen", "Leave out a piece in the middle"), "X", CutHere);
        Add("\uE8A3", "Zoom", _known.Count == 0 ? L.T("Fährt an Mausklicks heran. Zu diesem Video sind keine gemerkt: das geht gleich nach einer Aufnahme", "Moves in on mouse clicks. None are known for this video: it works right after recording") : _zoom != null ? L.T("Nicht mehr an Klicks heranfahren", "Stop moving in on clicks") : L.T("An jeden Mausklick heranfahren", "Move in on every mouse click"), "Z", () => ZoomOn(_zoom == null ? S.VideoZoom : null), _zoom != null ? "Primary" : "Btn");
        string? text = null;
        if (_veils.Chosen is { } v)
        {
            Add("\uE892", L.T("Ab hier", "From here"), L.T("Verpixelt ab der Stelle, die gerade zu sehen ist", "Pixelated from the moment shown now"), null, () => _veils.Time(from: _bar.At));
            Add("\uE893", L.T("Bis hier", "Until here"), L.T("Verpixelt bis zu der Stelle, die gerade zu sehen ist", "Pixelated until the moment shown now"), null, () => _veils.Time(to: _bar.At));
            Add("\uE74D", L.T("Entfernen", "Remove"), L.T("Diese Stelle nicht mehr verpixeln", "Stop pixelating this area"), L.T("Entf", "Del"), _veils.Remove);
            text = v.From <= 0.001 && v.To >= _clip.Length - 0.001 ? L.T("Im ganzen Video", "Throughout the video") : Film.Time(v.From) + " – " + Film.Time(v.To);
        }
        else if (_veils.Drawing) text = L.T("Bereich im Bild aufziehen", "Drag an area in the picture");
        else if (_cut is { } c)
        {
            Add("\uE892", L.T("Ab hier", "From here"), L.T("Fällt weg ab der Stelle, die gerade zu sehen ist", "Left out from the moment shown now"), null, () => CutTime(true));
            Add("\uE893", L.T("Bis hier", "Until here"), L.T("Fällt weg bis zu der Stelle, die gerade zu sehen ist", "Left out until the moment shown now"), null, () => CutTime(false));
            Add("\uE74D", L.T("Entfernen", "Remove"), L.T("Dieses Stück doch behalten", "Keep this piece after all"), L.T("Entf", "Del"), RemoveChosen);
            text = L.T($"{Film.Time(c.From)} – {Film.Time(c.To)} fällt weg", $"{Film.Time(c.From)} – {Film.Time(c.To)} is left out");
        }
        else if (_zoom != null)
        {
            var size = Ui.Segments([(1.5, L.T("1,5×", "1.5×")), (2.0, "2×"), (3.0, "3×")], S.VideoZoom, f => Dispatcher.BeginInvoke(() => ZoomOn(f)));
            size.Margin = new(0, 0, 8, 0);
            _veilRow.Children.Add(size);
            if (_click is { } k)
            {
                Add("\uE74D", L.T("Entfernen", "Remove"), L.T("An dieser Stelle nicht heranfahren", "Don't move in here"), L.T("Entf", "Del"), RemoveChosen);
                text = L.T($"Klick bei {Film.Time(k.At)}", $"Click at {Film.Time(k.At)}");
            }
            else text = _clicks.Count == 1 ? L.T("1 Klick herangeholt", "Moves in on 1 click") : L.T($"{_clicks.Count} Klicks herangeholt", $"Moves in on {_clicks.Count} clicks");
        }
        if (text == null) return;
        var t = Ui.Text(text);
        t.VerticalAlignment = VerticalAlignment.Center;
        _veilRow.Children.Add(t);
    }

    private static Settings S => App.Settings;

    private readonly CancellationTokenSource _gone = new();
    private Task _strip = Task.CompletedTask, _frames = Task.CompletedTask;
    private static Task _leaving = Task.CompletedTask;

    /// <summary>Erst wenn kein FFmpeg mehr liest, lässt sich der Ordner löschen.</summary>
    private async Task Leave()
    {
        try
        {
            await Task.WhenAll(_strip, _frames);
        }
        catch (Exception e)
        {
            App.Log(e);
        }
        Recorder.Drop(_dir!);
    }

    /// <summary>Vor dem Beenden: verworfene Aufnahmen sind weg, sonst böte der nächste Start sie wieder an.</summary>
    internal static async Task Settled()
    {
        try
        {
            await _leaving.WaitAsync(TimeSpan.FromSeconds(15));
        }
        catch (Exception e)
        {
            App.Log(e);
        }
    }

    internal void Watch(Task t) => _frames = _frames.IsCompleted ? t : Task.WhenAll(_frames, t);

    // ---- Ansehen

    private void Where()
    {
        _where.Text = Film.Time(_bar.At) + " / " + Film.Time(_clip.Length);
        // Vorschau: das Bild wird so vergrößert und verschoben, wie es das fertige Video zeigt
        var z = Zooming ? _zoom!.At(_bar.At) : new(0, 0, 1, 1);
        _moved.Matrix = z.Width > 0.9999 ? Matrix.Identity : new(1 / z.Width, 0, 0, 1 / z.Height, -z.X / z.Width * _still.ActualWidth, -z.Y / z.Height * _still.ActualHeight);
        _veils.InvalidateVisual(); // welche Stellen gerade gelten
    }

    private void Play()
    {
        if (_working != null) return;
        if (_playing)
        {
            Stop(null);
            return;
        }
        if (_bar.At < _bar.From || _bar.At >= _bar.To - 0.05) _bar.At = _bar.From;
        var pieces = Cut.Kept(_bar.At, _bar.To, _cuts);
        if (pieces.Count == 0) pieces = Cut.Kept(_bar.From, _bar.To, _cuts); // steht im ausgeschnittenen Schluss
        if (pieces.Count == 0)
        {
            _note.Text = L.T("Es ist alles ausgeschnitten", "Everything is cut out");
            return;
        }
        _playing = true;
        _stillRun++; // ein Standbild, das noch rechnet, käme zu spät
        ((TextBlock)_play.Content).Text = "\uE769";
        _ = Run();

        async Task Run()
        {
            try
            {
                await _player.Play(pieces);
            }
            catch (Exception e)
            {
                App.Log(e);
                Stop(null);
                _note.Text = L.T("Lässt sich gerade nicht abspielen", "Can't be played right now");
            }
        }
    }

    private void Stop(double? to)
    {
        _playing = false;
        _player.Stop();
        ((TextBlock)_play.Content).Text = "\uE768";
        if (to is { } t) Seek(t);
    }

    internal void Seek(double t)
    {
        if (_playing) Stop(null);
        _bar.At = Math.Clamp(t, 0, _clip.Length);
        Watch(ShowStill(_bar.At));
        Where();
    }

    private async Task ShowStill(double t)
    {
        var run = ++_stillRun;
        try
        {
            if (run > 1) await Task.Delay(60); // beim Ziehen nicht für jede Zwischenstelle rechnen
            if (run != _stillRun) return;
            var b = await _clip.Frame(t, Zooming ? 3000 : 1600, _veils.All, _gone.Token);
            if (run == _stillRun) _still.Source = b;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            App.Log(e);
        }
        catch (OperationCanceledException) { } // Fenster zu
    }

    internal ImageSource? Seen => _still.Source;

    /// <summary>Das Bild an dieser Stelle in voller Größe, mit allem Verpixelten.</summary>
    internal async Task<Shot> Now() => new(await _clip.Frame(_bar.At, veils: _veils.All), _title);

    private async Task Still()
    {
        try
        {
            new EditorWindow(await Now()).Show();
        }
        catch (Exception e)
        {
            App.Log(e);
            Ui.Ask(this, L.T("Bild lässt sich nicht holen", "Can't get this frame"), e.Message, "OK");
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (_working != null)
        {
            if (e.Key == Key.Escape) _working.Cancel();
            e.Handled = true;
            return;
        }
        if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is Button && e.Key is Key.Space) return;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.S when ctrl: _ = Save(); break;
            case Key.C when ctrl: _ = Save(copy: true); break;
            case Key.Space: Play(); break;
            case Key.I when !ctrl: _bar.Set(from: _bar.At); break;
            case Key.O when !ctrl: EndHere(); break;
            case Key.R when !ctrl: Whole(); break;
            case Key.B when !ctrl: Watch(Still()); break;
            case Key.V when !ctrl: _veils.Drawing = !_veils.Drawing; break;
            case Key.X when !ctrl: CutHere(); break;
            case Key.Z when !ctrl && _known.Count > 0: ZoomOn(_zoom == null ? S.VideoZoom : null); break;
            case Key.Delete when _veils.Chosen != null || _cut != null || _click != null: RemoveChosen(); break;
            case Key.Escape when _cut != null || _click != null: Pick(null, null); break;
            case Key.Escape when _veils.Drawing || _veils.Chosen != null: _veils.Leave(); break;
            case Key.Home: Seek(_bar.From); break;
            case Key.End: Seek(_bar.To); break;
            case Key.Left or Key.Right when _bar.IsKeyboardFocusWithin || Keyboard.FocusedElement is Window or ScrollViewer:
                Seek(_bar.At + (e.Key == Key.Left ? -1 : 1) * (Keyboard.Modifiers == ModifierKeys.Shift ? 1 : 1 / Math.Max(1, _clip.Fps)));
                break;
            default: e.Handled = false; break;
        }
    }

    // ---- Speichern

    private void Options()
    {
        void Later() => Dispatcher.BeginInvoke(Options);
        var row = Ui.Across(Ui.Segments([(false, "MP4"), (true, "GIF")], S.VideoGif, v =>
        {
            S.VideoGif = v;
            S.Save();
            Later();
        }));
        void Add(UIElement e)
        {
            ((FrameworkElement)e).Margin = new(10, 0, 0, 0);
            row.Children.Add(e);
        }
        if (S.VideoGif)
        {
            Add(Ui.Choice([(480, "480 px"), (640, "640 px"), (960, "960 px"), (1280, "1280 px"), (9999, L.T("Volle Breite", "Full width"))], S.GifWidth, v =>
            {
                S.GifWidth = v;
                S.Save();
            }, 118));
            Add(Ui.Choice([(8, L.T("8 Bilder/s", "8 fps")), (15, L.T("15 Bilder/s", "15 fps")), (25, L.T("25 Bilder/s", "25 fps"))], S.GifFps, v =>
            {
                S.GifFps = v;
                S.Save();
            }, 118));
        }
        _options.Child = row;
        var n = Cut.Kept(_bar.From, _bar.To, _cuts).Sum(p => p.To - p.From);
        _note.Text = S.VideoGif && n > 30 ? L.T("So lange GIFs werden sehr groß", "GIFs this long get very large") : _bar.Trimmed || _cuts.Count > 0 ? L.T($"Gekürzt auf {Film.Time(n)}", $"Trimmed to {Film.Time(n)}") : "";
        if (!_dirty && (_dir == null || _whole != null))
            if (_veils.All.Count > 0) _note.Text = L.T("Gespeichert. Das Video ohne Verpixelung gibt es auch noch", "Saved. The video without pixelation still exists too");
            else if (_cuts.Count > 0 || Zooming) _note.Text = L.T("Gespeichert. Das unveränderte Video gibt es auch noch", "Saved. The unchanged video still exists too");
        // Ohne Nachfrage beim Schließen, aber gesagt: das Original gibt es nur, solange das Fenster offen ist
        if (_part && _whole == null && !_dirty) _note.Text = L.T("Gespeichert. Das ganze Video ist weg, wenn du schließt", "Saved. The full video is gone once you close");
    }

    private Export Wanted(bool gif) => new(gif, _bar.From, _bar.To, S.VideoQuality, S.GifWidth, S.GifFps, [.. _veils.All], [.. _cuts], Zooming ? _zoom : null);

    internal Task<bool> Save(bool copy = false) => _working != null ? Task.FromResult(false) : Write(Deliver.Name(_title, _time, S.VideoGif ? "gif" : "mp4"), S.VideoGif, copy, false);

    private Task<bool> SaveAs()
    {
        if (_working != null) return Task.FromResult(false);
        var dlg = new SaveFileDialog
        {
            Title = L.T("Video speichern", "Save video"), Filter = "MP4|*.mp4|GIF|*.gif", FilterIndex = S.VideoGif ? 2 : 1, AddExtension = true,
            FileName = Path.GetFileName(ImageFiles.Name(S.Pattern, _title, _time, S.Counter)), InitialDirectory = Directory.Exists(S.Folder) ? S.Folder : "",
        };
        if (dlg.ShowDialog(this) != true) return Task.FromResult(false);
        var gif = dlg.FilterIndex == 2;
        var path = ImageFiles.WithExtension(dlg.FileName, gif ? ".gif" : ".mp4");
        if (path != dlg.FileName) path = ImageFiles.Free(path);
        if (path.Equals(_clip.File, StringComparison.OrdinalIgnoreCase))
        {
            Ui.Ask(this, L.T("Bitte einen anderen Namen wählen", "Please choose another name"), L.T("Das Video kann sich nicht selbst überschreiben.", "The video can't overwrite itself."), "OK");
            return Task.FromResult(false);
        }
        return Write(path, gif, false, true);
    }

    internal async Task<bool> Write(string path, bool gif, bool copy, bool replace)
    {
        if (_playing) Stop(null);
        _working = new(); // zuerst: ein Druck neben alle Stellen spielte sonst jetzt ab
        _veils.Release(); // was gerade noch aufgezogen wird, gehört dazu
        Lock(true);
        try
        {
            path = await _clip.Save(path, Wanted(gif), p => Dispatcher.BeginInvoke(() => _progress.Value = p), _working.Token, replace);
            _dirty = false;
            _part = _dir != null && (gif || Changed);
            if (_dir != null && !_part) _whole = path;
            else if (path.Equals(_whole, StringComparison.OrdinalIgnoreCase)) _whole = null; // eben überschrieben
            await Deliver.Saved(_clip, path, _title, _time, copy);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception e)
        {
            App.Log(e);
            Ui.Ask(this, L.T("Video nicht gespeichert", "Video not saved"), e.Message, "OK");
            return false;
        }
        finally
        {
            _working = null;
            Lock(false);
        }
    }

    private void Lock(bool on)
    {
        foreach (var e in _locks) e.IsEnabled = !on;
        _play.IsEnabled = !on;
        _save.IsEnabled = !on;
        _progress.Value = 0;
        _progress.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        if (on) _note.Text = L.T("Wird gespeichert, Esc bricht ab", "Saving, Esc cancels");
        else Options();
    }

    private bool _later, _part;
    /// <summary>Wo das ganze, unveränderte Video schon gespeichert ist.</summary>
    private string? _whole;

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (App.Ending || !IsLoaded && !IsVisible) return; // schon zu sehen, aber noch nicht geladen: auch da fragen
        if (_working != null)
        {
            e.Cancel = true;
            if (!_later) Going = CloseLater(); // erst fertig speichern oder mit Esc abbrechen
            return;
        }
        if (!_dirty) return;
        Activate();
        var a = Ui.Ask(this, L.T("Video speichern?", "Save the video?"), _dir != null && _whole == null ? _part ? L.T("Diese Fassung ist noch nicht gespeichert, und das ganze Video auch nicht.", "This version isn't saved yet, and neither is the full video.") : L.T("Es ist noch nirgends gespeichert.", "It isn't saved anywhere yet.") : L.T("Die geänderte Fassung ist noch nicht gespeichert. Das ganze Video bleibt.", "The changed version isn't saved yet. The full video stays."),
            L.T("Speichern", "Save"), L.T("Nicht speichern", "Don't save"), L.T("Abbrechen", "Cancel"));
        if (a == 1) return;
        e.Cancel = true;
        if (a == 0) Going = SaveAndClose();
    }

    /// <summary>Speichert noch und schließt dann: das Beenden wartet darauf.</summary>
    internal Task Going { get; private set; } = Task.CompletedTask;

    private async Task SaveAndClose()
    {
        await System.Windows.Threading.Dispatcher.Yield(); // Close() geht erst, wenn dieses Schließen abgebrochen ist
        if (await Save() && !_later) Close();
    }

    private async Task CloseLater()
    {
        _later = true;
        while (_working != null) await Task.Delay(50);
        _later = false;
        Close();
    }

    // Für Bilder und Tests
    internal TrimBar Bar => _bar;
    internal VeilLayer Veils => _veils;
    internal IReadOnlyList<Cut> Cuts => _cuts;
    internal IReadOnlyList<Click> Clicks => _clicks;
    internal bool ZoomActive => Zooming;
    internal bool Playing => _playing;
    internal void PlayForTest() => Play();
    internal Transform Moved => _still.RenderTransform;
    internal string Row => string.Join(" | ", _veilRow.Children.OfType<FrameworkElement>().Select(e => e is TextBlock t ? t.Text : System.Windows.Automation.AutomationProperties.GetName(e)));
    internal void KnowClicks(IEnumerable<Click> all)
    {
        _known.AddRange(all);
        Tools();
    }
    internal bool Unsaved => _dirty;
    internal string Note => _note.Text;
    internal void Picture(BitmapSource? b)
    {
        _still.Source = b ?? _still.Source;
        _dirty = false;
        Where();
    }
}

/// <summary>Filmstreifen mit zwei Griffen für Anfang und Ende und der Stelle, die gerade zu sehen ist.</summary>
public sealed class TrimBar : FrameworkElement
{
    private const double Grip = 12, High = 54;
    private enum Hold { None, From, To, At, CutFrom, CutTo }

    private readonly double _length;
    private ImageBrush? _strip;
    private double _from, _to, _at;
    private Hold _hold;

    public TrimBar(double length)
    {
        _length = Math.Max(0.1, length);
        _to = _length;
        Height = High;
        Focusable = true;
        Cursor = Cursors.Hand;
        System.Windows.Automation.AutomationProperties.SetName(this, L.T("Zeitleiste", "Timeline"));
    }

    public event Action<double>? Seek;
    public event Action? Changed;

    public double From => _from;
    public double To => _to;
    public bool Trimmed => _from > 0.001 || _to < _length - 0.001;

    /// <summary>Wann etwas verpixelt ist: ein Streifen unten je Stelle.</summary>
    public IReadOnlyList<(double From, double To, bool Chosen)> Veils { get => _veils; set { _veils = value; InvalidateVisual(); } }

    private IReadOnlyList<(double From, double To, bool Chosen)> _veils = [];

    /// <summary>Was ausgeschnitten ist: schraffiert, die Ränder des ausgewählten lassen sich ziehen.</summary>
    public IReadOnlyList<(double From, double To, bool Chosen)> Cuts { get => _cuts; set { _cuts = value; InvalidateVisual(); } }
    /// <summary>Wo das Bild herangeholt wird: ein blauer Balken oben je Klick.</summary>
    public IReadOnlyList<(double From, double To, bool Chosen)> Clicks { get => _clicks; set { _clicks = value; InvalidateVisual(); } }

    private IReadOnlyList<(double From, double To, bool Chosen)> _cuts = [], _clicks = [];

    public event Action<int>? CutPicked, ClickPicked;
    public event Action<double, double>? CutMoved;

    public double At { get => _at; set { _at = Math.Clamp(value, 0, _length); InvalidateVisual(); } }

    /// <summary>Mindestens eine Zehntelsekunde bleibt immer übrig.</summary>
    public void Set(double? from = null, double? to = null)
    {
        var least = Math.Min(0.1, _length);
        if (from is { } f) _from = Math.Clamp(f, 0, (to ?? _to) - least);
        if (to is { } t) _to = Math.Clamp(t, _from + least, _length);
        InvalidateVisual();
        Changed?.Invoke();
    }

    public async Task Fill(Film c, CancellationToken stop = default)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "gimboshot-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            const int n = 14;
            // Lange Videos: nur Schlüsselbilder, sonst müsste alles gerechnet werden
            string[] quick = c.Length > 40 ? ["-skip_frame", "nokey"] : [];
            await Ffmpeg.Run(["-y", .. quick, "-i", c.File, "-vf", $"fps={n}/{Ffmpeg.N(_length)}:round=up,scale=-2:80:out_range=pc,format=rgb24,tile={n}x1", "-frames:v", "1", tmp], stop: stop);
            var b = ImageFiles.Read(new MemoryStream(await File.ReadAllBytesAsync(tmp)));
            _strip = new(b) { Stretch = Stretch.Fill };
            InvalidateVisual();
        }
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            App.Log(e); // nur die Zierde fehlt
        }
        catch (OperationCanceledException) { } // Fenster zu
        finally
        {
            File.Delete(tmp);
        }
    }

    private double Wide => Math.Max(1, ActualWidth - 2 * Grip);
    private double X(double t) => Grip + t / _length * Wide;
    private double T(double x) => Math.Clamp((x - Grip) / Wide * _length, 0, _length);

    internal bool Held => _hold != Hold.None;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        Press(e.GetPosition(this));
        CaptureMouse();
        e.Handled = true;
    }

    internal void Press(Point p)
    {
        var x = p.X;
        double a = X(_from) - Grip / 2, b = X(_to) + Grip / 2;
        _hold = Math.Abs(x - a) <= Grip && Math.Abs(x - a) <= Math.Abs(x - b) ? Hold.From : Math.Abs(x - b) <= Grip ? Hold.To : Hold.At;
        if (_hold == Hold.At)
        {
            if (_cuts.FirstOrDefault(c => c.Chosen) is { Chosen: true } mine && Math.Min(Math.Abs(x - X(mine.From)), Math.Abs(x - X(mine.To))) <= 6) _hold = Math.Abs(x - X(mine.From)) < Math.Abs(x - X(mine.To)) ? Hold.CutFrom : Hold.CutTo;
            else if (p.Y < 18 && Index(_clicks, x) is >= 0 and var i) ClickPicked?.Invoke(i);
            else if (Index(_cuts, x) is >= 0 and var k) CutPicked?.Invoke(k);
        }
        Drag(x);
    }

    private int Index(IReadOnlyList<(double From, double To, bool Chosen)> all, double x)
    {
        for (var i = all.Count - 1; i >= 0; i--)
            if (x >= X(all[i].From) && x <= Math.Max(X(all[i].To), X(all[i].From) + 4)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_hold != Hold.None && e.LeftButton == MouseButtonState.Pressed) Drag(e.GetPosition(this).X);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _hold = Hold.None; // Taste woanders losgelassen
        base.OnLostMouseCapture(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _hold = Hold.None;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    internal void Drag(double x)
    {
        if (_hold is Hold.CutFrom or Hold.CutTo)
        {
            if (_cuts.FirstOrDefault(c => c.Chosen) is not { Chosen: true } c) return;
            var t = _hold == Hold.CutFrom ? Math.Min(T(x), c.To - 0.05) : Math.Max(T(x), c.From + 0.05);
            CutMoved?.Invoke(_hold == Hold.CutFrom ? t : c.From, _hold == Hold.CutTo ? t : c.To);
            Seek?.Invoke(t);
            return;
        }
        if (_hold == Hold.From) Set(from: T(x + Grip / 2));
        else if (_hold == Hold.To) Set(to: T(x - Grip / 2));
        Seek?.Invoke(_hold == Hold.From ? _from : _hold == Hold.To ? _to : T(x));
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        Brush B(string k) => (Brush)FindResource(k);
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, ActualWidth, High));
        var all = new Rect(Grip, 3, Wide, High - 6);
        dc.PushClip(new RectangleGeometry(all, 5, 5));
        dc.DrawRectangle(B("Field1"), null, all);
        if (_strip != null) dc.DrawRectangle(_strip, null, all);
        double a = X(_from), b = X(_to);
        var dim = new SolidColorBrush(Color.FromArgb(0xB4, 0, 0, 0));
        dc.DrawRectangle(dim, null, new(all.X, all.Y, Math.Max(0, a - all.X), all.Height));
        dc.DrawRectangle(dim, null, new(b, all.Y, Math.Max(0, all.Right - b), all.Height));
        var edge = B("Accent1");
        var lines = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xE8, 0x8A, 0x4A)), 1.5);
        var bright = new SolidColorBrush(Color.FromRgb(0xFF, 0xC0, 0x92));
        foreach (var (from, to, chosen) in _cuts)
        {
            var r = new Rect(X(from), all.Y, Math.Max(3, X(to) - X(from)), all.Height);
            dc.PushClip(new RectangleGeometry(r));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xC4, 0x14, 0x12, 0x12)), null, r);
            for (var s = r.X - r.Height; s < r.Right; s += 9) dc.DrawLine(lines, new(s, r.Bottom), new(s + r.Height, r.Y));
            dc.Pop();
            var w = chosen ? 3 : 1.5;
            dc.DrawRectangle(chosen ? bright : edge, null, new(r.X, r.Y, w, r.Height));
            dc.DrawRectangle(chosen ? bright : edge, null, new(r.Right - w, r.Y, w, r.Height));
        }
        dc.Pop();
        dc.DrawRectangle(edge, null, new(a, 1, b - a, 3));
        dc.DrawRectangle(edge, null, new(a, High - 4, b - a, 3));
        foreach (var (x, left) in new[] { (a - Grip, true), (b, false) })
        {
            dc.DrawRoundedRectangle(edge, null, new(x, 1, Grip, High - 2), 4, 4);
            dc.DrawRectangle(edge, null, new(left ? x + Grip - 4 : x, 1, 4, High - 2));
            dc.DrawRectangle(Brushes.White, null, new(x + Grip / 2 - 1, High / 2 - 8, 2, 16));
        }
        foreach (var (from, to, chosen) in _veils)
            dc.DrawRoundedRectangle(chosen ? edge : B("Text2"), new Pen(new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)), 1), new(X(from), High - 15, Math.Max(4, X(to) - X(from)), 7), 3.5, 3.5);
        foreach (var (from, to, chosen) in _clicks)
            dc.DrawRoundedRectangle(new SolidColorBrush(chosen ? Color.FromRgb(0xA8, 0xD8, 0xF5) : Color.FromRgb(0x4F, 0xA3, 0xD8)), new Pen(new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)), 1), new(X(from), 7, Math.Max(4, X(Math.Min(to, _length)) - X(from) - 1), 7), 3.5, 3.5);
        var p = X(_at);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)), null, new(p - 2, 0, 4, High));
        dc.DrawRectangle(Brushes.White, null, new(p - 1, 0, 2, High));
        if (IsKeyboardFocused) dc.DrawRoundedRectangle(null, new Pen(B("Text2"), 1), new(0.5, 0.5, ActualWidth - 1, High - 1), 4, 4);
    }
}
