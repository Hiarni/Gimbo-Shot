using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Output;

/// <summary>Dateinamen aus dem Muster und Bilder lesen und schreiben.</summary>
public static partial class ImageFiles
{
    public static readonly string[] Formats = ["png", "jpg", "bmp", "gif", "tif", "webp"];

    // Platzhalter wie bei Greenshot: ${YYYY}, ${title} oder ${capturetime:d"yyyy-MM-dd"}
    [GeneratedRegex("""\$\{(?<name>[A-Za-z]+)(?::d"(?<format>[^"]*)")?\}""")]
    private static partial Regex Token();

    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Reserved();

    /// <summary>Dateiname ohne Endung; „\“ im Muster legt Unterordner an, im Fenstertitel nicht.</summary>
    public static string Name(string pattern, string title, DateTime t, int counter)
    {
        var inv = CultureInfo.InvariantCulture;
        var text = Token().Replace(pattern, m => m.Groups["name"].Value switch
        {
            "YYYY" => t.ToString("yyyy", inv),
            "MM" => t.ToString("MM", inv),
            "DD" => t.ToString("dd", inv),
            "hh" => t.ToString("HH", inv),
            "mm" => t.ToString("mm", inv),
            "ss" => t.ToString("ss", inv),
            "capturetime" or "now" => Clean(Time(t, m.Groups["format"].Value)),
            "NUM" => counter.ToString("D6", inv),
            "title" => Clean(title),
            "user" => Clean(Environment.UserName),
            "hostname" => Clean(Environment.MachineName),
            _ => m.Value,
        });
        var parts = text.Split('\\', '/').Select(Clean).Where(p => p.Length > 0).ToArray();
        return parts.Length > 0 ? Path.Combine(parts) : t.ToString("yyyy-MM-dd HH_mm_ss", inv);
    }

    private static string Time(DateTime t, string format)
    {
        try
        {
            return t.ToString(format.Length > 0 ? format : "yyyy-MM-dd HH_mm_ss", CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return t.ToString("yyyy-MM-dd HH_mm_ss", CultureInfo.InvariantCulture);
        }
    }

    private static string Clean(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        var b = new StringBuilder();
        foreach (var c in s) b.Append(bad.Contains(c) ? '_' : c);
        var r = b.ToString().Trim().TrimEnd('.', ' ');
        if (r.Length > 110)
        {
            var cut = char.IsHighSurrogate(r[109]) ? 109 : 110;
            r = r[..cut].TrimEnd('.', ' ');
        }
        return Reserved().IsMatch(r) ? "_" + r : r;
    }

    /// <summary>Freier Name: hängt „ (2)“ an, statt etwas zu überschreiben.</summary>
    public static string Free(string path)
    {
        if (!File.Exists(path)) return path;
        var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        for (var i = 2; ; i++)
            if ($"{stem} ({i}){Path.GetExtension(path)}" is var p && !File.Exists(p)) return p;
    }

    /// <summary>Durchsichtige Stellen auf Weiß, für Formate und Programme ohne Transparenz.</summary>
    public static BitmapSource Opaque(BitmapSource img)
    {
        if (img.Format == PixelFormats.Bgr32 || img.Format == PixelFormats.Bgr24) return img;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            var r = new Rect(0, 0, img.PixelWidth, img.PixelHeight);
            dc.DrawRectangle(Brushes.White, null, r);
            dc.DrawImage(img, r);
        }
        var b = new RenderTargetBitmap(img.PixelWidth, img.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var o = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
        o.Freeze();
        return o;
    }

    public static byte[] Encode(BitmapSource img, string format, int quality)
    {
        if (format == "webp") return WebP(img, quality);
        BitmapEncoder e = format switch
        {
            "jpg" or "jpeg" => new JpegBitmapEncoder { QualityLevel = Math.Clamp(quality, 1, 100) },
            "bmp" => new BmpBitmapEncoder(),
            "gif" => new GifBitmapEncoder(),
            "tif" or "tiff" => new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw },
            _ => new PngBitmapEncoder(),
        };
        e.Frames.Add(BitmapFrame.Create(format is "png" or "tif" or "tiff" ? img : Opaque(img)));
        using var ms = new MemoryStream();
        e.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Windows kann WebP nur lesen, geschrieben wird es vom eingebauten FFmpeg. 100 heißt ohne Verlust; Durchsichtiges bleibt.</summary>
    private static byte[] WebP(BitmapSource img, int quality)
    {
        int w = img.PixelWidth, h = img.PixelHeight;
        if (Math.Max(w, h) > 16383) throw new InvalidOperationException(L.T($"WebP geht nur bis 16383 Pixel je Seite, das Bild hat {w} × {h}. Speichere es als PNG.", $"WebP is limited to 16383 pixels per side, the image has {w} × {h}. Save it as PNG."));
        var c = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
        var px = new byte[w * 4 * h];
        c.CopyPixels(px, w * 4, 0);
        string[] how = quality >= 100 ? ["-lossless", "1"] : ["-quality", $"{Math.Clamp(quality, 1, 99)}"];
        return Task.Run(() => Video.Ffmpeg.Pipe(["-f", "rawvideo", "-pixel_format", "bgra", "-video_size", $"{w}x{h}", "-i", "pipe:0", "-frames:v", "1", "-c:v", "libwebp", .. how, "-f", "image2pipe", "pipe:1"], px)).GetAwaiter().GetResult();
    }

    /// <summary>Tests tun so, als fehlte Windows der WebP-Leser (ältere Windows 10, N-Fassungen).</summary>
    internal static bool? ReadsWebP { get; set; }

    /// <summary>Bilddatei, die Windows sicher lesen kann: fehlt ihm der WebP-Leser, übersetzt das eingebaute FFmpeg.</summary>
    internal static byte[] Readable(byte[] data)
    {
        if (data.Length < 16 || !data.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !data.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return data;
        if (ReadsWebP ??= Known()) return data;
        try
        {
            return Task.Run(() => Video.Ffmpeg.Pipe(["-f", "webp_pipe", "-i", "pipe:0", "-frames:v", "1", "-f", "image2pipe", "-c:v", "png", "pipe:1"], data)).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            throw new NotSupportedException(e.Message, e); // damit rechnet jeder, der ein Bild liest
        }
        bool Known()
        {
            try
            {
                using var ms = new MemoryStream(data);
                return BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0].PixelWidth > 0;
            }
            catch (Exception e) when (e is NotSupportedException or FileFormatException or System.Runtime.InteropServices.COMException)
            {
                return false;
            }
        }
    }

    /// <summary>Format nach der Endung, unbekannte werden PNG.</summary>
    public static string FormatOf(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant() switch
    {
        "jpg" or "jpeg" => "jpg",
        "bmp" => "bmp",
        "gif" => "gif",
        "tif" or "tiff" => "tif",
        "webp" => "webp",
        _ => "png",
    };

    /// <summary>Hängt die gewählte Endung an, wenn der Name keine passende hat; ein Projekt bekommt immer die eigene. Ein Punkt im Fenstertitel („Main.cs – Editor“) ist keine.</summary>
    public static string WithExtension(string path, string wanted, params string[] others) =>
        (Formats.Contains(wanted[1..]) ? Formats.Append("jpeg").Append("tiff").Select(f => "." + f).Concat(others) : [wanted]).Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase)) ? path : path + wanted;

    public static void Write(BitmapSource img, string path, int quality)
    {
        var data = Encode(img, FormatOf(path), quality);
        if (Path.GetDirectoryName(path) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp"; // erst ganz schreiben, dann tauschen: ist das Laufwerk voll, bleibt das alte Bild heil
        try
        {
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, path, true);
        }
        catch
        {
            try { File.Delete(tmp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>Bilddatei lesen, ohne sie gesperrt zu halten; immer 96 dpi, damit ein Pixel ein Pixel bleibt.</summary>
    public static BitmapSource Read(string path)
    {
        using var ms = new MemoryStream(Readable(File.ReadAllBytes(path)));
        return Read(ms);
    }

    public static BitmapSource Read(Stream s) =>
        Normal(BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0]);

    public static BitmapSource Normal(BitmapSource img)
    {
        var c = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
        var stride = c.PixelWidth * 4;
        var px = new byte[stride * c.PixelHeight];
        c.CopyPixels(px, stride, 0);
        var b = BitmapSource.Create(c.PixelWidth, c.PixelHeight, 96, 96, PixelFormats.Bgra32, null, px, stride);
        b.Freeze();
        return b;
    }
}
