using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace GimboShot.Editor;

/// <summary>Farbverlauf mit Abstand, runden Ecken und Schatten um das Bild.</summary>
public static class Backdrop
{
    public static readonly (string Id, string De, string En, string From, string To)[] Looks =
    [
        ("copper", "Kupfer", "Copper", "#F3C9A6", "#A65D38"),
        ("evening", "Abend", "Evening", "#FFB88C", "#7A4B94"),
        ("sea", "Meer", "Sea", "#7FD8E8", "#2A5C9A"),
        ("forest", "Wald", "Forest", "#B7E4A8", "#2B7A5B"),
        ("lilac", "Flieder", "Lilac", "#E9D5F5", "#8C7AE6"),
        ("night", "Nacht", "Night", "#3A4256", "#12141C"),
        ("light", "Hell", "Light", "#FFFFFF", "#DDE2EA"),
    ];

    public static Brush Brush(string id)
    {
        var l = Looks.FirstOrDefault(l => l.Id == id) is { Id: not null } hit ? hit : Looks[0];
        var b = new LinearGradientBrush(Painter.Color(l.From), Painter.Color(l.To), new Point(0, 0), new Point(1, 1));
        b.Freeze();
        return b;
    }

    /// <param name="margin">Abstand ringsum in Pixeln; um so viel rücken auch die Elemente.</param>
    public static BitmapSource Apply(BitmapSource img, string look, int margin, int radius)
    {
        int w = img.PixelWidth + 2 * margin, h = img.PixelHeight + 2 * margin;
        var place = new Rect(margin, margin, img.PixelWidth, img.PixelHeight);
        var root = new ContainerVisual();
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen()) dc.DrawRectangle(Brush(look), null, new(0, 0, w, h));
        root.Children.Add(back);
        var front = new DrawingVisual { Effect = new DropShadowEffect { BlurRadius = Math.Clamp(margin * 0.7, 6, 60), ShadowDepth = Math.Clamp(margin * 0.15, 1, 14), Direction = 270, Opacity = 0.45, Color = Colors.Black } };
        using (var dc = front.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(place, radius, radius));
            dc.DrawImage(img, place);
        }
        root.Children.Add(front);
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        b.Render(root);
        b.Freeze();
        return b;
    }

    /// <summary>Auswahl mit Vorschau; ändert die gemerkten Einstellungen.</summary>
    internal static FrameworkElement Panel(BitmapSource img, Settings s)
    {
        // Vorschau aus einem kleinen Bild, damit die Regler auch bei großen Aufnahmen flüssig bleiben
        var k = Math.Min(1, Math.Min(360.0 / img.PixelWidth, 200.0 / img.PixelHeight));
        var small = k < 1 ? Effects.Scale(img, Math.Max(1, (int)(img.PixelWidth * k)), Math.Max(1, (int)(img.PixelHeight * k))) : img;
        var view = new Image { Height = 220, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new(0, 0, 0, 14) };
        void Show() => view.Source = Apply(small, s.BackLook, (int)Math.Round(s.BackMargin * k), (int)Math.Round(s.BackRadius * k));
        var swatches = new WrapPanel { Margin = new(0, 0, 0, 10) };
        foreach (var l in Looks)
        {
            var b = new RadioButton { Style = Ui.Style("Segment"), GroupName = "hintergrund", IsChecked = s.BackLook == l.Id, Padding = new(4), Margin = new(0, 0, 4, 0), Content = new Border { Width = 34, Height = 26, CornerRadius = new(6), Background = Brush(l.Id) } };
            Ui.Tip(b, L.T(l.De, l.En));
            b.Checked += (_, _) =>
            {
                s.BackLook = l.Id;
                Show();
            };
            swatches.Children.Add(b);
        }
        FrameworkElement Line(string name, double max, int value, Action<int> set)
        {
            var t = Ui.Text(name);
            t.Width = 76;
            t.VerticalAlignment = VerticalAlignment.Center;
            var r = Ui.Across(t, Ui.Range(0, max, value, v => $"{v:0} px", v =>
            {
                set((int)v);
                Show();
            }, 230));
            r.Margin = new(0, 3, 0, 3);
            return r;
        }
        Show();
        return Ui.Down(view, swatches, Line(L.T("Abstand", "Margin"), 200, s.BackMargin, v => s.BackMargin = v), Line(L.T("Ecken", "Corners"), 60, s.BackRadius, v => s.BackRadius = v));
    }
}
