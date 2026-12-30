using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;
using GimboShot.Output;

namespace GimboShot.Tests;

public class TableTests
{
    /// <summary>Zeilen aus „Spalte@x“; ein Zeichen ist 10 breit, eine Zeile 20 hoch und 30 vom nächsten entfernt.</summary>
    private static List<Word[]> Lay(params string[] rows) => [.. rows.SelectMany((r, y) => r.Split(" / ").Select(c =>
    {
        var at = c.Split('@');
        double x = double.Parse(at[1], CultureInfo.InvariantCulture);
        return at[0].Split(' ').Select(w => { var b = new Rect(x, y * 30, w.Length * 10, 20); x += w.Length * 10 + 5; return new Word(w, b); }).ToArray();
    }))];

    private static string Flat(string[][]? t) => t == null ? "nichts" : string.Join("\n", t.Select(r => string.Join("|", r)));

    [Fact]
    public void SpaltenAusDenStellen() => Assert.Equal("Haus|Dauer|Preis\nHütte am See|2 Nächte|96 €\nZelt||42 €",
        Flat(Tables.From(Lay("Haus@0 / Dauer@200 / Preis@330", "Hütte am See@0 / 2 Nächte@200 / 96 €@345", "Zelt@0 / 42 €@345"))));

    [Fact]
    public void UeberschriftGehtNichtVerloren() => Assert.Equal("Unterkunft im Vergleich für den Sommer|\nHütte|96\nHotel|190",
        Flat(Tables.From(Lay("Unterkunft im Vergleich für den Sommer@0", "Hütte@0 / 96@200", "Hotel@0 / 190@190"))));

    [Fact]
    public void EngeZeileBleibtZweiZellen() => Assert.Equal("Zelt|42\nHotel|190\nHaus|9\nFerienwohnung|150",
        Flat(Tables.From(Lay("Zelt@0 / 42@210", "Hotel@0 / 190@210", "Haus@0 / 9@210", "Ferienwohnung@78 / 150@222"))));

    /// <summary>Kästen sind je nach Ober- und Unterlängen verschieden hoch.</summary>
    [Fact]
    public void EinHoeheresWortMachtKeineUeberschrift()
    {
        Word[] tall = [new("Ferienwohnung", new(78, 87, 130, 26)), new("150", new(222, 90, 30, 20))];
        Assert.EndsWith("\nFerienwohnung|150", Flat(Tables.From([.. Lay("Zelt@0 / 42@210", "Hotel@0 / 190@210", "Haus@0 / 9@210"), tall])));
    }

    [Fact]
    public void GrosseUeberschriftBleibtGanz()
    {
        Word[] title = [new("Preise", new(0, -60, 120, 40)), new("im", new(133, -60, 40, 40)), new("Sommer", new(186, -60, 130, 40))];
        Assert.Equal("Preise im Sommer|\nHütte|96\nHotel|190\nHaus|9", Flat(Tables.From([title, .. Lay("Hütte@0 / 96@210", "Hotel@0 / 190@210", "Haus@0 / 9@210")])));
    }

    [Theory]
    [InlineData("12,50", "de-AT", false)]
    [InlineData("-5", "de-AT", false)]
    [InlineData("1.234,56 €", "de-DE", false)]
    [InlineData("96 €", "de-AT", false)]
    [InlineData("0", "de-AT", false)]
    [InlineData("Hütte", "de-AT", false)]
    [InlineData("12.50", "en-US", false)]
    [InlineData("1.2", "de-DE", true)] // wäre der 1. Februar
    [InlineData("1-2", "de-AT", true)]
    [InlineData("3/4", "en-US", true)]
    [InlineData("12E5", "de-AT", true)]
    [InlineData("-Rabatt", "de-AT", true)]
    [InlineData("28.12.2026", "de-AT", true)]
    [InlineData("0049", "de-AT", true)]
    public void ExcelVerfaelschtNichts(string cell, string region, bool text) => Assert.Equal(text, Tables.Html([[cell]], System.Globalization.CultureInfo.GetCultureInfo(region)).Contains("mso-number-format"));

    [Fact]
    public void FliesstextIstKeineTabelle() => Assert.Null(Tables.From(Lay("Zug bis zur Endstation danach@0", "zehn Minuten zu Fuß und dann@0", "links bis zum See hinunter@0")));

    [Fact]
    public void GezeichneteLinienStoerenNicht() => Assert.Equal("a1|b1\na2|b2", Flat(Tables.From(Lay("|@0 / a1@20 / |@70 / b1@100 / |@150", "|@0 / a2@20 / |@70 / b2@100 / |@150"))));

    [Fact]
    public void HtmlMitRichtigenStellen()
    {
        var html = Tables.Html([["Größe <m>", "0049"], ["=1+1", "12,50"], ["1234 5678 9012 3456", "-3"]], System.Globalization.CultureInfo.GetCultureInfo("de-AT"));
        var bytes = Encoding.UTF8.GetBytes(html);
        int N(string name) => int.Parse(html[(html.IndexOf(name + ":") + name.Length + 1)..][..10]);
        string Part(int from, int to) => Encoding.UTF8.GetString(bytes[from..to]);
        Assert.StartsWith("<html>", Part(N("StartHTML"), N("EndHTML")));
        Assert.EndsWith("</html>", Part(N("StartHTML"), N("EndHTML")));
        const string text = "<td style=\"mso-number-format:'\\@'\">";
        Assert.Equal($"<table><tr><td>Gr&#246;&#223;e &lt;m&gt;</td>{text}0049</td></tr><tr>{text}=1+1</td><td>12,50</td></tr><tr>{text}1234 5678 9012 3456</td><td>-3</td></tr></table>", Part(N("StartFragment"), N("EndFragment")));
    }

    private static BitmapSource Draw(int width, params (int X, int Y, string Text)[] texts)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new(0, 0, width, 300));
            foreach (var (x, y, t) in texts) dc.DrawText(new(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new("Segoe UI"), 15, Brushes.Black, 1), new(x, y));
        }
        var b = new RenderTargetBitmap(width, 300, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        return ImageFiles.Normal(b);
    }

    private static void Aside(Action<List<DataObject>, List<string>> run) => Wpf.Do(() =>
    {
        if (!Reader.Available) return;
        var (old, put, lib, answer) = (App.Settings, Targets.Put, App.Library, Ui.Answer);
        var copied = new List<DataObject>();
        var asked = new List<string>();
        // Auch vorher: WPF zählt Fenster ab dem Erzeugen, und andere Tests lassen nie gezeigte Editoren zurück
        void Clear()
        {
            foreach (var w in Application.Current.Windows.OfType<Window>().Where(w => w is Toast or EditorWindow or TargetMenu).ToList()) w.Close();
        }
        try
        {
            App.Settings = new() { KeepHistory = false, AskOnClose = false };
            Clear();
            Targets.Put = copied.Add;
            run(copied, asked);
        }
        finally
        {
            Clear();
            (App.Settings, Targets.Put, App.Library, Ui.Answer) = (old, put, lib, answer);
        }
    });

    private static T Wait<T>(Task<T> t)
    {
        LiveTests.Pump(() => t.IsCompleted, 20000);
        return t.Result;
    }

    [Fact]
    public void VomBildInDieZwischenablage() => Aside((copied, _) =>
    {
        var img = Draw(520, (20, 20, "Haus"), (200, 20, "Dauer"), (360, 20, "Preis"), (20, 60, "Hütte am See"), (200, 60, "2 Nächte"), (360, 60, "96,50"), (20, 100, "Pension"), (200, 100, "3 Nächte"), (360, 100, "128,00"));
        Assert.True(Wait(Targets.Run("table", new Shot(img, "x"))));
        Assert.Equal("Haus\tDauer\tPreis\r\nHütte am See\t2 Nächte\t96,50\r\nPension\t3 Nächte\t128,00", Assert.Single(copied).GetData(DataFormats.UnicodeText));
        Assert.False(Wait(Targets.Run("table", new Shot(Draw(520, (20, 20, "Nur ein Satz ohne Spalten")), "x"))));
        Assert.Single(copied);
    });

    [Theory]
    [InlineData("all", 2, false)] // Abbrechen
    [InlineData("all", 1, true)] // trotzdem
    [InlineData("mail", 2, true)] // Kopieren fragt dann nicht
    [InlineData("off", 2, true)]
    public void WarnungVorDemKopieren(string when, int answer, bool goes) => Aside((copied, asked) =>
    {
        App.Settings.WarnBefore = when;
        Ui.Answer = t =>
        {
            asked.Add(t);
            return answer;
        };
        var shot = new Shot(Draw(520, (20, 40, "Konto AT61 1904 3002 3457 3201")), "x");
        Assert.Equal(goes, Wait(Targets.Run("clip", shot)));
        Assert.Equal(goes ? 1 : 0, copied.Count);
        Assert.Equal(when == "all" ? 1 : 0, asked.Count);
        if (when == "all") Assert.StartsWith("IBAN", asked[0]);
        Assert.Equal(goes, shot.Asked == Guard.Answer.Go);
    });

    [Fact]
    public void AbgebrochenesGehtNichtVerloren() => Aside((copied, _) =>
    {
        Ui.Answer = _ => 2;
        var run = Targets.RunChosen(new Shot(Draw(520, (20, 40, "Konto AT61 1904 3002 3457 3201")), "x"), ["clip", "mail"]);
        LiveTests.Pump(() => run.IsCompleted, 20000);
        Assert.True(run.IsCompletedSuccessfully && copied.Count == 0);
        Assert.Single(Application.Current.Windows.OfType<TargetMenu>());
    });

    [Fact]
    public void SchwaerzenOeffnetDenEditorMitDerAbgedecktenStelle() => Aside((copied, _) =>
    {
        Ui.Answer = _ => 0;
        var run = Targets.RunChosen(new Shot(Draw(520, (20, 40, "Konto AT61 1904 3002 3457 3201"), (20, 90, "Rechnung vom Freitag")), "x"), ["clip", "editor", "mail"]);
        LiveTests.Pump(() => run.IsCompleted, 20000);
        Assert.Empty(copied);
        var w = Assert.Single(Application.Current.Windows.OfType<EditorWindow>());
        var again = Wait(Reader.Lines(w.Doc.Flatten()));
        var text = string.Join(' ', again.SelectMany(l => l).Select(x => x.Text));
        Assert.True(text.Contains("Rechnung") && !text.Contains("3457"), text);
        // Und jetzt geht es ohne Frage
        Ui.Answer = _ => throw new InvalidOperationException("nochmals gefragt");
        Assert.True(Wait(Targets.Run("clip", new Shot(w.Doc.Flatten(), "x"), w)));
        Assert.Single(copied);
    });

    /// <summary>Beim Lesen zugeschnitten: geschwärzt wird, wo die Nummer jetzt steht, nicht wo sie war.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)] // der Editor ist schon beim ersten Lesen zu: ein neuer zeigt das Bild geschwärzt
    [InlineData(2)] // erst beim zweiten Lesen
    public void SchwaerzenNachDemZuschneiden(int closed) => Aside((copied, _) =>
    {
        var shot = new Shot(Draw(620, (20, 40, "Rechnung vom Freitag"), (20, 200, "Konto AT61 1904 3002 3457 3201")), "x");
        var w = new EditorWindow(shot) { ShowActivated = false };
        w.Show();
        LiveTests.Pump(() => w.IsLoaded);
        void Shut()
        {
            App.Ending = true; // ohne Rückfrage
            w.Close();
            App.Ending = false;
        }
        Ui.Answer = _ =>
        {
            if (closed == 2) w.Dispatcher.BeginInvoke(Shut);
            return 0;
        };
        var run = Targets.Run("clip", new Shot(w.Doc.Flatten(), "x"), w);
        w.Doc.Crop(new(0, 150, w.Doc.Width, w.Doc.Height - 150)); // schneller als das Lesen
        if (closed == 1) Shut();
        LiveTests.Pump(() => run.IsCompleted, 20000);
        Assert.Empty(copied);
        if (closed > 0) w = Assert.Single(Application.Current.Windows.OfType<EditorWindow>());
        var text = string.Join(' ', Wait(Reader.Lines(w.Doc.Flatten())).SelectMany(l => l).Select(x => x.Text));
        Assert.True(text.Contains("Kon") && !text.Contains("3457") && !text.Contains("AT61"), text);
    });

    /// <summary>Die Stelle ist inzwischen weggeschnitten: das wird gesagt, statt still nichts zu tun.</summary>
    [Fact]
    public void NichtsMehrZuSchwaerzenWirdGesagt() => Aside((copied, _) =>
    {
        var w = new EditorWindow(new Shot(Draw(620, (20, 40, "Rechnung vom Freitag"), (20, 200, "Konto AT61 1904 3002 3457 3201")), "x")) { ShowActivated = false };
        w.Show();
        LiveTests.Pump(() => w.IsLoaded);
        var asked = new List<string>();
        Ui.Answer = title =>
        {
            asked.Add(title);
            return 0;
        };
        var run = Targets.Run("clip", new Shot(w.Doc.Flatten(), "x"), w);
        w.Doc.Crop(new(0, 0, w.Doc.Width, 120));
        LiveTests.Pump(() => run.IsCompleted, 20000);
        Assert.Empty(copied);
        Assert.Empty(w.Doc.Shapes);
        Assert.Equal(2, asked.Count);
        Assert.Contains("Nichts geschwärzt", asked[1]);
    });

    [Theory]
    [InlineData(Secret.Iban, "AT61 1904 3002 3457 3201", true)]
    [InlineData(Secret.Card, "4111 1111 1111 1111", true)]
    [InlineData(Secret.Card, "4539 57876362 7486", true)] // ungenau gelesen
    [InlineData(Secret.Card, "5555555555554444", true)]
    [InlineData(Secret.Card, "4006381333931", false)] // Artikelnummer
    [InlineData(Secret.Card, "1234567890123456", false)]
    [InlineData(Secret.Mail, "max@example.org", false)]
    public void NurSchwerwiegendesWarnt(Secret kind, string text, bool grave) => Assert.Equal(grave, Secrets.Grave(new(kind, text, default)));

    [Fact]
    public void MeldungVerraetDieNummerNicht() => Assert.Equal(("AT61 •••• 3201", "••••"), (Guard.Mask("AT61 1904 3002 3457 3201"), Guard.Mask("1234 56")));
}
