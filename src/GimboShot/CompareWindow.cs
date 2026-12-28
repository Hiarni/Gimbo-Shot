using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot;

/// <summary>Zwei Aufnahmen derselben Stelle: Unterschiede markiert, nebeneinander oder mit Schieber.</summary>
public sealed class CompareWindow : Window
{
    private enum View { Marked, Beside, Slider }

    private readonly Shot _before, _after;
    private readonly Grid _stage = new() { Margin = new(24) };
    private readonly TextBlock _info = Ui.Text("");
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private List<Int32Rect> _changes = [];
    private View _view;
    private double _at = 0.5;
    private int _run;
    private bool _busy;

    public CompareWindow(Shot before, Shot after, int view = 0)
    {
        _view = (View)view;
        (_before, _after) = (before, after);
        Title = L.T("Gimbo Shot · Vorher und nachher", "Gimbo Shot · Before and after");
        Icon = new BitmapImage(new Uri("pack://application:,,,/GimboShot;component/Assets/icon-32.png"));
        Width = Math.Clamp(after.Image.PixelWidth + 120, 760, Math.Max(760, SystemParameters.WorkArea.Width - 80));
        Height = Math.Clamp(after.Image.PixelHeight + 200, 480, Math.Max(480, SystemParameters.WorkArea.Height - 80));
        MinWidth = 700;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Design.Dress(this);

        var bar = new WrapPanel { Margin = new(14, 8, 14, 10) };
        void Add(FrameworkElement e, double right = 8)
        {
            e.Margin = new(0, 2, right, 2);
            bar.Children.Add(e);
        }
        Add(Ui.Segments([(View.Marked, L.T("Unterschiede", "Differences")), (View.Beside, L.T("Nebeneinander", "Side by side")), (View.Slider, L.T("Schieber", "Slider"))], _view, v =>
        {
            _view = v;
            Draw();
        }), 16);
        var label = Ui.Text(L.T("Toleranz", "Tolerance"));
        label.VerticalAlignment = VerticalAlignment.Center;
        Ui.Tip(label, L.T("Kleinere Farbunterschiede zählen nicht als Änderung", "Smaller colour differences don't count as a change"));
        Add(label);
        Add(Ui.Range(0, 120, App.Settings.CompareTolerance, v => $"{v:0}", v =>
        {
            App.Settings.CompareTolerance = (int)v; // nicht merken: „Zurücksetzen“ tauscht die Einstellungen aus
            _wait.Stop();
            _wait.Start();
        }, 100), 16);
        _wait.Tick += (_, _) =>
        {
            _wait.Stop();
            _ = Find();
        };
        Add(Ui.Button("\uE8C8", L.T("Kopieren", "Copy"), () => Run("clip")));
        Add(Ui.Button("\uE74E", L.T("Speichern", "Save"), () => Run("file"), "Primary"));
        Add(Ui.Button("\uE70F", L.T("Im Editor öffnen", "Open in editor"), () => Run("editor")));

        _info.Margin = new(16, 7, 16, 7);
        var root = new DockPanel();
        root.Children.Add(bar.At(Dock.Top));
        root.Children.Add(new Border { BorderThickness = new(0, 1, 0, 0), Child = _info }.Res(Border.BorderBrushProperty, "Line1").At(Dock.Bottom));
        root.Children.Add(new Border { BorderThickness = new(0, 1, 0, 0), Child = _stage }.Res(Border.BorderBrushProperty, "Line1").Res(Border.BackgroundProperty, "Side1"));
        Content = root;
        PreviewKeyDown += (_, e) =>
        {
            var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            e.Handled = true;
            if (e.Key == Key.Escape) Close();
            else if (ctrl && e.Key == Key.C) Run("clip");
            else if (ctrl && e.Key == Key.S) Run("file");
            else if (_view == View.Slider && e.Key is Key.Left or Key.Right && Keyboard.FocusedElement is not (Slider or RadioButton)) Slide(_at + (e.Key == Key.Left ? -0.02 : 0.02));
            else e.Handled = false;
        };
        Closed += (_, _) =>
        {
            _wait.Stop();
            App.Settings.Save();
        };
        _changes = Differ.Find(_before.Image, _after.Image, App.Settings.CompareTolerance);
        Draw();
    }

    private async Task Find()
    {
        var run = ++_run;
        BitmapSource a = _before.Image, b = _after.Image;
        var t = App.Settings.CompareTolerance;
        var found = await Task.Run(() => Differ.Find(a, b, t));
        if (run != _run) return; // der Regler ist schon weiter
        _changes = found;
        Draw();
    }

    private static string Before => L.T("Vorher", "Before");
    private static string After => L.T("Nachher", "After");

    /// <summary>So, wie es weitergegeben wird.</summary>
    internal BitmapSource Result => _view == View.Beside ? Differ.Beside(_before.Image, _after.Image, $"{Before} · {_before.Time:t}", $"{After} · {_after.Time:t}")
        : _view == View.Slider ? Split() : Differ.Marked(_after.Image, _changes);

    private BitmapSource Split()
    {
        int w = _after.Image.PixelWidth, h = _after.Image.PixelHeight, x = (int)(w * _at);
        return Differ.Draw(w, h, dc =>
        {
            dc.DrawImage(_after.Image, new(0, 0, w, h));
            dc.PushClip(new RectangleGeometry(new(0, 0, x, h)));
            dc.DrawImage(_before.Image, new(0, 0, _before.Image.PixelWidth, _before.Image.PixelHeight));
            dc.Pop();
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xE8, 0x8A, 0x4A)), null, new(Math.Clamp(x - 1, 0, Math.Max(0, w - 2)), 0, 2, h));
        });
    }

    private void Draw()
    {
        _stage.Children.Clear();
        var img = new Image { Source = Result, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        _stage.Children.Add(img);
        if (_view == View.Slider)
        {
            img.Cursor = Cursors.SizeWE;
            void Move(MouseEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed && img.ActualWidth > 0) Slide(e.GetPosition(img).X / img.ActualWidth, img);
            }
            img.MouseLeftButtonDown += (_, e) =>
            {
                img.CaptureMouse();
                Move(e);
            };
            img.MouseMove += (_, e) => Move(e);
            img.MouseLeftButtonUp += (_, _) => img.ReleaseMouseCapture();
        }
        var n = _changes.Count;
        _info.Text = (n == 0 ? L.T("Keine Unterschiede", "No differences") : n == 1 ? L.T("1 Stelle geändert", "1 place changed") : L.T($"{n} Stellen geändert", $"{n} places changed"))
            + (_before.Image.PixelWidth != _after.Image.PixelWidth || _before.Image.PixelHeight != _after.Image.PixelHeight ? L.T("  ·  verschieden groß, verglichen ist nur der gemeinsame Teil", "  ·  different sizes, only the shared part is compared") : "")
            + (_view == View.Slider ? L.T("  ·  im Bild ziehen: links vorher, rechts nachher", "  ·  drag in the image: before on the left, after on the right") : "");
    }

    private void Slide(double at, Image? img = null)
    {
        _at = Math.Clamp(at, 0, 1);
        if ((img ?? _stage.Children.OfType<Image>().FirstOrDefault()) is { } i) i.Source = Split();
    }

    private async void Run(string id)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await Targets.Run(id, new Shot(Result, L.T("Vergleich ", "Comparison ") + _after.Title), this);
        }
        finally
        {
            _busy = false;
        }
    }
}
