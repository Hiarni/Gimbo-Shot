using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GimboShot.Output;
using GimboShot.Services;
using GimboShot.Video;

namespace GimboShot.Tests;

/// <summary>Störungen von außen, nachgestellt: Virenscanner, belegte Zwischenablage, zu große Datei, langsamer PC.</summary>
[Collection("FFmpeg")]
public class ProofTests
{
    [Theory]
    [InlineData(true, true, "Window")] // Vorlage „Aktives Fenster“
    [InlineData(false, true, "PickWindow")]
    [InlineData(false, false, "Window")]
    public void VorlageNimmtWasSieSagt(bool preset, bool pick, string want) => Assert.Equal(want, Shooter.Meant(Mode.Window, preset, new() { PickWindow = pick }).ToString());

    [Fact]
    public void SpeichernUnterKenntOrdnerUndFormatDerVorlage() => Wpf.Do(() =>
    {
        var old = App.Settings;
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            App.Settings = new() { Folder = Path.GetTempPath(), Format = "png" };
            var own = Targets.SaveDialog(new(Wpf.Plain(10, 10, Colors.Red), "x") { Folder = dir, Format = "gif" }, null);
            Assert.Equal((dir, "GIF"), (own.InitialDirectory, own.Filter.Split('|')[(own.FilterIndex - 1) * 2]));
            var usual = Targets.SaveDialog(new(Wpf.Plain(10, 10, Colors.Red), "x"), null);
            Assert.Equal((Path.GetTempPath(), "PNG"), (usual.InitialDirectory, usual.Filter.Split('|')[(usual.FilterIndex - 1) * 2]));
        }
        finally
        {
            App.Settings = old;
            Directory.Delete(dir);
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BelegteZwischenablageHeisstNichtUngespeichert(bool busy) => Wpf.Do(() =>
    {
        var (old, put, lib) = (App.Settings, Targets.Put, App.Library);
        var tries = 0;
        try
        {
            App.Settings = new() { KeepHistory = false };
            Targets.Put = _ =>
            {
                tries++;
                if (busy) throw new COMException("CLIPBRD_E_CANT_OPEN", unchecked((int)0x800401D0));
            };
            var t = Deliver.Saved(new("gibt es nicht.mp4", 1, 10, 10, 30, false), "gibt es nicht.mp4", "x", DateTime.Now, copy: true);
            LiveTests.Pump(() => t.IsCompleted);
            Assert.True(t.IsCompletedSuccessfully, t.Exception?.ToString());
            Assert.Equal(busy ? 4 : 1, tries);
            Assert.NotEmpty(Application.Current.Windows.OfType<Toast>());
        }
        finally
        {
            foreach (var t in Application.Current.Windows.OfType<Toast>().ToList()) t.Close();
            (App.Settings, Targets.Put, App.Library) = (old, put, lib);
        }
    });

    /// <summary>Hält die erste Datei fest, die unter dem Ordner auftaucht, so wie ein Virenscanner.</summary>
    private static Task Scan(string root, string name, int ms, ManualResetEventSlim holds) => Task.Factory.StartNew(() =>
    {
        for (var end = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < end; Thread.Sleep(1))
            try
            {
                if (Directory.EnumerateFiles(root, name, SearchOption.AllDirectories).FirstOrDefault(f => f.Contains(".tmp-")) is not { } f) continue;
                using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read);
                holds.Set();
                Thread.Sleep(ms);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // wird noch geschrieben
        Assert.Fail("nichts zum Festhalten gefunden");
    }, TaskCreationOptions.LongRunning);

    /// <summary>Paket, dessen Rest erst zu lesen ist, wenn der Scanner die Datei davor hält: auf einem langsamen Rechner käme er sonst zu spät.</summary>
    private sealed class Slow(string root, string name, ManualResetEventSlim holds) : MemoryStream
    {
        public long Rest = long.MaxValue;

        public override int Read(Span<byte> to)
        {
            Await();
            return base.Read(to);
        }

        public override int Read(byte[] to, int at, int count)
        {
            Await();
            return base.Read(to, at, count);
        }

        // Genau bei Rest endet noch die Datei davor. Das Inhaltsverzeichnis steht auch hinten, wird aber gelesen, bevor es die Datei gibt
        private void Await()
        {
            if (Position > Rest && Directory.EnumerateFiles(root, name, SearchOption.AllDirectories).Any()) holds.Wait(20000);
        }
    }

    [Fact]
    public async Task VirenscannerHaeltDasEntpackenNichtAuf()
    {
        var root = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            using var holds = new ManualResetEventSlim();
            var ms = new Slow(root, "ffmpeg.exe", holds);
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                foreach (var (n, t) in new[] { ("version.txt", "9.1"), ("ffmpeg.exe", "eins"), ("z.dll", "zwei") })
                {
                    if (n == "z.dll") ms.Rest = ms.Length;
                    using var w = new StreamWriter(z.CreateEntry(n, CompressionLevel.Fastest).Open());
                    w.Write(t);
                }
            var scan = Scan(root, "ffmpeg.exe", 1500, holds);
            var clock = Stopwatch.StartNew();
            var dir = await Task.Run(() => Ffmpeg.Unpack(ms, root));
            Assert.True(clock.ElapsedMilliseconds > 1000, "der Scanner kam zu spät, der Test sagt nichts");
            await scan;
            Assert.Equal([dir], Directory.GetDirectories(root));
            Assert.Equal("eins", File.ReadAllText(Path.Combine(dir, "ffmpeg.exe")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle f, uint code, nint a, uint b, nint c, uint d, out uint got, nint e);

    /// <summary>Größer als jeder Papierkorb, belegt aber fast nichts: Windows löschte sie sonst ohne Rückfrage endgültig.</summary>
    [Fact]
    public void ZuGrossFuerDenPapierkorbVonWindows() => Wpf.Do(() =>
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        Library.Bin = (false, 50000); // an, 50 GB groß
        try
        {
            var small = Path.Combine(dir, "klein.png");
            File.WriteAllText(small, "x");
            Assert.True(Library.HasWindowsBin(small));
            var file = Path.Combine(dir, "riesig.mp4");
            using (var s = File.Create(file))
            {
                Assert.True(DeviceIoControl(s.SafeFileHandle, 0x900C4 /* FSCTL_SET_SPARSE */, 0, 0, 0, 0, out _, 0));
                s.SetLength(12L << 40);
            }
            Assert.False(Library.HasWindowsBin(file));
            var lib = new Library(Path.Combine(dir, "daten"));
            var e = lib.Add(file, "x", DateTime.Now, 1, 1);
            var t = lib.Delete([e], "windows");
            LiveTests.Pump(() => t.IsCompleted);
            Assert.Empty(t.Result);
            Assert.Empty(lib.Entries);
            Assert.Equal(12L << 40, new FileInfo(Path.Combine(dir, "daten", "Papierkorb", Assert.Single(lib.Trash).File)).Length);
        }
        finally
        {
            Library.Bin = null;
            Directory.Delete(dir, true);
        }
    });

    /// <summary>Geht während des Wartens wieder etwas auf, wird die EXE noch nicht getauscht.</summary>
    [Fact]
    public async Task UpdateSiehtVorDemTauschNochEinmalNach()
    {
        var open = false;
        int settled = 0, asked = 0;
        await App.Free(() =>
        {
            asked++;
            if (asked > 4) open = false; // der Nutzer schließt es wieder
            return open;
        }, () =>
        {
            open = ++settled == 1; // beim ersten Mal ging gerade ein Editor auf
            return Task.CompletedTask;
        }, TimeSpan.FromMilliseconds(1));
        Assert.False(open);
        Assert.Equal(2, settled);
    }

    [Fact]
    public void GriffLaesstLosWennDieMausWegIst() => Wpf.Do(() =>
    {
        var b = new TrimBar(10);
        void Raise(RoutedEvent e) => b.RaiseEvent(e == Mouse.LostMouseCaptureEvent ? new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = e } : new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = e });
        foreach (var end in new[] { Mouse.LostMouseCaptureEvent, UIElement.MouseLeftButtonUpEvent })
        {
            Raise(UIElement.MouseLeftButtonDownEvent);
            Assert.True(b.Held);
            Raise(end);
            Assert.False(b.Held);
        }
    });

    private static async Task<Film> Clip(string dir, int seconds)
    {
        var f = Path.Combine(Directory.CreateDirectory(dir).FullName, "video.mp4");
        await Ffmpeg.Run(["-y", "-f", "lavfi", "-i", $"testsrc=s=320x200:r=30:d={seconds}", "-pix_fmt", "yuv420p", f]);
        return await Film.Open(f);
    }

    private static async Task With(int seconds, Action<Film, string> test)
    {
        try { await Ffmpeg.Ready(); }
        catch (InvalidOperationException) when (Environment.GetEnvironmentVariable("CI") != "true") { return; } // auf dem PC ohne FFmpeg; im Bau muss es da sein
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            var take = Path.Combine(dir, "aufnahme");
            var film = await Clip(take, seconds);
            Wpf.Do(() => test(film, take));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>Jedes Bild dauert doppelt so lang wie erlaubt: Das Bild bleibt trotzdem nie länger stehen.</summary>
    [Fact]
    public Task LangsamerPcFriertNichtEin() => With(3, (film, take) =>
    {
        using var p = new Player(film) { Slow = 60 };
        var at = new List<double>();
        var clock = Stopwatch.StartNew();
        var ended = false;
        p.Shown += (_, _) => at.Add(clock.Elapsed.TotalSeconds);
        p.Ended += () => ended = true;
        _ = p.Play(0, 3);
        LiveTests.Pump(() => ended, 40000);
        Assert.True(ended);
        Assert.True(at.Count >= 6, $"nur {at.Count} Bilder");
        Assert.True(at.Zip(at.Skip(1), (a, b) => b - a).Max() < 1.5, string.Join(" ", at.Select(t => t.ToString("0.0"))));
    });

    /// <summary>Gleich wieder angehalten: Es kommt weder ein Bild noch bleibt ein FFmpeg übrig.</summary>
    [Fact]
    public Task SofortAngehaltenBleibtStill() => With(2, (film, take) =>
    {
        using var p = new Player(film);
        var seen = 0;
        p.Shown += (_, _) => seen++;
        var first = p.Play(0, 2);
        p.Stop();
        var second = p.Play(0, 2);
        var third = p.Play(1, 2); // sprang gleich weiter
        LiveTests.Pump(() => first.IsCompleted && second.IsCompleted && seen > 3);
        Assert.True(first.IsCompletedSuccessfully && second.IsCompletedSuccessfully);
        p.Stop();
        LiveTests.Pump(() => third.IsCompleted);
        var n = seen;
        LiveTests.Pump(() => false, 300);
        Assert.Equal(n, seen);
        File.Delete(film.File); // ginge nicht, läse noch eines
    });

    [Fact]
    public Task VerworfenesIstAuchNachEinemFehlerWeg() => With(1, (film, take) =>
    {
        var w = new VideoWindow(film, "x", take) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 };
        w.Show();
        LiveTests.Pump(() => w.IsLoaded);
        w.Watch(Task.FromException(new NotSupportedException("Filmstreifen")));
        Ui.Answer = _ => 1; // nicht speichern
        try { w.Close(); }
        finally { Ui.Answer = null; }
        var gone = VideoWindow.Settled();
        LiveTests.Pump(() => gone.IsCompleted);
        Assert.False(Directory.Exists(take));
    });
}
