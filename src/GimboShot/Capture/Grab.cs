using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Capture;

/// <summary>Ein Fenster zum Zeitpunkt der Aufnahme, Maße in Bildschirmpixeln.</summary>
public sealed record WindowInfo(IntPtr Handle, Int32Rect Rect, string Title, bool Rounded, Int32Rect[] Parts);

/// <summary>Holt Pixel, Mauszeiger und Fensterliste vom Bildschirm.</summary>
public static class Grab
{
    /// <summary>Alle Bildschirme zusammen, in Pixeln; der Ursprung kann negativ sein.</summary>
    public static Int32Rect Everything => new(Native.GetSystemMetrics(76), Native.GetSystemMetrics(77), Native.GetSystemMetrics(78), Native.GetSystemMetrics(79));

    public static Int32Rect MonitorAt(int x, int y)
    {
        var mi = new Native.MONITORINFO { Size = Marshal.SizeOf<Native.MONITORINFO>() };
        return Native.GetMonitorInfo(Native.MonitorFromPoint(new() { X = x, Y = y }, 2), ref mi) ? ToRect(mi.Monitor) : Everything;
    }

    internal static Int32Rect ToRect(Native.RECT r) => new(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));

    public static Int32Rect Intersect(Int32Rect a, Int32Rect b)
    {
        int x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y);
        int r = Math.Min(a.X + a.Width, b.X + b.Width), t = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return r > x && t > y ? new(x, y, r - x, t - y) : default;
    }

    /// <summary>Bildschirminhalt als eingefrorenes Bild mit 96 dpi (ein Pixel = eine Einheit).</summary>
    public static BitmapSource Pixels(Int32Rect r, bool cursor)
    {
        var screen = Native.GetDC(0);
        var dc = Native.CreateCompatibleDC(screen);
        var info = new Native.BITMAPINFO { Size = 40, Width = r.Width, Height = -r.Height, Planes = 1, BitCount = 32 };
        var bmp = Native.CreateDIBSection(dc, ref info, 0, out var bits, 0, 0);
        try
        {
            if (bmp == 0) throw new InvalidOperationException(L.T("Der Bildschirm lässt sich gerade nicht aufnehmen.", "The screen can't be captured right now."));
            var old = Native.SelectObject(dc, bmp);
            var ok = Native.BitBlt(dc, 0, 0, r.Width, r.Height, screen, r.X, r.Y, 0x00CC0020 | 0x40000000 /* SRCCOPY | CAPTUREBLT */);
            if (ok && cursor) DrawCursor(dc, r);
            Native.GdiFlush();
            Native.SelectObject(dc, old);
            if (!ok) throw new InvalidOperationException(L.T("Der Bildschirm lässt sich gerade nicht aufnehmen (gesperrt oder Abfrage von Windows offen).",
                                                             "The screen can't be captured right now (locked, or a Windows prompt is open)."));
            var img = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgr32, null, bits, r.Width * 4 * r.Height, r.Width * 4);
            img.Freeze();
            return img;
        }
        finally
        {
            if (bmp != 0) Native.DeleteObject(bmp);
            Native.DeleteDC(dc);
            Native.ReleaseDC(0, screen);
        }
    }

    /// <summary>Mauszeiger nachträglich auf ein Bild des Schreibtischs.</summary>
    /// <param name="r">Wo das Bild liegt.</param>
    /// <param name="p">Wie er beim Auslösen aussah und stand.</param>
    public static BitmapSource WithCursor(BitmapSource img, Int32Rect r, Pointer p)
    {
        var dc = Native.CreateCompatibleDC(0);
        var info = new Native.BITMAPINFO { Size = 40, Width = r.Width, Height = -r.Height, Planes = 1, BitCount = 32 };
        var bmp = Native.CreateDIBSection(dc, ref info, 0, out var bits, 0, 0);
        try
        {
            if (bmp == 0) return img;
            img.CopyPixels(new Int32Rect(0, 0, r.Width, r.Height), bits, r.Width * 4 * r.Height, r.Width * 4);
            var old = Native.SelectObject(dc, bmp);
            p.Draw(dc, r);
            Native.GdiFlush();
            Native.SelectObject(dc, old);
            var b = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgr32, null, bits, r.Width * 4 * r.Height, r.Width * 4);
            b.Freeze();
            return b;
        }
        finally
        {
            if (bmp != 0) Native.DeleteObject(bmp);
            Native.DeleteDC(dc);
        }
    }

    private static void DrawCursor(IntPtr dc, Int32Rect r)
    {
        using var p = Pointer.Now();
        p?.Draw(dc, r);
    }

    /// <summary>Mauszeiger zu einem Zeitpunkt.</summary>
    public sealed class Pointer : IDisposable
    {
        private readonly IntPtr _icon;
        private readonly int _x, _y;

        private Pointer(IntPtr icon, int x, int y) => (_icon, _x, _y) = (icon, x, y);

        /// <summary>null, wenn gerade keiner zu sehen ist.</summary>
        public static Pointer? Now()
        {
            var ci = new Native.CURSORINFO { Size = Marshal.SizeOf<Native.CURSORINFO>() };
            // Als Kopie: der Zeiger gehört einem anderen Programm, das ihn jederzeit wegwerfen darf
            if (!Native.GetCursorInfo(ref ci) || (ci.Flags & 1) == 0 || Native.CopyIcon(ci.Cursor) is not (not 0 and var icon)) return null;
            if (!Native.GetIconInfo(icon, out var ii))
            {
                Native.DestroyIcon(icon);
                return null;
            }
            if (ii.Mask != 0) Native.DeleteObject(ii.Mask);
            if (ii.Color != 0) Native.DeleteObject(ii.Color);
            return new(icon, ci.Pos.X - ii.HotX, ci.Pos.Y - ii.HotY);
        }

        internal void Draw(IntPtr dc, Int32Rect r) => Native.DrawIconEx(dc, _x - r.X, _y - r.Y, _icon, 0, 0, 0, 0, 3);

        public void Dispose() => Native.DestroyIcon(_icon);
    }

    /// <summary>Eigenständige Kopie eines Ausschnitts: der Rest des Bildschirms bleibt nicht im Speicher oder in einer Datei hängen.</summary>
    public static BitmapSource Crop(BitmapSource img, Int32Rect r)
    {
        r = Intersect(r, new(0, 0, img.PixelWidth, img.PixelHeight));
        if (r.Width == 0) throw new ArgumentException("leerer Ausschnitt");
        var stride = (r.Width * img.Format.BitsPerPixel + 7) / 8;
        var px = new byte[stride * r.Height];
        img.CopyPixels(r, px, stride, 0);
        var b = BitmapSource.Create(r.Width, r.Height, 96, 96, img.Format, img.Palette, px, stride);
        b.Freeze();
        return b;
    }

    public static BitmapSource Paste(BitmapSource img, BitmapSource part, int x, int y)
    {
        var b = new WriteableBitmap(img);
        var src = part.Format == b.Format ? part : new FormatConvertedBitmap(part, b.Format, null, 0);
        var stride = (part.PixelWidth * b.Format.BitsPerPixel + 7) / 8;
        var px = new byte[stride * part.PixelHeight];
        src.CopyPixels(px, stride, 0);
        b.WritePixels(new(x, y, part.PixelWidth, part.PixelHeight), px, stride, 0);
        b.Freeze();
        return b;
    }

    /// <summary>Rechteck ohne den unsichtbaren Rand, den Windows um Fenster legt.</summary>
    private static Int32Rect Frame(IntPtr h) =>
        Native.DwmGetWindowAttribute(h, 9 /* EXTENDED_FRAME_BOUNDS */, out Native.RECT r, 16) == 0 || Native.GetWindowRect(h, out r) ? ToRect(r) : default;

    public static WindowInfo? Describe(IntPtr h, bool parts = false)
    {
        var rect = Frame(h);
        if (h == 0 || rect.Width < 4 || rect.Height < 4) return null;
        var title = new StringBuilder(512);
        Native.GetWindowText(h, title, title.Capacity);
        var style = Native.GetWindowLong(h, -16);
        var rounded = Environment.OSVersion.Version.Build >= 22000 && (style & 0x00C00000) == 0x00C00000 && !Native.IsZoomed(h);
        var children = new List<Int32Rect>();
        if (parts)
            Native.EnumChildWindows(h, (c, _) =>
            {
                if (Native.IsWindowVisible(c) && Native.GetWindowRect(c, out var r))
                {
                    var i = Intersect(ToRect(r), rect);
                    if (i.Width > 8 && i.Height > 8 && !i.Equals(rect)) children.Add(i);
                }
                return children.Count < 400;
            }, 0);
        return new(h, rect, title.ToString(), rounded, [.. children.Distinct()]);
    }

    /// <summary>Sichtbare Fenster von vorn nach hinten.</summary>
    public static List<WindowInfo> Windows()
    {
        var list = new List<WindowInfo>();
        var cls = new StringBuilder(128);
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            if ((Native.GetWindowLong(h, -20) & 0x20 /* WS_EX_TRANSPARENT: unsichtbare Überlagerungen */) != 0) return true;
            if (Native.DwmGetWindowAttribute(h, 14 /* CLOAKED */, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (Native.GetWindowDisplayAffinity(h, out var hidden) && hidden == 0x11) return true; // auf dem Bild nicht zu sehen
            cls.Clear();
            Native.GetClassName(h, cls, cls.Capacity);
            if (cls.ToString() is "Progman" or "WorkerW") return true; // Desktop: dafür gibt es den ganzen Bildschirm
            if (Describe(h, parts: true) is { } w) list.Add(w);
            return true;
        }, 0);
        return list;
    }

    /// <summary>Windows 11 rundet Fensterecken ab: den Hintergrund in den Ecken durchsichtig machen.</summary>
    public static BitmapSource Rounded(BitmapSource img, double radius)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            var r = new Rect(0, 0, img.PixelWidth, img.PixelHeight);
            dc.PushClip(new RectangleGeometry(r, radius, radius));
            dc.DrawImage(img, r);
        }
        var b = new RenderTargetBitmap(img.PixelWidth, img.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        b.Freeze();
        return b;
    }

    public static double ScaleAt(int x, int y) =>
        Native.GetDpiForMonitor(Native.MonitorFromPoint(new() { X = x, Y = y }, 2), 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
}
