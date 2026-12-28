using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;
using Microsoft.Win32;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace GimboShot.Output;

/// <summary>Eine Aufnahme auf dem Weg zu ihren Zielen.</summary>
public sealed class Shot(BitmapSource image, string title)
{
    public BitmapSource Image { get; set; } = image;
    public string Title { get; } = title;
    public DateTime Time { get; } = DateTime.Now;
    /// <summary>Wo das Bild schon liegt, sonst null.</summary>
    public string? Path { get; set; }
    /// <summary>Wo auf dem Bildschirm das Bild herkommt, in Pixeln; null bei Dateien und bearbeiteten Bildern.</summary>
    public Int32Rect? Origin { get; init; }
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
            new("print", "\uE749", L.T("Drucken …", "Print …")),
            new("mail", "\uE715", L.T("Per E-Mail …", "By email …")),
        ];
        foreach (var a in App.Settings.Apps.Where(a => a.Name.Length > 0)) list.Add(new("app:" + a.Name, "\uE8A7", a.Name));
        return list;
    }

    /// <summary>Alle gewählten Ziele der Reihe nach; steht das Auswahlmenü dabei oder ist nichts gewählt, fragt es.</summary>
    public static async Task RunChosen(Shot shot)
    {
        var known = All().Select(t => t.Id).ToHashSet();
        var ids = App.Settings.Targets.Where(known.Contains).ToList();
        if (ids.Count == 0 || App.Settings.Targets.Contains("picker"))
        {
            new TargetMenu(shot).Open();
            return;
        }
        // Speichern zuerst: E-Mail, Programme und Meldung nehmen dann dieselbe Datei; der Editor zuletzt, damit er vorn liegt
        foreach (var id in ids.OrderBy(i => i == "file" ? 0 : i == "editor" ? 2 : 1)) await Run(id, shot);
    }

    /// <returns>Ob die Aufnahme angekommen ist.</returns>
    public static async Task<bool> Run(string id, Shot shot, Window? owner = null)
    {
        try
        {
            switch (id)
            {
                case "editor":
                    new EditorWindow(shot).Show();
                    return true;
                case "file":
                    Save(shot);
                    Toast.Show(shot.Image, L.T("Gespeichert", "Saved"), System.IO.Path.GetFileName(shot.Path!), shot.Path);
                    return true;
                case "saveas":
                    return SaveAs(shot, owner);
                case "clip":
                    await Copy(shot.Image);
                    Toast.Show(shot.Image, L.T("In der Zwischenablage", "Copied"), $"{shot.Image.PixelWidth} × {shot.Image.PixelHeight}", shot.Path);
                    return true;
                case "pin":
                    new PinWindow(shot).Show();
                    return true;
                case "text":
                    return await Text(shot);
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
            if (owner == null && id != "editor") new EditorWindow(shot).Show();
            return false;
        }
    }

    public static void Save(Shot shot)
    {
        var s = App.Settings;
        var path = ImageFiles.Free(System.IO.Path.Combine(s.Folder, ImageFiles.Name(s.Pattern, shot.Title, shot.Time, s.Counter) + "." + s.Format));
        ImageFiles.Write(shot.Image, path, s.Quality);
        if (s.Pattern.Contains("${NUM}")) s.Counter++;
        Saved(shot, path);
    }

    private static void Saved(Shot shot, string path)
    {
        shot.Path = path;
        App.Remember(path);
        if (App.Settings.CopyPath) _ = SetClipboard(new DataObject(DataFormats.UnicodeText, path));
    }

    private static bool SaveAs(Shot shot, Window? owner)
    {
        var s = App.Settings;
        var filter = "PNG|*.png|JPEG|*.jpg|BMP|*.bmp|GIF|*.gif|TIFF|*.tif"; // Reihenfolge wie ImageFiles.Formats
        if (owner is EditorWindow) filter += L.T("|Gimbo-Shot-Projekt (weiter bearbeitbar)|*", "|Gimbo Shot project (stays editable)|*") + Project.Extension;
        var dlg = new SaveFileDialog
        {
            Title = L.T("Aufnahme speichern", "Save capture"),
            Filter = filter,
            FilterIndex = Array.IndexOf(ImageFiles.Formats, s.Format) + 1,
            FileName = System.IO.Path.GetFileName(ImageFiles.Name(s.Pattern, shot.Title, shot.Time, s.Counter)),
            InitialDirectory = Directory.Exists(s.Folder) ? s.Folder : "",
            AddExtension = true,
        };
        if (dlg.ShowDialog(owner) != true) return false;
        if (owner is EditorWindow e && dlg.FileName.EndsWith(Project.Extension, StringComparison.OrdinalIgnoreCase)) Project.Save(e.Doc, dlg.FileName);
        else
        {
            ImageFiles.Write(shot.Image, dlg.FileName, s.Quality);
            Saved(shot, dlg.FileName);
        }
        Toast.Show(shot.Image, L.T("Gespeichert", "Saved"), System.IO.Path.GetFileName(dlg.FileName), dlg.FileName);
        return true;
    }

    /// <summary>Als Bild für alle Programme und als PNG für jene, die Transparenz können.</summary>
    public static Task Copy(BitmapSource img)
    {
        var d = new DataObject();
        d.SetImage(ImageFiles.Opaque(img));
        d.SetData("PNG", new MemoryStream(ImageFiles.Encode(img, "png", 100)));
        return SetClipboard(d);
    }

    /// <summary>Andere Programme halten die Zwischenablage oft kurz offen: ein paarmal versuchen.</summary>
    public static async Task SetClipboard(DataObject d)
    {
        for (var i = 0; ; i++)
            try
            {
                Clipboard.SetDataObject(d, true);
                return;
            }
            catch (ExternalException) when (i < 10)
            {
                await Task.Delay(80);
            }
    }

    private static string TempDir => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Gimbo Shot");

    private static string Temp(Shot shot)
    {
        var name = System.IO.Path.GetFileName(ImageFiles.Name(App.Settings.Pattern, shot.Title, shot.Time, App.Settings.Counter));
        var path = ImageFiles.Free(System.IO.Path.Combine(TempDir, name + "." + App.Settings.Format));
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

    /// <summary>Texterkennung von Windows, ganz ohne Internet; das Ergebnis liegt danach in der Zwischenablage.</summary>
    public static async Task<string> Read(BitmapSource img)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new InvalidOperationException(L.T("In Windows ist keine Texterkennung installiert (Einstellungen › Zeit und Sprache › Sprache).", "Windows has no text recognition installed (Settings › Time & language › Language)."));
        var max = (double)OcrEngine.MaxImageDimension / Math.Max(img.PixelWidth, img.PixelHeight);
        var scale = Math.Min(max, 2); // Bildschirmschrift ist klein: doppelt so groß wird sie deutlich besser erkannt
        var big = new FormatConvertedBitmap(new TransformedBitmap(ImageFiles.Opaque(img), new ScaleTransform(scale, scale)), PixelFormats.Bgra32, null, 0);
        var px = new byte[big.PixelWidth * 4 * big.PixelHeight];
        big.CopyPixels(px, big.PixelWidth * 4, 0);
        using var soft = SoftwareBitmap.CreateCopyFromBuffer(px.AsBuffer(), BitmapPixelFormat.Bgra8, big.PixelWidth, big.PixelHeight, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(soft);
        return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));
    }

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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MapiFile { public int Reserved, Flags, Position; public string Path, Name; public IntPtr Type; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MapiMessage { public int Reserved; public string? Subject, Text, Type, Date, Conversation; public int Flags; public IntPtr From; public int RecipCount; public IntPtr Recips; public int FileCount; public IntPtr Files; }

    [DllImport("mapi32.dll", CharSet = CharSet.Unicode)]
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
