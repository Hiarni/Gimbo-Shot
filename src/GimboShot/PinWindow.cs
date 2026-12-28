using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot;

/// <summary>Angeheftete Aufnahme: bleibt über allen Fenstern, dort wo sie aufgenommen wurde.</summary>
public sealed class PinWindow : Window
{
    private readonly Shot _shot;
    private readonly Image _image;
    private readonly Border _frame;
    private double _scale = 1;

    public PinWindow(Shot shot)
    {
        _shot = shot;
        Title = "Gimbo Shot";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; // für Deckkraft und durchsichtige Ecken
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Cursor = Cursors.SizeAll;
        UseLayoutRounding = true;
        _image = new Image { Source = shot.Image, Stretch = Stretch.Fill };
        _frame = new Border { BorderThickness = new(1), Child = _image }.Res(Border.BorderBrushProperty, "Accent1");
        Content = _frame;
        Ui.Tip(_frame, L.T("Ziehen verschiebt, Mausrad ändert die Größe, mit Strg die Deckkraft, Doppelklick schließt", "Drag to move, wheel to resize, with Ctrl for opacity, double-click to close"));
        ToolTipService.SetInitialShowDelay(_frame, 1200);
        SourceInitialized += (_, _) => PutInPlace();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Size);
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) Close();
            else DragMove();
        };
        MouseWheel += (_, e) =>
        {
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) Opacity = Math.Clamp(Math.Round(Opacity + (e.Delta > 0 ? 0.1 : -0.1), 1), 0.2, 1);
            else Zoom(_scale * (e.Delta > 0 ? 1.1 : 1 / 1.1), e.GetPosition(this));
        };
        KeyDown += OnKey;
        ContextMenu = Ui.Menu(
            ("\uE70F", L.T("Im Editor öffnen", "Open in editor"), "Enter", Edit),
            ("\uE8C8", L.T("Kopieren", "Copy"), L.T("Strg+C", "Ctrl+C"), () => Run("clip")),
            ("\uE74E", L.T("Speichern", "Save"), L.T("Strg+S", "Ctrl+S"), () => Run("file")),
            (null, "-", null, null),
            ("\uE9A6", L.T("Originalgröße, volle Deckkraft", "Original size, full opacity"), "1", Reset),
            (null, "-", null, null),
            ("\uE711", L.T("Schließen", "Close"), "Esc", Close),
            (null, L.T("Alle angehefteten schließen", "Close all pinned"), null, CloseAll));
    }

    internal double Scale => _scale;

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private void PutInPlace()
    {
        var h = new WindowInteropHelper(this).Handle;
        Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 /* TOOLWINDOW: nicht in Alt+Tab */);
        int w = _shot.Image.PixelWidth, height = _shot.Image.PixelHeight, x, y;
        if (_shot.Origin is { } o) (x, y) = (o.X - 1, o.Y - 1); // der Rahmen liegt außen herum
        else
        {
            var m = Grab.MonitorAt(Native.Mouse.X, Native.Mouse.Y);
            _scale = Math.Min(1, Math.Min(m.Width * 0.6 / w, m.Height * 0.6 / height));
            (x, y) = (m.X + (int)(m.Width - w * _scale) / 2, m.Y + (int)(m.Height - height * _scale) / 2);
        }
        if (!TrayPane.Offscreen) Native.SetWindowPos(h, 0, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
        Size();
    }

    private new void Size()
    {
        RenderOptions.SetBitmapScalingMode(_image, _scale >= 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        _image.Width = _shot.Image.PixelWidth * _scale / Dpi;
        _image.Height = _shot.Image.PixelHeight * _scale / Dpi;
    }

    /// <summary>Größe ändern; der Punkt unter der Maus bleibt, wo er ist.</summary>
    internal void Zoom(double scale, Point keep)
    {
        double w = _shot.Image.PixelWidth, h = _shot.Image.PixelHeight, small = Math.Min(1, 40 / Math.Min(w, h)), big = Math.Max(1, Math.Min(8, 8000 / Math.Max(w, h)));
        scale = Math.Clamp(scale, small, big);
        if (Math.Abs(scale - 1) < 0.04) scale = 1;
        var k = scale / _scale;
        _scale = scale;
        Left -= keep.X * (k - 1);
        Top -= keep.Y * (k - 1);
        Size();
    }

    private void Reset()
    {
        Opacity = 1;
        Zoom(1, default);
    }

    private void Edit()
    {
        Close();
        new EditorWindow(_shot).Show();
    }

    private async void Run(string id) => await Targets.Run(id, _shot, this);

    private static void CloseAll()
    {
        foreach (var p in Application.Current.Windows.OfType<PinWindow>().ToArray()) p.Close();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 / Dpi : 1 / Dpi;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Enter: Edit(); break;
            case Key.C when ctrl: Run("clip"); break;
            case Key.S when ctrl: Run("file"); break;
            case Key.D1 or Key.NumPad1: Reset(); break;
            case Key.Left: Left -= step; break;
            case Key.Right: Left += step; break;
            case Key.Up: Top -= step; break;
            case Key.Down: Top += step; break;
            default: e.Handled = false; break;
        }
    }
}
