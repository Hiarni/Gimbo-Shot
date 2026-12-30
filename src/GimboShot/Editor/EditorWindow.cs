using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Output;

namespace GimboShot.Editor;

/// <summary>Bildeditor: Werkzeuge links, Aktionen oben, darunter die Eigenschaften des Werkzeugs oder der Auswahl.</summary>
public sealed class EditorWindow : Window
{
    private const string ShapesFormat = "GimboShot.Elemente";

    private static readonly (Tool Tool, string Icon, Key Key, string De, string En)[] Tools =
    [
        (Tool.Select, Icons.Select, Key.V, "Auswählen", "Select"),
        (Tool.Rect, Icons.Rect, Key.R, "Rechteck", "Rectangle"),
        (Tool.Ellipse, Icons.Ellipse, Key.E, "Ellipse", "Ellipse"),
        (Tool.Line, Icons.Line, Key.L, "Linie", "Line"),
        (Tool.Arrow, Icons.Arrow, Key.A, "Pfeil", "Arrow"),
        (Tool.Free, Icons.Free, Key.F, "Freihand", "Freehand"),
        (Tool.Text, Icons.Text, Key.T, "Text", "Text"),
        (Tool.Bubble, Icons.Bubble, Key.S, "Sprechblase", "Speech bubble"),
        (Tool.Counter, Icons.Counter, Key.I, "Zähler", "Counter"),
        (Tool.Highlight, Icons.Highlight, Key.H, "Hervorheben", "Highlight"),
        (Tool.Obscure, Icons.Obscure, Key.O, "Unkenntlich machen", "Obscure"),
        (Tool.Words, Icons.Words, Key.W, "Text im Bild markieren", "Select text in the image"),
        (Tool.Crop, Icons.Crop, Key.C, "Zuschneiden", "Crop"),
    ];

    private readonly Shot _shot;
    private readonly Action<BitmapSource>? _back;
    private readonly Surface _surface = new();
    private readonly Grid _stage = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new(28) };
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly WrapPanel _props = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Dictionary<Tool, ToggleButton> _tools = [];
    private readonly TextBlock _info = Ui.Text(""), _zoomText = Ui.Text("");
    private readonly Button _undo, _redo;
    private TextBox? _text;
    private string? _projectPath;
    private int _savedRevision;
    /// <summary>Stand, den die Datei in <see cref="_shot"/> zeigt; -1, wenn es keine gibt. Kopiert oder verschickt heißt nicht, dass die Datei stimmt.</summary>
    private int _fileRevision = -1;
    private bool _exported, _closing;
    private double _zoom = 1;
    private Point _pan;
    private (string Name, DateTime At) _lastChange;

    public Doc Doc { get; }

    public EditorWindow(Doc doc, string path) : this(new Shot(doc.Image, System.IO.Path.GetFileNameWithoutExtension(path)), doc)
    {
        _projectPath = path;
        _exported = true;
        ShowTitle();
    }

    /// <param name="back">Statt zu speichern geht das fertige Bild hierhin zurück (Bild einer Anleitung).</param>
    public EditorWindow(Shot shot, Doc? doc = null, Action<BitmapSource>? back = null)
    {
        _back = back;
        _shot = shot;
        Doc = doc ?? new Doc(shot.Image);
        _exported = shot.Path != null || back != null;
        if (_exported) _fileRevision = Doc.Revision;
        Icon = new BitmapImage(new Uri("pack://application:,,,/GimboShot;component/Assets/icon-32.png"));
        var s = App.Settings;
        MinWidth = 720;
        MinHeight = 460;
        Width = Math.Clamp(s.EditorWidth, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width - 40));
        Height = Math.Clamp(s.EditorHeight, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height - 40));
        if (s.EditorMaximized) WindowState = WindowState.Maximized;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AllowDrop = true;
        Design.Dress(this);

        // Oben: Aktionen
        Button Act(string glyph, string name, string? key, Action run)
        {
            var b = Ui.Button(glyph, null, run, "Ghost");
            b.Margin = new(1, 0, 1, 0);
            Ui.Tip(b, name, key);
            return b;
        }
        var save = Ui.Button(back != null ? "\uE73E" : "\uE74E", back != null ? L.T("Übernehmen", "Apply") : L.T("Speichern", "Save"), () => _ = Export("file"), "Primary");
        Ui.Tip(save, back != null ? L.T("Zurück in die Anleitung", "Back to the guide") : L.T("Im Ordner speichern", "Save to folder"), L.T("Strg+S", "Ctrl+S"));
        var copy = Ui.Button("\uE8C8", L.T("Kopieren", "Copy"), () => _ = Export("clip"));
        copy.Margin = new(8, 0, 8, 0);
        Ui.Tip(copy, L.T("Fertiges Bild in die Zwischenablage", "Finished image to clipboard"), L.T("Strg+Umschalt+C", "Ctrl+Shift+C"));
        var pull = Ui.Button("\uE784", L.T("Hinausziehen", "Drag out"), () => _info.Text = L.T("In einen Chat, eine E-Mail oder einen Ordner ziehen", "Drag it into a chat, an email or a folder"));
        pull.Cursor = Cursors.Hand;
        pull.Margin = new(0, 0, 8, 0);
        Ui.Tip(pull, L.T("Fertiges Bild als Datei in ein anderes Programm ziehen", "Drag the finished image into another program as a file"));
        DragOut.From(pull, () => [Loose()], () =>
        {
            // Wie nach dem Kopieren; ein Projekt und eine Anleitung sind damit noch nicht gesichert
            if (_projectPath == null && _back == null) Done(Doc.Revision);
        });
        _undo = Act("\uE7A7", L.T("Rückgängig", "Undo"), L.T("Strg+Z", "Ctrl+Z"), Undo);
        _redo = Act("\uE7A6", L.T("Wiederholen", "Redo"), L.T("Strg+Y", "Ctrl+Y"), Redo);
        Button effects = null!, element = null!, more = null!;
        effects = Ui.Button("\uE790", L.T("Effekte", "Effects"), () => EffectsMenu().Under(effects), "Ghost");
        element = Ui.Button("\uE8B3", L.T("Element", "Element"), () => ElementMenu().Under(element), "Ghost");
        more = Ui.Button("\uE712", null, () => MoreMenu().Under(more), "Ghost");
        Ui.Tip(more, L.T("Weitere Ziele", "More targets"));
        var bar = new WrapPanel { Margin = new(12, 6, 12, 8) };
        foreach (var x in new UIElement[]
                 {
                     save, copy, pull,
                     Act("\uE792", L.T("Speichern unter", "Save as"), L.T("Strg+Umschalt+S", "Ctrl+Shift+S"), () => _ = Export("saveas")),
                     Act("\uE749", L.T("Drucken", "Print"), L.T("Strg+P", "Ctrl+P"), () => _ = Export("print")),
                     Act("\uE715", L.T("Per E-Mail", "By email"), L.T("Strg+E", "Ctrl+E"), () => _ = Export("mail")),
                     Act("\uE8D2", L.T("Text erkennen", "Recognise text"), L.T("Strg+T", "Ctrl+T"), () => _ = Export("text")),
                     more, Split(), _undo, _redo, Split(),
                     Act("\uE7AD", L.T("Nach rechts drehen", "Rotate right"), L.T("Strg+.", "Ctrl+."), () => Turn(true)),
                     Act("\uE740", L.T("Größe ändern", "Resize"), null, ResizeImage),
                     effects, element,
                 }) bar.Children.Add(x);

        // Links: Werkzeuge
        var tools = new StackPanel { Margin = new(8, 8, 8, 8) };
        foreach (var t in Tools)
        {
            var b = new ToggleButton { Style = Ui.Style("Ghost"), Padding = new(9), Margin = new(0, 1, 0, 1), Content = Ui.Line(t.Icon, 20, null) };
            Ui.Tip(b, L.T(t.De, t.En), t.Key.ToString());
            b.Click += (_, _) => Use(t.Tool);
            _tools[t.Tool] = b;
            tools.Children.Add(b);
        }

        // Unten: Maße und Vergrößerung
        var foot = new DockPanel { Margin = new(14, 5, 10, 5) };
        _zoomText.MinWidth = 44;
        _zoomText.TextAlignment = TextAlignment.Center;
        _zoomText.VerticalAlignment = _info.VerticalAlignment = VerticalAlignment.Center;
        Button Zoomer(string g, string n, string k, Action run)
        {
            var b = Ui.Button(g, null, run, "Ghost");
            b.Padding = new(6);
            Ui.Tip(b, n, k);
            return b;
        }
        foot.Children.Add(Ui.Across(
            Zoomer("\uE71F", L.T("Kleiner", "Smaller"), L.T("Strg+Minus", "Ctrl+Minus"), () => SetZoom(_zoom / 1.25)), _zoomText,
            Zoomer("\uE8A3", L.T("Größer", "Larger"), L.T("Strg+Plus", "Ctrl+Plus"), () => SetZoom(_zoom * 1.25)),
            Zoomer("\uE9A6", L.T("Einpassen", "Fit"), L.T("Strg+9", "Ctrl+9"), Fit)).At(Dock.Right));
        foot.Children.Add(_info);

        _surface.Set(Doc);
        _surface.StyleOf = k => App.Settings.Styles.TryGetValue(k.ToString(), out var st) && st.Kind == k ? st.Style() : Shape.Default(k);
        _surface.SelectionChanged += ShowProps;
        _surface.Changed += ShowState;
        _surface.EditText += BeginText;
        _stage.Children.Add(_surface);
        _scroll.Content = _stage;
        Border Plate(UIElement c, Dock d, Thickness line, string back = "Ground1") =>
            new Border { Child = c, BorderThickness = line }.Res(Border.BorderBrushProperty, "Line1").Res(Border.BackgroundProperty, back).At(d);
        var root = new DockPanel();
        root.Children.Add(Plate(bar, Dock.Top, new(0)));
        root.Children.Add(Plate(new Border { Child = _props, MinHeight = 44, Padding = new(14, 3, 12, 3) }, Dock.Top, new(0, 1, 0, 1), "Card1"));
        root.Children.Add(Plate(foot, Dock.Bottom, new(0, 1, 0, 0)));
        root.Children.Add(Plate(new ScrollViewer { Content = tools, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }, Dock.Left, new(0, 0, 1, 0)));
        root.Children.Add(new Border { Child = _scroll }.Res(Border.BackgroundProperty, "Side1"));
        Content = root;

        PreviewKeyDown += OnKey;
        _scroll.PreviewMouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            e.Handled = true;
            SetZoom(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), e.GetPosition(_surface));
        };
        // Mit der mittleren Taste das Bild schieben
        _scroll.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            _pan = e.GetPosition(_scroll);
            _scroll.CaptureMouse();
            e.Handled = true;
        };
        _scroll.PreviewMouseMove += (_, e) =>
        {
            if (e.MiddleButton != MouseButtonState.Pressed || !_scroll.IsMouseCaptured) return;
            var p = e.GetPosition(_scroll);
            _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset - p.X + _pan.X);
            _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - p.Y + _pan.Y);
            _pan = p;
        };
        _scroll.PreviewMouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle) _scroll.ReleaseMouseCapture();
        };
        _surface.MouseRightButtonUp += (_, e) =>
        {
            var p = e.GetPosition(_surface);
            if (Doc.Shapes.AsEnumerable().Reverse().FirstOrDefault(s => s.Hit(p, 4)) is { } hit && !_surface.Selected.Contains(hit)) _surface.Pick(hit);
            var m = ElementMenu();
            m.Placement = PlacementMode.MousePoint;
            m.IsOpen = true;
        };
        Drop += OnDrop;
        PreviewDragOver += (_, e) =>
        {
            if (!DragOut.Within(this)) return;
            e.Effects = DragDropEffects.None; // das eigene Bild landet nicht noch einmal in sich selbst
            e.Handled = true;
        };
        DpiChanged += (_, _) => SetZoom(_zoom);
        Loaded += (_, _) =>
        {
            Use(Tool.Select);
            Fit();
            ShowState();
            Activate();
            _surface.Focus();
        };
        Closing += OnClosing;
        ShowTitle();
    }

    private static UIElement Split() => new Border { Width = 1, Height = 22, Margin = new(8, 0, 8, 0) }.Res(Border.BackgroundProperty, "Line1");

    private void ShowTitle() => Title = (_shot.Title.Length > 0 ? _shot.Title + " · " : "") + "Gimbo Shot";

    /// <summary>Bei einer Anleitung immer fragen: eine Schwärzung darf nicht still verloren gehen.</summary>
    internal bool Unsaved => Dirty && (App.Settings.AskOnClose || _back != null);
    private bool Dirty => !_exported || Doc.Revision != _savedRevision;

    private void ShowState()
    {
        _undo.IsEnabled = Doc.CanUndo;
        _redo.IsEnabled = Doc.CanRedo;
        _info.Text = $"{Doc.Width} × {Doc.Height} px" + (Dirty ? L.T("  ·  nicht gespeichert", "  ·  not saved") : L.T("  ·  gespeichert", "  ·  saved"));
        _surface.Refresh();
        if (_surface.Tool == Tool.Words && _wordsOf != Doc.Revision) _ = ReadWords(); // rückgängig oder gedreht: die Stellen passen nicht mehr
    }

    // ---- Werkzeuge und Eigenschaften

    public void Use(Tool t)
    {
        EndText();
        _surface.Tool = t;
        foreach (var (k, b) in _tools) b.IsChecked = k == t;
        ShowProps();
        if (t == Tool.Words) _ = ReadWords();
    }

    private int _wordsOf = -1, _wordsNow = -1;

    /// <summary>Gelesen wird das Bild, wie es zu sehen ist: Abgedecktes lässt sich nicht herauskopieren.</summary>
    private async Task ReadWords()
    {
        var revision = Doc.Revision;
        if (_wordsNow == revision || _wordsOf == revision && _surface.Lines != null) return; // läuft schon oder steht schon da
        _wordsOf = _wordsNow = revision;
        _surface.Lines = null;
        try
        {
            var lines = await Reader.Lines(Doc.Flatten());
            if (IsLoaded && _surface.Tool == Tool.Words && _wordsOf == revision) _surface.Lines = lines;
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
            App.Log(e);
            if (!IsLoaded || _surface.Tool != Tool.Words) return;
            Use(Tool.Select);
            Ui.Ask(this, L.T("Das hat nicht geklappt", "That didn't work"), e.Message, "OK");
        }
        finally
        {
            if (_wordsNow == revision) _wordsNow = -1;
        }
    }

    private async void CopyWords()
    {
        if (_surface.MarkedText is not { Length: > 0 } text) return;
        try
        {
            await Targets.SetClipboard(new DataObject(DataFormats.UnicodeText, text));
            _info.Text = L.T("Text kopiert", "Text copied");
        }
        catch (ExternalException e)
        {
            App.Log(e);
            _info.Text = L.T("Nicht kopiert, ein anderes Programm hält die Zwischenablage fest", "Not copied, another program is holding the clipboard");
        }
    }

    private Kind? ToolKind => Enum.TryParse<Kind>(_surface.Tool.ToString(), out var k) ? k : null;

    private void ShowProps()
    {
        _props.Children.Clear();
        var target = _surface.Selected.FirstOrDefault() ?? (ToolKind is { } k ? _surface.StyleOf(k) : null);
        void Add(string? label, FrameworkElement e)
        {
            e.Margin = new(0, 2, 14, 2);
            if (label == null)
            {
                _props.Children.Add(e);
                return;
            }
            var t = Ui.Text(label);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new(0, 0, 6, 0);
            _props.Children.Add(Ui.Across(t, e));
        }
        void Hint(string t)
        {
            var h = Ui.Text(t);
            h.VerticalAlignment = VerticalAlignment.Center;
            _props.Children.Add(h);
        }
        if (_surface.Tool == Tool.Words)
        {
            if (_surface.Lines is not { } lines)
            {
                Hint(L.T("Text wird gelesen …", "Reading text …"));
                return;
            }
            if (lines.Count == 0)
            {
                Hint(L.T("Kein Text im Bild gefunden", "No text found in the image"));
                return;
            }
            if (_surface.MarkedText.Length > 0) Add(null, Ui.Button("\uE8C8", L.T("Text kopieren", "Copy text"), CopyWords, "Primary"));
            Add(null, Ui.Button("\uE8B3", L.T("Alles markieren", "Select all"), _surface.MarkAllText));
            Hint(L.T("Mit der Maus über den Text ziehen, Strg+C kopiert. Dreifachklick nimmt die Zeile.", "Drag across the text, Ctrl+C copies. Triple-click takes the line."));
            return;
        }
        if (_surface.Tool == Tool.Crop)
        {
            Add(null, Ui.Segments([(0, L.T("Frei", "Free")), (1, L.T("Senkrecht", "Vertical")), (2, L.T("Waagrecht", "Horizontal"))], _surface.CropMode, v => _surface.CropMode = v));
            Add(null, Ui.Button("\uE7C5", L.T("Einfarbigen Rand entfernen", "Trim plain border"), AutoCrop));
            if (_surface.CropRect is { } c)
            {
                Add(null, Ui.Button("\uE73E", L.T("Zuschneiden", "Crop"), Crop, "Primary"));
                Hint($"{c.Width:0} × {c.Height:0}  ·  Enter");
            }
            else Hint(L.T("Bereich aufziehen, Enter schneidet zu", "Drag an area, Enter crops"));
            return;
        }
        if (target == null)
        {
            Hint(L.T("Element anklicken zum Ändern, oder links ein Werkzeug wählen", "Click an element to change it, or choose a tool on the left"));
            return;
        }
        var s = target;
        if (s.Kind == Kind.Image)
        {
            Hint(L.T("Eingefügtes Bild: an den Ecken ziehen ändert die Größe", "Inserted image: drag the corners to resize"));
            return;
        }
        if (s.IsFilter)
        {
            (Filter, string)[] kinds = s.Kind == Kind.Obscure
                ? [(Filter.Pixelate, L.T("Verpixeln", "Pixelate")), (Filter.Blur, L.T("Weichzeichnen", "Blur"))]
                : [(Filter.Marker, L.T("Textmarker", "Marker")), (Filter.Lighten, L.T("Aufhellen", "Lighten")), (Filter.Grayscale, L.T("Graustufen", "Greyscale")), (Filter.Magnify, L.T("Lupe", "Magnifier"))];
            Add(null, Ui.Segments(kinds, s.Filter, v =>
            {
                Change("filter", s.Kind, x =>
                {
                    x.Filter = v;
                    x.Amount = v switch { Filter.Magnify => 2, Filter.Lighten => 50, Filter.Blur => 8, _ => 12 };
                });
                Dispatcher.BeginInvoke(ShowProps);
            }));
            if (s.Filter == Filter.Marker) Add(L.T("Farbe", "Colour"), new ColorButton(s.Fill, false, L.T("Farbe", "Colour"), v => Change("fill", s.Kind, x => x.Fill = v)));
            else if (s.Filter == Filter.Magnify) Add(L.T("Vergrößerung", "Zoom"), Ui.Range(2, 8, s.Amount, v => $"{v:0}×", v => Change("amount", s.Kind, x => x.Amount = v)));
            else if (s.Filter != Filter.Grayscale)
                Add(s.Filter == Filter.Pixelate ? L.T("Kästchen", "Blocks") : L.T("Stärke", "Strength"), Ui.Range(s.Filter == Filter.Lighten ? 10 : 4, s.Filter == Filter.Lighten ? 90 : Math.Max(40, s.Amount), s.Amount, v => $"{v:0}", v => Change("amount", s.Kind, x => x.Amount = v)));
            if (s.Kind == Kind.Obscure) Add(null, Ui.Button("\uE72E", L.T("Von selbst suchen …", "Find automatically …"), () => _ = Redact()));
            return;
        }
        Add(s.HasText || s.Kind == Kind.Counter ? L.T("Schrift", "Text") : L.T("Linie", "Line"), new ColorButton(s.Stroke, false, L.T("Farbe", "Colour"), v => Change("stroke", x => x.Stroke = v)));
        if (s.Kind is not (Kind.Line or Kind.Arrow or Kind.Free))
            Add(L.T("Füllung", "Fill"), new ColorButton(s.Fill, true, L.T("Füllfarbe", "Fill colour"), v => Change("fill", x => x.Fill = v)));
        Add(L.T("Stärke", "Width"), Ui.Range(s.IsLine || s.Kind == Kind.Free ? 1 : 0, 30, s.Thick, v => $"{v:0} px", v => Change("thick", x => x.Thick = v), 100));
        if (s.IsLine)
        {
            Add(null, Toggle("\uE72B", L.T("Spitze am Anfang", "Arrowhead at start"), s.StartHead, v => Change("start", x => x.StartHead = v)));
            Add(null, Toggle("\uE72A", L.T("Spitze am Ende", "Arrowhead at end"), s.EndHead, v => Change("end", x => x.EndHead = v)));
        }
        if (s.HasText)
        {
            Add(null, Ui.Choice(FontNames.Select(f => (f, f)), s.Font, v => Change("font", x => x.Font = v), 150));
            Add(null, Ui.Choice(new double[] { 10, 12, 14, 16, 18, 20, 22, 26, 30, 36, 44, 56, 72, 96 }.Append(s.Size).Distinct().Order().Select(v => (v, $"{v:0.#}")), s.Size, v => Change("size", x => x.Size = v), 74));
            Add(null, Toggle("\uE8DD", L.T("Fett", "Bold"), s.Bold, v => Change("bold", x => x.Bold = v)));
            Add(null, Toggle("\uE8DB", L.T("Kursiv", "Italic"), s.Italic, v => Change("italic", x => x.Italic = v)));
            Add(null, Ui.Segments([(0, L.T("Links", "Left")), (1, L.T("Mitte", "Centre")), (2, L.T("Rechts", "Right"))], s.Align, v => Change("align", x => x.Align = v)));
        }
        Add(L.T("Schatten", "Shadow"), Ui.Switch(s.Shadow, v => Change("shadow", x => x.Shadow = v)));
    }

    private static ToggleButton Toggle(string glyph, string name, bool on, Action<bool> set)
    {
        var b = new ToggleButton { Style = Ui.Style("Ghost"), Padding = new(7), IsChecked = on, Content = Ui.Glyph(glyph, 14) };
        Ui.Tip(b, name);
        b.Click += (_, _) => set(b.IsChecked == true);
        return b;
    }

    private static List<string>? _fonts;
    private static List<string> FontNames => _fonts ??= [.. Fonts.SystemFontFamilies.Select(f => f.Source).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Eigenschaft an der Auswahl ändern und fürs nächste Element derselben Art merken.</summary>
    private void Change(string name, Action<Shape> set) => Change(name, null, set);

    /// <param name="only">Nur diese Art: Filter bedeuten je Art etwas anderes, Graustufen würden Verpixeltes wieder lesbar machen.</param>
    private void Change(string name, Kind? only, Action<Shape> set)
    {
        var chosen = _surface.Selected.Where(s => only == null || s.Kind == only).ToList();
        if (chosen.Count > 0)
        {
            // Ein Zug am Regler ist ein Schritt für Rückgängig, nicht hundert
            // Ein gerade erst begonnener Text ist schon ein Schritt; bleibt er leer, verschwindet er spurlos
            if (_text is not { Tag: null } && (_lastChange.Name != name || DateTime.UtcNow - _lastChange.At > TimeSpan.FromMilliseconds(800))) Doc.Mark();
            _lastChange = (name, DateTime.UtcNow);
            foreach (var s in chosen) set(s);
        }
        foreach (var k in chosen.Select(s => s.Kind).Append(only ?? ToolKind ?? chosen.FirstOrDefault()?.Kind ?? Kind.Rect).Distinct())
        {
            var style = _surface.StyleOf(k);
            set(style);
            App.Settings.Styles[k.ToString()] = style;
        }
        if (_text != null && _surface.Editing is { } e)
        {
            StyleText(_text, e);
            // Weiterschreiben, sobald die Einstellung fertig ist; am Regler und in offenen Listen nicht dazwischenfahren
            Dispatcher.BeginInvoke(() =>
            {
                if (Keyboard.FocusedElement is not (Slider or Thumb or ComboBoxItem)) _text?.Focus();
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
        ShowState();
    }

    // ---- Text

    private void BeginText(Shape s)
    {
        EndText();
        _surface.Editing = s;
        var before = s.Text;
        var box = _text = new TextBox
        {
            Text = s.Text ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            BorderThickness = new(0), Padding = new(0), MinHeight = 0, MinWidth = 0, Background = Brushes.Transparent, Template = PlainBox,
        };
        void Lay()
        {
            var r = s.Box;
            var pad = s.Kind == Kind.Bubble ? 8 : 0;
            box.LayoutTransform = new ScaleTransform(_surface.Zoom, _surface.Zoom);
            box.Margin = new((r.X + pad) * _surface.Zoom, (r.Y + (pad > 0 ? 6 : 0)) * _surface.Zoom, 0, 0);
            box.Width = Math.Max(20, r.Width - 2 * pad);
        }
        StyleText(box, s);
        Lay();
        box.TextChanged += (_, _) =>
        {
            s.Text = box.Text;
            var need = Painter.Measure(s, box.Width).Height + (s.Kind == Kind.Bubble ? 14 : 2);
            if (need > s.H)
            {
                s.TailY += s.TailY > s.H ? need - s.H : 0;
                s.H = need; // Kasten wächst mit dem Text
            }
            _surface.InvalidateVisual();
        };
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape && !(e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)) return;
            e.Handled = true;
            EndText();
        };
        box.Tag = before;
        _stage.Children.Add(box);
        // Beim Loslassen der Maus nimmt sonst die Fläche den Fokus gleich wieder
        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            box.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Input);
        box.LostKeyboardFocus += (_, e) =>
        {
            // Farbe oder Schrift ändern, ohne das Schreiben zu beenden; nur die Zeichenfläche beendet es
            if (e.NewFocus == _surface) EndText();
        };
    }

    private static readonly ControlTemplate PlainBox = new(typeof(TextBox)) { VisualTree = new(typeof(ScrollViewer), "PART_ContentHost") };

    private static void StyleText(TextBox b, Shape s)
    {
        b.FontFamily = new(s.Font);
        b.FontSize = s.Size;
        b.FontWeight = s.Bold ? FontWeights.Bold : FontWeights.Normal;
        b.FontStyle = s.Italic ? FontStyles.Italic : FontStyles.Normal;
        b.TextAlignment = s.Align == 1 ? TextAlignment.Center : s.Align == 2 ? TextAlignment.Right : TextAlignment.Left;
        b.Foreground = b.CaretBrush = new SolidColorBrush(Painter.Color(s.Stroke));
    }

    private void EndText()
    {
        if (_text is not { } box || _surface.Editing is not { } s) return;
        _text = null;
        _surface.Editing = null;
        _stage.Children.Remove(box);
        if (string.IsNullOrWhiteSpace(s.Text))
        {
            if (box.Tag is string gone)
            {
                s.Text = gone;
                Doc.Mark();
            }
            else Doc.Unmark(); // gerade erst angelegt und leer gelassen
            Doc.Shapes.Remove(s);
            _surface.Pick();
        }
        else if (box.Tag is string old && old != s.Text)
        {
            var now = s.Text;
            s.Text = old;
            Doc.Mark();
            s.Text = now;
        }
        ShowState();
        _surface.Focus();
    }

    // ---- Befehle

    private void Undo()
    {
        EndText();
        if (Doc.Undo()) Reset();
    }

    private void Redo()
    {
        EndText();
        if (Doc.Redo()) Reset();
    }

    private void Reset()
    {
        _surface.Pick();
        ShowState();
    }

    private void Apply(Func<BitmapSource, BitmapSource> f, double offset = 0)
    {
        EndText();
        Doc.Mark();
        Doc.Replace(f(Doc.Image), offset, offset);
        ShowState();
    }

    private static void TellBaked() => Toast.Show(null, L.T("Elemente fest ins Bild übernommen", "Elements merged into the image"),
        L.T("Sonst käme zum Vorschein, was sie verdecken. Strg+Z macht es rückgängig.", "Otherwise what they cover would show. Ctrl+Z undoes it."), null);

    private void Turn(bool right)
    {
        EndText();
        if (Doc.Rotate(right)) TellBaked();
        Reset();
        Fit();
    }

    private void Crop()
    {
        if (_surface.CropRect is not { } r) return;
        Doc.Crop(new((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height));
        Use(Tool.Select);
        ShowState();
        Fit();
    }

    private void AutoCrop()
    {
        if (Effects.AutoCrop(Doc.Image) is not { } r)
        {
            _info.Text = L.T("Kein einfarbiger Rand gefunden", "No plain border found");
            return;
        }
        Doc.Crop(r);
        Use(Tool.Select);
        ShowState();
        Fit();
    }

    private void ResizeImage()
    {
        EndText();
        TextBox w = new() { Text = Doc.Width.ToString(), Width = 96 }, h = new() { Text = Doc.Height.ToString(), Width = 96 };
        var keep = new CheckBox { Content = L.T("Verhältnis beibehalten", "Keep ratio"), IsChecked = true, Margin = new(0, 12, 0, 0) };
        var busy = false;
        void Link(TextBox from, TextBox to, double k) => from.TextChanged += (_, _) =>
        {
            if (busy || keep.IsChecked != true || !double.TryParse(from.Text, out var v)) return;
            busy = true;
            to.Text = Math.Max(1, Math.Round(v * k)).ToString();
            busy = false;
        };
        Link(w, h, (double)Doc.Height / Doc.Width);
        Link(h, w, (double)Doc.Width / Doc.Height);
        var x = new TextBlock { Text = "×", Margin = new(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        if (Ui.Dialog(this, L.T("Größe in Pixeln", "Size in pixels"), Ui.Down(Ui.Across(w, x, h), keep), L.T("Ändern", "Resize"), L.T("Abbrechen", "Cancel")) != 0) return;
        if (!int.TryParse(w.Text, out var nw) || !int.TryParse(h.Text, out var nh) || nw < 1 || nh < 1 || nw > 20000 || nh > 20000 || (long)nw * nh > 200_000_000) return;
        if (Doc.Resize(nw, nh)) TellBaked();
        Reset();
        Fit();
    }

    private void SetBackdrop()
    {
        EndText();
        var s = App.Settings;
        var before = (s.BackLook, s.BackMargin, s.BackRadius);
        if (Ui.Dialog(this, L.T("Hintergrund", "Background"), Backdrop.Panel(Doc.Flatten(), s), L.T("Übernehmen", "Apply"), L.T("Abbrechen", "Cancel")) != 0)
        {
            (s.BackLook, s.BackMargin, s.BackRadius) = before;
            return;
        }
        s.Save();
        Apply(b => Backdrop.Apply(b, s.BackLook, s.BackMargin, s.BackRadius), s.BackMargin);
        Fit();
    }

    private bool _reading;

    /// <summary>Mailadressen, Telefonnummern und Ähnliches suchen; abgedeckt wird nur, was im Fenster angehakt bleibt.</summary>
    private async Task Redact()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            EndText();
            _info.Text = L.T("Text wird gelesen …", "Reading text …");
            var revision = Doc.Revision;
            var found = Secrets.In(await Reader.Lines(Doc.Flatten()));
            ShowState();
            // Inzwischen geändert oder geschlossen: die Stellen würden nicht mehr passen
            if (!IsLoaded || Doc.Revision != revision) return;
            if (found.Count == 0)
            {
                Ui.Ask(this, L.T("Nichts gefunden", "Nothing found"), L.T("Keine E-Mail-Adressen, Telefonnummern, IBANs, Kartennummern oder Netzwerkadressen erkannt. Namen und Passwörter sucht Gimbo Shot nicht, schau also selbst noch einmal hin.",
                    "No email addresses, phone numbers, IBANs, card numbers or network addresses recognised. Gimbo Shot doesn't look for names or passwords, so check again yourself."), "OK");
                return;
            }
            var (body, chosen) = RedactList(found);
            var a = Ui.Dialog(this, L.T("Vertrauliches abdecken?", "Cover private data?"), body, L.T("Schwärzen", "Black out"), L.T("Verpixeln", "Pixelate"), L.T("Abbrechen", "Cancel"));
            if (a is 0 or 1 && chosen() is { Count: > 0 } list) AddAll([.. list.Select(f => Secrets.Cover(f.Box, a == 0, Doc))], 0);
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
            App.Log(e);
            ShowState();
            Ui.Ask(this, L.T("Das hat nicht geklappt", "That didn't work"), e.Message, "OK");
        }
        finally
        {
            _reading = false;
        }
    }

    internal static (FrameworkElement Body, Func<List<Finding>> Chosen) RedactList(List<Finding> found)
    {
        var boxes = found.Select(f => new CheckBox { IsChecked = true, Margin = new(0, 2, 0, 2), Content = Ui.Across(
            new TextBlock { Text = Secrets.Name(f.Kind), Width = 118 }.Res(TextBlock.ForegroundProperty, "Text2"), new TextBlock { Text = f.Text, MaxWidth = 240, TextTrimming = TextTrimming.CharacterEllipsis }) }).ToList();
        var note = Ui.Text(L.T("Die Erkennung kann etwas übersehen, Namen und Passwörter sucht sie nicht. Schau das Bild vor dem Teilen selbst durch.", "Recognition can miss things and doesn't look for names or passwords. Check the image yourself before sharing."));
        note.Margin = new(0, 12, 0, 0);
        return (Ui.Down(new ScrollViewer { MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = Ui.Down([.. boxes]) }, note),
            () => [.. found.Where((_, i) => boxes[i].IsChecked == true)]);
    }

    private ContextMenu EffectsMenu() => Ui.Menu(
        ("\uE7C5", L.T("Schatten", "Drop shadow"), null, () => Apply(Effects.Shadow, Effects.ShadowMargin)),
        ("\uE7E6", L.T("Abgerissener Rand", "Torn edge"), null, () => Apply(Effects.Torn, Effects.ShadowMargin)),
        ("\uE771", L.T("Hintergrund …", "Background …"), L.T("Strg+B", "Ctrl+B"), SetBackdrop),
        ("\uE739", L.T("Rahmen", "Border"), null, () => Apply(b => Effects.Border(b, Colors.Black, 2), 2)),
        (null, "-", null, null),
        ("\uE7A1", L.T("Graustufen", "Greyscale"), null, () => Apply(Effects.Gray)),
        ("\uE793", L.T("Farben umkehren", "Invert colours"), null, () => Apply(Effects.Invert)),
        ("\uE706", L.T("Durchsichtiges weiß füllen", "Fill transparency with white"), null, () => Apply(ImageFiles.Opaque)),
        (null, "-", null, null),
        ("\uE72E", L.T("Vertrauliches schwärzen …", "Redact private data …"), L.T("Strg+R", "Ctrl+R"), () => _ = Redact()),
        (null, "-", null, null),
        ("\uE7AD", L.T("Nach links drehen", "Rotate left"), L.T("Strg+,", "Ctrl+,"), () => Turn(false)));

    private ContextMenu ElementMenu()
    {
        var any = _surface.Selected.Count > 0;
        Action? If(Action a) => any ? a : null;
        return Ui.Menu(
            ("\uE8C6", L.T("Ausschneiden", "Cut"), L.T("Strg+X", "Ctrl+X"), If(Cut)),
            ("\uE8C8", L.T("Element kopieren", "Copy element"), L.T("Strg+C", "Ctrl+C"), If(() => _ = CopyShapes())),
            ("\uE77F", L.T("Einfügen", "Paste"), L.T("Strg+V", "Ctrl+V"), Paste),
            ("\uE8C8", L.T("Verdoppeln", "Duplicate"), L.T("Strg+D", "Ctrl+D"), If(Duplicate)),
            ("\uE8B3", L.T("Alles auswählen", "Select all"), L.T("Strg+A", "Ctrl+A"), () => _surface.Pick([.. Doc.Shapes])),
            (null, "-", null, null),
            ("\uE74A", L.T("Nach vorn", "Bring forward"), L.T("Bild auf", "Page up"), If(() => Order(1))),
            ("\uE74B", L.T("Nach hinten", "Send backward"), L.T("Bild ab", "Page down"), If(() => Order(-1))),
            (null, "-", null, null),
            ("\uE8B9", L.T("Bild einfügen …", "Insert image …"), null, InsertImage),
            ("\uE74D", L.T("Löschen", "Delete"), L.T("Entf", "Del"), If(Delete)));
    }

    private ContextMenu MoreMenu()
    {
        var items = new List<(string?, string, string?, Action?)>
        {
            ("\uE8E5", L.T("Bild öffnen …", "Open image …"), L.T("Strg+O", "Ctrl+O"), App.OpenImage),
            ("\uE792", L.T("Als Projekt speichern …", "Save as project …"), null, SaveProject),
            ("\uE718", L.T("Anheften", "Pin to screen"), null, () => _ = Export("pin")),
            ("\uE80A", L.T("Tabelle kopieren", "Copy table"), null, () => _ = Export("table")),
            ("\uED14", L.T("QR-Code lesen", "Read QR code"), null, () => _ = Export("code")),
        };
        if (App.Settings.Apps.Count > 0) items.Add((null, "-", null, null));
        foreach (var a in App.Settings.Apps.Where(a => a.Name.Length > 0)) items.Add(("\uE8A7", L.T($"In {a.Name} öffnen", $"Open in {a.Name}"), null, () => _ = Export("app:" + a.Name)));
        return Ui.Menu([.. items]);
    }

    private void SaveProject()
    {
        EndText();
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = L.T("Gimbo-Shot-Projekt", "Gimbo Shot project") + "|*" + Project.Extension,
            FileName = _projectPath != null ? System.IO.Path.GetFileName(_projectPath) : System.IO.Path.GetFileName(ImageFiles.Name(App.Settings.Pattern, _shot.Title, _shot.Time, App.Settings.Counter)),
            InitialDirectory = _projectPath != null ? System.IO.Path.GetDirectoryName(_projectPath) : Directory.Exists(App.Settings.Folder) ? App.Settings.Folder : "",
        };
        if (dlg.ShowDialog(this) != true) return;
        var path = ImageFiles.WithExtension(dlg.FileName, Project.Extension);
        SaveTo(path == dlg.FileName ? path : ImageFiles.Free(path));
    }

    internal bool SaveTo(string path)
    {
        try
        {
            Project.Save(Doc, path);
            _projectPath = path;
            if (_back == null) Done(Doc.Revision);
            else ShowState(); // die Projektdatei ist nur eine Kopie, die Anleitung hat noch das alte Bild
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
            Ui.Ask(this, L.T("Nicht gespeichert", "Not saved"), e.Message, "OK");
            return false;
        }
    }

    private void Done(int revision)
    {
        _exported = true;
        _savedRevision = revision;
        _lastChange = default; // die nächste Änderung zählt wieder als neue
        ShowState();
    }

    private async Task<bool> Export(string target)
    {
        EndText();
        if (target == "file" && _back != null)
        {
            _back(Doc.Flatten());
            Done(Doc.Revision);
            if (!_closing) Close();
            return true;
        }
        if (target == "file" && _projectPath != null) // ein geöffnetes Projekt bleibt ein Projekt
        {
            if (!SaveTo(_projectPath)) return false;
            if (App.Settings.CloseAfterExport && !_closing) Close();
            return true;
        }
        _lastChange = default;
        var revision = Doc.Revision; // während E-Mail oder Programm läuft, kann weitergezeichnet werden
        var shot = new Shot(Doc.Flatten(), _shot.Title) { Folder = _shot.Folder, Format = _shot.Format };
        if (target is "file" or "saveas") (shot.Kept, _shot.Kept) = (_shot.Kept, null);
        // Zeigt die gespeicherte Datei genau diesen Stand, nehmen Programme und E-Mail sie
        if (_fileRevision == revision && target is not ("file" or "saveas")) shot.Path = _shot.Path;
        if (!await Targets.Run(target, shot, this))
        {
            _shot.Kept ??= shot.Kept;
            return false;
        }
        _shot.Kept ??= shot.Kept; // als Projekt gespeichert: die Kopie im Verlauf bleibt
        if (target is "text" or "table" or "code" or "print" or "pin") return true; // damit ist nichts gespeichert
        if (_back != null) // nur eine Kopie: in der Anleitung steht noch das alte Bild
        {
            ShowState();
            return true;
        }
        var project = target == "saveas" && shot.Path?.EndsWith(Project.Extension, StringComparison.OrdinalIgnoreCase) == true;
        if (project) _projectPath = shot.Path;
        else if (target is "file" or "saveas") (_shot.Path, _fileRevision) = (shot.Path, revision);
        // Bei einem Projekt ist alles andere nur eine Kopie: die Elemente stehen erst in der Projektdatei
        if (project || _projectPath == null) Done(revision);
        else ShowState();
        if (App.Settings.CloseAfterExport && !_closing && !Dirty && target is ("file" or "saveas" or "clip")) Close();
        return true;
    }

    private string? _loose;
    private int _looseOf = -1;

    /// <summary>Datei zum Hinausziehen: die gespeicherte, wenn sie diesen Stand zeigt, sonst eine Zwischendatei.</summary>
    internal string Loose()
    {
        EndText();
        if (_fileRevision == Doc.Revision && File.Exists(_shot.Path)) return _shot.Path;
        if (_looseOf == Doc.Revision && File.Exists(_loose)) return _loose;
        (_loose, _looseOf) = (Targets.Temp(new Shot(Doc.Flatten(), _shot.Title) { Format = _shot.Format }), Doc.Revision);
        return _loose;
    }

    private async void Cut()
    {
        var chosen = _surface.Selected.ToArray();
        if (await CopyShapes() && chosen.SequenceEqual(_surface.Selected)) Delete();
    }

    private async Task<bool> CopyShapes()
    {
        var d = new DataObject();
        d.SetData(ShapesFormat, JsonSerializer.Serialize(_surface.Selected));
        try
        {
            await Targets.SetClipboard(d);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException e)
        {
            App.Log(e);
            Toast.Show(null, L.T("Nicht kopiert", "Not copied"), L.T("Ein anderes Programm hält die Zwischenablage gerade fest", "Another program is holding the clipboard right now"), null, error: true);
            return false;
        }
    }

    public static BitmapSource? ClipboardImage()
    {
        try
        {
            var d = Clipboard.GetDataObject();
            if (d?.GetDataPresent("PNG") == true && d.GetData("PNG") is Stream png) return ImageFiles.Read(png);
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } b)
            {
                // Viele Programme liefern hier eine leere Deckkraft: das Bild wäre unsichtbar
                var rgb = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
                return ImageFiles.Normal(rgb);
            }
            if (Clipboard.ContainsFileDropList())
                foreach (var f in Clipboard.GetFileDropList())
                    if (f != null && File.Exists(f)) return ImageFiles.Read(f);
        }
        catch (Exception e) when (e is ExternalException or NotSupportedException or IOException or FileFormatException or UnauthorizedAccessException)
        {
            App.Log(e);
        }
        return null;
    }

    private void Paste()
    {
        try
        {
            if (Clipboard.GetDataObject()?.GetData(ShapesFormat) is string json && JsonSerializer.Deserialize<List<Shape?>>(json) is { } list && Shape.Usable(list) is { Count: > 0 } shapes)
            {
                AddAll(shapes, 16);
                return;
            }
        }
        catch (Exception e) when (e is ExternalException or JsonException)
        {
            App.Log(e);
        }
        if (ClipboardImage() is { } b) Insert(b);
        else if (Clipboard.ContainsText() && Clipboard.GetText().Trim() is { Length: > 0 } text)
        {
            var s = _surface.StyleOf(Kind.Text);
            s.Text = text.Length > 5000 ? text[..5000] : text;
            (s.X, s.Y) = (24, 24);
            s.W = Math.Min(Painter.Measure(s).Width, Math.Max(60, Doc.Width - 48));
            s.H = Painter.Measure(s, s.W).Height;
            AddAll([s], 0);
        }
    }

    private void Insert(BitmapSource b)
    {
        var k = Math.Min(1, Math.Min(Doc.Width * 0.9 / b.PixelWidth, Doc.Height * 0.9 / b.PixelHeight));
        double w = b.PixelWidth * k, h = b.PixelHeight * k;
        AddAll([new Shape { Kind = Kind.Image, Picture = Doc.AddPicture(b), X = Math.Round((Doc.Width - w) / 2), Y = Math.Round((Doc.Height - h) / 2), W = w, H = h, Shadow = false, Thick = 0 }], 0);
    }

    private void InsertImage()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Bilder", "Images") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.ico" };
        if (dlg.ShowDialog(this) == true) InsertFile(dlg.FileName);
    }

    private void InsertFile(string file)
    {
        try
        {
            Insert(ImageFiles.Read(file));
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException)
        {
            App.Log(e);
            Ui.Ask(this, L.T("Das ist kein lesbares Bild", "This is not a readable image"), System.IO.Path.GetFileName(file), "OK");
        }
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DragOut.Within(this) || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        Insert(files);
    }

    internal void Insert(string[] files)
    {
        DragOut.Kept();
        foreach (var f in files.Where(File.Exists))
            if (f.EndsWith(Project.Extension, StringComparison.OrdinalIgnoreCase)) App.Open(f);
            else InsertFile(f);
    }

    /// <summary>Stellen schwärzen, die die Warnung vor dem Weitergeben gefunden hat.</summary>
    internal void Cover(List<Finding> found)
    {
        AddAll([.. found.Select(f => Secrets.Cover(f.Box, true, Doc))], 0);
        Activate();
    }

    private void AddAll(List<Shape> shapes, double offset)
    {
        EndText();
        if (_surface.Tool != Tool.Select) Use(Tool.Select);
        Doc.Mark();
        foreach (var s in shapes) s.Move(offset, offset);
        Doc.Shapes.AddRange(shapes);
        _surface.Pick([.. shapes]);
        ShowState();
    }

    private void Duplicate()
    {
        if (_surface.Selected.Count > 0) AddAll([.. _surface.Selected.Select(s => s.Clone())], 16);
    }

    private void Delete()
    {
        if (_surface.Selected.Count == 0) return;
        Doc.Mark();
        foreach (var s in _surface.Selected) Doc.Shapes.Remove(s);
        _surface.Pick();
        ShowState();
    }

    private void Order(int by)
    {
        if (_surface.Selected.Count == 0) return;
        var moved = false;
        Doc.Mark();
        foreach (var s in by > 0 ? _surface.Selected.OrderByDescending(Doc.Shapes.IndexOf) : _surface.Selected.OrderBy(Doc.Shapes.IndexOf))
        {
            int i = Doc.Shapes.IndexOf(s), j = i + by;
            if (j < 0 || j >= Doc.Shapes.Count || _surface.Selected.Contains(Doc.Shapes[j])) continue;
            Doc.Shapes.RemoveAt(i);
            Doc.Shapes.Insert(j, s);
            moved = true;
        }
        if (!moved) Doc.Unmark();
        ShowState();
    }

    // ---- Vergrößerung: 100 % heißt ein Bildpixel je Bildschirmpixel

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private void SetZoom(double z, Point? keep = null)
    {
        z = Math.Clamp(z, 0.05, 16);
        if (Math.Abs(z - 1) < 0.04) z = 1;
        var before = keep is { } k ? _surface.TranslatePoint(k, _scroll) : default;
        _zoom = z;
        EndText();
        RenderOptions.SetBitmapScalingMode(_surface, z >= 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        _surface.Zoom = z / Dpi;
        _zoomText.Text = $"{z * 100:0} %";
        if (keep is not { } p) return;
        _scroll.UpdateLayout(); // der Punkt unter der Maus bleibt unter der Maus
        var after = _surface.TranslatePoint(p, _scroll);
        _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset + after.X - before.X);
        _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + after.Y - before.Y);
    }

    private void Fit()
    {
        double w = _scroll.ActualWidth - 60, h = _scroll.ActualHeight - 60;
        if (w > 0 && h > 0) SetZoom(Math.Min(1, Math.Min(w * Dpi / Doc.Width, h * Dpi / Doc.Height)));
    }

    // ---- Tasten

    private void OnKey(object sender, KeyEventArgs e)
    {
        var focus = Keyboard.FocusedElement;
        if (_surface.Dragging && e.Key == Key.System) e.Handled = true; // Alt setzt das Einrasten aus und soll kein Menü öffnen
        if (focus is TextBox || _surface.Dragging) return; // beim Schreiben gehören die Tasten dem Text, beim Ziehen der Maus
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) return;
        if (!ctrl && focus is ComboBox or ComboBoxItem or Slider && (_text != null || e.Key is not (Key.Delete or Key.Escape))) return;
        if (!ctrl && _text != null)
        {
            // Nach einem Klick in die Leiste: Buchstaben gehören weiter dem offenen Text, nicht den Werkzeugen
            if (e.Key == Key.Escape) EndText();
            else _text.Focus();
            return;
        }
        Action? run = (ctrl, shift, e.Key) switch
        {
            (true, false, Key.S) => () => _ = Export("file"),
            (true, true, Key.S) => () => _ = Export("saveas"),
            (true, true, Key.C) => () => _ = Export("clip"),
            (true, false, Key.C) when _surface.Tool == Tool.Words && _surface.Lines != null && _surface.MarkedText.Length > 0 => CopyWords,
            (true, false, Key.A) when _surface.Tool == Tool.Words => _surface.MarkAllText,
            (true, false, Key.C) => _surface.Selected.Count > 0 ? () => _ = CopyShapes() : () => _ = Export("clip"),
            (true, false, Key.X) when _surface.Selected.Count > 0 => Cut,
            (true, false, Key.V) => Paste,
            (true, false, Key.D) => Duplicate,
            (true, false, Key.A) => () => _surface.Pick([.. Doc.Shapes]),
            (true, false, Key.P) => () => _ = Export("print"),
            (true, false, Key.E) => () => _ = Export("mail"),
            (true, false, Key.T) => () => _ = Export("text"),
            (true, false, Key.O) => App.OpenImage,
            (true, false, Key.B) => SetBackdrop,
            (true, false, Key.R) => () => _ = Redact(),
            (true, false, Key.Z) => Undo,
            (true, false, Key.Y) or (true, true, Key.Z) => Redo,
            (true, _, Key.OemPeriod) => () => Turn(true),
            (true, _, Key.OemComma) => () => Turn(false),
            (true, _, Key.OemPlus or Key.Add) => () => SetZoom(_zoom * 1.25),
            (true, _, Key.OemMinus or Key.Subtract) => () => SetZoom(_zoom / 1.25),
            (true, false, Key.D0 or Key.NumPad0) => () => SetZoom(1),
            (true, false, Key.D9 or Key.NumPad9) => Fit,
            (false, _, Key.Delete) => Delete,
            (false, _, Key.PageUp) => () => Order(1),
            (false, _, Key.PageDown) => () => Order(-1),
            (false, _, Key.Enter) when _surface.Tool == Tool.Crop => Crop,
            (false, _, Key.Enter) when _surface.Selected is [{ HasText: true } t] => () => BeginText(t),
            (false, _, Key.Escape) when _surface.CropRect != null => _surface.ClearCrop,
            (false, _, Key.Escape) => () => Use(Tool.Select),
            (false, _, Key.Left) when _surface.Selected.Count > 0 => () => Nudge(-1, 0),
            (false, _, Key.Right) when _surface.Selected.Count > 0 => () => Nudge(1, 0),
            (false, _, Key.Up) when _surface.Selected.Count > 0 => () => Nudge(0, -1),
            (false, _, Key.Down) when _surface.Selected.Count > 0 => () => Nudge(0, 1),
            (false, false, _) when Array.Find(Tools, t => t.Key == e.Key) is { Icon: not null } t => () => Use(t.Tool),
            _ => null,
        };
        if (run == null) return;
        e.Handled = true;
        run();
    }

    private void Nudge(int dx, int dy)
    {
        if (_lastChange.Name != "nudge" || DateTime.UtcNow - _lastChange.At > TimeSpan.FromMilliseconds(800)) Doc.Mark();
        _lastChange = ("nudge", DateTime.UtcNow);
        var k = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
        foreach (var s in _surface.Selected) s.Move(dx * k, dy * k);
        ShowState();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!IsLoaded) return; // nie gezeigt
        EndText();
        if (Unsaved)
        {
            Activate();
            var a = _back != null ? Ui.Ask(this, L.T("Änderungen übernehmen?", "Apply the changes?"), L.T("Das Bild in der Anleitung bleibt sonst, wie es war.", "Otherwise the image in the guide stays as it was."),
                L.T("Übernehmen", "Apply"), L.T("Nicht übernehmen", "Don't apply"), L.T("Abbrechen", "Cancel"))
                : Ui.Ask(this, L.T("Aufnahme speichern?", "Save the capture?"), L.T("Sie ist noch nirgends gespeichert oder seitdem geändert.", "It hasn't been saved yet, or it changed since."),
                L.T("Speichern", "Save"), L.T("Nicht speichern", "Don't save"), L.T("Abbrechen", "Cancel"));
            // Speichern läuft ohne Warten durch, das Ergebnis steht sofort fest
            _closing = true; // Speichern darf das Fenster nicht noch einmal schließen
            var stay = a is -1 or 2 || a == 0 && !Export("file").GetAwaiter().GetResult();
            _closing = false;
            if (stay)
            {
                e.Cancel = true;
                return;
            }
        }
        var s = App.Settings;
        s.EditorMaximized = WindowState == WindowState.Maximized;
        if (RestoreBounds is { IsEmpty: false } r) (s.EditorWidth, s.EditorHeight) = (r.Width, r.Height);
        s.Save();
    }

    /// <summary>Für Bilder und Tests.</summary>
    internal Surface Surface => _surface;
    internal TextBox? Typing => _text;
    internal Task<bool> ExportForTest(string target) => Export(target);
}
