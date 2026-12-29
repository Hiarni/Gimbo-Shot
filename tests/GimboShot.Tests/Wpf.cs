using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GimboShot.Tests;

/// <summary>Ein Oberflächen-Thread mit den Stilen des Programms für alle Tests; echte Einstellungen bleiben unberührt.</summary>
public static class Wpf
{
    private static readonly Dispatcher Thread = Start();

    private static Dispatcher Start()
    {
        Settings.ReadOnly = true;
        Editor.Surface.Held = () => System.Windows.Input.ModifierKeys.None;
        Dispatcher? d = null;
        using var ready = new ManualResetEventSlim();
        var t = new System.Threading.Thread(() =>
        {
            d = Dispatcher.CurrentDispatcher;
            // Über DirectX zeichnet WPF nichts, solange der Bildschirm aus ist oder als verdeckt gilt, auf GitHubs Rechnern auch zwischendurch
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
            L.Use("de");
            Design.Apply("dark");
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        ready.Wait();
        return d!;
    }

    private static readonly Lock One = new();

    /// <summary>Einer nach dem anderen: Wartet ein Test, schöbe sich sonst ein anderer dazwischen, hielte seine Uhr auf und änderte die Einstellungen.</summary>
    public static T Do<T>(Func<T> f)
    {
        if (Thread.CheckAccess()) return f();
        lock (One) return Thread.Invoke(f);
    }

    public static void Do(Action a) => Do(() =>
    {
        a();
        return true;
    });

    public static BitmapSource Plain(int w, int h, Color c)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2], px[i + 3]) = (c.B, c.G, c.R, c.A);
        return Editor.Filters.Image(px, w, h);
    }

    public static Color At(BitmapSource b, int x, int y)
    {
        var px = Editor.Filters.Pixels(b);
        var i = (y * b.PixelWidth + x) * 4;
        return Color.FromArgb(px[i + 3], px[i + 2], px[i + 1], px[i]);
    }

    /// <summary>Bild, in dem jeder Pixel seine Stelle trägt.</summary>
    public static BitmapSource Grid(int w, int h)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                (px[i], px[i + 1], px[i + 2], px[i + 3]) = ((byte)x, (byte)y, 100, 255);
            }
        return Editor.Filters.Image(px, w, h);
    }
}
