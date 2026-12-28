using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using GimboShot.Capture;

namespace GimboShot.Tests;

/// <summary>Braucht den echten Bildschirm. Ohne GIMBO_SHOT_LIVE=1 sichtbar übersprungen statt still bestanden.</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    /// <inheritdoc cref="LiveTheoryAttribute.Quiet"/>
    public bool Quiet { get; set; }

    public override string? Skip { get => Quiet && Environment.GetEnvironmentVariable("GIMBO_SHOT_LIVE") == "1" ? null : Live.Why; set { } }
}

/// <inheritdoc cref="LiveFactAttribute"/>
public sealed class LiveTheoryAttribute : TheoryAttribute
{
    /// <summary>Rührt weder Maus noch Tastatur an und stört nicht, wenn jemand am PC sitzt.</summary>
    public bool Quiet { get; set; }

    public override string? Skip { get => Quiet && Environment.GetEnvironmentVariable("GIMBO_SHOT_LIVE") == "1" ? null : Live.Why; set { } }
}

internal static class Live
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Time; }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput i);

    // Einmal beim Start gemessen: danach zählen auch die Klicks der Tests selbst
    public static readonly string? Why = Environment.GetEnvironmentVariable("GIMBO_SHOT_LIVE") != "1" ? "Nur mit GIMBO_SHOT_LIVE=1"
        : Idle() < 20 ? "Der PC wird gerade benutzt: Maus und Fenster kämen sich in die Quere" : null;

    private static double Idle()
    {
        if (Environment.GetEnvironmentVariable("CI") == "true") return double.MaxValue;
        var i = new LastInput { Size = 8 };
        return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.Time) / 1000.0 : 0;
    }
}

/// <summary>Echter Browser mit eigenem, leerem Profil. Nur mit GIMBO_SHOT_LIVE=1; fehlt dann ein Browser, schlägt der Test fehl, statt still zu bestehen.</summary>
internal sealed class Browser : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("gimboshot");
    private readonly Process _process;

    public WindowInfo Window { get; private set; } = null!;

    public Browser(string title, string body, int width, int height, Color ready)
    {
        var page = Path.Combine(_dir.FullName, "a.html");
        File.WriteAllText(page, $"<!doctype html><meta charset=utf-8><title>{title}</title>{body}");
        var url = "file:///" + page.Replace('\\', '/');
        var profile = Directory.CreateDirectory(Path.Combine(_dir.FullName, "p")).FullName;
        string? Find(Environment.SpecialFolder f, string p) => Path.Combine(Environment.GetFolderPath(f), p) is var x && File.Exists(x) ? x : null;
        if (Find(Environment.SpecialFolder.ProgramFilesX86, @"Microsoft\Edge\Application\msedge.exe") is { } edge)
            _process = Start(edge, $"--user-data-dir=\"{profile}\" --no-first-run --app=\"{url}\" --window-position=60,60 --window-size={width},{height}");
        else
        {
            var fox = Find(Environment.SpecialFolder.ProgramFiles, @"Mozilla Firefox\firefox.exe");
            Assert.True(fox != null, "Weder Edge noch Firefox gefunden");
            File.WriteAllText(Path.Combine(profile, "user.js"), string.Join("\n", new[]
            {
                "\"browser.aboutwelcome.enabled\", false", "\"browser.shell.checkDefaultBrowser\", false", "\"datareporting.policy.dataSubmissionEnabled\", false", "\"browser.startup.homepage_override.mstone\", \"ignore\"",
                "\"toolkit.telemetry.reportingpolicy.firstRun\", false", "\"termsofuse.bypassNotification\", true", "\"browser.sessionstore.resume_from_crash\", false", "\"app.update.enabled\", false", "\"widget.windows.window_occlusion_tracking.enabled\", false",
            }.Select(p => $"user_pref({p});")));
            _process = Start(fox!, $"-no-remote -profile \"{profile}\" -width {width} -height {height} \"{url}\"");
        }
        try
        {
            WindowInfo? w = null;
            LiveTests.Pump(() => (w = Grab.Windows().FirstOrDefault(x => x.Title.Contains(title))) != null, 45000);
            Assert.True(w != null, "Browserfenster nicht erschienen");
            Native.SetWindowPos(w!.Handle, -1, 60, 60, 0, 0, 0x0001 | 0x0010); // vor allen anderen, sonst nähme der Test fremde Fenster auf
            // Erst wenn die Farbe der Seite zu sehen ist, ist sie gezeichnet; danach noch kurz beruhigen lassen
            bool Painted()
            {
                Window = Grab.Describe(w!.Handle)!;
                var px = Editor.Filters.Pixels(Grab.Pixels(Window.Rect, false));
                var hits = 0;
                for (var i = 0; i < px.Length; i += 4)
                    if (Math.Abs(px[i] - ready.B) < 12 && Math.Abs(px[i + 1] - ready.G) < 12 && Math.Abs(px[i + 2] - ready.R) < 12) hits++;
                return hits > 5000;
            }
            var seen = false;
            LiveTests.Pump(() => seen = Painted(), 30000);
            Assert.True(seen, "Seite nicht gezeichnet");
            LiveTests.Pump(() => false, 1000);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static Process Start(string exe, string args) => Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false })!;

    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int id);

    public void Dispose()
    {
        // Der gestartete Prozess reicht oft nur weiter: darum auch den, dem unser eigenes Fenster gehört.
        // Erst höflich schließen: nach einem harten Ende startet Firefox beim nächsten Mal anders
        if (Window != null && GetWindowThreadProcessId(Window.Handle, out var id) != 0)
        {
            using var owner = Process.GetProcessById(id);
            PostMessage(Window.Handle, 0x0010 /* WM_CLOSE */, 0, 0);
            if (!owner.WaitForExit(10000)) Kill(owner);
        }
        Kill(_process);
        for (var i = 0; i < 25; i++)
            try
            {
                _dir.Delete(true);
                break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
    }

    private static void Kill(Process p)
    {
        try
        {
            p.Kill(entireProcessTree: true);
            p.WaitForExit(5000);
        }
        catch (InvalidOperationException)
        {
            // schon beendet
        }
    }
}
