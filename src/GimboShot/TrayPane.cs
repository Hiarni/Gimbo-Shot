using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using GimboShot.Capture;

namespace GimboShot;

/// <summary>Rahmenloses kleines Fenster (Karte, Menü, Auswahl, Meldung): runde Ecken wie Windows 11, schließt genau einmal.</summary>
public abstract class TrayPane : Window
{
    private static readonly List<TrayPane> Live = [];
    private static readonly Dictionary<Type, DateTime> ClosedAt = [];

    /// <summary>Fürs Bildermachen: außerhalb des Bildschirms anzeigen.</summary>
    internal static bool Offscreen { get; set; }

    public bool IsClosing { get; private set; }
    protected bool CloseOnDeactivate { get; init; } = true;

    protected TrayPane(double width)
    {
        Title = "Gimbo Shot";
        Width = width;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.Height;
        Design.Dress(this);
        SourceInitialized += (_, _) =>
        {
            var round = 2; // DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND
            Native.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, sizeof(int));
        };
        Deactivated += (_, _) =>
        {
            if (CloseOnDeactivate) CloseOnce();
        };
        Closing += (_, _) => IsClosing = true;
        Closed += (_, _) =>
        {
            Live.Remove(this);
            ClosedAt[GetType()] = DateTime.UtcNow;
        };
        Live.Add(this);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) CloseOnce();
            else if (e.Key is Key.Down or Key.Up) MoveFocus(new(e.Key == Key.Down ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous));
        };
    }

    protected UIElement Body
    {
        set => Content = new Border { BorderThickness = new(1), Child = value }.Res(Border.BorderBrushProperty, "Line1");
    }

    /// <summary>Close() während des Schließens lässt das Programm abstürzen.</summary>
    public void CloseOnce()
    {
        if (!IsClosing) Close();
    }

    /// <summary>Karte und Menü vor einer Aufnahme schließen. Sagt, ob etwas offen war.</summary>
    public static bool CloseAll()
    {
        var open = Live.Where(p => p.CloseOnDeactivate).ToArray();
        foreach (var p in open) p.CloseOnce();
        return open.Length > 0;
    }

    public static void Toggle<T>() where T : TrayPane, new()
    {
        if (Live.OfType<T>().FirstOrDefault() is { } open)
        {
            open.CloseOnce();
            return;
        }
        // Der Klick aufs Symbol hat es eben schon durch Fokusverlust geschlossen: nicht gleich wieder öffnen
        if (ClosedAt.TryGetValue(typeof(T), out var t) && DateTime.UtcNow - t < TimeSpan.FromMilliseconds(400)) return;
        var w = new T();
        w.Show();
        w.Activate();
    }

    /// <summary>
    /// In Bildschirmpixeln an den Punkt legen, ganz im Arbeitsbereich des Bildschirms dort.
    /// Erst hinschieben, dann messen: bei anderer Skalierung ändert das Fenster dabei seine Größe.
    /// </summary>
    protected void Place(int x, int y, bool above, int bottomOffset = 0, bool corner = false)
    {
        if (Offscreen)
        {
            Left = Top = -20000;
            return;
        }
        var h = new WindowInteropHelper(this).Handle;
        var mi = new Native.MONITORINFO { Size = Marshal.SizeOf<Native.MONITORINFO>() };
        Native.GetMonitorInfo(Native.MonitorFromPoint(new() { X = x, Y = y }, 2), ref mi);
        const uint moveOnly = 0x0001 | 0x0004 | 0x0010;
        Native.SetWindowPos(h, 0, mi.Work.Left, mi.Work.Top, 0, 0, moveOnly);
        UpdateLayout();
        Native.GetWindowRect(h, out var r);
        int w = r.Right - r.Left, height = r.Bottom - r.Top, gap = 12;
        var left = corner ? mi.Work.Right - w - gap : above ? x - w : x;
        var top = corner ? mi.Work.Bottom - height - gap - bottomOffset : above ? y - height : y;
        Native.SetWindowPos(h, 0, Math.Clamp(left, mi.Work.Left + 8, Math.Max(mi.Work.Left + 8, mi.Work.Right - w - 8)),
            Math.Clamp(top, mi.Work.Top + 8, Math.Max(mi.Work.Top + 8, mi.Work.Bottom - height - 8)), 0, 0, moveOnly);
    }

    protected static Button MenuRow(UIElement icon, string text, string? key, Action run)
    {
        var d = new DockPanel();
        d.Children.Add(new Border { Width = 18, Margin = new(0, 0, 12, 0), Child = icon });
        if (key != null) d.Children.Add(new TextBlock { Text = key, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new(16, 0, 0, 0) }.Res(TextBlock.ForegroundProperty, "Text2").At(Dock.Right));
        d.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var b = new Button { Style = Ui.Style("MenuRow"), Content = d };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => run();
        return b;
    }

    protected static UIElement Small(string path) => new Viewbox { Width = 16, Height = 16, Child = Ui.Line(path, 20, (System.Windows.Media.Brush)Application.Current.FindResource("Link1")) };
}
