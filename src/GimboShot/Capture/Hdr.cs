using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Capture;

/// <summary>
/// Bildschirme mit eingeschaltetem HDR. Der übliche Weg liefert von dort blasse oder zu helle Farben; hier kommt das Bild mit 16 Bit
/// je Farbe (scRGB, linear) und wird so umgerechnet, dass Weiß wieder Weiß ist. Was heller strahlt, wird weiß.
/// </summary>
public static class Hdr
{
    /// <param name="White">Helligkeit gewöhnlicher Fenster in scRGB; 1 sind 80 Nits.</param>
    public sealed record Screen(IntPtr Monitor, Int32Rect Rect, double White);

    /// <summary>Leer, wenn HDR nirgends an ist, also auf den meisten PCs.</summary>
    public static List<Screen> Screens()
    {
        List<Screen> list = [];
        try
        {
            var white = Whites();
            if (white.Count > 0)
                EnumDisplayMonitors(0, 0, (IntPtr m, IntPtr _, ref Native.RECT _, IntPtr _) =>
                {
                    var i = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>(), Device = "" };
                    if (GetMonitorInfo(m, ref i) && white.TryGetValue(i.Device, out var w)) list.Add(new(m, Grab.ToRect(i.Monitor), w));
                    return true;
                }, 0);
        }
        catch (EntryPointNotFoundException e)
        {
            App.Log(e);
        }
        return list;
    }

    /// <summary>Name des Bildschirms (\\.\DISPLAY1) und sein Weiß, nur für jene mit HDR.</summary>
    private static Dictionary<string, double> Whites()
    {
        Dictionary<string, double> found = [];
        if (GetDisplayConfigBufferSizes(2, out var paths, out var modes) != 0 || paths == 0) return found; // 2: nur aktive
        byte[] p = new byte[paths * 72], m = new byte[modes * 64];
        if (QueryDisplayConfig(2, ref paths, p, ref modes, m, 0) != 0) return found;
        for (var i = 0; i < paths; i++)
        {
            var source = p.AsSpan(i * 72, 12); // Grafikkarte und Nummer: erst der Ausgang, 20 Byte weiter der Bildschirm
            var target = p.AsSpan(i * 72 + 20, 12);
            if (!On(target) || Ask(11, 24, target) is not { } level || Ask(1, 84, source) is not { } name) continue;
            var white = BitConverter.ToUInt32(level, 20) / 1000.0;
            found[Encoding.Unicode.GetString(name, 20, 64).Split('\0')[0]] = white is >= 0.5 and <= 20 ? white : 2.5;
        }
        return found;
    }

    private static bool On(ReadOnlySpan<byte> target)
    {
        // Seit Windows 11 24H2 steht dabei, ob es wirklich HDR ist oder nur der erweiterte Farbraum
        if (Ask(15, 36, target) is { } now) return BitConverter.ToInt32(now, 32) == 2;
        return Ask(9, 32, target) is { } old && (old[20] & 0b110) == 0b010;
    }

    private static byte[]? Ask(int what, int size, ReadOnlySpan<byte> who)
    {
        var b = new byte[size];
        BitConverter.TryWriteBytes(b.AsSpan(0), what);
        BitConverter.TryWriteBytes(b.AsSpan(4), size);
        who.CopyTo(b.AsSpan(8));
        return DisplayConfigGetDeviceInfo(b) == 0 ? b : null;
    }

    /// <summary>Ersetzt auf dem Bild die Bildschirme mit HDR. Klappt es bei einem nicht, bleibt dort das gewöhnliche Bild.</summary>
    /// <param name="all">Wo das Bild auf dem Schreibtisch liegt.</param>
    public static async Task<BitmapSource> Correct(BitmapSource image, Int32Rect all, IReadOnlyList<Screen> screens)
    {
        var parts = await Task.WhenAll(screens.Select(s => Task.Run(() => Picture(s))));
        for (var i = 0; i < parts.Length; i++)
            if (parts[i] is { } part) image = Grab.Paste(image, part, screens[i].Rect.X - all.X, screens[i].Rect.Y - all.Y);
        return image;
    }

    /// <summary>Länger wartet niemand auf die Auswahl.</summary>
    internal static TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(6);

    internal static async Task<BitmapSource?> Picture(Screen s)
    {
        int w = s.Rect.Width, h = s.Rect.Height;
        try
        {
            using var limit = new CancellationTokenSource(Patience);
            await Video.Ffmpeg.Ready().WaitAsync(limit.Token); // das erste Entpacken dauert länger; es läuft weiter und hilft der nächsten Aufnahme
            var px = await Video.Ffmpeg.Pipe(["-f", "lavfi", "-i", $"gfxcapture=hmonitor={(ulong)s.Monitor}:capture_cursor=0:display_border=0:output_fmt=16bit,hwdownload,format=rgbaf16le", "-frames:v", "1", "-f", "rawvideo", "pipe:1"], default, limit.Token);
            if (px.Length != (long)w * h * 8) throw new InvalidOperationException($"HDR: {px.Length} Byte statt {(long)w * h * 8}");
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, ToScreen(px, w, h, s.White), w * 4);
            b.Freeze();
            return b;
        }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            App.Log(e);
            return null;
        }
    }

    /// <summary>16 Bit je Farbe, linear, RGBA nach gewöhnlichem Bgr32.</summary>
    internal static byte[] ToScreen(byte[] half, int w, int h, double white)
    {
        var table = new byte[65536];
        for (var i = 0; i < table.Length; i++)
        {
            var v = (double)BitConverter.UInt16BitsToHalf((ushort)i) / white;
            v = double.IsNaN(v) ? 0 : Math.Clamp(v, 0, 1);
            table[i] = (byte)Math.Round(255 * (v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055));
        }
        var to = new byte[w * 4 * h];
        Parallel.For(0, h, y =>
        {
            var from = MemoryMarshal.Cast<byte, ushort>(half.AsSpan(y * w * 8, w * 8));
            var row = to.AsSpan(y * w * 4, w * 4);
            for (var i = 0; i < row.Length; i += 4) (row[i], row[i + 1], row[i + 2], row[i + 3]) = (table[from[i + 2]], table[from[i + 1]], table[from[i]], 255);
        });
        return to;
    }

    /// <summary>
    /// Dasselbe für Video, auf der Grafikkarte: FFmpegs eigene Umrechnung schneidet alles über 1 ab, bevor man es abdunkeln kann,
    /// darum macht es ein kleiner Shader.
    /// </summary>
    internal static string Filter(double white)
    {
        var file = Path.Combine(Path.GetTempPath(), "Gimbo Shot", FormattableString.Invariant($"hdr-{white:0.###}.glsl"));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, FormattableString.Invariant($"//!HOOK MAIN\n//!BIND HOOKED\n//!DESC gain\nvec4 hook() {{ return vec4(HOOKED_tex(HOOKED_pos).rgb * {1 / white:0.000000}, 1.0); }}\n"));
        // Im Filter trennt „:“ die Angaben und „\“ hebt auf, auch in Hochkommas noch einmal
        var path = file.Replace('\\', '/').Replace(":", @"\:").Replace("'", @"'\\\''");
        return $"setparams=colorspace=gbr:color_primaries=bt709:color_trc=linear:range=pc,libplacebo=custom_shader_path='{path}':colorspace=gbr:color_primaries=bt709:color_trc=iec61966-2-1:range=pc:tonemapping=clip:gamut_mode=clip:peak_detect=0:format=bgra";
    }

    private delegate bool EnumProc(IntPtr monitor, IntPtr dc, ref Native.RECT r, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int Size;
        public Native.RECT Monitor, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EnumProc each, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] path, ref uint modes, byte[] mode, IntPtr topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(byte[] packet);
}
