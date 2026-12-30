using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;
using Microsoft.Win32;

namespace GimboShot.Output;

/// <summary>Eine Aufnahme auf dem Weg zu ihren Zielen.</summary>
public sealed class Shot(BitmapSource image, string title)
{
    public BitmapSource Image { get; set; } = image;
    public string Title { get; } = title;
    public DateTime Time { get; init; } = DateTime.Now;
    /// <summary>Wo das Bild schon liegt, sonst null.</summary>
    public string? Path { get; set; }
    /// <summary>Wo auf dem Bildschirm das Bild herkommt, in Pixeln; null bei Dateien und bearbeiteten Bildern.</summary>
    public Int32Rect? Origin { get; init; }
    /// <summary>Ordner und Format einer Vorlage; null heißt wie eingestellt.</summary>
    public string? Folder { get; set; }
    public string? Format { get; set; }
    /// <summary>Kopie im Verlauf, solange die Aufnahme nirgends gespeichert ist.</summary>
    public (Services.Entry Entry, Task Writing)? Kept { get; set; }
    /// <summary>Antwort auf die letzte Warnung vor dem Weitergeben.</summary>
    internal Guard.Answer Asked { get; set; }
}

/// <summary>Wohin eine Aufnahme gehen kann.</summary>
public sealed record Target(string Id, string Glyph, string Name);

public static class Targets
{
    public static List<Target> All()
    {
        List<Target> list =
        [
            new("editor", "\uE70F", L.T("Im Editor öffnen", "Open in editor")),
            new("file", "\uE74E", L.T("Speichern", "Save")),
            new("saveas", "\uE792", L.T("Speichern unter …", "Save as …")),
            new("clip", "\uE8C8", L.T("In die Zwischenablage", "Copy to clipboard")),
            new("pin", "\uE718", L.T("Anheften", "Pin to screen")),
            new("text", "\uE8D2", L.T("Text erkennen", "Recognise text")),
            new("table", "\uE80A", L.T("Tabelle kopieren", "Copy table")),
            new("code", "\uED14", L.T("QR-Code lesen", "Read QR code")),
            new("print", "\uE749", L.T("Drucken …", "Print …")),
            new("mail", "\uE715", L.T("Per E-Mail …", "By email …")),
        ];
        foreach (var a in App.Settings.Apps.Where(a => a.Name.Length > 0)) list.Add(new("app:" + a.Name, "\uE8A7", a.Name));
        return list;
    }

    /// <summary>Alle gewählten Ziele der Reihe nach; steht das Auswahlmenü dabei oder ist nichts gewählt, fragt es.</summary>
    public static async Task RunChosen(Shot shot, List<string>? chosen = null)
    {
        chosen ??= App.Settings.Targets;
        var known = All().Select(t => t.Id).ToHashSet();
        var ids = chosen.Where(known.Contains).ToList();
        if (ids.Count == 0 || chosen.Contains("picker"))
        {
            new TargetMenu(shot).Open();
            return;
        }
        // Speichern zuerst: E-Mail, Programme und Meldung nehmen dann dieselbe Datei; der Editor danach, damit er vorn liegt; E-Mail zuletzt, sie wartet, bis die Nachricht weg ist
        var asked = Guard.Answer.Go;
        foreach (var id in ids.OrderBy(i => i == "file" ? 0 : i == "editor" ? 2 : i == "mail" ? 3 : 1).ToList())
        {
            if (asked != Guard.Answer.Go && id == "mail" || asked == Guard.Answer.Cover && id == "editor") continue; // schon entschieden, und im Editor steht sie schon
            await Run(id, shot);
            if (shot.Asked != Guard.Answer.Go) asked = shot.Asked;
        }
        if (asked == Guard.Answer.Stop && shot.Path == null && !ids.Contains("editor")) new TargetMenu(shot).Open(); // sonst wäre sie weg
    }

    /// <returns>Ob die Aufnahme angekommen ist.</returns>
    public static async Task<bool> Run(string id, Shot shot, Window? owner = null)
    {
        shot.Asked = Guard.Answer.Go;
        try
        {
            if (id is "mail" or "clip" && (shot.Asked = await Guard.Ask(shot, id == "mail", owner)) != Guard.Answer.Go)
                return shot.Asked == Guard.Answer.Cover && owner is not EditorWindow; // steht dann abgedeckt im Editor
            switch (id)
            {
                case "editor":
                    await Capture.Overlay.Gone();
                    new EditorWindow(shot).Show();
                    return true;
                case "file":
                    Save(shot);
                    Toast.Show(shot.Image, L.T("Gespeichert", "Saved"), System.IO.Path.GetFileName(shot.Path!), shot.Path, routine: true);
                    return true;
                case "saveas":
                    return SaveAs(shot, owner);
                case "clip":
                    await Copy(shot.Image);
                    Toast.Show(shot.Image, L.T("In der Zwischenablage", "Copied"), $"{shot.Image.PixelWidth} × {shot.Image.PixelHeight}", shot.Path, routine: true);
                    return true;
                case "pin":
                    await Capture.Overlay.Gone();
                    new PinWindow(shot).Show();
                    return true;
                case "text":
                    return await Text(shot);
                case "table":
                    return await Table(shot);
                case "code":
                    return await Code(shot);
                case "print":
                    return Print(shot);
                case "mail":
                    return await Mail(shot);
                default:
                    if (App.Settings.Apps.FirstOrDefault(a => "app:" + a.Name == id) is not { } app) return false;
                    var file = shot.Path ?? Temp(shot);
                    Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(app.Exe), app.Args.Replace("{0}", file)) { UseShellExecute = true })?.Dispose();
                    return true;
            }
        }
        catch (Exception e)
        {
            App.Log(e);
            Toast.Show(shot.Image, L.T("Das hat nicht geklappt", "That didn't work"), e.Message, null, error: true);
            // Die Aufnahme darf nicht verloren gehen: im Editor kann man es anders versuchen
            if (owner == null && id != "editor")
            {
                await Capture.Overlay.Gone();
                new EditorWindow(shot).Show();
            }
            return false;
        }
    }

    public static void Save(Shot shot)
    {
        var s = App.Settings;
        var path = ImageFiles.Free(System.IO.Path.Combine(shot.Folder ?? s.Folder, ImageFiles.Name(s.Pattern, shot.Title, shot.Time, s.Counter) + "." + (shot.Format ?? s.Format)));
        ImageFiles.Write(shot.Image, path, s.Quality);
        if (s.Pattern.Contains("${NUM}")) s.Counter++;
        Saved(shot, path);
    }

    private static void Saved(Shot shot, string path)
    {
        shot.Path = path;
        App.Remember(shot, path);
        if (App.Settings.CopyPath) _ = SetClipboard(new DataObject(DataFormats.UnicodeText, path));
    }

    private static bool SaveAs(Shot shot, Window? owner)
    {
        var s = App.Settings;
        var dlg = SaveDialog(shot, owner);
        if (dlg.ShowDialog(owner) != true) return false;
        var i = dlg.FilterIndex - 1;
        var path = ImageFiles.WithExtension(dlg.FileName, i >= ImageFiles.Formats.Length ? Project.Extension : "." + ImageFiles.Formats[Math.Max(0, i)], owner is EditorWindow ? [Project.Extension] : []);
        if (path != dlg.FileName) path = ImageFiles.Free(path); // nach dem Überschreiben hat Windows nur beim Namen ohne Endung gefragt
        if (owner is EditorWindow e && path.EndsWith(Project.Extension, StringComparison.OrdinalIgnoreCase))
        {
            Project.Save(e.Doc, path);
            shot.Path = path;
        }
        else
        {
            ImageFiles.Write(shot.Image, path, s.Quality);
            Saved(shot, path);
        }
        Toast.Show(shot.Image, L.T("Gespeichert", "Saved"), System.IO.Path.GetFileName(path), path, routine: true);
        return true;
    }

    /// <summary>Ordner und Format der Vorlage gehen vor.</summary>
    internal static SaveFileDialog SaveDialog(Shot shot, Window? owner)
    {
        var s = App.Settings;
        var filter = "PNG|*.png|JPEG|*.jpg|BMP|*.bmp|GIF|*.gif|TIFF|*.tif|WebP|*.webp"; // Reihenfolge wie ImageFiles.Formats
        if (owner is EditorWindow) filter += L.T("|Gimbo-Shot-Projekt (weiter bearbeitbar)|*", "|Gimbo Shot project (stays editable)|*") + Project.Extension;
        return new()
        {
            Title = L.T("Aufnahme speichern", "Save capture"),
            Filter = filter,
            FilterIndex = Array.IndexOf(ImageFiles.Formats, shot.Format ?? s.Format) + 1,
            FileName = System.IO.Path.GetFileName(ImageFiles.Name(s.Pattern, shot.Title, shot.Time, s.Counter)),
            InitialDirectory = Directory.Exists(shot.Folder) ? shot.Folder : Directory.Exists(s.Folder) ? s.Folder : "",
            AddExtension = true,
        };
    }

    /// <summary>Als Bild für alle Programme und als PNG für jene, die Transparenz können.</summary>
    public static Task Copy(BitmapSource img)
    {
        var d = new DataObject();
        d.SetImage(ImageFiles.Opaque(img));
        d.SetData("PNG", new MemoryStream(ImageFiles.Encode(img, "png", 100)));
        return SetClipboard(d);
    }

    /// <summary>Gespeicherte Aufnahme kopieren: Bilder als Bild, Videos und bewegte GIFs als Datei.</summary>
    public static async Task CopyFile(string file, Window? owner = null)
    {
        if (Video.Film.Is(file) || file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) && App.Moves(file))
        {
            await SetClipboard(Video.Deliver.Files(file));
            return;
        }
        var image = ImageFiles.Read(file);
        if (await Guard.Ask(new Shot(image, System.IO.Path.GetFileNameWithoutExtension(file)) { Path = file }, false, owner) == Guard.Answer.Go) await Copy(image);
    }

    /// <summary>Tests lassen die Zwischenablage in Ruhe.</summary>
    internal static Action<DataObject> Put { get; set; } = d => Clipboard.SetDataObject(d, true);

    /// <summary>Andere Programme halten die Zwischenablage oft kurz offen: ein paarmal versuchen.</summary>
    public static async Task SetClipboard(DataObject d)
    {
        for (var i = 0; ; i++)
            try
            {
                Put(d);
                return;
            }
            catch (ExternalException) when (i < 3) // Windows selbst wartet dabei jedes Mal schon eine Sekunde
            {
                await Task.Delay(80);
            }
    }

    private static string TempDir => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Gimbo Shot");

    internal static string Temp(Shot shot)
    {
        var name = System.IO.Path.GetFileName(ImageFiles.Name(App.Settings.Pattern, shot.Title, shot.Time, App.Settings.Counter));
        var path = ImageFiles.Free(System.IO.Path.Combine(TempDir, name + "." + (shot.Format ?? App.Settings.Format)));
        ImageFiles.Write(shot.Image, path, App.Settings.Quality);
        return path;
    }

    /// <summary>Zwischendateien für E-Mail und andere Programme nach zwei Tagen wegräumen.</summary>
    public static void CleanTemp()
    {
        try
        {
            if (!Directory.Exists(TempDir)) return;
            foreach (var f in Directory.GetFiles(TempDir))
                if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-2)) File.Delete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // noch in Benutzung: beim nächsten Start
        }
    }

    private static bool Print(Shot shot)
    {
        var dlg = new PrintDialog();
        if (shot.Image.PixelWidth > shot.Image.PixelHeight) dlg.PrintTicket.PageOrientation = System.Printing.PageOrientation.Landscape;
        if (dlg.ShowDialog() != true) return false;
        const double margin = 38; // 1 cm
        double w = dlg.PrintableAreaWidth - 2 * margin, h = dlg.PrintableAreaHeight - 2 * margin;
        var k = Math.Min(1, Math.Min(w / shot.Image.PixelWidth, h / shot.Image.PixelHeight)); // verkleinern, nie vergrößern
        var size = new Size(shot.Image.PixelWidth * k, shot.Image.PixelHeight * k);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) dc.DrawImage(shot.Image, new Rect(new Point(margin + (w - size.Width) / 2, margin), size));
        dlg.PrintVisual(v, "Gimbo Shot");
        return true;
    }

    public static async Task<string> Read(BitmapSource img) =>
        string.Join(Environment.NewLine, (await Reader.Lines(img)).Select(l => string.Join(' ', l.Select(w => w.Text))));

    private static async Task<bool> Text(Shot shot)
    {
        var text = await Read(shot.Image);
        if (text.Length == 0)
        {
            Toast.Show(shot.Image, L.T("Kein Text gefunden", "No text found"), L.T("Die Zwischenablage bleibt, wie sie war", "The clipboard is unchanged"), null);
            return false;
        }
        await SetClipboard(new DataObject(DataFormats.UnicodeText, text));
        Toast.Show(shot.Image, L.T("Text in der Zwischenablage", "Text copied"), text.ReplaceLineEndings(" "), null);
        return true;
    }

    private static async Task<bool> Table(Shot shot)
    {
        var image = shot.Image;
        if (Tables.From(image.IsFrozen ? await Task.Run(() => Reader.Lines(image)) : await Reader.Lines(image)) is not { } t)
        {
            Toast.Show(shot.Image, L.T("Keine Tabelle gefunden", "No table found"), L.T("Die Zwischenablage bleibt, wie sie war", "The clipboard is unchanged"), null);
            return false;
        }
        await SetClipboard(Tables.Data(t));
        Toast.Show(shot.Image, L.T("Tabelle in der Zwischenablage", "Table copied"), L.T($"{t.Length} Zeilen · {t[0].Length} Spalten", $"{t.Length} rows · {t[0].Length} columns"), null);
        return true;
    }

    private static async Task<bool> Code(Shot shot)
    {
        var image = shot.Image;
        var found = await Task.Run(() => Codes.Read(image));
        if (found.Length == 0)
        {
            Toast.Show(shot.Image, L.T("Kein Code gefunden", "No code found"), L.T("Die Zwischenablage bleibt, wie sie war", "The clipboard is unchanged"), null);
            return false;
        }
        await SetClipboard(new DataObject(DataFormats.UnicodeText, string.Join(Environment.NewLine, found)));
        var link = found.Length == 1 ? Codes.Link(found[0]) : null;
        Toast.Show(shot.Image, found.Length == 1 ? L.T("Code in der Zwischenablage", "Code copied") : L.T($"{found.Length} Codes in der Zwischenablage", $"{found.Length} codes copied"),
            string.Join("  ·  ", found).ReplaceLineEndings(" "), null, link: link);
        return true;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MapiFile { public int Reserved, Flags, Position; public string Path, Name; public IntPtr Type; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MapiMessage { public int Reserved; public string? Subject, Text, Type, Date, Conversation; public int Flags; public IntPtr From; public int RecipCount; public IntPtr Recips; public int FileCount; public IntPtr Files; }

    [DllImport("mapi32.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int MAPISendMailW(IntPtr session, IntPtr hwnd, ref MapiMessage message, int flags, int reserved);

    /// <summary>Neue Nachricht mit Anhang im Standard-Mailprogramm; abgeschickt wird sie nur dort, von Hand.</summary>
    private static async Task<bool> Mail(Shot shot)
    {
        var file = shot.Path ?? Temp(shot);
        var done = new TaskCompletionSource<int>();
        var thread = new Thread(() => // wartet, bis das Mailprogramm fertig ist: nie im Fenster-Thread
        {
            var f = new MapiFile { Position = -1, Path = file, Name = System.IO.Path.GetFileName(file) };
            var p = Marshal.AllocHGlobal(Marshal.SizeOf<MapiFile>());
            try
            {
                Marshal.StructureToPtr(f, p, false);
                var m = new MapiMessage { Subject = System.IO.Path.GetFileNameWithoutExtension(file), FileCount = 1, Files = p };
                done.SetResult(MAPISendMailW(0, 0, ref m, 0x1 | 0x8 /* anmelden, Fenster zeigen */, 0));
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
            finally
            {
                Marshal.DestroyStructure<MapiFile>(p);
                Marshal.FreeHGlobal(p);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var code = await done.Task;
        if (code > 1) throw new InvalidOperationException(L.T("Kein Mailprogramm gefunden, das Anhänge annimmt.", "No mail program found that accepts attachments."));
        return code == 0;
    }
}
