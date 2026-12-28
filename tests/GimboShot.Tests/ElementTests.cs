using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;

namespace GimboShot.Tests;

public class ElementTests
{
    private static BitmapSource Draw(int w, int h, Color back, Action<DrawingContext> draw)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(back), null, new(0, 0, w, h));
            draw(dc);
        }
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        return Output.ImageFiles.Normal(b);
    }

    [Theory]
    [InlineData(4, "#FFFFFF", "#0F6CBD"), InlineData(8, "#202020", "#2B2B2B"), InlineData(8, "#F3F3F3", "#FFFFFF"), InlineData(20, "#FFFFFF", "#D13438"), InlineData(0, "#FFFFFF", "#107C10"), InlineData(12, "#1E1E1E", "#E8E8E8")]
    public void RundungWirdAbgelesen(int radius, string back, string fill) => Wpf.Do(() =>
    {
        Color B(string c) => (Color)ColorConverter.ConvertFromString(c);
        var img = Draw(200, 100, B(back), dc => dc.DrawRoundedRectangle(new SolidColorBrush(B(fill)), null, new(30, 20, 120, 40), radius, radius));
        foreach (var rect in new[] { new Int32Rect(30, 20, 120, 40), new Int32Rect(26, 17, 128, 46) }) // genau und etwas zu groß gemeldet
        {
            var o = Outline.Of(img, rect);
            Assert.Equal(new Int32Rect(30, 20, 120, 40), o.Rect);
            Assert.All(o.Radii, r => Assert.InRange(r, radius == 0 ? 0 : radius - 1.5, radius + 1.5));
        }
    });

    [Fact]
    public void RandUndEinzelneEcken() => Wpf.Do(() =>
    {
        var border = Draw(200, 100, Colors.White, dc => dc.DrawRoundedRectangle(Brushes.WhiteSmoke, new Pen(Brushes.DarkGray, 1), new(30.5, 20.5, 119, 39), 6, 6));
        Assert.All(Outline.Of(border, new(30, 20, 120, 40)).Radii, r => Assert.InRange(r, 4.5, 8));
        var left = Draw(200, 100, Colors.White, dc =>
        {
            dc.DrawRoundedRectangle(Brushes.Navy, null, new(30, 20, 120, 40), 8, 8);
            dc.DrawRectangle(Brushes.Navy, null, new(90, 20, 60, 40));
        });
        var o = Outline.Of(left, new(30, 20, 120, 40));
        Assert.InRange(o.Radii[0], 6.5, 9.5);
        Assert.InRange(o.Radii[3], 6.5, 9.5);
        Assert.Equal((0, 0), (o.Radii[1], o.Radii[2]));
    });

    [Fact]
    public void GrossesElementHaeltNichtAuf() => Wpf.Do(() =>
    {
        var img = Draw(3840, 2160, Colors.White, dc => dc.DrawRoundedRectangle(Brushes.Navy, null, new(20, 20, 3800, 2120), 700, 700));
        // Bester von drei: auf GitHubs Rechnern bremst zwischendurch anderes
        var best = long.MaxValue;
        for (var i = 0; i < 3 && best >= 3000; i++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.All(Outline.Of(img, new(20, 20, 3800, 2120)).Radii, r => Assert.InRange(r, 695, 705));
            best = Math.Min(best, watch.ElapsedMilliseconds);
        }
        Assert.True(best < 3000, $"{best} ms");
    });

    [Fact]
    public void TextOhneRandBleibtRechteck() => Wpf.Do(() =>
    {
        var img = Draw(200, 60, Colors.White, dc => dc.DrawText(new FormattedText("Nur Text", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 24, Brushes.Black, 1), new(40, 12)));
        var o = Outline.Of(img, new(30, 8, 140, 44));
        Assert.Equal(new Int32Rect(30, 8, 140, 44), o.Rect);
        Assert.All(o.Radii, r => Assert.Equal(0, r));
    });

    [Fact]
    public void FreigestelltOhneSaum() => Wpf.Do(() =>
    {
        var img = Draw(300, 120, Colors.Red, dc =>
        {
            dc.DrawRoundedRectangle(Brushes.Blue, null, new(20, 20, 80, 30), 15, 15);
            dc.DrawEllipse(Brushes.Blue, null, new(200, 60), 25, 25);
        });
        var cut = Outline.Cut(img, [Outline.Of(img, new(20, 20, 80, 30)), Outline.Of(img, new(175, 35, 50, 50))]);
        Assert.Equal((205, 65), (cut.PixelWidth, cut.PixelHeight));
        Assert.Equal(0, Wpf.At(cut, 0, 0).A);
        Assert.Equal(0, Wpf.At(cut, 120, 30).A); // zwischen den Elementen
        Assert.Equal(0, Wpf.At(cut, 156, 16).A); // Ecke am Kreis
        Assert.Equal(Colors.Blue, Wpf.At(cut, 40, 15));
        Assert.Equal(Colors.Blue, Wpf.At(cut, 180, 40));
        var px = Editor.Filters.Pixels(cut);
        for (var i = 0; i < px.Length; i += 4) Assert.False(px[i + 3] > 128 && px[i + 2] > 90, $"roter Saum bei {i / 4 % 205},{i / 4 / 205}");
    });

    [Fact]
    public void KnopfStattAufschriftUndMehrereMitStrg() => Wpf.Do(() =>
    {
        if (Grab.Everything.Width == 0) return;
        ControlTemplate Round()
        {
            var f = new FrameworkElementFactory(typeof(Border));
            f.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            f.SetValue(Border.BackgroundProperty, Brushes.RoyalBlue);
            return new ControlTemplate(typeof(Button)) { VisualTree = f };
        }
        Button a = new() { Width = 100, Height = 36, Margin = new(20), Template = Round() }, b = new() { Width = 60, Height = 36, Margin = new(20), Template = Round() };
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Background = Brushes.White, Width = 260, Height = 90, Left = 40, Top = 40, Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { a, b } } };
        try
        {
            w.Show();
            LiveTests.Shown(w, Colors.White);
            LiveTests.Pump(() => false, 300);
            var all = Grab.Everything;
            var info = Grab.Describe(new WindowInteropHelper(w).Handle)!;
            var view = new OverlayView(Grab.Pixels(all, false), all, [info]) { Mode = Pick.Element };
            Chain? chain = null;
            using var find = new Elements(c => w.Dispatcher.BeginInvoke(() => view.Show(chain = c)), (win, r) => w.Dispatcher.BeginInvoke(() => view.MarkAll(win, r)));
            foreach (var button in new[] { a, b })
            {
                var p = button.PointToScreen(new(button.ActualWidth / 2, button.ActualHeight / 2));
                chain = null;
                view.MoveTo((int)p.X - all.X, (int)p.Y - all.Y, false, false);
                find.Ask(info.Handle, (int)p.X, (int)p.Y);
                var from = button.PointToScreen(new(0, 0));
                var to = button.PointToScreen(new(button.ActualWidth, button.ActualHeight));
                var want = new Int32Rect((int)from.X - all.X, (int)from.Y - all.Y, (int)(to.X - from.X), (int)(to.Y - from.Y));
                // Die erste Antwort kann noch leer sein, solange Windows die Elemente anlegt; dann wird von selbst nachgefragt
                LiveTests.Pump(() => chain is { X: var x } && x == (int)p.X && view.Element?.Rect == want, 15000);
                Assert.Equal(want, view.Element!.Rect);
                Assert.True(view.Element.Radii.All(r => r > 6));
                view.Mark();
            }
            Assert.Equal(2, view.Marked.Count);
            view.Mark(only: true);
            Assert.Equal(2, view.Marked.Count);
            view.Mark();
            Assert.Single(view.Marked);
            // Vom zweiten Knopf aus alle gleichartigen
            view.Unmark();
            find.AskAlike(info.Handle, chain!.X, chain.Y, view.Raw!.Value);
            LiveTests.Pump(() => view.Marked.Count == 2, 20000);
            Assert.Equal(2, view.Marked.Count);
        }
        finally
        {
            w.Close();
        }
    });

    // Ein Knopf, den Windows bei den ersten Fragen fälschlich als „nicht im Bild“ meldet
    private sealed class Flaky : Button
    {
        public int Wrong;

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(Flaky b) : System.Windows.Automation.Peers.ButtonAutomationPeer(b)
        {
            protected override string GetClassNameCore() => "Button";
            protected override bool IsOffscreenCore() => b.Wrong > 0 && b.Wrong-- > 0;
        }
    }

    [Theory]
    [InlineData(2, 0), InlineData(0, 2), InlineData(2, 2)]
    public void KurzFalschGemeldetesWirdTrotzdemGefunden(int asked, int other) => Wpf.Do(() =>
    {
        if (Grab.Everything.Width == 0) return;
        Flaky a = new() { Width = 100, Height = 36, Margin = new(20) }, b = new() { Width = 60, Height = 36, Margin = new(20) };
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Background = Brushes.White, Width = 260, Height = 90, Left = 40, Top = 40, Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { a, b } } };
        try
        {
            w.Show();
            LiveTests.Pump(() => false, 300);
            var h = new WindowInteropHelper(w).Handle;
            Int32Rect[]? same = null;
            using var find = new Elements(_ => { }, (_, r) => same = r);
            Int32Rect At(Button x)
            {
                Point from = x.PointToScreen(new(0, 0)), to = x.PointToScreen(new(x.ActualWidth, x.ActualHeight));
                return new((int)from.X, (int)from.Y, (int)(to.X - from.X), (int)(to.Y - from.Y));
            }
            var r = At(a);
            (a.Wrong, b.Wrong) = (asked, other);
            find.AskAlike(h, r.X + r.Width / 2, r.Y + r.Height / 2, r);
            LiveTests.Pump(() => same != null, 20000);
            Assert.Equal((0, 0), (a.Wrong, b.Wrong));
            Assert.Equal([At(a), At(b)], same!.OrderBy(x => x.X));
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void AbstaendeZwischenElementen()
    {
        var a = new Int32Rect(10, 10, 40, 20);
        Assert.Equal(14, Assert.Single(OverlayView.Gaps(a, new(64, 10, 30, 20))).Px);
        Assert.Equal(14, Assert.Single(OverlayView.Gaps(new(64, 10, 30, 20), a)).Px);
        Assert.Equal(5, Assert.Single(OverlayView.Gaps(a, new(20, 35, 90, 20))).Px);
        Assert.Equal([14, 5], OverlayView.Gaps(a, new(64, 35, 30, 20)).Select(g => g.Px)); // schräg: beide Richtungen
        Assert.Equal([10, 50, 10, 70], OverlayView.Gaps(new(0, 0, 100, 100), a).Select(g => g.Px)); // innen
        Assert.Empty(OverlayView.Gaps(a, new(30, 15, 40, 20)));
        Assert.Empty(OverlayView.Gaps(a, a));
    }

    // Echter Browser mit eigenem leerem Profil, darum nur auf Wunsch: GIMBO_SHOT_LIVE=1
    [LiveFact]
    public void KnopfAufEinerWebseite() => Wpf.Do(() =>
    {
        using var browser = new Browser("GimboShotProbe", "<body style='margin:0;background:#fff'><div><div><button style='position:absolute;left:60px;top:80px;width:200px;height:60px;border:0;border-radius:16px;background:#d00000;color:#fff'>Kaufen</button></div></div>", 500, 400, Color.FromRgb(0xD0, 0, 0));
        var info = browser.Window;
        var img = Grab.Pixels(info.Rect, false);
        // Den roten Knopf im Bild suchen: dort muss die Erkennung ihn auch finden
        var px = Editor.Filters.Pixels(img);
        var red = Enumerable.Range(0, px.Length / 4).Where(i => px[i * 4] < 20 && px[i * 4 + 1] < 20 && px[i * 4 + 2] is > 195 and < 220).ToList();
        Assert.True(red.Count > 5000);
        int l = red.Min(i => i % img.PixelWidth), r = red.Max(i => i % img.PixelWidth), t = red.Min(i => i / img.PixelWidth), b = red.Max(i => i / img.PixelWidth);
        Chain? chain = null;
        using (var find = new Elements(c => chain = c))
        {
            find.Ask(info.Handle, info.Rect.X + (l + r) / 2, info.Rect.Y + (t + b) / 2);
            LiveTests.Pump(() => chain is { } c && c.Rects.Length > 0 && c.Rects[c.Start].Height <= b - t + 6, 8000);
        }
        var found = chain!.Rects[chain.Start];
        var o = Outline.Of(img, new(found.X - info.Rect.X, found.Y - info.Rect.Y, found.Width, found.Height));
        Assert.InRange(o.Rect.X, l - 1, l + 1);
        Assert.InRange(o.Rect.Width, r - l - 1, r - l + 3);
        Assert.All(o.Radii, q => Assert.InRange(q, 13, 50));
    });
}
