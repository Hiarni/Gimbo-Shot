using System.Windows;
using GimboShot.Capture;
using GimboShot.Output;

namespace GimboShot;

public enum Mode { Region, Last, Window, PickWindow, Screen, Text, Element, Code }

/// <summary>Ablauf einer Aufnahme: Bild holen, Ausschnitt bestimmen, an die Ziele geben.</summary>
public static class Shooter
{
    private static bool _busy;

    public static async void Take(Mode mode)
    {
        if (_busy) return; // Taste zweimal gedrückt, während die Auswahl offen ist
        _busy = true;
        try
        {
            if (await Capture(mode) is not { } shot) return;
            if (App.Settings.Sound) App.Click();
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
            _busy = false;
        }
    }

    private static async Task<Shot?> Capture(Mode mode)
    {
        var s = App.Settings;
        if (mode == Mode.Window && s.PickWindow) mode = Mode.PickWindow;
        // Aus Karte oder Menü gestartet: warten, bis Windows sie ausgeblendet hat
        if (TrayPane.CloseAll()) await Task.Delay(220);
        if (s.DelaySeconds > 0) await Task.Delay(TimeSpan.FromSeconds(s.DelaySeconds));

        var front = Native.GetForegroundWindow(); // vor dem Auswahlbildschirm, danach wäre es der
        var all = Grab.Everything;
        var mouse = Native.Mouse;
        var cursor = s.Cursor && mode is not (Mode.Text or Mode.Element or Mode.Code);
        // Beim Freistellen stört der Mauszeiger: die Stelle darunter auch ohne ihn aufheben
        var around = Grab.Intersect(new(mouse.X - 160, mouse.Y - 160, 320, 320), all);
        var clean = cursor && around.Width > 0 ? Grab.Pixels(around, false) : null;
        var image = Grab.Pixels(all, cursor);
        Int32Rect Local(Int32Rect r) => new(r.X - all.X, r.Y - all.Y, r.Width, r.Height);

        Int32Rect rect;
        WindowInfo? window = null;
        if (mode == Mode.Last && s.LastRegion is [var x, var y, var w, var h] && Grab.Intersect(new(x, y, w, h), all) is { Width: > 0 } last)
            rect = Local(last);
        else if (mode == Mode.Window && Grab.Describe(front) is { } f && Grab.Intersect(f.Rect, all).Width > 0)
        {
            window = f;
            rect = Local(f.Rect);
        }
        else if (mode == Mode.Screen)
            rect = s.AllScreens ? new(0, 0, all.Width, all.Height) : Local(Grab.MonitorAt(mouse.X, mouse.Y));
        else
        {
            var hint = mode == Mode.Text ? L.T("Text erkennen", "Recognise text") : mode == Mode.Code ? L.T("QR-Code lesen", "Read QR code") : null;
            if (await Overlay.Ask(image, all, Grab.Windows(), mode == Mode.PickWindow ? Pick.Window : mode == Mode.Element ? Pick.Element : Pick.Region, hint) is not { } picked) return null;
            rect = picked.Rect;
            window = picked.Window;
            if (picked.Parts is { } parts)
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
        if (window is { Rounded: true } && s.RoundCorners && rect.Width == window.Rect.Width && rect.Height == window.Rect.Height)
            cut = Grab.Rounded(cut, 8 * Grab.ScaleAt(window.Rect.X + rect.Width / 2, window.Rect.Y + rect.Height / 2));
        var title = window?.Title is { Length: > 0 } t ? t : Grab.Describe(front)?.Title ?? "";
        return new Shot(cut, title) { Origin = new(rect.X + all.X, rect.Y + all.Y, rect.Width, rect.Height) };
    }
}
