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
        var (title, text, buttons) = Message(found, mail);
        switch (Ui.Ask(Open(owner) ? owner : null, title, text, buttons))
        {
            case 0:
                if (editor != null && Open(editor) && (editor.Doc.Image == picture && editor.Doc.Revision == revision ? found : await Again(editor)) is var here && Open(editor))
                {
                    if (here.Count > 0) editor.Cover(here);
                    if (here.Count < found.Count) Ui.Ask(editor, here.Count == 0 ? L.T("Nichts geschwärzt", "Nothing blacked out") : L.T("Nicht alles geschwärzt", "Not everything blacked out"), L.T("Das Bild wurde inzwischen geändert, und nicht jede Stelle ist darauf noch zu finden. Bitte sieh selbst nach.", "The picture has changed in the meantime, and not every place can still be found on it. Please check for yourself."), "OK");
                }
                else // kein Editor, oder er wurde inzwischen geschlossen
                {
                    editor = new EditorWindow(shot);
                    editor.Show();
                    editor.Cover(found);
                }
                return Answer.Cover;
            case 1:
                return Answer.Go;
            default:
                return Answer.Stop;
        }
    }

    /// <summary>Überschrift, Text und Knöpfe der Warnung.</summary>
    internal static (string Title, string Text, string[] Buttons) Message(List<Finding> found, bool mail)
    {
        var kinds = found.Select(f => f.Kind).Distinct().ToList();
        var title = kinds.Count > 1 ? L.T("IBAN und Kartennummer auf dem Bild", "IBAN and card number in the picture") : L.T(Secrets.Name(kinds[0]) + " auf dem Bild", Secrets.Name(kinds[0]) + " in the picture");
        var what = string.Join(", ", found.Take(3).Select(f => Mask(f.Text))) + (found.Count > 3 ? L.T($" und {found.Count - 3} weitere", $" and {found.Count - 3} more") : "");
        var one = found.Count == 1;
        var text = what + (mail ? L.T(one ? " ist lesbar. Trotzdem per E-Mail senden?" : " sind lesbar. Trotzdem per E-Mail senden?", one ? " is readable. Send it by email anyway?" : " are readable. Send them by email anyway?")
            : L.T(one ? " ist lesbar. Trotzdem kopieren?" : " sind lesbar. Trotzdem kopieren?", one ? " is readable. Copy it anyway?" : " are readable. Copy anyway?"));
        return (title, text, [L.T("Schwärzen", "Black out"), mail ? L.T("Trotzdem senden", "Send anyway") : L.T("Trotzdem kopieren", "Copy anyway"), L.T("Abbrechen", "Cancel")]);
    }

    /// <summary>„IsLoaded“ stimmt nach dem Schließen noch eine Weile, diese Liste nicht.</summary>
    private static bool Open(Window? w) => w != null && Application.Current.Windows.OfType<Window>().Contains(w);

    /// <summary>Zweifach genügt für Ziffern und ist bei einem ganzen Bildschirm mehrmals so schnell; neben der Oberfläche, denn kopiert wird ständig.</summary>
    private static async Task<List<Finding>> Find(System.Windows.Media.Imaging.BitmapSource image) =>
        [.. Secrets.In(image.IsFrozen ? await Task.Run(() => Reader.Lines(image, 2)) : await Reader.Lines(image, 2)).Where(Secrets.Grave)];

    /// <summary>Während des Lesens wurde weitergearbeitet, etwa zugeschnitten: die alten Stellen lägen daneben und täuschten Sicherheit vor.</summary>
    private static async Task<List<Finding>> Again(EditorWindow w)
    {
        w.IsEnabled = false;
        try
        {
            return await Find(w.Doc.Flatten());
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or OutOfMemoryException)
        {
            App.Log(e);
            return [];
        }
        finally
        {
            w.IsEnabled = true;
        }
    }

    /// <summary>Anfang und Ende genügen zum Wiedererkennen; die Meldung selbst soll nichts verraten.</summary>
    internal static string Mask(string s)
    {
        var c = string.Concat(s.Where(char.IsLetterOrDigit));
        return c.Length < 9 ? "••••" : c[..4] + " •••• " + c[^4..];
    }
}
