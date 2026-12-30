using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace GimboShot;

/// <summary>Bausteine der Oberfläche, damit alle Fenster gleich aussehen.</summary>
public static class Ui
{
    public static Style Style(string key) => (Style)Application.Current.FindResource(key);

    public static T Res<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement
    {
        e.SetResourceReference(p, key);
        return e;
    }

    public static TextBlock Glyph(string g, double size = 16, string brush = "Text1") =>
        new TextBlock { Text = g, Style = Style("Glyph"), FontSize = size }.Res(TextBlock.ForegroundProperty, brush);

    public static TextBlock Text(string t, string style = "Sub") => new() { Text = t, Style = Style(style) };

    /// <summary>Gleich beim Anlegen noch etwas damit tun.</summary>
    public static T With<T>(this T e, Action<T> run)
    {
        run(e);
        return e;
    }

    public static T At<T>(this T e, Dock d) where T : UIElement
    {
        DockPanel.SetDock(e, d);
        return e;
    }

    public static StackPanel Across(params UIElement[] items) => Fill(new StackPanel { Orientation = Orientation.Horizontal }, items);
    public static StackPanel Down(params UIElement[] items) => Fill(new StackPanel(), items);

    private static StackPanel Fill(StackPanel p, UIElement[] items)
    {
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    /// <summary>Hinweis mit Name und Taste als kleinem Abzeichen.</summary>
    public static void Tip(FrameworkElement e, string name, string? key = null)
    {
        var p = Across(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, FontFamily = new("Segoe UI"), MaxWidth = 380, TextWrapping = TextWrapping.Wrap });
        if (key != null)
            p.Children.Add(new Border
            {
                CornerRadius = new(4), Padding = new(6, 1, 6, 1), Margin = new(9, 0, 0, 0), BorderThickness = new(1),
                Child = new TextBlock { Text = key, FontSize = 11, FontFamily = new("Segoe UI") },
            }.Res(Border.BorderBrushProperty, "Text2"));
        e.ToolTip = p;
        ToolTipService.SetInitialShowDelay(e, 450);
        AutomationProperties.SetName(e, name);
    }

    public static Button Button(string? glyph, string? text, Action click, string style = "Btn")
    {
        var b = new Button { Style = Style(style) };
        TextBlock? g = null;
        if (glyph != null)
        {
            g = Glyph(glyph, text == null ? 16 : 14);
            g.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
        }
        if (g != null && text != null) g.Margin = new(0, 0, 8, 0);
        b.Content = g == null ? text : text == null ? g : Across(g, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        if (text != null) AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    public static CheckBox Switch(bool on, Action<bool> set)
    {
        var c = new CheckBox { Style = Style("Switch"), IsChecked = on };
        c.Click += (_, _) => set(c.IsChecked == true);
        return c;
    }

    private static int _group;

    /// <summary>Auswahl-Leiste wie im Materialmanager.</summary>
    /// <summary>Zeichnen und Rechnen neben der Oberfläche. WPF braucht dafür einen eigenen Faden; das Ergebnis muss eingefroren sein.</summary>
    public static Task<T> Aside<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
            finally
            {
                System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }

    public static Border Segments<T>(IEnumerable<(T Value, string Name)> items, T current, Action<T> set)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        var group = "seg" + _group++;
        foreach (var (value, name) in items)
        {
            var r = new RadioButton { Style = Style("Segment"), Content = name, GroupName = group, IsChecked = Equals(value, current) };
            r.Checked += (_, _) => set(value);
            p.Children.Add(r);
        }
        return new Border { Child = p, CornerRadius = new(8), Padding = new(3), BorderThickness = new(1), VerticalAlignment = VerticalAlignment.Center }
            .Res(Border.BorderBrushProperty, "Line1").Res(Border.BackgroundProperty, "Field1");
    }

    public static ComboBox Choice<T>(IEnumerable<(T Value, string Name)> items, T current, Action<T> set, double width = 170)
    {
        var c = new ComboBox { MinWidth = width, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (value, name) in items)
        {
            var i = new ComboBoxItem { Content = name, Tag = value };
            c.Items.Add(i);
            if (Equals(value, current)) c.SelectedItem = i;
        }
        c.SelectionChanged += (_, _) =>
        {
            if (c.SelectedItem is ComboBoxItem { Tag: T v }) set(v);
        };
        return c;
    }

    public static StackPanel Range(double min, double max, double value, Func<double, string> show, Action<double> set, double width = 130)
    {
        var label = new TextBlock { MinWidth = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, Text = show(value) }.Res(TextBlock.ForegroundProperty, "Text2");
        var s = new Slider { Minimum = min, Maximum = max, Value = value, Width = width, IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 5, VerticalAlignment = VerticalAlignment.Center };
        s.ValueChanged += (_, _) =>
        {
            label.Text = show(s.Value);
            set(s.Value);
        };
        return Across(s, label);
    }

    /// <summary>Zahlenfeld mit Einheit dahinter; Unsinn und leere Eingaben springen beim Verlassen zurück.</summary>
    public static StackPanel Number(int min, int max, int value, string unit, Action<int> set)
    {
        var t = new TextBox { Text = value.ToString(), Width = 72, MaxLength = 5, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        void Take()
        {
            var v = int.TryParse(t.Text, out var n) ? Math.Clamp(n, min, max) : value;
            t.Text = v.ToString();
            if (v == value) return;
            value = v;
            set(v);
        }
        t.LostKeyboardFocus += (_, _) => Take();
        t.Unloaded += (_, _) => Take(); // Seite gewechselt oder Fenster zu, ohne das Feld zu verlassen
        t.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Take();
        };
        var p = Across(t, new TextBlock { Text = unit, Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 }.Res(TextBlock.ForegroundProperty, "Text2"));
        AutomationProperties.SetName(t, unit);
        return p;
    }

    /// <summary>Zeile einer Einstellungsgruppe: Symbol, Titel, Erklärung, rechts das Bedienelement. Ohne Symbol eingerückt (gehört zur Zeile darüber).</summary>
    public static FrameworkElement Row(string? glyph, string title, string? sub, FrameworkElement? control = null, FrameworkElement? below = null)
    {
        var d = new DockPanel { Margin = new(16, 11, 16, 11), MinHeight = 34 };
        var g = glyph == null ? new TextBlock() : Glyph(glyph, 20, "Link1");
        g.Width = 24;
        g.Margin = new(0, 0, 14, 0);
        d.Children.Add(g);
        if (control != null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            if (string.IsNullOrEmpty(AutomationProperties.GetName(control))) AutomationProperties.SetName(control, title);
            d.Children.Add(control.At(Dock.Right));
        }
        var t = Down(Text(title, "Title"));
        if (sub != null) t.Children.Add(Text(sub));
        t.VerticalAlignment = VerticalAlignment.Center;
        t.Margin = new(0, 0, 16, 0);
        d.Children.Add(t);
        if (below == null) return d;
        below.Margin = new(54, 0, 16, 13);
        return Down(d, below);
    }

    /// <summary>Gruppenkasten: Zeilen untereinander, mit feinen Linien getrennt.</summary>
    public static StackPanel Group(string? title, params FrameworkElement?[] rows)
    {
        var p = new StackPanel();
        foreach (var r in rows.OfType<FrameworkElement>())
        {
            if (p.Children.Count > 0) p.Children.Add(Rule(new(16, 0, 16, 0)));
            p.Children.Add(r);
        }
        var box = new Border { Style = Style("Card"), Child = p };
        return title == null ? Down(box) : Down(Text(title.Replace("ß", "ss").ToUpperInvariant(), "Group"), box);
    }

    public static Rectangle Rule(Thickness margin) => new Rectangle { Height = 1, Margin = margin }.Res(Shape.FillProperty, "Line1");

    public static Rectangle BrandLine(double width = double.NaN) => new()
    {
        Height = 3, Width = width, RadiusX = double.IsNaN(width) ? 0 : 1.5, RadiusY = double.IsNaN(width) ? 0 : 1.5,
        HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, Fill = (Brush)Application.Current.FindResource("Brand"),
    };

    /// <summary>Rundes Markenzeichen im Kopf von Karte und Menü.</summary>
    public static Grid Badge(double size)
    {
        var g = new Grid { Width = size, Height = size };
        g.Children.Add(new Ellipse { Fill = (Brush)Application.Current.FindResource("Brand") });
        g.Children.Add(new Viewbox { Width = size * 0.56, Height = size * 0.56, Child = Line(Icons.Camera, 20, Brushes.White, 1.9) });
        return g;
    }

    /// <summary>Strichsymbol auf einem Raster von 20 × 20.</summary>
    public static Canvas Line(string data, double size, Brush? brush, double thick = 1.5)
    {
        var p = new Path { Data = Geometry.Parse(data), StrokeThickness = thick, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        if (brush != null) p.Stroke = brush;
        else p.SetResourceReference(Shape.StrokeProperty, "Text1");
        return new Canvas { Width = 20, Height = 20, Children = { p } };
    }

    public static ContextMenu Menu(params (string? Glyph, string Name, string? Key, Action? Run)[] items)
    {
        var m = new ContextMenu();
        foreach (var (glyph, name, key, run) in items)
        {
            if (name == "-")
            {
                m.Items.Add(new Separator());
                continue;
            }
            var i = new MenuItem { Header = name, InputGestureText = key ?? "", IsEnabled = run != null };
            if (glyph != null) i.Icon = Glyph(glyph, 14, "Text2");
            if (run != null) i.Click += (_, _) => run();
            m.Items.Add(i);
        }
        return m;
    }

    public static void Under(this ContextMenu m, UIElement at)
    {
        m.PlacementTarget = at;
        m.Placement = PlacementMode.Bottom;
        m.IsOpen = true;
    }

    /// <summary>Kleine Rückfrage im Stil des Programms. Gibt die Nummer des Knopfs zurück, -1 bei Esc oder Schließen.</summary>
    /// <summary>Tests antworten selbst, sonst stünde das Fenster für immer da.</summary>
    internal static Func<string, int>? Answer;

    public static int Ask(Window? owner, string title, string text, params string[] buttons) => Answer?.Invoke(title) ?? Dialog(owner, title, Text(text), buttons);

    public static int Dialog(Window? owner, string title, FrameworkElement body, params string[] buttons)
    {
        var result = -1;
        Box(owner, title, body, buttons, n => result = n).ShowDialog();
        return result;
    }

    /// <summary>Das Fenster zu Dialog, noch nicht gezeigt.</summary>
    internal static Window Box(Window? owner, string title, FrameworkElement body, string[] buttons, Action<int> pressed)
    {
        var w = new Window { Owner = owner, Title = "Gimbo Shot", SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, ShowInTaskbar = owner == null, Topmost = owner == null };
        Design.Dress(w);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 22, 0, 0) };
        for (var i = 0; i < buttons.Length; i++)
        {
            var n = i;
            var b = Button(null, buttons[i], () =>
            {
                pressed(n);
                w.Close();
            }, i == 0 ? "Primary" : "Btn");
            b.IsDefault = i == 0;
            b.Margin = new(8, 0, 0, 0);
            row.Children.Add(b);
        }
        if (double.IsNaN(body.Width)) body.MaxWidth = 420;
        var head = Text(title, "Title");
        head.FontSize = 17;
        head.Margin = new(0, 0, 0, 8);
        w.Content = new Border { Padding = new(24, 14, 24, 22), MinWidth = 340, Child = Down(head, body, row) };
        w.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Keyboard.FocusedElement is not KeyField { Listening: true }) w.Close();
        };
        return w;
    }
}

/// <summary>Eigene Strichsymbole, wo die Windows-Schrift nichts Passendes hat (Raster 20 × 20).</summary>
public static class Icons
{
    public const string Shot = "M3,7 V3 H7 M13,3 H17 V7 M17,13 V17 H13 M7,17 H3 V13 M10,7 V13 M7,10 H13";
    public const string Camera = "M2.5,6.5 H6.2 L7.6,4 H12.4 L13.8,6.5 H17.5 V16 H2.5 Z M10,8 A3,3 0 1 0 10,14 A3,3 0 1 0 10,8 Z";
    public const string Select = "M5,3 L5,16 L8.5,12.8 L11,18 L13,17 L10.6,12 L15.3,11.6 Z";
    public const string Rect = "M3,5 H17 V15 H3 Z";
    public const string Ellipse = "M3,10 A7,5.5 0 1 0 17,10 A7,5.5 0 1 0 3,10 Z";
    public const string Line = "M4,16 L16,4";
    public const string Arrow = "M4,16 L16,4 M9,4 H16 V11";
    public const string Free = "M3,14 C5,6 8,5 9,9 S10,16 13,13 S15,7 17,6";
    public const string Text = "M4,6 V4 H16 V6 M10,4 V16 M8,16 H12";
    public const string Bubble = "M3,4 H17 V13 H10 L6,17 V13 H3 Z";
    public const string Counter = "M10,3 A7,7 0 1 0 10,17 A7,7 0 1 0 10,3 Z M8.5,8 L10.5,6.5 V13.5";
    public const string Highlight = "M5,12 L13,4 L16,7 L8,15 L4.5,15.5 Z M3,18 H17";
    public const string Obscure = "M3,3 H17 V17 H3 Z M3,10 H17 M10,3 V17 M5,5 H8 M5,7.5 H8 M12,12.5 H15 M12,15 H15";
    public const string Crop = "M6,2 V14 H18 M2,6 H14 V18";
    public const string Window = "M3,4 H17 V16 H3 Z M3,7.5 H17";
    public const string Screen = "M2,4 H18 V14 H2 Z M10,14 V17 M7,17 H13";
    public const string Element = "M3,6 A2,2 0 0 1 5,4 H15 A2,2 0 0 1 17,6 V9 M9,13 H5 A2,2 0 0 1 3,11 V6 M11,10 L11,17.5 L13,15.6 L14.4,18.3 L15.7,17.6 L14.4,15 L17,14.8 Z";
    public const string Scroll = "M4,3 H16 V12 M4,3 V17 H9 M7,6.5 H13 M7,9.5 H13 M13.5,12 V18 M10.8,15.4 L13.5,18 L16.2,15.4";
    public const string Words = "M3,4 H12 M3,8 H9 M3,16 H8 M12,8 H17 M14.5,8 V17 M12,17 H17";
    public const string Compare = "M3,4 H9 V16 H3 Z M11,4 H17 V16 H11 Z M13,8 H15 M13,11 H15";
    public const string Steps = "M3,4 H5 V8 M3,8 H7 M9,6 H17 M3,12 H6.5 V14 H3.5 V16 H7 M9,14 H17";
    public const string Film = "M2.5,5.5 H12.5 V14.5 H2.5 Z M12.5,9 L17.5,6 V14 L12.5,11";
    public const string Again = "M3,7 V3 H7 M13,3 H17 V7 M17,13 V17 H13 M7,17 H3 V13 M10,7 V10.5 L12.5,12";
}
