using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Video;

namespace GimboShot.Tests;

public class SketchTests
{
    private static void With(Action<Sketch> test) => Wpf.Do(() =>
    {
        var s = new Sketch(new(-20000, -20000, 600, 400)); // neben allen Bildschirmen
        s.Show();
        try { test(s); }
        finally { s.Close(); }
    });

    private static BitmapSource Seen(Sketch s)
    {
        s.UpdateLayout();
        var sheet = (FrameworkElement)s.Content;
        var b = new RenderTargetBitmap(600, 400, 96, 96, PixelFormats.Pbgra32);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new(0, 0, 600, 400));
            dc.DrawRectangle(new VisualBrush(sheet) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new(0, 0, 600, 400) }, null, new(0, 0, 600, 400));
        }
        b.Render(v);
        return b;
    }

    private static void Pull(Sketch s, params Point[] p)
    {
        s.Press(p[0]);
        foreach (var q in p[1..]) s.Drag(q);
        s.Release();
    }

    [Fact]
    public void StiftPfeilRahmenUndZurueck() => With(s =>
    {
        Pull(s, new(10, 10), new(100, 10)); // noch aus: nichts
        Assert.Equal(0, s.Count);
        s.On = true;
        Pull(s, new(20, 50), new(150, 50), new(300, 50));
        s.Tool = Kind.Rect;
        s.Color = "#FF4FA3D8";
        Pull(s, new(400, 300), new(100, 100)); // nach links oben gezogen
        s.Tool = Kind.Arrow;
        s.Color = "#FFF2C230";
        Pull(s, new(450, 350), new(550, 350));
        Assert.Equal(3, s.Count);
        var b = Seen(s);
        Assert.True(Wpf.At(b, 150, 50) is { R: > 200, G: < 90 }, $"{Wpf.At(b, 150, 50)}");
        Assert.True(Wpf.At(b, 100, 200) is { B: > 180, R: < 120 }, $"{Wpf.At(b, 100, 200)}");
        Assert.True(Wpf.At(b, 480, 350) is { R: > 200, B: < 90 }, $"{Wpf.At(b, 480, 350)}");
        s.Undo();
        Assert.Equal(2, s.Count);
        Assert.True(Wpf.At(Seen(s), 480, 350).B > 240);
        s.Clear();
        Assert.Equal(0, s.Count);
        s.Undo(); // leer: nichts zu tun
        Assert.True(Wpf.At(Seen(s), 150, 50).G > 240);
    });

    [Fact]
    public void TippenUndMittendrinAus() => With(s =>
    {
        s.On = true;
        s.Tool = Kind.Rect;
        Pull(s, new Point(50, 50)); // nur getippt: kein Rahmen ohne Größe
        Assert.Equal(0, s.Count);
        s.Tool = Kind.Free;
        Pull(s, new Point(50, 50)); // ein Punkt mit dem Stift ist einer
        Assert.Equal(1, s.Count);
        s.Press(new(100, 100));
        s.Drag(new(200, 100));
        s.On = false;
        s.Drag(new(300, 300)); // Stift aus: der Strich endet, wo er war
        Assert.Equal(2, s.Count);
        Assert.True(Wpf.At(Seen(s), 290, 285).G > 240);
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint which);

    /// <summary>Beim Aufnehmen des ganzen Bildschirms liegt die Leiste im Bereich: verdeckt, ginge der Stift nie wieder aus.</summary>
    [Fact]
    public void LeisteBleibtUeberDerZeichenflaeche() => Wpf.Do(() =>
    {
        var old = TrayPane.Offscreen;
        TrayPane.Offscreen = true;
        var bar = new VideoBar(new(-20000, -20000, 800, 600), "");
        try
        {
            bar.Show();
            LiveTests.Pump(() => bar.IsLoaded);
            for (var i = 0; i < 2; i++)
            {
                bar.ShowForPicture(TimeSpan.FromSeconds(5), pen: true);
                LiveTests.Pump(() => bar.Sketched!.IsLoaded);
                LiveTests.Pump(() => false, 200);
                var (over, h) = (false, new WindowInteropHelper(bar.Sketched!).Handle);
                while ((h = GetWindow(h, 3 /* GW_HWNDPREV: das darüber */)) != 0) over |= h == new WindowInteropHelper(bar).Handle;
                Assert.True(over, "die Leiste liegt unter der Zeichenfläche");
                bar.Draw(false);
            }
        }
        finally
        {
            bar.CloseOnce();
            TrayPane.Offscreen = old;
        }
    });

    [Fact]
    public void KlicksGehenNurOhneStiftHindurch() => With(s =>
    {
        bool Through() => (Native.GetWindowLong(new WindowInteropHelper(s).Handle, -20) & 0x20) != 0;
        Assert.True(Through());
        s.On = true;
        Assert.False(Through());
        s.On = false;
        Assert.True(Through());
    });
}
