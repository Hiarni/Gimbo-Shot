using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Capture;

public enum Ending { Bottom, Stopped, Limit, Lost, Blocked }

/// <summary>Dreht am Mausrad, bis es nicht weitergeht, und nimmt nach jedem Schritt den Ausschnitt auf.</summary>
public static class Scroller
{
    private const int MaxHeight = 30000;
    private const long MaxPixels = 120_000_000;

    /// <param name="area">Ausschnitt in Bildschirmpixeln.</param>
    /// <param name="stop">Zusätzlicher Abbruch neben Esc, für Tests.</param>
    public static async Task<(BitmapSource Image, Ending End)> Run(Int32Rect area, IntPtr window, Func<bool>? stop = null)
    {
        var stopped = false;
        // Auch ein kurzer Tipp zwischen zwei Abfragen zählt (unterstes Bit: seit der letzten Abfrage gedrückt)
        bool Esc() => stopped |= (Native.GetAsyncKeyState(0x1B) & 0x8001) != 0 || stop?.Invoke() == true;
        // Mit gehaltener Strg-Taste würde das Rad zoomen
        for (var i = 0; i < 40 && new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (Native.GetAsyncKeyState(k) & 0x8000) != 0); i++) await Task.Delay(50);
        var back = Native.Mouse;
        var note = new Note(area);
        var s = new Stitcher(area.Width, area.Height);
        try
        {
            Native.GetAsyncKeyState(0x1B); // ein Esc von vorhin gilt nicht mehr
            note.Show();
            if (window != 0) Native.SetForegroundWindow(window);
            int cx = area.X + area.Width / 2, cy = area.Y + area.Height / 2;
            Native.SetCursorPos(cx, cy);
            await Task.Delay(250); // Hervorhebungen unter der Maus zur Ruhe kommen lassen
            var frame = Pixels(area);
            s.Add(frame);
            int notches = 1, still = 0;
            var torn = false; // Anschluss verloren und seither nichts Neues dazugekommen
            var perNotch = 0.0;
            for (var round = 0; ; round++)
            {
                if (Esc()) return (s.Result(), Ending.Stopped);
                if (round > 400 || s.Height >= MaxHeight || (long)s.Height * area.Width >= MaxPixels) return (s.Result(), Ending.Limit);
                Native.SetCursorPos(cx, cy);
                for (var i = 0; i < notches; i++)
                {
                    if (i > 0) await Task.Delay(20); // zu schnell hintereinander zählt mancher Programmrahmen nur als eine Raste
                    Native.Wheel(-120);
                }
                var want = (int)(perNotch * notches);
                var gained = 0;
                async Task<Step> Look()
                {
                    frame = await Settled(area, frame, Esc);
                    s.Expected = Math.Max(0, want - gained);
                    if (Esc()) return Step.Same; // mitten im Schritt: dieses Bild nicht mehr nehmen
                    var r = await Task.Run(() => s.Add(frame));
                    if (r == Step.Moved) gained += s.Moved;
                    return r;
                }
                var step = await Look();
                // Auf einem ausgelasteten Rechner läuft das Scrollen nach: erst weiterdrehen, wenn der Schritt ganz angekommen ist
                for (var i = 0; i < (still > 0 ? 1 : 4) && step != Step.Lost && gained < want * 0.8 && !Esc(); i++)
                {
                    await Task.Delay(150);
                    step = await Look();
                }
                // Zu weit gesprungen: stückweise zurück, bis der Anschluss wieder passt
                torn |= step == Step.Lost;
                for (var i = 0; i < notches + 4 && step == Step.Lost && !Esc(); i++)
                {
                    await Task.Delay(150);
                    if (i > 0) Native.Wheel(120);
                    step = await Look();
                }
                if (stopped) return (s.Result(), Ending.Stopped);
                if (step == Step.Lost) return (s.Result(), Ending.Lost);
                if (step == Step.Back || torn) notches = 1; // von hier in kleinen Schritten wieder heran
                if (gained == 0 && step != Step.Back)
                {
                    if (++still >= 3) return (s.Result(), torn ? Ending.Lost : Ending.Bottom);
                    await Task.Delay(250); // viele Seiten laden am Ende nach
                    continue;
                }
                still = 0;
                if (gained == 0) continue;
                if (torn)
                {
                    // Den Abriss hinter sich lassen, dann erst wieder größere Schritte
                    torn = false;
                    note.Tell(s.Height);
                    continue;
                }
                note.Tell(s.Height);
                perNotch = Math.Max(perNotch, (double)gained / notches);
                // Gut die Hälfte überlappen lassen, damit die Naht sicher sitzt
                notches = Math.Clamp((int)(area.Height * 0.45 / perNotch), 1, 12);
            }
        }
        catch (InvalidOperationException e) when (s.Height > 0)
        {
            App.Log(e); // Bildschirm gesperrt oder Abfrage der Benutzerkontensteuerung: behalten, was schon da ist
            return (s.Result(), Ending.Blocked);
        }
        finally
        {
            note.Close();
            Native.SetCursorPos(back.X, back.Y);
        }
    }

    private static byte[] Pixels(Int32Rect r)
    {
        var b = Grab.Pixels(r, false);
        var px = new byte[r.Width * 4 * r.Height];
        b.CopyPixels(px, r.Width * 4, 0);
        return px;
    }

    /// <summary>Warten, bis sanftes Scrollen ausgelaufen ist. Bewegt sich dauernd etwas (Video), nach gut einer Sekunde trotzdem weiter.</summary>
    private static async Task<byte[]> Settled(Int32Rect area, byte[] before, Func<bool> stop)
    {
        var watch = Stopwatch.StartNew();
        byte[] last = before;
        var quiet = 0;
        while (watch.ElapsedMilliseconds < 1300 && !stop())
        {
            await Task.Delay(50);
            var now = Pixels(area);
            quiet = now.AsSpan().SequenceEqual(last) ? quiet + 1 : 0;
            last = now;
            // Hat sich noch gar nichts getan, länger warten: manche Programme reagieren träge
            if (quiet >= 3 && (watch.ElapsedMilliseconds > 450 || !now.AsSpan().SequenceEqual(before))) break;
        }
        return last;
    }

    /// <summary>Kleiner Hinweis am Rand; Mausrad und Klicks gehen hindurch, auf der Aufnahme fehlt er.</summary>
    private sealed class Note : Window
    {
        private readonly TextBlock _text = new() { Foreground = Brushes.White, FontSize = 13, Margin = new(16, 8, 16, 9) };

        public Note(Int32Rect area)
        {
            Title = "Gimbo Shot";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            IsHitTestVisible = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Content = new Border { CornerRadius = new(18), Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1C, 0x1C, 0x20)), Child = _text };
            Tell(area.Height);
            SourceInitialized += (_, _) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000 /* TRANSPARENT, TOOLWINDOW, NOACTIVATE */);
                Native.SetWindowDisplayAffinity(h, 0x11);
                var m = Grab.MonitorAt(area.X + area.Width / 2, area.Y + area.Height / 2);
                // Oben, außer der Ausschnitt reicht bis dorthin und lässt unten Platz
                var low = area.Y - m.Y < 70 && m.Y + m.Height - area.Y - area.Height > 110;
                Native.SetWindowPos(h, 0, m.X + m.Width / 2 - (int)(150 * Grab.ScaleAt(m.X, m.Y)), low ? m.Y + m.Height - 100 : m.Y + 16, 0, 0, 0x0001 | 0x0004 | 0x0010);
            };
        }

        public void Tell(int height) => _text.Text = L.T($"Scrollt …  {height} px  ·  Esc: fertig", $"Scrolling …  {height} px  ·  Esc: done");
    }
}
