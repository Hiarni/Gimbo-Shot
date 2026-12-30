using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace GimboShot.Output;

/// <summary>Ein erkanntes Wort und seine Stelle im Bild.</summary>
public sealed record Word(string Text, Rect Box);

/// <summary>Texterkennung von Windows, ganz ohne Internet.</summary>
public static class Reader
{
    public static bool Available => OcrEngine.TryCreateFromUserProfileLanguages() != null;

    /// <summary>Zeilen von oben nach unten. Hohe Bilder werden in Streifen gelesen, sonst müsste die Schrift dafür zu klein werden.</summary>
    /// <param name="grow">So stark wird höchstens vergrößert. Kleine Bildschirmschrift wird dreimal so groß deutlich besser erkannt, es dauert aber auch viel länger.</param>
    public static async Task<List<Word[]>> Lines(BitmapSource img, double grow = 3)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new InvalidOperationException(L.T("In Windows ist keine Texterkennung installiert (Einstellungen › Zeit und Sprache › Sprache).", "Windows has no text recognition installed (Settings › Time & language › Language)."));
        const int overlap = 120;
        double max = OcrEngine.MaxImageDimension, scale = Math.Min(grow, max / img.PixelWidth);
        int strip = Math.Min(2000, (int)(max / scale)), step = strip - overlap, h = img.PixelHeight;
        var opaque = ImageFiles.Opaque(img);
        var lines = new List<Word[]>();
        for (var top = 0; ; top += step)
        {
            var last = top + strip >= h;
            var part = h <= strip ? opaque : Grab.Crop(opaque, new(0, top, img.PixelWidth, Math.Min(strip, h - top)));
            var big = new FormatConvertedBitmap(new TransformedBitmap(part, new ScaleTransform(scale, scale)), PixelFormats.Bgra32, null, 0);
            int bw = big.PixelWidth, bh = big.PixelHeight; // nach dem Warten geht es vielleicht in einem anderen Thread weiter, dort ist das Bild tabu
            var px = new byte[bw * 4 * bh];
            big.CopyPixels(px, bw * 4, 0);
            using var soft = SoftwareBitmap.CreateCopyFromBuffer(px.AsBuffer(), BitmapPixelFormat.Bgra8, bw, bh, BitmapAlphaMode.Premultiplied);
            var result = await engine.RecognizeAsync(soft);
            // Bei schiefen Fotos liefert Windows die Stellen im gerade gedrehten Bild: zurück auf das echte
            var turn = Matrix.Identity;
            turn.RotateAt(result.TextAngle ?? 0, bw / 2.0, bh / 2.0);
            foreach (var line in result.Lines)
            {
                var words = line.Words.Select(w =>
                {
                    var b = Rect.Transform(new Rect(w.BoundingRect.X, w.BoundingRect.Y, w.BoundingRect.Width, w.BoundingRect.Height), turn);
                    return new Word(w.Text, new(b.X / scale, b.Y / scale + top, b.Width / scale, b.Height / scale));
                }).ToArray();
                if (words.Length == 0) continue;
                // Im überlappenden Stück zählt jede Zeile nur in dem Streifen, in dem ihre Mitte weiter innen liegt
                var mid = words.Average(w => w.Box.Y + w.Box.Height / 2);
                if (top > 0 && mid < top + overlap / 2 || !last && mid >= top + step + overlap / 2) continue;
                lines.Add(words);
            }
            if (last) return lines;
        }
    }
}
