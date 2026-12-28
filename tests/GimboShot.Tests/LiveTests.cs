using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot.Tests;

/// <summary>Mit echten Fenstern auf dem Bildschirm. Nimmt nur das eigene Testfenster auf.</summary>
public class LiveTests
{
    internal static void Pump(Func<bool> done, int ms = 5000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(ms);
        while (!done() && DateTime.UtcNow < end)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(10);
        }
    }

    /// <summary>Warten, bis das Testfenster wirklich auf dem Bildschirm steht: auf langsamen Rechnern dauert das nach Show noch. Bei ausgeschaltetem Bildschirm zeichnet Windows nichts.</summary>
    internal static void Shown(Window w, Color corner)
    {
        var seen = Colors.Transparent;
        Pump(() => Grab.Describe(new WindowInteropHelper(w).Handle) is { } i && (seen = Wpf.At(Grab.Pixels(new(i.Rect.X + 12, i.Rect.Y + 12, 1, 1), false), 0, 0)) == corner, 15000);
        Assert.True(seen == corner, $"Testfenster nicht zu sehen (Bildschirm aus?), dort ist {seen}, vorn: {Grab.Windows().FirstOrDefault()?.Title}");
    }

    [Fact]
    public void BereichBisZurDatei() => Wpf.Do(() =>
    {
        var all = Grab.Everything;
        if (all.Width == 0) return;
        var dir = Directory.CreateTempSubdirectory("gimboshot");
        var old = App.Settings;
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Background = Brushes.Lime, Width = 120, Height = 90, Left = 40, Top = 40 };
        try
        {
            w.Show();
            Shown(w, Colors.Lime);
            var info = Grab.Describe(new WindowInteropHelper(w).Handle)!;
            var r = info.Rect;
            App.Settings = new Settings { Targets = ["file"], Folder = dir.FullName, Pattern = "test", Notify = false, Cursor = false, LastRegion = [r.X + 10, r.Y + 10, r.Width - 20, r.Height - 20] };
            Shooter.Take(Mode.Last);
            var file = Path.Combine(dir.FullName, "test.png");
            Pump(() => App.Settings.History.Count > 0);
            var b = ImageFiles.Read(file);
            Assert.Equal((r.Width - 20, r.Height - 20), (b.PixelWidth, b.PixelHeight));
            Assert.Equal(Colors.Lime, Wpf.At(b, 0, 0));
            Assert.Equal(Colors.Lime, Wpf.At(b, b.PixelWidth - 1, b.PixelHeight - 1));
            Assert.Equal(file, App.Settings.History[0]);
        }
        finally
        {
            w.Close();
            App.Settings = old;
            dir.Delete(true);
        }
    });

    [Fact]
    public void TextSchreibenSpeichernSchliessen() => Wpf.Do(() =>
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot");
        var old = App.Settings;
        App.Settings = new Settings { Folder = dir.FullName, Pattern = "text", Notify = false, CloseAfterExport = true };
        try
        {
            var w = new EditorWindow(new Shot(Wpf.Plain(300, 200, Colors.White), "x")) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
            w.Show();
            Pump(() => false, 200);
            w.Use(Tool.Text);
            w.Surface.Press(new(20, 20));
            w.Surface.MoveTo(new(200, 60));
            w.Surface.Release();
            Assert.NotNull(w.Typing);
            w.Typing.Text = "Hallo\nzweite Zeile\ndritte Zeile\nvierte Zeile";
            w.Use(Tool.Select);
            Assert.Null(w.Typing);
            var s = Assert.Single(w.Doc.Shapes);
            Assert.True(s.H > 60); // Kasten ist mit dem Text gewachsen
            // Leerer Text verschwindet wieder
            w.Use(Tool.Text);
            w.Surface.Press(new(20, 150));
            w.Surface.Release();
            w.Use(Tool.Select);
            Assert.Single(w.Doc.Shapes);
            var saved = w.ExportForTest("file");
            Pump(() => saved.IsCompleted && !w.IsVisible);
            Assert.True(saved.Result);
            Assert.False(w.IsVisible);
            var b = ImageFiles.Read(Path.Combine(dir.FullName, "text.png"));
            Assert.Contains(Enumerable.Range(20, 80), x => Enumerable.Range(20, 30).Any(y => Wpf.At(b, x, y) != Colors.White));
        }
        finally
        {
            App.Settings = old;
            dir.Delete(true);
        }
    });

    [Fact]
    public void TextWirdErkannt() => Wpf.Do(() =>
    {
        if (Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages() == null) return; // keine Sprache dafür eingerichtet
        var doc = new Doc(Wpf.Plain(500, 120, Colors.White));
        doc.Shapes.Add(new Shape { Kind = Kind.Text, X = 20, Y = 20, W = 460, H = 60, Size = 34, Stroke = "#FF000000", Shadow = false, Text = "Reiseplan 2026" });
        var read = Targets.Read(doc.Flatten());
        Pump(() => read.IsCompleted);
        Assert.Contains("Reiseplan 2026", read.Result);
    });

    // Deckt kurz alle Bildschirme zu, darum nur auf Wunsch: GIMBO_SHOT_LIVE=1
    [LiveFact]
    public void AuswahlLiegtGenauUeberAllenBildschirmen() => Wpf.Do(() =>
    {
        var all = Grab.Everything;
        // Die Auswahl schließt sich mit Absicht, wenn ein anderes Fenster nach vorn kommt, etwa weil gerade ein Testbrowser zuging
        var ask = Task.FromResult<Picked?>(null);
        for (var i = 0; i < 3 && ask.IsCompleted; i++)
        {
            ask = Overlay.Ask(Wpf.Plain(all.Width, all.Height, Colors.SlateGray), all, []);
            Pump(() => ask.IsCompleted, 300);
        }
        var o = Application.Current.Windows.OfType<Overlay>().Single();
        GetWindowRect(new WindowInteropHelper(o).Handle, out var r);
        var view = Find(o)!;
        var dpi = VisualTreeHelper.GetDpi(o).DpiScaleX;
        var corner = view.PointToScreen(new(0, 0));
        o.Close();
        Pump(() => ask.IsCompleted);
        Assert.Null(ask.Result);
        Assert.Equal((all.X, all.Y, all.Width, all.Height), (r[0], r[1], r[2] - r[0], r[3] - r[1]));
        Assert.Equal((all.X, all.Y), ((int)corner.X, (int)corner.Y));
        Assert.True(dpi >= 1);
    });

    // Nach der Verzögerung ist meist ein anderes Programm vorn: Esc, Umschalt und Pfeile müssen trotzdem bei der Auswahl ankommen
    [LiveFact]
    public void AuswahlHoltSichDieTastatur() => Wpf.Do(() =>
    {
        using var other = new Browser("GimboShotProbe", "<body style='margin:0;background:#d00000'>", 500, 400, Color.FromRgb(0xD0, 0, 0));
        var all = Grab.Everything;
        for (var i = 0; i < 5; i++)
        {
            Pump(() => false, 300);
            GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid);
            Assert.NotEqual(Environment.ProcessId, pid);
            var ask = Overlay.Ask(Wpf.Plain(all.Width, all.Height, Colors.SlateGray), all, []);
            var o = Application.Current.Windows.OfType<Overlay>().Single();
            Pump(() => o.IsKeyboardFocusWithin && Native.GetForegroundWindow() == new WindowInteropHelper(o).Handle, 1000);
            Assert.True(o.IsKeyboardFocusWithin);
            Assert.Equal(new WindowInteropHelper(o).Handle, Native.GetForegroundWindow());
            o.Close();
            Pump(() => ask.IsCompleted);
        }
    });

    [DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    private static OverlayView? Find(DependencyObject o)
    {
        if (o is OverlayView v) return v;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            if (Find(VisualTreeHelper.GetChild(o, i)) is { } f) return f;
        return null;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr h, [Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 4)] int[] r);

    private static void GetWindowRect(IntPtr h, out int[] r) => GetWindowRect(h, r = new int[4]);
}
