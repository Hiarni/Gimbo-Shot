using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;
using GimboShot.Editor;

namespace GimboShot.Tests;

public class ScrollTests
{
    private const int W = 400, H = 300;

    /// <summary>Lange „Seite“ aus Textzeilen verschiedener Länge.</summary>
    private static byte[] Page(int h, int seed = 5)
    {
        var rnd = new Random(seed);
        var px = Filters.Pixels(Wpf.Plain(W, h, Colors.White));
        for (var y = 10; y < h - 14; y += 22)
            for (var x = 20; x < 20 + rnd.Next(60, 330); x += rnd.Next(6, 14))
                for (var yy = y; yy < y + 12; yy++)
                    for (var xx = x; xx < x + 4; xx++) px.AsSpan((yy * W + xx) * 4, 3).Fill(30);
        return px;
    }

    private static void Bar(byte[] f, int from, int count, byte value)
    {
        for (var i = from * W * 4; i < (from + count) * W * 4; i++) if (i % 4 != 3) f[i] = (byte)(i / 4 % 31 < 9 ? 200 : value);
    }

    private static byte[] Frame(byte[] page, int y, bool bars = false, int blink = -1)
    {
        var f = page.AsSpan(y * W * 4, H * W * 4).ToArray();
        if (bars)
        {
            Bar(f, 0, 40, 60);
            Bar(f, H - 24, 24, 90);
            for (var yy = 60; yy < 220; yy++) f.AsSpan((yy * W + 4) * 4, 3 * 4).Fill((byte)(yy * 7)); // feste Spalte
        }
        // Bildlaufleiste rechts, ein blinkendes Bildchen links
        for (var yy = 0; yy < 30; yy++) f.AsSpan(((yy + y / 12 % 250) * W + W - 8) * 4, 6 * 4).Fill(120);
        if (blink >= 0) for (var yy = 100; yy < 116; yy++) f.AsSpan((yy * W + 8) * 4, 12 * 4).Fill((byte)(blink * 90));
        return f;
    }

    [Theory]
    [InlineData(false, 90), InlineData(false, 137), InlineData(true, 100), InlineData(true, 61)]
    public void ZusammengesetztWieDasOriginal(bool bars, int step) => Wpf.Do(() =>
    {
        const int total = 1700;
        var page = Page(total);
        var s = new Stitcher(W, H) { Expected = step };
        var y = 0;
        s.Add(Frame(page, 0, bars));
        while (y < total - H)
        {
            y = Math.Min(total - H, y + step); // der letzte Schritt ist kürzer
            Assert.Equal(Step.Moved, s.Add(Frame(page, y, bars, y % 3)));
        }
        Assert.Equal(Step.Same, s.Add(Frame(page, y, bars, y % 3)));
        Assert.Equal(total, s.Height);
        var got = Filters.Pixels(s.Result());
        int from = bars ? 60 : 0, to = bars ? total - 30 : total;
        for (var row = from; row < to; row++)
            for (var x = 30; x < W - 10; x += 7) Assert.True(got[(row * W + x) * 4] == page[(row * W + x) * 4], $"Zeile {row}, Spalte {x}");
        if (!bars) return;
        Assert.Equal(60, got[20 * 4]); // Kopfzeile oben
    });

    [Fact]
    public void ZurueckscrollenNaehtNichtsAn() => Wpf.Do(() =>
    {
        // Lauter ähnliche Zeilen, wie in einem Chat: nur der Anfang unterscheidet sie
        var page = Page(1200);
        for (var y = 10; y < 1180; y += 22)
            for (var yy = y; yy < y + 12; yy++) page.AsSpan((yy * W + 60) * 4, 330 * 4).Clear();
        var s = new Stitcher(W, H);
        s.Add(Frame(page, 200));
        Assert.Equal(Step.Moved, s.Add(Frame(page, 300)));
        s.Expected = 100;
        Assert.Equal(Step.Back, s.Add(Frame(page, 230)));
        Assert.Equal(H + 100, s.Height);
        Assert.Equal(Step.Moved, s.Add(Frame(page, 360))); // Anschluss sitzt wieder am letzten guten Bild
        Assert.Equal(H + 160, s.Height);
        // Halb gezeichnetes Bild wird durch das fertige ersetzt
        var half = Frame(page, 420);
        half.AsSpan((H - 30) * W * 4, 20 * W * 4).Fill(255);
        Assert.Equal(Step.Moved, s.Add(half));
        Assert.Equal(Step.Same, s.Add(Frame(page, 420)));
        Assert.Equal(H + 220, s.Height);
        var done = Filters.Pixels(s.Result());
        for (var y = 0; y < H + 220; y++) Assert.Equal(page[((200 + y) * W + 70) * 4], done[(y * W + 70) * 4]);
        // Nur die Bildlaufleiste blendet sich aus
        var gone = Frame(page, 420);
        for (var y = 0; y < H; y++) gone.AsSpan((y * W + W - 8) * 4, 6 * 4).Fill(255);
        Assert.Equal(Step.Same, s.Add(gone));
    });

    // Cursor, Rädchen oder Uhr auf einer Seite, die am Ende steht
    [Theory]
    [InlineData(2, 18, 8), InlineData(2, 18, 200), InlineData(12, 16, 8), InlineData(14, 14, 60), InlineData(14, 60, 300), InlineData(120, 80, 150)]
    public void BlinkendesIstKeineBewegung(int w, int h, int x) => Wpf.Do(() =>
    {
        byte[] page = Page(900), blank = Filters.Pixels(Wpf.Plain(W, 900, Colors.White));
        byte[] At(byte[] p, int y, byte v)
        {
            var f = Frame(p, y);
            for (var yy = 100; yy < Math.Min(H, 100 + h); yy++) f.AsSpan((yy * W + x) * 4, w * 4).Fill(v);
            return f;
        }
        var s = new Stitcher(W, H) { Expected = 100 };
        s.Add(At(page, 0, 0));
        Assert.Equal(Step.Same, s.Add(At(page, 0, 160)));
        if (w > 20) return; // ein großes, am Bildschirm festes Video beim Scrollen: dort darf der Anschluss fehlen
        Assert.Equal(Step.Moved, s.Add(At(page, 100, 0)));
        for (var i = 1; i < 5; i++) Assert.Equal(Step.Same, s.Add(At(page, 100, (byte)(i % 2 * 160))));
        Assert.Equal(H + 100, s.Height);
        s = new Stitcher(W, H);
        s.Add(At(blank, 0, 0));
        Assert.Equal(Step.Same, s.Add(At(blank, 0, 160)));
    });

    // Mehr als die Hälfte steht fest, und der Rest ist weiter gesprungen, als er hoch ist
    [Theory]
    [InlineData(0.55), InlineData(0.7)]
    public void ZuWeiterSprungGiltNichtAlsStillstand(double share) => Wpf.Do(() =>
    {
        var page = Page(1500);
        var head = Frame(page, 0).AsSpan(0, (int)(H * share) * W * 4).ToArray();
        byte[] At(int y)
        {
            var f = Frame(page, y);
            head.CopyTo(f, 0);
            return f;
        }
        var s = new Stitcher(W, H);
        s.Add(At(0));
        Assert.Equal(Step.Lost, s.Add(At(H + 37)));
    });

    [Fact]
    public void FremdesBildWirdNichtAngenaeht() => Wpf.Do(() =>
    {
        var s = new Stitcher(W, H);
        s.Add(Frame(Page(600), 0));
        Assert.Equal(Step.Lost, s.Add(Frame(Page(600, seed: 99), 40)));
        Assert.Equal(H, s.Result().PixelHeight);
    });

    // Tabelle, in der sich die Zeilen kaum unterscheiden: der beste Treffer zählt, nicht der erwartete Weg
    [Theory]
    [InlineData(24), InlineData(48), InlineData(72), InlineData(120), InlineData(144)]
    public void FastGleicheZeilenSitzenGenau(int expected) => Wpf.Do(() =>
    {
        const int total = 1200;
        var page = Filters.Pixels(Wpf.Plain(W, total, Colors.White));
        void Box(int x, int y, int w, int h) { for (var yy = y; yy < y + h; yy++) page.AsSpan((yy * W + x) * 4, w * 4).Fill(20); }
        for (var i = 0; i * 24 + 20 < total; i++)
        {
            Box(20, i * 24 + 6, 300, 12);
            if (i is 3 or 7 or 8 or 14 or 19 or 27 or 28 or 36 or 45) Box(334, i * 24 + 6, 6, 12); // nur wenige Zeilen sehen ein wenig anders aus
        }
        var s = new Stitcher(W, H) { Expected = 120 };
        s.Add(Frame(page, 0));
        Assert.Equal(Step.Moved, s.Add(Frame(page, 120)));
        Assert.Equal(120, s.Moved);
        s.Expected = expected;
        Assert.Equal(Step.Moved, s.Add(Frame(page, 216)));
        Assert.Equal(96, s.Moved);
        Assert.Equal(Step.Back, s.Add(Frame(page, 168)));
        Assert.Equal(Step.Same, s.Add(Frame(page, 216)));
        Assert.Equal(H + 216, s.Height);
    });

    // Protokoll: jede Zeile gleich bis auf eine laufende Nummer
    [Theory]
    [InlineData(500, 72), InlineData(500, 120), InlineData(900, 96), InlineData(1900, 72), InlineData(1900, 240)]
    public void NurDieNummerUnterscheidetDieZeilen(int width, int step) => Wpf.Do(() =>
    {
        const int total = 1620, view = 660;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new(0, 0, width, total));
            for (var i = 0; i * 24 < total; i++)
                dc.DrawText(new($"12:00:00 INFO Anfrage {1000 + i} verarbeitet", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new("Consolas"), 14, Brushes.Black, 1), new(10, i * 24 + 4));
        }
        var b = new RenderTargetBitmap(width, total, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var page = Filters.Pixels(b);
        byte[] At(int y) => page.AsSpan(y * width * 4, view * width * 4).ToArray();
        var s = new Stitcher(width, view) { Expected = step };
        s.Add(At(0));
        for (var y = step; y + view <= total; y += step)
        {
            Assert.Equal(Step.Moved, s.Add(At(y)));
            Assert.Equal(step, s.Moved);
            Assert.Equal(Step.Same, s.Add(At(y)));
            if (y + step + view <= total) continue;
            var got = Filters.Pixels(s.Result());
            for (var i = 0; i < got.Length; i++) Assert.True(i % 4 == 3 || got[i] == page[i], $"Zeile {i / 4 / width}, Spalte {i / 4 % width}: {got[i]} statt {page[i]}");
        }
    });

    // Springt weiter, als der Ausschnitt hoch ist: das darf nicht als „Ende erreicht“ gelten
    [LiveFact]
    public void SprungIstNichtDasEnde() => Wpf.Do(() =>
    {
        var list = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = new Image { Source = Filters.Image(Page(2600), W, 2600), Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left } };
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Left = 60, Top = 60, Content = list };
        var y = 0;
        list.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            y = e.Delta < 0 ? y >= 600 ? 1600 : y + 60 : y >= 1600 ? 600 : Math.Max(0, y - 60);
            list.ScrollToVerticalOffset(y);
        };
        w.SourceInitialized += (_, _) =>
        {
            var k = 1 / HwndSource.FromHwnd(new WindowInteropHelper(w).Handle).CompositionTarget.TransformToDevice.M11;
            list.LayoutTransform = new ScaleTransform(k, k);
            (w.Width, w.Height) = (W * k, 420 * k);
        };
        try
        {
            w.Show();
            LiveTests.Pump(() => false, 400);
            var info = Grab.Describe(new WindowInteropHelper(w).Handle)!;
            var run = Scroller.Run(info.Rect, info.Handle);
            LiveTests.Pump(() => run.IsCompleted, 40000);
            Assert.Equal((Ending.Lost, 600 + 420), (run.Result.End, run.Result.Image.PixelHeight));
        }
        finally
        {
            w.Close();
        }
    });

    // Bewegt kurz die echte Maus, darum nur auf Wunsch: GIMBO_SHOT_LIVE=1
    [LiveFact]
    public void EchtesFenster() => Wpf.Do(() =>
    {
        const int total = 2600;
        var list = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = new Image { Source = Filters.Image(Page(total), W, total), Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left } };
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Left = 60, Top = 60, Content = list };
        w.SourceInitialized += (_, _) =>
        {
            var k = 1 / HwndSource.FromHwnd(new WindowInteropHelper(w).Handle).CompositionTarget.TransformToDevice.M11;
            list.LayoutTransform = new ScaleTransform(k, k);
            (w.Width, w.Height) = (W * k, 420 * k);
        };
        try
        {
            w.Show();
            LiveTests.Pump(() => false, 400);
            var info = Grab.Describe(new WindowInteropHelper(w).Handle)!;
            var run = Scroller.Run(info.Rect, info.Handle);
            LiveTests.Pump(() => run.IsCompleted, 40000);
            var (img, end) = run.Result;
            Assert.Equal((Ending.Bottom, total), (end, img.PixelHeight));
            var (got, want) = (Filters.Pixels(img), Page(total));
            for (var y = 0; y < total; y += 3) Assert.True(Math.Abs(got[(y * W + 34) * 4] - want[(y * W + 34) * 4]) < 6, $"Zeile {y}");
        }
        finally
        {
            w.Close();
        }
    });

    // Echter Browser mit eigenem leerem Profil: fester Kopf und sanftes Scrollen
    [LiveFact]
    public void WebseiteMitFestemKopf() => Wpf.Do(() =>
    {
        var rows = string.Concat(Enumerable.Range(1, 80).Select(i => $"<p style='margin:0;height:40px;font:18px Segoe UI'>Zeile {i}: {string.Concat(Enumerable.Repeat("Wort ", i * 7 % 11 + 1))}<i style='position:absolute;left:0;width:12px;height:20px;background:rgb({i * 3},0,0)'></i></p>"));
        using var browser = new Browser("GimboScrollProbe", $"<body style='margin:0;padding-top:60px;background:#fff'><header style='position:fixed;top:0;left:0;right:0;height:60px;z-index:9;background:#0a0'>Kopf</header><main style='position:relative;padding-left:30px'>{rows}</main>", 700, 640, Color.FromRgb(0, 0xAA, 0));
        var info = browser.Window;
        var run = Scroller.Run(info.Rect, info.Handle);
        LiveTests.Pump(() => run.IsCompleted, 45000);
        var (img, end) = run.Result;
        if (Environment.GetEnvironmentVariable("GIMBO_SHOT_ZEIGEN") is { Length: > 0 } show) Output.ImageFiles.Write(img, show, 90);
        Assert.Equal(Ending.Bottom, end);
        // Alle 80 Farbmarken in der richtigen Reihenfolge, jede gleich hoch: nichts fehlt, nichts doppelt
        var px = Filters.Pixels(img);
        var k = Grab.ScaleAt(info.Rect.X + 100, info.Rect.Y + 100);
        var x0 = (int)(9 * k) + 2;
        var marks = new List<(int Value, int Rows)>();
        var greens = 0;
        for (var y = 0; y < img.PixelHeight; y++)
        {
            var i = (y * img.PixelWidth + x0) * 4;
            if (px[i] < 6 && px[i + 1] is > 160 and < 180 && px[i + 2] < 6) greens++;
            if (px[i] > 4 || px[i + 1] > 4 || px[i + 2] is < 2 or > 242) continue;
            if (marks.Count > 0 && Math.Abs(marks[^1].Value - px[i + 2]) <= 1) marks[^1] = (marks[^1].Value, marks[^1].Rows + 1);
            else marks.Add((px[i + 2], 1));
        }
        Assert.Equal(Enumerable.Range(1, 80).Select(i => i * 3), marks.Select(m => m.Value));
        Assert.All(marks, m => Assert.InRange(m.Rows, 20 * k - 2, 20 * k + 2));
        Assert.InRange(greens, 60 * k - 2, 60 * k + 2); // Kopfzeile genau einmal
    });
}
