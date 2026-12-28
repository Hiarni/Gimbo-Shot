using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GimboShot.Capture;
using GimboShot.Output;

namespace GimboShot.Tests;

public class PinTests
{
    [Fact]
    public void LiegtGenauUeberDerAufnahmestelle() => Wpf.Do(() =>
    {
        if (Grab.Everything.Width == 0) return;
        var m = Grab.MonitorAt(0, 0);
        var at = new Int32Rect(m.X + 60, m.Y + 70, 90, 50);
        var w = new PinWindow(new Shot(Wpf.Grid(90, 50), "x") { Origin = at }) { ShowActivated = false };
        try
        {
            w.Show();
            LiveTests.Pump(() => false, 300);
            var seen = Grab.Pixels(at, false);
            foreach (var (x, y) in new[] { (0, 0), (89, 49), (40, 20) }) Assert.Equal(Color.FromRgb(100, (byte)y, (byte)x), Wpf.At(seen, x, y)); // Pixel auf Pixel
            // Vergrößern lässt den Punkt unter der Maus stehen
            Native.GetWindowRect(new WindowInteropHelper(w).Handle, out var a);
            w.Zoom(2, new(w.ActualWidth, w.ActualHeight));
            LiveTests.Pump(() => false, 200);
            Native.GetWindowRect(new WindowInteropHelper(w).Handle, out var b);
            Assert.InRange(b.Right - b.Left, 180, 184);
            Assert.InRange(b.Right - a.Right, -3, 3);
            w.Zoom(0.0001, default);
            Assert.InRange(w.Scale * 50, 39, 41); // bleibt anfassbar
        }
        finally
        {
            w.Close();
        }
    });
}
