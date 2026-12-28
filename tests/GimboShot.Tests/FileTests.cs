using System.Windows.Input;
using System.Windows.Media;
using GimboShot.Editor;
using GimboShot.Output;
using GimboShot.Services;

namespace GimboShot.Tests;

public class FileTests
{
    private static readonly DateTime T = new(2026, 3, 9, 7, 5, 2);

    [Theory]
    [InlineData("${YYYY}-${MM}-${DD} ${hh}_${mm}_${ss} ${title}", "Brief", "2026-03-09 07_05_02 Brief")]
    [InlineData("${title}", "a/b\\c:d?.", "a_b_c_d_")]
    [InlineData("${title}", "CON", "_CON")]
    [InlineData("${NUM}", "", "000042")]
    [InlineData("${YYYY}\\${MM}\\x", "", "2026\\03\\x")]
    [InlineData("..\\..\\${title}", "weg", "weg")]
    [InlineData("${title}", "", "2026-03-09 07_05_02")]
    [InlineData("${capturetime:d\"yyyy-MM-dd HH_mm_ss\"}-${title}", "x", "2026-03-09 07_05_02-x")] // Muster aus Greenshot
    public void Dateiname(string pattern, string title, string want) => Assert.Equal(want, ImageFiles.Name(pattern, title, T, 42));

    [Fact]
    public void LangerTitelBleibtSpeicherbar() => Assert.InRange(ImageFiles.Name("${title}", new string('ä', 400), T, 1).Length, 50, 120);

    [Fact]
    public void NichtsWirdUeberschrieben()
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot");
        try
        {
            var f = Path.Combine(dir.FullName, "a.png");
            File.WriteAllText(f, "");
            File.WriteAllText(Path.Combine(dir.FullName, "a (2).png"), "");
            Assert.EndsWith("a (3).png", ImageFiles.Free(f));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Theory]
    [InlineData("png"), InlineData("jpg"), InlineData("bmp"), InlineData("gif"), InlineData("tif")]
    public void FormateHinUndZurueck(string format)
    {
        var b = ImageFiles.Read(new MemoryStream(ImageFiles.Encode(Wpf.Plain(40, 30, Color.FromRgb(200, 40, 20)), format, 95)));
        Assert.Equal((40, 30), (b.PixelWidth, b.PixelHeight));
        var c = Wpf.At(b, 20, 15);
        Assert.InRange(c.R, 190, 210);
        Assert.InRange(c.G, 30, 50);
        Assert.Equal(255, c.A);
    }

    [Fact]
    public void JpgMachtDurchsichtigesWeiss()
    {
        var c = Wpf.At(ImageFiles.Read(new MemoryStream(ImageFiles.Encode(Wpf.Plain(8, 8, Colors.Transparent), "jpg", 95))), 4, 4);
        Assert.True(c is { R: > 250, G: > 250, B: > 250 });
    }

    [Fact]
    public void ProjektBehaeltAlles()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + Project.Extension);
        try
        {
            var doc = new Doc(Wpf.Grid(50, 40));
            doc.Shapes.Add(new Shape { Kind = Kind.Text, X = 3, Y = 4, W = 30, H = 20, Text = "Grüße", Bold = true });
            doc.Shapes.Add(new Shape { Kind = Kind.Image, W = 9, H = 9, Picture = Doc.AddPicture(Wpf.Plain(9, 9, Colors.Lime)) });
            doc.Shapes.Add(new Shape { Kind = Kind.Free, W = 9, H = 9, Points = [new(0, 0), new(1, 1)] });
            Project.Save(doc, file);
            var back = Project.Load(file);
            Assert.Equal((50, 40, 3), (back.Width, back.Height, back.Shapes.Count));
            Assert.Equal("Grüße", back.Shapes[0].Text);
            Assert.Equal(Colors.Lime, Wpf.At(Doc.Pictures[back.Shapes[1].Picture!], 4, 4));
            Assert.Equal(2, back.Shapes[2].Points!.Count);
            Assert.Equal(Wpf.At(doc.Image, 33, 21), Wpf.At(back.Image, 33, 21));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void KaputteEinstellungenGebenStandard()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "{ kaputt");
            Assert.Equal("PrintScreen", Settings.Load(file).KeyRegion);
            Assert.True(File.Exists(file + ".kaputt"));
            File.WriteAllText(file, """{ "Format": "exe", "Quality": 900, "Targets": null, "LastRegion": [1], "DelaySeconds": -4 }""");
            var s = Settings.Load(file);
            Assert.Equal(("png", 100, 0), (s.Format, s.Quality, s.DelaySeconds));
            Assert.Null(s.LastRegion);
            Assert.Equal(["picker"], s.Targets);
        }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".kaputt");
        }
    }

    [Theory]
    [InlineData("PrintScreen", ModifierKeys.None, Key.Snapshot)]
    [InlineData("Ctrl+Shift+F5", ModifierKeys.Control | ModifierKeys.Shift, Key.F5)]
    [InlineData("Alt+PrintScreen", ModifierKeys.Alt, Key.Snapshot)]
    public void Tasten(string text, ModifierKeys mods, Key key)
    {
        Assert.True(Hotkeys.TryParse(text, out var m, out var k));
        Assert.Equal((mods, key), (m, k));
        Assert.Equal(text, Hotkeys.Format(m, k));
    }

    [Theory]
    [InlineData(""), InlineData(null), InlineData("Ctrl+"), InlineData("Quatsch"), InlineData("A+B")]
    public void KeineTasten(string? text) => Assert.False(Hotkeys.TryParse(text, out _, out _));

    [Fact]
    public void BuchstabenAlleinSindVerboten()
    {
        Assert.False(Hotkeys.Allowed(ModifierKeys.Shift, Key.A));
        Assert.True(Hotkeys.Allowed(ModifierKeys.Control, Key.A));
        Assert.True(Hotkeys.Allowed(ModifierKeys.None, Key.Snapshot));
    }

    [Fact]
    public void ChangelogBeideSprachenGleichLang()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "CHANGELOG.md"))) root = Path.GetDirectoryName(root)!;
        var de = ChangelogNotes.Parse(File.ReadAllText(Path.Combine(root, "CHANGELOG.md")));
        var en = ChangelogNotes.Parse(File.ReadAllText(Path.Combine(root, "CHANGELOG.en.md")));
        Assert.Equal(de.Select(e => (e.Version, e.Points.Length, e.Fixes.Length)), en.Select(e => (e.Version, e.Points.Length, e.Fixes.Length)));
        Assert.Equal(SettingsWindow.Version, de[0].Version);
    }

    [Fact]
    public void Signatur() => AppUpdate.SelfCheck();
}
