using System.Windows;
using System.Windows.Media;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot.Tests;

public class SecretsTests
{
    private static List<Finding> Find(string line)
    {
        double x = 0;
        return Secrets.In([[.. line.Split(' ').Select(w => { var b = new Rect(x, 0, w.Length * 10, 20); x += w.Length * 10 + 10; return new Word(w, b); })]]);
    }

    [Theory]
    [InlineData("Schreib an max.muster@example.org bitte", Secret.Mail, "max.muster@example.org")]
    [InlineData("max©example. org", Secret.Mail, "max©example. org")]
    [InlineData("Tel. +43 660 1234567 abends", Secret.Phone, "+43 660 1234567")]
    [InlineData("Büro: (0662) 12 34 56-7", Secret.Phone, "(0662) 12 34 56-7")]
    [InlineData("0171/2345678", Secret.Phone, "0171/2345678")]
    [InlineData("Konto AT61 1904 3002 3457 3201 bei", Secret.Iban, "AT61 1904 3002 3457 3201")]
    [InlineData("DE89370400440532013000", Secret.Iban, "DE89370400440532013000")]
    [InlineData("Karte 4111 1111 1111 1111", Secret.Card, "4111 1111 1111 1111")]
    [InlineData("Server 192.168.178.24", Secret.Address, "192.168.178.24")]
    [InlineData("fe80:0:0:12ab:34cd:56ef:7890:1", Secret.Address, "fe80:0:0:12ab:34cd:56ef:7890:1")]
    [InlineData("Host fe80::1", Secret.Address, "fe80::1")]
    [InlineData("0171-23-45-678", Secret.Phone, "0171-23-45-678")]
    [InlineData("0171-23-45-67", Secret.Phone, "0171-23-45-67")]
    [InlineData("01.23.45.67.89", Secret.Phone, "01.23.45.67.89")]
    [InlineData("0660 1234567 0662 123456", Secret.Phone, "0660 1234567 0662 123456")]
    [InlineData("MAX@EXAMPLE.COM", Secret.Mail, "MAX@EXAMPLE.COM")]
    [InlineData("MAC 00-1A-2B-3C-4D-5E", Secret.Address, "00-1A-2B-3C-4D-5E")]
    public void Gefunden(string line, Secret kind, string text)
    {
        var f = Assert.Single(Find(line));
        Assert.Equal((kind, text), (f.Kind, f.Text));
        var start = line.IndexOf(text, StringComparison.Ordinal) * 10.0;
        Assert.InRange(f.Box.X, start - 5, start);
        Assert.InRange(f.Box.Width, text.Length * 10, text.Length * 10 + 9);
    }

    [Theory]
    [InlineData("Termin am 01.02.2026 08:15 Uhr")]
    [InlineData("2026-12-28 10:42:08")]
    [InlineData("Urlaub 01.02.2026 – 05.02.2026")]
    [InlineData("std::vector und Add::Face")]
    [InlineData("Version 10.0.26300.1")]
    [InlineData("Preis 1.234,50 € für 12 Stück")]
    [InlineData("QX7-4481-MUSTER")]
    [InlineData("Einwohner 8 932 664")]
    public void KeinFehlalarm(string line) => Assert.Empty(Find(line));

    [Fact]
    public void KommaHinterDerKarte() => Assert.Equal("4111 1111 1111 1111", Assert.Single(Find("4111 1111 1111 1111, gültig")).Text);

    [Fact]
    public void DoppelpunktDirektVorDerNummer() => Assert.Equal("+43 660 1234567", Assert.Single(Find("Tel:+43 660 1234567")).Text);

    [Fact]
    public void SchiefesFotoWirdAnDerRichtigenStelleAbgedeckt() => Wpf.Do(() =>
    {
        if (Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages() == null) return;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new(0, 0, 1000, 600));
            dc.PushTransform(new RotateTransform(8, 500, 300));
            foreach (var (y, t) in new[] { (120, "Bestellung für den Garten"), (180, "Mail max.muster@example.org"), (240, "Lieferung am Freitag") })
                dc.DrawText(new(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new("Segoe UI"), 30, t.StartsWith("Mail") ? Brushes.Red : Brushes.Black, 1), new(120, y));
        }
        var b = new System.Windows.Media.Imaging.RenderTargetBitmap(1000, 600, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var read = Reader.Lines(ImageFiles.Normal(b));
        LiveTests.Pump(() => read.IsCompleted, 20000);
        var words = read.Result.SelectMany(l => l).Where(w => w.Text.Contains("muster")).ToList();
        var m = Assert.Single(words).Box;
        // Rot ist nur diese Zeile: ringsum in der Höhe des Kastens muss sie enthalten, darüber und darunter frei sein
        var px = Filters.Pixels(ImageFiles.Normal(b));
        int inside = 0, column = 0;
        for (var y = 0; y < 600; y++)
            for (var x = (int)m.X + 5; x < (int)m.Right - 5; x++)
                if (px[(y * 1000 + x) * 4 + 2] > 200 && px[(y * 1000 + x) * 4] < 60)
                {
                    column++;
                    if (y >= m.Y - 3 && y <= m.Bottom + 3) inside++;
                }
        Assert.True(column > 100 && inside == column, $"{inside} von {column}, {m}");
    });

    [Fact]
    public void VomBildBisZurAbdeckung() => Wpf.Do(() =>
    {
        if (Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages() == null) return;
        // Höher als ein Streifen der Texterkennung: beide Stellen müssen genau einmal gefunden werden
        var doc = new Doc(Wpf.Plain(700, 9000, Colors.White));
        foreach (var (y, text) in new[] { (100, "Mail: max.muster@example.org"), (3900, "Telefon +43 660 1234567"), (8800, "IP 192.168.178.24") })
            doc.Shapes.Add(new Shape { Kind = Kind.Text, X = 20, Y = y, W = 660, H = 40, Size = 20, Stroke = "#FF000000", Shadow = false, Text = text });
        var read = Reader.Lines(doc.Flatten());
        LiveTests.Pump(() => read.IsCompleted, 20000);
        var found = Secrets.In(read.Result);
        Assert.Equal([Secret.Mail, Secret.Phone, Secret.Address], found.Select(f => f.Kind));
        doc.Shapes.AddRange(found.Select(f => Secrets.Cover(f.Box, true, doc)));
        var flat = doc.Flatten();
        foreach (var f in found) Assert.Equal(Colors.Black, Wpf.At(flat, (int)(f.Box.X + f.Box.Width / 2), (int)(f.Box.Y + f.Box.Height / 2)));
        var again = Reader.Lines(flat);
        LiveTests.Pump(() => again.IsCompleted, 20000);
        Assert.Empty(Secrets.In(again.Result));
        Assert.DoesNotContain("1234567", string.Join(' ', again.Result.SelectMany(l => l).Select(w => w.Text)));
    });
}
