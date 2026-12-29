using System.Windows;
using System.Windows.Media.Imaging;
using GimboShot.Capture;
using GimboShot.Output;

namespace GimboShot;

public enum Mode { Region, Last, Window, PickWindow, Screen, Text, Element, Code, Scroll, Compare, Video }

/// <summary>Ablauf einer Aufnahme: Bild holen, Ausschnitt bestimmen, an die Ziele geben.</summary>
public static class Shooter
{
    private static bool _busy;
    private static int _handing;

    /// <summary>Eine Aufnahme läuft oder ist noch auf dem Weg zu ihrem Ziel.</summary>
    public static bool Busy => _busy || _handing > 0 || Before != null && DateTime.Now - Before.Time < TimeSpan.FromHours(1);

    /// <summary>Das „Vorher“ eines Vergleichs, solange das „Nachher“ fehlt.</summary>
    public static Shot? Before { get; private set; }

    public static void ForgetBefore() => Before = null;

    public static async void Take(Mode mode, Preset? preset = null)
    {
        if (_busy) return; // Taste zweimal gedrückt, während die Auswahl offen ist
        _busy = true;
        _handing++;
        try
        {
            Shot? shot;
            try
            {
                shot = await Capture(mode, preset);
            }
            finally
            {
                _busy = false; // ein offenes Mailfenster oder ein Dialog sperrt die nächste Aufnahme nicht
            }
            if (shot == null) return;
            if (App.Settings.Sound) App.Click();
            if (mode == Mode.Compare)
            {
                Compare(shot);
                return;
            }
            if (preset != null)
            {
                shot = new Shot(preset.Finish(shot.Image), shot.Title) { Origin = preset.Effect.Length == 0 ? shot.Origin : null, Folder = preset.Folder, Format = preset.Format };
                if (App.Settings is { KeepHistory: true, KeepUnsaved: true }) App.Library.Keep(shot);
                await Targets.RunChosen(shot, preset.Targets);
                return;
            }
            if (App.Settings is { KeepHistory: true, KeepUnsaved: true } && mode is not (Mode.Text or Mode.Code)) App.Library.Keep(shot);
            if (mode == Mode.Text) await Targets.Run("text", shot);
            else if (mode == Mode.Code) await Targets.Run("code", shot);
            else await Targets.RunChosen(shot);
        }
        catch (Exception e)
        {
            App.Log(e);
            Toast.Show(null, L.T("Aufnahme nicht möglich", "Capture failed"), e.Message, null, error: true);
        }
        finally
        {
            _handing--;
        }
    }

    private static void Compare(Shot shot)
    {
        if (Before is not { } before)
        {
            Before = shot;
            var key = App.Settings.KeyCompare;
            Toast.Show(shot.Image, L.T("Vorher ist gemerkt", "Before is stored"), key.Length > 0
                ? L.T($"Ändere etwas, dann noch einmal {Services.Hotkeys.Show(key)}", $"Change something, then press {Services.Hotkeys.Show(key)} again")
                : L.T("Ändere etwas, dann im Menü am Symbol „Nachher aufnehmen“", "Change something, then choose “Capture after” in the tray menu"), null);
            return;
        }
        Before = null;
        new CompareWindow(before, shot).Show();
    }

    private static async Task<Shot?> Scrolled(Int32Rect area)
    {
        // Das Fenster unter der Mitte bekommt das Mausrad, auch wenn nur ein Teil davon gewählt ist
        int cx = area.X + area.Width / 2, cy = area.Y + area.Height / 2;
        var window = Grab.Windows().FirstOrDefault(w => cx >= w.Rect.X && cy >= w.Rect.Y && cx < w.Rect.X + w.Rect.Width && cy < w.Rect.Y + w.Rect.Height);
        var (image, end) = await Scroller.Run(area, window?.Handle ?? 0);
        if (image.PixelHeight == area.Height && end is not (Ending.Stopped or Ending.Lost or Ending.Blocked))
            Toast.Show(image, L.T("Hier ließ sich nichts scrollen", "Nothing to scroll here"), L.T("Aufgenommen ist nur, was zu sehen war", "Only the visible part was captured"), null);
        else if (end == Ending.Lost)
            Toast.Show(image, L.T("Nicht bis zum Ende gekommen", "Didn't reach the end"), L.T("Der Inhalt hat sich beim Scrollen zu stark verändert", "The content changed too much while scrolling"), null);
        else if (end == Ending.Blocked)
            Toast.Show(image, L.T("Unterbrochen", "Interrupted"), L.T("Der Bildschirm war gesperrt. Behalten ist, was bis dahin aufgenommen war.", "The screen was locked. Everything captured until then is kept."), null);
        else if (end == Ending.Limit)
            Toast.Show(image, L.T("Sehr lang, darum hier beendet", "Very long, so it ends here"), $"{image.PixelWidth} × {image.PixelHeight}", null);
        return new Shot(image, window?.Title ?? "");
    }

    /// <summary>„Fenster aussuchen“ gilt der Taste; eine Vorlage nimmt, was sie sagt.</summary>
    internal static Mode Meant(Mode mode, bool preset, Settings s) => !preset && mode == Mode.Window && s.PickWindow ? Mode.PickWindow : mode;

    private static async Task<Shot?> Capture(Mode mode, Preset? preset)
    {
        var s = App.Settings;
        mode = Meant(mode, preset != null, s);
        // Aus Karte oder Menü gestartet: warten, bis Windows sie ausgeblendet hat
        if (TrayPane.CloseAll()) await Task.Delay(220);
        if (mode != Mode.Video && (preset?.Delay ?? s.DelaySeconds) is > 0 and var delay) // das Video zählt selbst herunter
             await Task.Delay(TimeSpan.FromSeconds(delay));

        var front = Native.GetForegroundWindow(); // vor dem Auswahlbildschirm, danach wäre es der
        // Das eigene Auswahlmenü ist auf dem Bild nicht zu sehen: gemeint ist das Fenster darunter
        if (Native.GetWindowDisplayAffinity(front, out var hidden) && hidden == 0x11) front = Grab.Windows().FirstOrDefault()?.Handle ?? front;
        var all = Grab.Everything;
        var mouse = Native.Mouse;
        var cursor = s.Cursor && mode is not (Mode.Text or Mode.Element or Mode.Code or Mode.Scroll or Mode.Compare or Mode.Video);
        // Beim Freistellen stört der Mauszeiger: die Stelle darunter auch ohne ihn aufheben
        var around = Grab.Intersect(new(mouse.X - 160, mouse.Y - 160, 320, 320), all);
        Int32Rect Local(Int32Rect r) => new(r.X - all.X, r.Y - all.Y, r.Width, r.Height);
        BitmapSource image;
        BitmapSource? clean = null;
        // Gleich mit dem Bild festhalten: bei HDR vergeht danach Zeit, in der Fenster wandern oder verschwinden
        WindowInfo? active = null;
        List<WindowInfo> open = [];
        void Look() => (active, open) = (Grab.Describe(front), Grab.Windows());
        if (Hdr.Screens() is { Count: > 0 } bright)
        {
            using var pointer = cursor ? Grab.Pointer.Now() : null;
            image = Grab.Pixels(all, false);
            Look();
            image = await Hdr.Correct(image, all, bright);
            if (pointer != null)
            {
                if (around.Width > 0) clean = Grab.Crop(image, Local(around));
                image = Grab.WithCursor(image, all, pointer);
            }
        }
        else
        {
            if (cursor && around.Width > 0) clean = Grab.Pixels(around, false);
            image = Grab.Pixels(all, cursor);
            Look();
        }

        Int32Rect rect;
        WindowInfo? window = null;
        if (mode == Mode.Compare && Before?.Origin is { } same && Grab.Intersect(same, all).Equals(same)) rect = Local(same); // das Nachher nimmt genau dieselbe Stelle
        else if (mode == Mode.Last && s.LastRegion is [var x, var y, var w, var h] && Grab.Intersect(new(x, y, w, h), all) is { Width: > 0 } last)
            rect = Local(last);
        else if (mode == Mode.Window && active is { } f && Grab.Intersect(f.Rect, all).Width > 0)
        {
            window = f;
            rect = Local(f.Rect);
        }
        else if (mode == Mode.Screen)
            rect = s.AllScreens ? new(0, 0, all.Width, all.Height) : Local(Grab.MonitorAt(mouse.X, mouse.Y));
        else
        {
            var hint = mode == Mode.Text ? L.T("Text erkennen", "Recognise text") : mode == Mode.Code ? L.T("QR-Code lesen", "Read QR code") : mode == Mode.Compare ? L.T("Vorher aufnehmen", "Capture before") : mode == Mode.Video ? L.T("Video aufnehmen", "Record a video") : mode == Mode.Scroll ? L.T("Was soll gescrollt werden?", "What should be scrolled?") : null;
            if (await Overlay.Ask(image, all, open, mode is Mode.PickWindow or Mode.Scroll ? Pick.Window : mode == Mode.Element ? Pick.Element : Pick.Region, hint) is not { } picked) return null;
            rect = picked.Rect;
            window = picked.Window;
            if (mode == Mode.Scroll) return await Scrolled(new(rect.X + all.X, rect.Y + all.Y, rect.Width, rect.Height));
            if (mode == Mode.Video)
            {
                Video.VideoBar.Begin(new(rect.X + all.X, rect.Y + all.Y, rect.Width, rect.Height), window?.Title is { Length: > 0 } name ? name : active?.Title ?? "");
                return null;
            }
            if (picked.Parts is { } parts && mode != Mode.Compare)
            {
                if (clean != null) image = Grab.Paste(image, clean, around.X - all.X, around.Y - all.Y);
                if (!s.RoundCorners) parts = [.. parts.Select(p => p with { Radii = new double[4] })];
                return new Shot(Outline.Cut(image, parts), window?.Title ?? "") { Origin = new(rect.X + all.X, rect.Y + all.Y, rect.Width, rect.Height) };
            }
            if (window == null && mode is Mode.Region or Mode.Last)
            {
                s.LastRegion = [rect.X + all.X, rect.Y + all.Y, rect.Width, rect.Height];
                s.Save();
            }
        }
        var cut = Grab.Crop(image, rect);
        // Nur wenn das Fenster ganz auf dem Bild ist, sonst bekäme die abgeschnittene Kante runde Ecken
        if (window is { Rounded: true } && s.RoundCorners && mode != Mode.Compare && rect.Width == window.Rect.Width && rect.Height == window.Rect.Height)
            cut = Grab.Rounded(cut, 8 * Grab.ScaleAt(window.Rect.X + rect.Width / 2, window.Rect.Y + rect.Height / 2));
        var title = window?.Title is { Length: > 0 } t ? t : active?.Title ?? "";
        return new Shot(cut, title) { Origin = new(rect.X + all.X, rect.Y + all.Y, rect.Width, rect.Height) };
    }
}
