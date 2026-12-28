using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace GimboShot.Editor;

/// <summary>Farbfeld mit Tafel: feste Farben, zuletzt benutzte, eigener Wert und Deckkraft.</summary>
public sealed class ColorButton : Button
{
    private static readonly string[] Palette =
    [
        "#E5383B", "#F4722B", "#FFB703", "#FFE94A", "#8AC926", "#2A9D4B", "#14B8A6", "#2D9CDB",
        "#2563EB", "#6D4AFF", "#B5179E", "#EC4899", "#8B5A2B", "#FFFFFF", "#C4C7CD", "#7A7F89", "#3A3D44", "#000000",
    ];

    private readonly Action<string> _set;
    private readonly bool _none;
    private readonly Border _swatch = new() { Width = 20, Height = 20, CornerRadius = new(5), BorderThickness = new(1) };
    private string _value;

    public ColorButton(string value, bool allowNone, string name, Action<string> set)
    {
        _value = value;
        _none = allowNone;
        _set = set;
        Style = Ui.Style("Ghost");
        Padding = new(6);
        _swatch.SetResourceReference(Border.BorderBrushProperty, "Text2");
        Content = _swatch;
        Ui.Tip(this, name);
        Show(value);
        Click += (_, _) => Open();
    }

    private void Show(string v)
    {
        var c = Painter.Color(v);
        _swatch.Background = c.A == 0 ? null : new SolidColorBrush(c);
        _swatch.Child = c.A == 0 ? new System.Windows.Shapes.Line { X1 = 2, Y1 = 16, X2 = 16, Y2 = 2, StrokeThickness = 1.6, Stroke = Brushes.IndianRed } : null;
    }

    private void Choose(string v)
    {
        _value = v;
        Show(v);
        _set(v);
    }

    private static string WithAlpha(string v, double percent)
    {
        var c = Painter.Color(v);
        return $"#{(byte)Math.Round(percent * 2.55):X2}{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    private void Open()
    {
        var pop = new Popup { PlacementTarget = this, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
        var box = new TextBox { Width = 108, Text = _value };
        double alpha = Math.Max(1, Math.Round(Painter.Color(_value).A / 2.55));
        if (Painter.Color(_value).A == 0) alpha = 100;
        WrapPanel Row(IEnumerable<string> colors)
        {
            var w = new WrapPanel { Width = 252 };
            foreach (var c in colors)
            {
                var b = new Button { Style = Ui.Style("Ghost"), Padding = new(3), Content = new Border { Width = 22, Height = 22, CornerRadius = new(5), BorderThickness = new(1), Background = new SolidColorBrush(Painter.Color(c)) }.Res(Border.BorderBrushProperty, "Line1") };
                System.Windows.Automation.AutomationProperties.SetName(b, c);
                b.Click += (_, _) =>
                {
                    Choose(WithAlpha(c, alpha));
                    Keep(c);
                    pop.IsOpen = false;
                };
                w.Children.Add(b);
            }
            return w;
        }
        void Typed()
        {
            var t = box.Text.Trim();
            if (!t.StartsWith('#')) t = "#" + t;
            if (t.Length is not (7 or 9) || !t.Skip(1).All(Uri.IsHexDigit)) return;
            Choose(t.Length == 9 ? t.ToUpperInvariant() : WithAlpha(t, alpha));
            Keep("#" + t[^6..]);
            pop.IsOpen = false;
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Typed();
        };
        var p = Ui.Down(Row(Palette));
        if (App.Settings.RecentColors.Count > 0)
        {
            var h = Ui.Text(L.T("ZULETZT", "RECENT"), "Group");
            h.Margin = new(4, 8, 0, 3);
            p.Children.Add(h);
            p.Children.Add(Row(App.Settings.RecentColors.Take(9)));
        }
        var custom = Ui.Across(box, Ui.Button(null, "OK", Typed));
        ((FrameworkElement)custom.Children[1]).Margin = new(6, 0, 0, 0);
        custom.Margin = new(3, 10, 0, 0);
        if (_none)
        {
            var none = Ui.Button(null, L.T("Keine", "None"), () =>
            {
                Choose("#00FFFFFF");
                pop.IsOpen = false;
            });
            none.Margin = new(6, 0, 0, 0);
            custom.Children.Add(none);
        }
        p.Children.Add(custom);
        var opacity = Ui.Across(Ui.Text(L.T("Deckkraft", "Opacity")), Ui.Range(5, 100, Math.Max(5, alpha), v => $"{v:0} %", v =>
        {
            alpha = v;
            if (Painter.Color(_value).A > 0) Choose(WithAlpha(_value, v));
        }, 120));
        ((TextBlock)opacity.Children[0]).VerticalAlignment = VerticalAlignment.Center;
        ((TextBlock)opacity.Children[0]).Margin = new(0, 0, 10, 0);
        opacity.Margin = new(3, 10, 0, 0);
        p.Children.Add(opacity);
        pop.Child = new Border { Style = Ui.Style("Card"), Padding = new(10), Child = p };
        pop.IsOpen = true;
    }

    private static void Keep(string c)
    {
        var l = App.Settings.RecentColors;
        if (Palette.Contains(c.ToUpperInvariant())) return;
        l.Remove(c);
        l.Insert(0, c);
        if (l.Count > 9) l.RemoveRange(9, l.Count - 9);
    }
}
