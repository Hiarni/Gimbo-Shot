using System.Windows;
using GimboShot.Editor;

namespace GimboShot.Output;

/// <summary>Fragt nach, bevor ein Bild mit einer IBAN oder Kartennummer in eine E-Mail oder die Zwischenablage geht.</summary>
internal static class Guard
{
    public enum Answer { Go, Stop, Cover }

    /// <param name="mail">E-Mail; sonst Kopieren.</param>
    public static async Task<Answer> Ask(Shot shot, bool mail, Window? owner)
    {
        if (App.Settings.WarnBefore == "off" || App.Settings.WarnBefore == "mail" && !mail || !Reader.Available) return Answer.Go;
        List<Finding> found;
        var editor = owner as EditorWindow;
        var (picture, revision) = (editor?.Doc.Image, editor?.Doc.Revision);
        try
        {
            found = await Find(shot.Image);
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or OutOfMemoryException)
        {
            App.Log(e); // am Lesen soll das Weitergeben nicht scheitern
            return Answer.Go;
        }
        if (found.Count == 0) return Answer.Go;
        await Capture.Overlay.Gone();
        var kinds = found.Select(f => f.Kind).Distinct().ToList();
        var title = kinds.Count > 1 ? L.T("IBAN und Kartennummer auf dem Bild", "IBAN and card number in the picture") : L.T(Secrets.Name(kinds[0]) + " auf dem Bild", Secrets.Name(kinds[0]) + " in the picture");
        var what = string.Join(", ", found.Take(3).Select(f => Mask(f.Text))) + (found.Count > 3 ? L.T($" und {found.Count - 3} weitere", $" and {found.Count - 3} more") : "");
        var one = found.Count == 1;
        var text = what + (mail ? L.T(one ? " ist lesbar. Trotzdem per E-Mail senden?" : " sind lesbar. Trotzdem per E-Mail senden?", one ? " is readable. Send it by email anyway?" : " are readable. Send them by email anyway?")
            : L.T(one ? " ist lesbar. Trotzdem kopieren?" : " sind lesbar. Trotzdem kopieren?", one ? " is readable. Copy it anyway?" : " are readable. Copy anyway?"));
        switch (Ui.Ask(owner is { IsLoaded: true } ? owner : null, title, text, L.T("Schwärzen", "Black out"), mail ? L.T("Trotzdem senden", "Send anyway") : L.T("Trotzdem kopieren", "Copy anyway"), L.T("Abbrechen", "Cancel")))
        {
            case 0:
                if (editor is not { IsLoaded: true }) // auch wenn er inzwischen geschlossen wurde
                {
                    editor = new EditorWindow(shot);
                    editor.Show();
                    editor.Cover(found);
                }
                else if (editor.Doc.Image != picture || editor.Doc.Revision != revision) await Again(editor);
                else editor.Cover(found);
                return Answer.Cover;
            case 1:
                return Answer.Go;
            default:
                return Answer.Stop;
        }
    }

    /// <summary>Zweifach genügt für Ziffern und ist bei einem ganzen Bildschirm mehrmals so schnell; neben der Oberfläche, denn kopiert wird ständig.</summary>
    private static async Task<List<Finding>> Find(System.Windows.Media.Imaging.BitmapSource image) =>
        [.. Secrets.In(image.IsFrozen ? await Task.Run(() => Reader.Lines(image, 2)) : await Reader.Lines(image, 2)).Where(Secrets.Grave)];

    /// <summary>Während des Lesens wurde weitergearbeitet, etwa zugeschnitten: die alten Stellen lägen daneben und täuschten Sicherheit vor.</summary>
    private static async Task Again(EditorWindow w)
    {
        List<Finding> found = [];
        w.IsEnabled = false;
        try
        {
            found = await Find(w.Doc.Flatten());
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or OutOfMemoryException)
        {
            App.Log(e);
        }
        finally
        {
            w.IsEnabled = true;
        }
        if (found.Count > 0) w.Cover(found);
        else Ui.Ask(w, L.T("Nichts geschwärzt", "Nothing blacked out"), L.T("Das Bild wurde inzwischen geändert, die Stelle ist darauf nicht mehr zu finden. Bitte sieh selbst nach.", "The picture has changed in the meantime and the place can't be found on it any more. Please check for yourself."), "OK");
    }

    /// <summary>Anfang und Ende genügen zum Wiedererkennen; die Meldung selbst soll nichts verraten.</summary>
    internal static string Mask(string s)
    {
        var c = string.Concat(s.Where(char.IsLetterOrDigit));
        return c.Length < 9 ? "••••" : c[..4] + " •••• " + c[^4..];
    }
}
