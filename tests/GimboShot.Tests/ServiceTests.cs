using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using GimboShot.Output;
using GimboShot.Services;

namespace GimboShot.Tests;

/// <summary>Updates, Einstellungen, Autostart, Speichern.</summary>
public class ServiceTests
{
    private sealed class Reply(Func<Stream> body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body()) });
    }

    /// <summary>Verbindung, über die nach den ersten Bytes nichts mehr kommt.</summary>
    private sealed class Dead : MemoryStream
    {
        private bool _first = true;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (!_first) await Task.Delay(Timeout.Infinite, ct);
            _first = false;
            return 10;
        }
    }

    [Fact]
    public async Task AbgerisseneVerbindungHaengtNicht()
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            var exe = Path.Combine(dir, "GimboShot.exe");
            using var http = new HttpClient(new Reply(() => new Dead()));
            var load = AppUpdate.PrepareAsync(http, new(new(9, 9, 9), new("https://example.org/x.zip"), new string('a', 64), true), exe, patience: TimeSpan.FromMilliseconds(200));
            Assert.Same(load, await Task.WhenAny(load, Task.Delay(10000)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => load);
            Assert.Empty(Directory.GetFiles(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TauschUndZurueck()
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            string exe = Path.Combine(dir, "a.exe"), fresh = exe + ".new";
            File.WriteAllText(exe, "alt");
            File.WriteAllText(fresh, "neu");
            AppUpdate.Swap(exe, fresh);
            Assert.Equal("neu", File.ReadAllText(exe));
            AppUpdate.Undo(exe);
            Assert.Equal("alt", File.ReadAllText(exe));
            Assert.Single(Directory.GetFiles(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("1.0.0", "1.0.0-beta.1+abc", true), InlineData("1.0.0", "1.0.0+ab-cd", false), InlineData("1.0.1", "1.0.0", true), InlineData("1.0.0", "1.0.1-beta", false), InlineData("1.0.0", "Unsinn", null)]
    public void VorabfassungIstAelter(string offered, string mine, bool? newer) => Assert.Equal(newer, AppUpdate.IsNewerThan(Version.Parse(offered), mine));

    [Fact]
    public void GesperrteEinstellungenBleibenUnberuehrt()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """{ "Quality": 55 }""");
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var s = Settings.Load(file);
                Assert.True(s.Unread);
                Assert.False(s.AutoUpdate); // ob er das will, steht in der gesperrten Datei
                Assert.Equal(90, s.Quality);
            }
            Assert.False(File.Exists(file + ".kaputt"));
            var again = Settings.Load(file);
            Assert.False(again.Unread);
            Assert.Equal(55, again.Quality);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData(null, false), InlineData(new byte[] { 2, 0, 0, 0 }, false), InlineData(new byte[] { 3, 0, 0, 0 }, true), InlineData(new byte[0], false)]
    public void ImTaskManagerAbgeschaltet(byte[]? value, bool off) => Assert.Equal(off, Autostart.Blocked(value));

    [Fact]
    public void DoppeltesKuerzelIstKeinFremdes() => Wpf.Do(() =>
    {
        using var keys = new Hotkeys();
        keys.Set([("Ctrl+Shift+Alt+F23", () => { }), ("Alt+Ctrl+Shift+F23", () => { }), ("", () => { })]);
        Assert.Empty(keys.Taken);
        Assert.Single(keys.Twice);
        keys.Set([("Ctrl+Shift+Alt+F23", () => { })]);
        Assert.Empty(keys.Twice);
    });

    [Theory]
    [InlineData("Main.cs – Editor", "Main.cs – Editor.png"), InlineData("Bild.JPG", "Bild.JPG"), InlineData("Bild.jpeg", "Bild.jpeg"), InlineData("Version 1.0", "Version 1.0.png"), InlineData("a.gimboshot", "a.gimboshot")]
    public void EndungNachWahl(string typed, string want) => Assert.Equal(want, ImageFiles.WithExtension(typed, ".png", ".gimboshot"));

    [Theory]
    [InlineData("Main.cs – Editor", "Main.cs – Editor.gimboshot"), InlineData("foto.jpg", "foto.jpg.gimboshot"), InlineData("a.GimboShot", "a.GimboShot")]
    public void ProjektBekommtSeineEndung(string typed, string want) => Assert.Equal(want, ImageFiles.WithExtension(typed, ".gimboshot", ".gimboshot"));

    [Fact]
    public void MisslungenesSpeichernLaesstDasAlteHeil() => Wpf.Do(() =>
    {
        var dir = Directory.CreateTempSubdirectory("gimboshot").FullName;
        try
        {
            var file = Path.Combine(dir, "a.png");
            ImageFiles.Write(Wpf.Plain(5, 5, Colors.Red), file, 90);
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.ThrowsAny<Exception>(() => ImageFiles.Write(Wpf.Plain(5, 5, Colors.Blue), file, 90));
            Assert.Equal(Colors.Red, Wpf.At(ImageFiles.Read(file), 2, 2));
            Assert.Single(Directory.GetFiles(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    });

    [Fact]
    public void AngeheftetesBildHaeltDasUpdateAuf() => Wpf.Do(() =>
    {
        var shot = new Shot(Wpf.Plain(20, 20, Colors.White), "x");
        Assert.True(App.Holds(new PinWindow(shot), settings: false));
        Assert.True(App.Holds(new TargetMenu(shot), settings: false));
        var s = new SettingsWindow("info");
        Assert.True(App.Holds(s, settings: true));
        Assert.False(App.Holds(s, settings: false)); // von dort aus wird das Update angestoßen
    });
}
