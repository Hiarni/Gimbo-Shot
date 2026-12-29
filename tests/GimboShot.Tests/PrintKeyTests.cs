using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;
using GimboShot.Services;

namespace GimboShot.Tests;

public class PrintKeyTests
{
    [Fact]
    public void FesthaltenLoestEinmalAusUndWindowsSiehtNichts()
    {
        var got = new List<ModifierKeys>();
        using var k = new PrintKey(m =>
        {
            got.Add(m);
            return m == ModifierKeys.None;
        });
        Assert.True(k.Seen(true, ModifierKeys.None, 1000));
        Assert.True(k.Seen(true, ModifierKeys.None, 1500));
        Assert.True(k.Seen(true, ModifierKeys.None, 1530));
        Assert.True(k.Seen(false, ModifierKeys.None, 1600));
        Assert.Single(got);

        // Was uns nicht gehört, bleibt ganz bei Windows, auch das Loslassen
        Assert.False(k.Seen(true, ModifierKeys.Windows, 2000));
        Assert.False(k.Seen(false, ModifierKeys.Windows, 2100));

        // Das Loslassen ging verloren (Anmeldebildschirm): der nächste Druck zählt trotzdem
        Assert.True(k.Seen(true, ModifierKeys.None, 3000));
        Assert.True(k.Seen(true, ModifierKeys.None, 9000));
        Assert.Equal(4, got.Count);
    }

    // Die nachgestellte Taste verschluckt das Programm selbst: kein Snipping Tool, keine Zwischenablage
    [LiveFact(Quiet = true)]
    public void DruckKommtGenauEinmalAn() => Wpf.Do(() =>
    {
        int region = 0, field = 0;
        using var keys = new Hotkeys();
        keys.Set([("PrintScreen", () => region++)]);
        Assert.Empty(keys.Taken);
        Press();
        Wait(() => region > 0);
        Assert.Equal((1, 0), (region, field));

        // Das Feld in den Einstellungen wartet: jetzt gehört die Taste ihm
        keys.Clear();
        keys.Listen(_ => field++);
        Press();
        Wait(() => field > 0);
        Assert.Equal((1, 1), (region, field));

        keys.Listen(null);
        keys.Set([("PrintScreen", () => region++)]);
        Press();
        Wait(() => region > 1);
        Assert.Equal((2, 1), (region, field));
    });

    private static void Press()
    {
        keybd_event(0x2C, 0, 0, 0);
        keybd_event(0x2C, 0, 2, 0);
    }

    // Danach noch kurz weiter warten: ein doppeltes Auslösen käme erst jetzt
    private static void Wait(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < 3000) Pump();
        clock.Restart();
        while (clock.ElapsedMilliseconds < 300) Pump();

        static void Pump()
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(10);
        }
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
}
