using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GimboShot.Capture;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot;

/// <summary>Bilder fürs README: alle Fenster mit erfundenem Inhalt, außerhalb des Bildschirms gezeichnet.</summary>
internal static class Pictures
{
    private const double Scale = 1.5;

    public static void Make(string folder)
    {
        TrayPane.Offscreen = true;
        Directory.CreateDirectory(folder);
        foreach (var lang in new[] { "de", "en" })
        {
            L.Use(lang);
            foreach (var theme in new[] { "dark", "light", "warm" })
            {
                if (lang == "en" && theme != "dark") continue;
                var demo = Path.Combine(folder, "beispiel-" + lang);
                var desk = Desk();
                App.Settings = new Settings { Language = lang, Theme = theme, AskOnClose = false, Folder = @"C:\Users\Alex\Pictures\Gimbo Shot" };
                foreach (var (name, r) in new[] { (L.T("Reiseplan", "Travel plan"), new Int32Rect(180, 110, 860, 560)), (L.T("Karte", "Map"), new Int32Rect(1080, 220, 360, 300)), (L.T("Kosten", "Costs"), new Int32Rect(210, 400, 380, 230)) })
                {
                    var f = Path.Combine(demo, $"2026-12-28 10_{42 - App.Settings.History.Count * 7}_08 {name}.png");
                    ImageFiles.Write(Grab.Crop(desk, r), f, 90);
                    App.Settings.History.Add(f);
                }
                Design.Apply(theme);
                string To(string n) => Path.Combine(folder, $"{n}-{theme}-{lang}.png");
                foreach (var page in new[] { "capture", "after", "save", "keys", "editor", "look", "info" })
                    Shoot(new SettingsWindow(page) { Width = 940, Height = 660 }, To("einstellungen-" + page));
                Shoot(new Flyout(), To("karte"));
                Shoot(new TrayMenu(), To("menue"));
                Shoot(new TargetMenu(new Shot(Grab.Crop(desk, new(180, 110, 860, 560)), "Test")), To("auswahl"));
                Shoot(Editor(desk), To("editor"));
                if (theme != "dark") continue;
                var view = new OverlayView(desk, new(0, 0, 1600, 1000), []) { Width = 1600, Height = 1000, Magnifier = true };
                view.MoveTo(222, 406, false, false);
                view.Begin();
                view.MoveTo(566, 541, false, false);
                Render(view, new(1600, 1000), To("aufnahme"), 1);
                // Element-Auswahl: drei gesammelt, eines unter der Maus
                var pick = new OverlayView(desk, new(0, 0, 1600, 1000), []) { Width = 1600, Height = 1000, Mode = Pick.Element };
                foreach (var r in Parts)
                {
                    pick.MoveTo(r.X + r.Width / 2, r.Y + r.Height / 2, false, false);
                    pick.Show(new(0, 0, [r], 0));
                    if (r.Equals(Parts[^1])) break;
                    pick.Mark();
                }
                Render(pick, new(1600, 1000), To("elemente"), 2);
                pick.Mark();
                ImageFiles.Write(Outline.Cut(desk, pick.Marked), To("freigestellt"), 90);
            }
        }
    }

    /// <summary>Knöpfe im Fenster „Fähre“ auf dem erfundenen Schreibtisch.</summary>
    private static readonly Int32Rect[] Parts = [new(1108, 638, 188, 46), new(1312, 633, 56, 56), new(1108, 708, 128, 38), new(1254, 708, 128, 38)];

    private static EditorWindow Editor(BitmapSource desk)
    {
        var w = new EditorWindow(new Shot(Grab.Crop(desk, new(180, 110, 860, 560)), L.T("Reiseplan", "Travel plan"))) { Width = 1120, Height = 740 };
        var red = "#FFE5383B";
        w.Doc.Shapes.AddRange([
            new Shape { Kind = Kind.Highlight, Filter = Filter.Marker, Fill = "#FFFFE94A", X = 44, Y = 96, W = 250, H = 30 },
            new Shape { Kind = Kind.Obscure, Filter = Filter.Pixelate, Amount = 9, X = 560, Y = 170, W = 200, H = 30 },
            new Shape { Kind = Kind.Rect, Stroke = red, Fill = "#00FFFFFF", Thick = 4, X = 34, Y = 292, W = 380, H = 226 },
            new Shape { Kind = Kind.Arrow, Stroke = red, Thick = 5, X = 560, Y = 330, W = -132, H = 40, EndHead = true },
            new Shape { Kind = Kind.Bubble, Stroke = "#FF1A1B1E", Fill = "#FFFFE94A", Thick = 2, Size = 19, Bold = true, Align = 1, X = 545, Y = 236, W = 236, H = 64, TailX = 24, TailY = 96, Text = L.T("Das ist günstiger!", "This one is cheaper!") },
            new Shape { Kind = Kind.Counter, Stroke = "#FFFFFFFF", Fill = red, X = 14, Y = 90, W = 38, H = 38, Size = 20 },
            new Shape { Kind = Kind.Counter, Stroke = "#FFFFFFFF", Fill = red, X = 14, Y = 272, W = 38, H = 38, Size = 20 },
        ]);
        w.Loaded += (_, _) => w.Dispatcher.BeginInvoke(() => w.Surface.Pick(w.Doc.Shapes[4]), DispatcherPriority.Loaded);
        return w;
    }

    private static void Shoot(Window w, string file)
    {
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = w.Top = -20000;
        w.Show();
        Settle();
        var c = (FrameworkElement)w.Content;
        var size = new Size(c.ActualWidth, c.ActualHeight);
        Save(c, size, file, Scale, w.Background);
        w.Close();
        Settle();
    }

    private static void Render(FrameworkElement e, Size size, string file, double scale)
    {
        e.Measure(size);
        e.Arrange(new(size));
        e.UpdateLayout();
        Settle();
        Save(e, size, file, scale, null);
    }

    private static void Save(Visual v, Size size, string file, double scale, Brush? back)
    {
        var d = new DrawingVisual();
        using (var dc = d.RenderOpen())
        {
            if (back != null) dc.DrawRectangle(back, null, new(size));
            dc.DrawRectangle(new VisualBrush(v) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new(size) }, null, new(size));
        }
        var r = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        r.Render(d);
        r.Freeze();
        ImageFiles.Write(r, file, 90);
    }

    private static void Settle()
    {
        for (var i = 0; i < 2; i++) Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    /// <summary>Erfundener Schreibtisch mit zwei Fenstern, damit nie etwas Echtes auf einem Bild landet.</summary>
    private static BitmapSource Desk()
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            Brush B(string c) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
            void T(string t, double x, double y, double size, string color, bool bold = false) => dc.DrawText(new FormattedText(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, B(color), 1), new(x, y));
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x24, 0x5B, 0x7A), Color.FromRgb(0xE7, 0xA9, 0x77), 60), null, new(0, 0, 1600, 1000));
            dc.DrawGeometry(B("#33224A63"), null, Geometry.Parse("M0,760 C260,600 420,700 640,640 S1100,470 1600,690 V1000 H0 Z"));
            dc.DrawGeometry(B("#55203A52"), null, Geometry.Parse("M0,880 C300,760 620,860 900,800 S1400,760 1600,840 V1000 H0 Z"));
            void Win(double x, double y, double w, double h, string title)
            {
                dc.DrawRoundedRectangle(B("#30000000"), null, new(x - 4, y + 4, w + 8, h + 8), 12, 12);
                dc.DrawRoundedRectangle(B("#FFFFFF"), null, new(x, y, w, h), 9, 9);
                dc.DrawRoundedRectangle(B("#EEF1F5"), null, new(x, y, w, 38), 9, 9);
                dc.DrawRectangle(B("#EEF1F5"), null, new(x, y + 20, w, 18));
                T(title, x + 16, y + 9, 14, "#3A3D44");
                var p = new Pen(B("#5A5F69"), 1.2);
                dc.DrawLine(p, new(x + w - 28, y + 14), new(x + w - 18, y + 24));
                dc.DrawLine(p, new(x + w - 18, y + 14), new(x + w - 28, y + 24));
                dc.DrawRectangle(null, p, new(x + w - 66, y + 14, 10, 10));
                dc.DrawLine(p, new(x + w - 104, y + 19), new(x + w - 94, y + 19));
            }
            Win(180, 110, 860, 560, L.T("Reiseplan", "Travel plan"));
            T(L.T("Drei Tage am See", "Three days at the lake"), 226, 162, 28, "#1A1B1E", true);
            T(L.T("Abfahrt Freitag um 8:15 Uhr", "Leaving Friday at 8:15"), 232, 210, 18, "#1A1B1E");
            T(L.T("Zug bis zur Endstation, danach zehn Minuten zu Fuß.", "Take the train to the last stop, then walk ten minutes."), 232, 246, 16, "#4A4E57");
            T(L.T("Buchungsnummer", "Booking number"), 742, 254, 13, "#7A7F89");
            T("QX7-4481-MUSTER", 742, 283, 18, "#1A1B1E", true);
            T(L.T("Unterkunft im Vergleich", "Places to stay"), 232, 340, 18, "#1A1B1E", true);
            var names = new[] { L.T("Hütte", "Cabin"), L.T("Pension", "Guest house"), "Hotel", L.T("Zelt", "Tent") };
            var cost = new[] { 96, 128, 190, 42 };
            for (var i = 0; i < 4; i++)
            {
                var y = 420 + i * 48;
                T(names[i], 236, y, 15, "#4A4E57");
                dc.DrawRoundedRectangle(B(i == 0 ? "#2A9D8F" : "#A9C7D9"), null, new(330, y, cost[i], 22), 5, 5);
                T(cost[i] + " €", 340 + cost[i], y, 15, "#1A1B1E", true);
            }
            T(L.T("Mitnehmen", "Bring along"), 742, 480, 16, "#1A1B1E", true);
            var things = L.T("de", "en") == "en" ? new[] { "Rain jacket", "Swimming things", "Card games" } : ["Regenjacke", "Badesachen", "Kartenspiel"];
            for (var i = 0; i < 3; i++) T("•  " + things[i], 746, 512 + i * 28, 15, "#4A4E57");
            Win(1080, 220, 360, 300, L.T("Karte", "Map"));
            dc.DrawRectangle(B("#DDEBD3"), null, new(1081, 258, 358, 261));
            dc.DrawGeometry(B("#8CC4E0"), null, Geometry.Parse("M1150,330 C1220,280 1330,300 1370,360 S1330,470 1240,460 S1090,400 1150,330 Z"));
            dc.DrawGeometry(null, new Pen(B("#FFFFFF"), 6), Geometry.Parse("M1081,480 C1180,500 1290,490 1439,420"));
            dc.DrawEllipse(B("#E5383B"), new Pen(B("#FFFFFF"), 3), new(1180, 466), 9, 9);
            Win(1080, 560, 330, 220, L.T("Fähre", "Ferry"));
            void Center(string t, Int32Rect r, double size, string color)
            {
                var f = new FormattedText(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, B(color), 1);
                dc.DrawText(f, new(r.X + (r.Width - f.Width) / 2, r.Y + (r.Height - f.Height) / 2));
            }
            void Knob(int i, double q, string color, string text, string ink)
            {
                var r = Parts[i];
                dc.DrawRoundedRectangle(B(color), null, new(r.X, r.Y, r.Width, r.Height), q, q);
                Center(text, r, i == 1 ? 26 : 16, ink);
            }
            Knob(0, 23, "#1F6FEB", L.T("Jetzt buchen", "Book now"), "#FFFFFF");
            Knob(1, 28, "#E5383B", "♥", "#FFFFFF");
            Knob(2, 9, "#2A9D8F", L.T("Hinfahrt", "Outbound"), "#FFFFFF");
            Knob(3, 9, "#F4A259", L.T("Rückfahrt", "Return"), "#2B1A08");
            dc.DrawRectangle(B("#E61C2430"), null, new(0, 952, 1600, 48));
            for (var i = 0; i < 6; i++) dc.DrawRoundedRectangle(B(new[] { "#5AA9E6", "#F4A259", "#7FC29B", "#C6A5E8", "#F28482", "#E0E4EA" }[i]), null, new(668 + i * 46, 963, 26, 26), 6, 6);
            T("10:42", 1540, 966, 14, "#FFFFFF");
        }
        var r = new RenderTargetBitmap(1600, 1000, 96, 96, PixelFormats.Pbgra32);
        r.Render(v);
        return ImageFiles.Normal(r);
    }
}
