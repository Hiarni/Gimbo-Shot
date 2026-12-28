using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GimboShot.Services;

namespace GimboShot;

/// <summary>Alle Versionen zugeklappt, der erste Punkt als Vorschau.</summary>
public sealed class ChangelogWindow : Window
{
    public ChangelogWindow(IReadOnlyList<ChangelogNotes.Entry> entries)
    {
        Title = L.T("Gimbo Shot · Was ist neu", "Gimbo Shot · What's new");
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/GimboShot;component/Assets/icon-32.png"));
        Width = 600;
        Height = Math.Min(720, SystemParameters.WorkArea.Height - 80);
        MinWidth = 420;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Design.Dress(this);
        var line = Ui.BrandLine(44);
        line.Margin = new(0, 6, 0, 14);
        var head = Ui.Text(L.T("Was ist neu", "What's new"), "Title");
        head.FontSize = 22;
        var page = Ui.Down(head, line, Accordion(entries));
        page.Margin = new(24, 12, 24, 24);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page, Focusable = false };
    }

    /// <summary>Punkte und Fehlerbehebungen einer Version.</summary>
    public static StackPanel Notes(ChangelogNotes.Entry e)
    {
        var body = new StackPanel();
        void Line(string mark, string text)
        {
            var d = new DockPanel { Margin = new(0, 2, 0, 2) };
            d.Children.Add(new TextBlock { Text = mark, Width = 18, FontSize = 12.5 }.Res(TextBlock.ForegroundProperty, "Link1"));
            d.Children.Add(Ui.Text(text));
            body.Children.Add(d);
        }
        foreach (var p in e.Points) Line("✓", p);
        if (e.Fixes.Length == 0) return body;
        var head = Ui.Text(e.Fixes.Length == 1 ? L.T("1 Fehlerbehebung", "1 bug fix") : L.T($"{e.Fixes.Length} Fehlerbehebungen", $"{e.Fixes.Length} bug fixes"));
        head.FontWeight = FontWeights.SemiBold;
        head.Margin = new(0, 8, 0, 2);
        body.Children.Add(head);
        foreach (var f in e.Fixes) Line("•", f);
        return body;
    }

    private static StackPanel Accordion(IEnumerable<ChangelogNotes.Entry> entries)
    {
        var list = new StackPanel();
        foreach (var e in entries)
        {
            var body = Notes(e);
            body.Margin = new(28, 0, 0, 8);
            body.Visibility = Visibility.Collapsed;
            var chevron = Ui.Glyph("\uE76C", 11, "Text2");
            chevron.Width = 22;
            var preview = Ui.Text(e.Points.FirstOrDefault() ?? e.Fixes.FirstOrDefault() ?? "");
            preview.TextWrapping = TextWrapping.NoWrap;
            preview.TextTrimming = TextTrimming.CharacterEllipsis;
            preview.Margin = new(10, 0, 0, 0);
            preview.VerticalAlignment = VerticalAlignment.Center;
            var header = new DockPanel { Children = { chevron, Ui.Text(e.Version, "Title"), preview } };
            var toggle = new Button { Content = header, Style = Ui.Style("Ghost"), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(toggle, e.Version);
            toggle.Click += (_, _) =>
            {
                var open = body.Visibility != Visibility.Visible;
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                preview.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
                chevron.Text = open ? "\uE70D" : "\uE76C";
            };
            list.Children.Add(toggle);
            list.Children.Add(body);
        }
        return list;
    }
}
