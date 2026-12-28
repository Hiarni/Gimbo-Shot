using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using GimboShot.Capture;

namespace GimboShot.Tests;

/// <summary>Klickt mit der echten Maus auf ein Fenster eines anderen Prozesses, deshalb nur mit GIMBO_SHOT_LIVE=1.</summary>
public class ClickTests
{
    [DllImport("user32.dll", EntryPoint = "mouse_event")] private static extern void Mouse(uint flags, int x, int y, int data, IntPtr extra);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr w, uint which);

    // Der Knopf macht das Fenster rot: auf dem Bild muss es noch grün sein
    private const string Form = """
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        $f = New-Object Windows.Forms.Form -Property @{ Text='GimboShotKlick'; BackColor='Lime'; StartPosition='Manual'; Left=80; Top=80; Width=420; Height=300; TopMost=$true }
        $b = New-Object Windows.Forms.Button -Property @{ Text='Weiter'; Left=120; Top=90; Width=140; Height=50; BackColor='White' }
        $b.Add_Click({ $f.BackColor='Red' })
        $f.Controls.Add($b)
        [Windows.Forms.Application]::Run($f)
        """;

    [LiveFact]
    public void KlickInFremdemFenster() => Wpf.Do(() =>
    {
        var code = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(Form));
        using var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -EncodedCommand " + code) { CreateNoWindow = true, UseShellExecute = false })!;
        var back = Native.Mouse;
        List<Click> clicks = [];
        var twice = 0;
        try
        {
            WindowInfo? w = null;
            LiveTests.Pump(() => (w = Grab.Windows().FirstOrDefault(x => x.Title == "GimboShotKlick")) != null, 30000);
            Assert.NotNull(w);
            var spot = new Native.POINT { X = w.Rect.X + w.Rect.Width / 2 - 10, Y = w.Rect.Y + w.Rect.Height / 2 };
            LiveTests.Pump(() => Wpf.At(Grab.Pixels(new(w.Rect.X + 30, w.Rect.Y + w.Rect.Height - 30, 1, 1), false), 0, 0) == Colors.Lime);
            using var watch = new ClickWatch(false, c => { if (c.Name == "Weiter") clicks.Add(c); } /* fremde Klicks sofort vergessen */, () => twice++);
            void Press()
            {
                Native.SetCursorPos(spot.X, spot.Y);
                Assert.Equal(w.Handle, GetAncestor(WindowFromPoint(spot), 2)); // nie auf etwas anderes klicken
                Mouse(2, 0, 0, 0, 0);
                Mouse(4, 0, 0, 0, 0);
            }
            Press();
            Press();
            LiveTests.Pump(() => twice > 0);
            Assert.Equal(1, twice);
            var c = Assert.Single(clicks);
            Assert.Equal(("Weiter", "button", false), (c.Name, c.Kind, c.Right));
            Assert.Equal((w.Rect.Width, w.Rect.Height), (c.Image.PixelWidth, c.Image.PixelHeight));
            Assert.Equal(Colors.Lime, Wpf.At(c.Image, 30, c.Image.PixelHeight - 30));
            Assert.Equal(spot.X - w.Rect.X, c.At.X);
            LiveTests.Pump(() => Wpf.At(Grab.Pixels(new(w.Rect.X + 30, w.Rect.Y + w.Rect.Height - 30, 1, 1), false), 0, 0) == Colors.Red);
            Assert.Equal(Colors.Red, Wpf.At(Grab.Pixels(new(w.Rect.X + 30, w.Rect.Y + w.Rect.Height - 30, 1, 1), false), 0, 0)); // der Klick kam trotzdem an
            watch.Paused = true;
            Thread.Sleep(700);
            Press();
            LiveTests.Pump(() => false, 400);
            Assert.Single(clicks);
        }
        finally
        {
            Native.SetCursorPos(back.X, back.Y);
            p.Kill();
        }
    });
}
