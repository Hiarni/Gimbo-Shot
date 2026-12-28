using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.Common;

namespace GimboShot.Output;

/// <summary>Liest QR-Codes und die gängigen Strichcodes aus einem Bild.</summary>
public static class Codes
{
    private static readonly BarcodeFormat[] Others = [BarcodeFormat.DATA_MATRIX, BarcodeFormat.AZTEC, BarcodeFormat.PDF_417, BarcodeFormat.EAN_13, BarcodeFormat.EAN_8, BarcodeFormat.CODE_128];

    public static string[] Read(BitmapSource img)
    {
        var opaque = ImageFiles.Opaque(img);
        // Kleine Codes vom Bildschirm brauchen mehr Pixel je Kästchen
        foreach (var scale in new[] { 1, 2, 3 })
        {
            if ((long)img.PixelWidth * img.PixelHeight * scale * scale > 40_000_000 && scale > 1) break;
            BitmapSource b = scale == 1 ? opaque : new TransformedBitmap(opaque, new ScaleTransform(scale, scale));
            b = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
            var px = new byte[b.PixelWidth * 4 * b.PixelHeight];
            b.CopyPixels(px, b.PixelWidth * 4, 0);
            var source = new RGBLuminanceSource(px, b.PixelWidth, b.PixelHeight, RGBLuminanceSource.BitmapFormat.BGR32);
            // QR allein nutzt den Leser, der mehrere Codes auf einem Bild auseinanderhält
            foreach (var formats in new BarcodeFormat[][] { [BarcodeFormat.QR_CODE], Others })
            {
                var reader = new BarcodeReaderGeneric { Options = new DecodingOptions { TryHarder = true, PossibleFormats = formats } };
                foreach (var light in new[] { false, true }) // auch helle Codes auf dunklem Grund
                {
                    var hits = reader.DecodeMultiple(light ? source.invert() : source)?.Where(r => !string.IsNullOrEmpty(r.Text)).ToArray();
                    if (hits is not { Length: > 0 }) continue;
                    return [.. hits.OrderBy(r => r.ResultPoints is { Length: > 0 } p ? p.Where(q => q != null).Min(q => q.Y) : 0).Select(r => r.Text).Distinct()];
                }
            }
        }
        return [];
    }

    /// <summary>Nur Webadressen darf man öffnen, sonst könnte ein Code beliebige Programme starten.</summary>
    public static Uri? Link(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) ? u : null;
}
