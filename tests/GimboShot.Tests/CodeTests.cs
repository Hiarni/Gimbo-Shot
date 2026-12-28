using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;
using GimboShot.Output;
using ZXing;

namespace GimboShot.Tests;

public class CodeTests
{
    /// <summary>Codes mit so vielen Pixeln je Kästchen auf farbigem Grund.</summary>
    private static BitmapSource Draw(int module, Color back, Color ink, params (string Text, BarcodeFormat Format, int X, int Y)[] codes)
    {
        const int w = 700, h = 420;
        var px = Filters.Pixels(Wpf.Plain(w, h, back));
        foreach (var (text, format, x0, y0) in codes)
        {
            var m = new MultiFormatWriter().encode(text, format, 0, format == BarcodeFormat.EAN_13 ? 30 : 0, new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 2 });
            for (var y = 0; y < m.Height * module; y++)
                for (var x = 0; x < m.Width * module; x++)
                    if (m[x / module, y / module]) (px[((y0 + y) * w + x0 + x) * 4], px[((y0 + y) * w + x0 + x) * 4 + 1], px[((y0 + y) * w + x0 + x) * 4 + 2]) = (ink.B, ink.G, ink.R);
        }
        return Filters.Image(px, w, h);
    }

    [Theory]
    [InlineData(1, "#FFFFFF", "#000000"), InlineData(2, "#FFFFFF", "#000000"), InlineData(6, "#F3F3F3", "#1F3A5F"), InlineData(4, "#1E1E1E", "#FFFFFF")]
    public void QrInJederGroesse(int module, string back, string ink) => Wpf.Do(() =>
    {
        var c = (string s) => (Color)ColorConverter.ConvertFromString(s);
        Assert.Equal(["https://example.org/ä?x=1"], Codes.Read(Draw(module, c(back), c(ink), ("https://example.org/ä?x=1", BarcodeFormat.QR_CODE, 90, 60))));
    });

    [Fact]
    public void MehrereUndStrichcode() => Wpf.Do(() =>
    {
        Assert.Equal(["eins", "zwei"], Codes.Read(Draw(5, Colors.White, Colors.Black, ("eins", BarcodeFormat.QR_CODE, 20, 20), ("zwei", BarcodeFormat.QR_CODE, 420, 220))));
        Assert.Equal(["4006381333931"], Codes.Read(Draw(3, Colors.White, Colors.Black, ("4006381333931", BarcodeFormat.EAN_13, 60, 60))));
        Assert.Empty(Codes.Read(Wpf.Grid(300, 200)));
    });

    [Theory]
    [InlineData("https://example.org/a", true), InlineData(" http://example.org ", true), InlineData("file:///C:/Windows/System32/calc.exe", false), InlineData("ms-settings:", false), InlineData("WIFI:S:Netz;P:geheim;;", false), InlineData("Hallo", false)]
    public void NurWebadressenLassenSichOeffnen(string text, bool ok) => Assert.Equal(ok, Codes.Link(text) != null);
}
