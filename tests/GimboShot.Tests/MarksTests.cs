using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Capture;
using GimboShot.Video;

namespace GimboShot.Tests;

/// <summary>Klicks und Tastenkürzel im Video.</summary>
public sealed class MarksTests
{
    private const ModifierKeys C = ModifierKeys.Control, S = ModifierKeys.Shift, A = ModifierKeys.Alt, W = ModifierKeys.Windows;

    public static TheoryData<ModifierKeys, Key> Typed => new()
    {
        { 0, Key.A }, { S, Key.A }, { 0, Key.D1 }, { S, Key.D1 }, { 0, Key.Space }, { S, Key.Space }, { 0, Key.Return }, { 0, Key.Back }, { 0, Key.OemPlus }, { 0, Key.NumPad5 }, { 0, Key.Tab }, { 0, Key.Left },
        { C | A, Key.Q }, { C | A, Key.E }, { C | A | S, Key.D7 }, { C | A, Key.OemPlus }, // schreibt dasselbe wie AltGr
        { A, Key.NumPad0 }, { A, Key.NumPad6 }, // Zeichen über ihre Nummer
        { C, Key.LeftCtrl }, { C, Key.None }, { C | S, Key.LeftShift }, { A, Key.LeftAlt }, { W, Key.LWin },
    };

    [Theory, MemberData(nameof(Typed))]
    public void GetippterTextErscheintNie(ModifierKeys mods, Key key) => Assert.Null(InputWatch.Name(mods, key, false, key is >= Key.NumPad0 and <= Key.NumPad9));

    [Fact]
    public void MitAltGrErscheintKeineEinzigeTaste()
    {
        foreach (var k in Enum.GetValues<Key>().Where(k => k is not (Key.Escape or (>= Key.F1 and <= Key.F24))))
            Assert.Null(InputWatch.Name(C | A, k, true, false));
    }

    [Theory]
    [InlineData(C, Key.S, "Strg + S")]
    [InlineData(C | S, Key.Escape, "Strg + Umschalt + Esc")]
    [InlineData(A, Key.Tab, "Alt + Tab")]
    [InlineData(W, Key.D, "Win + D")]
    [InlineData(C, Key.D1, "Strg + 1")]
    [InlineData(C, Key.Left, "Strg + ←")]
    [InlineData(C, Key.NumPad0, "Strg + Num 0")]
    [InlineData(C | A, Key.Delete, "Strg + Alt + Entf")]
    [InlineData((ModifierKeys)0, Key.F5, "F5")]
    [InlineData((ModifierKeys)0, Key.Escape, "Esc")]
    [InlineData(C, Key.Snapshot, "Strg + Druck")]
    [InlineData(C, Key.Decimal, "Strg + Num ,")]
    [InlineData(C, Key.Clear, "Strg + Num 5")]
    public void Kuerzel(ModifierKeys mods, Key key, string want)
    {
        L.Use("de");
        Assert.Equal(want, InputWatch.Name(mods, key, false, false));
    }

    [Fact]
    public void ZeichenUeberIhreNummerAuchOhneNumLock()
    {
        L.Use("de");
        foreach (var k in new[] { Key.Insert, Key.End, Key.Down, Key.Next, Key.Left, Key.Clear, Key.Right, Key.Home, Key.Up, Key.Prior }) Assert.Null(InputWatch.Name(A, k, false, true));
        Assert.Equal("Alt + ←", InputWatch.Name(A, Key.Left, false, false)); // die echte Pfeiltaste
    }

    [Fact]
    public void ZiffernblockWirdAmBitErkannt()
    {
        foreach (var k in new[] { Key.Insert, Key.End, Key.Left, Key.Prior })
        {
            Assert.True(InputWatch.Pad(k, 0x20)); // mit Alt
            Assert.False(InputWatch.Pad(k, 0x21)); // dieselbe Taste neben dem Ziffernblock
        }
        Assert.True(InputWatch.Pad(Key.NumPad4, 0) && InputWatch.Pad(Key.Clear, 0));
        Assert.False(InputWatch.Pad(Key.S, 0));
    }

    [Fact]
    public void NachDemSchliessenWirdNichtMehrBeobachtet() => Wpf.Do(() =>
    {
        var m = Hidden(400, 300);
        m.Close();
        m.Watch(true);
        Assert.False(m.Watching);
    });

    [Fact]
    public void SonderzeichenHeissenWieAufDerTaste()
    {
        var name = InputWatch.Name(C, Key.OemPlus, false, false)!;
        Assert.DoesNotContain("Oem", name);
        Assert.Equal(1, name.Split(" + ", 2)[1].Length);
    }

    private static Marks Hidden(int w, int h)
    {
        var m = new Marks(new(-20000, -20000, w, h), true, true); // neben allen Bildschirmen
        m.Show();
        return m;
    }

    [Fact]
    public void KreisKommtUndGehtNurImBereich() => Wpf.Do(() =>
    {
        var m = Hidden(800, 600);
        try
        {
            m.Click(-20001, -19900, false);
            m.Click(-19200, -19900, false);
            Assert.Equal(0, m.State.Circles);
            m.Click(-19900, -19900, false);
            m.Click(-19700, -19900, true);
            Assert.Equal(2, m.State.Circles);
            m.Key("Strg + S");
            Assert.Equal(("Strg + S", 1.0), (m.State.Sign, m.State.Seen));
            LiveTests.Pump(() => false, 1200);
            Assert.Equal(0, m.State.Circles);
            Assert.Equal(1.0, m.State.Seen);
            LiveTests.Pump(() => false, 1000);
            Assert.Equal(0.0, m.State.Seen);
        }
        finally
        {
            m.Close();
        }
    });

    [Fact]
    public void KreisSitztGenauAufDerMaus() => Wpf.Do(() =>
    {
        var m = Hidden(400, 300);
        try
        {
            m.Click(-20000 + 100, -20000 + 80, false);
            LiveTests.Pump(() => false, 250);
            var all = (FrameworkElement)m.Content;
            all.LayoutTransform = Transform.Identity; // ein Pixel je Einheit, wie auf dem Video
            all.UpdateLayout();
            var b = new RenderTargetBitmap(400, 300, 96, 96, PixelFormats.Pbgra32);
            b.Render(all);
            var px = new byte[400 * 300 * 4];
            b.CopyPixels(px, 1600, 0);
            var hit = Enumerable.Range(0, 400 * 300).Where(i => px[i * 4 + 3] > 20).ToList();
            Assert.NotEmpty(hit);
            Assert.InRange(hit.Average(i => i % 400 + 0.5), 99, 101);
            Assert.InRange(hit.Average(i => i / 400 + 0.5), 79, 81);
        }
        finally
        {
            m.Close();
        }
    });

    /// <summary>Anders als Rahmen und Leiste muss der Kreis auf der Aufnahme zu sehen sein.</summary>
    [Fact]
    public void AufDerAufnahmeZuSehen() => Wpf.Do(() =>
    {
        if (Grab.Everything.Width == 0) return;
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Background = Brushes.Lime, Width = 120, Height = 90, Left = 40, Top = 40 };
        Marks? m = null;
        try
        {
            w.Show();
            LiveTests.Shown(w, Colors.Lime);
            var r = Grab.Describe(new WindowInteropHelper(w).Handle)!.Rect;
            m = new(r, true, false);
            m.Show();
            var seen = false;
            for (var i = 0; i < 10 && !seen; i++)
            {
                m.Click(r.X + r.Width / 2, r.Y + r.Height / 2, false);
                LiveTests.Pump(() => seen = Wpf.At(Grab.Pixels(new(r.X + r.Width / 2, r.Y + r.Height / 2, 1, 1), false), 0, 0) is { R: > 30, G: < 250 }, 600);
            }
            Assert.True(seen);
            Assert.DoesNotContain(Grab.Windows(), x => x.Handle == new WindowInteropHelper(m).Handle); // lässt sich nicht aus Versehen auswählen
        }
        finally
        {
            m?.Close();
            w.Close();
        }
    });

    [Fact]
    public void BeobachterMeldetSichAnUndAb() => Wpf.Do(() =>
    {
        var m = Hidden(100, 100);
        m.Watch(true);
        m.Watch(true);
        m.Watch(false);
        m.Watch(true);
        m.Close();
        Assert.Null(typeof(Marks).GetField("_watch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(m));
    });

    /// <summary>Über einem großen Bereich darf das Fenster die Aufnahme nicht ausbremsen.</summary>
    [Fact]
    public void KlicksKostenWenigRechenzeit() => Wpf.Do(() =>
    {
        var m = Hidden(2560, 1440);
        try
        {
            LiveTests.Pump(() => false, 500);
            var p = Process.GetCurrentProcess();
            var before = p.TotalProcessorTime;
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 8; i++)
            {
                m.Click(-20000 + 200 + i * 250, -19400, false);
                LiveTests.Pump(() => false, 250);
            }
            p.Refresh();
            var load = (p.TotalProcessorTime - before) / clock.Elapsed;
            Assert.True(load < 1.5, $"{load:0.00} Kerne");
        }
        finally
        {
            m.Close();
        }
    });
}
