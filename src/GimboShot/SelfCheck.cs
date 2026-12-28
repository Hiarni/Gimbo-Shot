using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;
using GimboShot.Output;
using GimboShot.Services;

namespace GimboShot;

/// <summary>Prüft die fertige Einzel-EXE im Bau: Signatur, Zeichnen, Bildformate, Projektdatei und eingebaute Dateien.</summary>
internal static class SelfCheck
{
    public static void Run()
    {
        AppUpdate.SelfCheck();
        void Need(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Selbsttest: " + what);
        }
        var img = BitmapSource.Create(120, 80, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat((byte)255, 120 * 80 * 4).ToArray(), 480);
        var doc = new Doc(img);
        doc.Shapes.Add(new Shape { Kind = Kind.Rect, X = 10, Y = 10, W = 60, H = 40, Stroke = "#FFFF0000", Thick = 6, Shadow = false });
        doc.Shapes.Add(new Shape { Kind = Kind.Text, X = 10, Y = 10, W = 60, H = 40, Text = "Aa" });
        var flat = doc.Flatten();
        foreach (var f in ImageFiles.Formats) Need(ImageFiles.Encode(flat, f, 90).Length > 100, f);
        var back = ImageFiles.Read(new MemoryStream(ImageFiles.Encode(flat, "png", 90)));
        var px = new byte[4];
        back.CopyPixels(new Int32Rect(40, 10, 1, 1), px, 4, 0);
        Need(back.PixelWidth == 120 && px[2] > 200 && px[1] < 60, "Rechteck fehlt im Bild");
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + Project.Extension);
        try
        {
            Project.Save(doc, file);
            Need(Project.Load(file).Shapes.Count == 2, "Projektdatei");
        }
        finally
        {
            File.Delete(file);
        }
        // Gehört der QR-Leser wirklich zur Einzel-EXE?
        var code = new ZXing.QrCode.QRCodeWriter().encode("Gimbo Shot", ZXing.BarcodeFormat.QR_CODE, 120, 120);
        var dots = new byte[120 * 120 * 4];
        for (var i = 0; i < 120 * 120; i++) dots.AsSpan(i * 4, 4).Fill(code[i % 120, i / 120] ? (byte)0 : (byte)255);
        for (var i = 3; i < dots.Length; i += 4) dots[i] = 255;
        Need(Codes.Read(BitmapSource.Create(120, 120, 96, 96, PixelFormats.Bgra32, null, dots, 480)) is ["Gimbo Shot"], "QR-Code");
        Need(ChangelogNotes.Load().Count > 0, "Changelog fehlt");
        Need(Application.GetResourceStream(new Uri("pack://application:,,,/GimboShot;component/Assets/klick.wav")) != null, "Ton fehlt");
        // Fenster einmal aufbauen: fehlende Stile oder DLLs fallen sonst erst beim Nutzer auf
        Design.Apply("dark");
        new EditorWindow(new Shot(img, "Test")).Measure(new(900, 600));
        foreach (var p in new[] { "capture", "video", "history", "presets", "keys" }) new SettingsWindow(p).Measure(new(900, 600));
        new HistoryWindow().Measure(new(900, 600));
        new CompareWindow(new Shot(img, "a"), new Shot(flat, "b")).Measure(new(900, 600));
        // Das eingebaute FFmpeg entpacken und einmal wirklich benutzen: Encoder, Filter, GIF
        if (Video.Ffmpeg.Built || Environment.GetEnvironmentVariable("FFMPEG_DIR") is { Length: > 0 })
        {
            var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
            try
            {
                Task.Run(async () =>
                {
                    var a = Path.Combine(dir, "a.mp4");
                    await Video.Ffmpeg.Run(["-f", "lavfi", "-i", "testsrc=s=320x200:r=30:d=1", "-f", "lavfi", "-i", "sine=d=1", "-pix_fmt", "yuv420p", .. Video.Ffmpeg.Encoder(null, "normal"), "-c:a", "aac", a]);
                    var film = await Video.Film.Open(a);
                    Need(film is { Width: 320, Height: 200, HasSound: true }, "Video");
                    await film.Save(Path.Combine(dir, "b.gif"), new(true, 0.2, 0.8, "normal", 160, 10));
                    Need(App.Moves(Path.Combine(dir, "b.gif")), "GIF");
                    var filters = await Video.Ffmpeg.Text("-filters");
                    Need(filters.Contains(" gfxcapture ") && (await Video.Ffmpeg.Text("-devices")).Contains(" gdigrab "), "Bildschirmaufnahme fehlt in FFmpeg");
                }).GetAwaiter().GetResult();
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
        var pdf = Pdf.Guide("Prüfung", [("Schritt", flat)]);
        Need(pdf.Length > 2000 && pdf[0] == '%', "PDF");
    }
}
