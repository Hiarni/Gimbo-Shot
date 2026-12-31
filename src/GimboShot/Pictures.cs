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

    /// <param name="only">z. B. „dark-de“: nur diese Fassung, so lassen sich alle zugleich zeichnen.</param>
    public static void Make(string folder, string? only = null)
    {
        TrayPane.Offscreen = true;
        Directory.CreateDirectory(folder);
        foreach (var lang in new[] { "de", "en" })
        {
            L.Use(lang);
            foreach (var theme in new[] { "dark", "light", "warm" })
            {
                if (only != null && only != theme + "-" + lang) continue;
                var demo = Path.Combine(folder, "beispiel-" + theme + "-" + lang);
                var desk = Desk();
                if (Directory.Exists(demo)) Directory.Delete(demo, true);
                App.Library = new Services.Library(Path.Combine(demo, "liste"));
                App.Settings = new Settings { Language = lang, Theme = theme, AskOnClose = false, Folder = @"C:\Users\Alex\Pictures\Gimbo Shot" };
                foreach (var (name, r) in new[] { (L.T("Reiseplan", "Travel plan"), new Int32Rect(180, 110, 860, 560)), (L.T("Karte", "Map"), new Int32Rect(1080, 220, 360, 300)), (L.T("Kosten", "Costs"), new Int32Rect(210, 400, 380, 230)) })
                {
                    var time = new DateTime(2026, 12, 28, 10, 42 - App.Library.Entries.Count * 7, 8);
                    var f = Path.Combine(demo, $"{time:yyyy-MM-dd HH_mm_ss} {name}.png");
                    ImageFiles.Write(Grab.Crop(desk, r), f, 90);
                    App.Library.Add(f, name, time, r.Width, r.Height);
                }
                Design.Apply(theme);
                string To(string n) => Path.Combine(folder, $"{n}-{theme}-{lang}.png");
                foreach (var page in new[] { "capture", "video", "after", "save", "keys", "editor", "look", "info" })
                    Shoot(new SettingsWindow(page) { Width = 940, Height = 660 }, To("einstellungen-" + page));
                if (theme == "dark") Movie(desk, demo, To);
                ShootSlow(new Flyout(), To("karte"));
                News(desk, demo, To);
                Shoot(new TrayMenu(), To("menue"));
                Shoot(new TargetMenu(new Shot(Grab.Crop(desk, new(180, 110, 860, 560)), "Test")), To("auswahl"));
                Shoot(Editor(desk), To("editor"));
                if (theme != "dark") continue;
                var view = new OverlayView(desk, new(0, 0, 1600, 1000), []) { Width = 1600, Height = 1000, Magnifier = true };
                view.MoveTo(222, 406, false, false);
                view.Begin();
                view.MoveTo(566, 541, false, false);
                Render(view, new(1600, 1000), To("aufnahme"), 1);
                // Feste Größe: der Rahmen hängt an der Maus
                var fix = new OverlayView(desk, new(0, 0, 1600, 1000), []) { Width = 1600, Height = 1000, Formats = Format.Read(Format.Usual), Screen = new(0, 0, 1600, 1000) };
                fix.Choose(5);
                fix.MoveTo(790, 520, false, false);
                Render(fix, new(1600, 1000), To("groesse"), 1);
                // Hilfslinien: der gelbe Hinweis rastet am roten Rahmen ein
                ShootSlow(Editor(desk), To("hilfslinien"), w =>
                {
                    var s = w.Doc.Shapes[4];
                    var from = new Point(s.X + 20, s.Y + 10);
                    w.Surface.Press(from);
                    w.Surface.MoveTo(new(from.X + 13, from.Y + 54));
                });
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
                Scrolling(To);
                Redacting(To);
                Table(To);
                Pinned(desk, To);
                foreach (var look in new[] { "copper", "sea", "evening" })
                    ImageFiles.Write(Backdrop.Apply(Grab.Crop(desk, look == "copper" ? new(1080, 220, 360, 300) : look == "sea" ? new(1080, 560, 330, 220) : new(210, 380, 400, 250)), look, 48, 10), To("hintergrund-" + look), 90);
            }
        }
    }

    private static Brush B(string c) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));

    private static void Write(DrawingContext dc, string t, double x, double y, double size, string color, bool bold = false, double width = 0, bool middle = false)
    {
        var f = new FormattedText(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, B(color), 1);
        if (width > 0) f.MaxTextWidth = width;
        dc.DrawText(f, new(x, middle ? y - f.Height / 2 : y));
    }

    private static BitmapSource Paint(int w, int h, Action<DrawingContext> draw)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new(0, 0, w, h));
            draw(dc);
        }
        var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        r.Render(v);
        return ImageFiles.Normal(r);
    }

    /// <summary>Erfundener Chat, länger als sein Fenster; zusammengesetzt wie bei einer echten Aufnahme.</summary>
    private static void Scrolling(Func<string, string> to)
    {
        (bool Me, string Text)[] talk = [
            (false, L.T("Wer bringt am Freitag was mit?", "Who is bringing what on Friday?")), (true, L.T("Ich nehme Brot und Käse.", "I'll take bread and cheese.")),
            (false, L.T("Super! Dann mache ich einen Salat.", "Great! I'll make a salad then.")), (false, L.T("Hat jemand eine große Decke?", "Does anyone have a big blanket?")),
            (true, L.T("Ja, liegt schon im Rucksack.", "Yes, it's already in my backpack.")), (false, L.T("Und Badesachen nicht vergessen, das Wasser hat 21 Grad.", "And don't forget swimming things, the water is at 21 degrees.")),
            (true, L.T("Bin dabei. Wann fährt der Zug?", "I'm in. When does the train leave?")), (false, L.T("8:15 Uhr, Gleis 4.", "8:15, platform 4.")),
            (true, L.T("Dann treffen wir uns um acht beim Bäcker.", "Let's meet at the bakery at eight then.")), (false, L.T("Abgemacht. Ich bringe die Karten zum Spielen mit.", "Deal. I'll bring the playing cards.")),
            (true, L.T("Nur nicht wieder die ohne Herzdame.", "Just not the deck without the queen of hearts.")), (false, L.T("Die ist wieder da! Sie war im Kochbuch.", "She's back! She was in the cookbook.")), (true, L.T("Perfekt. Bis Freitag!", "Perfect. See you Friday!")),
        ];
        const int w = 420, view = 460, head = 58, step = 84, rows = head + 20 + 13 * step;
        BitmapSource Frame(int y) => Paint(w, view, dc =>
        {
            dc.DrawRectangle(B("#F3F6FA"), null, new(0, 0, w, view));
            for (var i = 0; i < talk.Length; i++)
            {
                var (me, text) = talk[i];
                double top = head + 20 + i * step - y, x = me ? 120 : 20;
                if (top > view || top < -step) continue;
                dc.DrawRoundedRectangle(B(me ? "#2A9D8F" : "#FFFFFF"), new Pen(B(me ? "#2A9D8F" : "#DDE4EC"), 1), new(x, top, 280, 64), 14, 14);
                Write(dc, text, x + 16, top + 32, 15, me ? "#FFFFFF" : "#23262D", width: 250, middle: true);
            }
            dc.DrawRectangle(B("#245B7A"), null, new(0, 0, w, head));
            dc.DrawEllipse(B("#F4A259"), null, new(34, head / 2), 17, 17);
            Write(dc, L.T("Ausflug zum See", "Trip to the lake"), 64, 18, 16, "#FFFFFF", true);
        });
        var s = new Stitcher(w, view);
        byte[] Bytes(BitmapSource b)
        {
            var px = new byte[w * 4 * view];
            new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0).CopyPixels(px, w * 4, 0);
            return px;
        }
        for (var y = 0; ; y = Math.Min(rows - view, y + 150))
        {
            if (s.Add(Bytes(Frame(y))) != Step.Moved) throw new InvalidOperationException("Beispielbild lässt sich nicht zusammensetzen");
            if (y == rows - view) break;
        }
        ImageFiles.Write(Frame(0), to("scroll-fenster"), 90);
        ImageFiles.Write(s.Result(), to("scroll-lang"), 90);
    }

    /// <summary>Erfundene Kontaktdaten, gefunden mit der echten Texterkennung.</summary>
    private static void Redacting(Func<string, string> to)
    {
        var doc = new Doc(Paint(560, 400, dc =>
        {
            Write(dc, L.T("Bestellung 2047", "Order 2047"), 32, 24, 24, "#1A1B1E", true);
            (string, string)[] lines = [
                (L.T("Name", "Name"), "Kim Muster"), (L.T("E-Mail", "Email"), "kim.muster@example.org"), (L.T("Telefon", "Phone"), "+43 660 1234567"),
                (L.T("Konto", "Account"), "AT61 1904 3002 3457 3201"), (L.T("Gerät", "Device"), "192.168.178.24"), (L.T("Lieferung", "Delivery"), L.T("Freitag, 8:15 Uhr", "Friday, 8:15")),
            ];
            for (var i = 0; i < lines.Length; i++)
            {
                Write(dc, lines[i].Item1, 34, 88 + i * 48, 15, "#7A7F89");
                Write(dc, lines[i].Item2, 160, 85 + i * 48, 18, "#1A1B1E");
                dc.DrawLine(new Pen(B("#E6E9EE"), 1), new(32, 122 + i * 48), new(528, 122 + i * 48));
            }
        }));
        var read = Reader.Lines(doc.Image);
        while (!read.IsCompleted) Settle();
        var found = Secrets.In(read.Result);
        var body = new Border { Padding = new(22, 18, 22, 18), Width = 420, Child = Ui.Down(Ui.Text(L.T("Vertrauliches abdecken?", "Cover private data?"), "Title"), EditorWindow.RedactList(found).Body) }.Res(Border.BackgroundProperty, "Ground1");
        body.Measure(new(420, double.PositiveInfinity));
        Render(body, body.DesiredSize, to("schwaerzen-liste"), Scale);
        var back = new Border { Padding = new(22, 18, 22, 18), Child = Backdrop.Panel(doc.Image, App.Settings) }.Res(Border.BackgroundProperty, "Ground1");
        back.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        Render(back, back.DesiredSize, to("hintergrund-dialog"), Scale);
        doc.Shapes.AddRange(found.Select(f => Secrets.Cover(f.Box, true, doc)));
        ImageFiles.Write(doc.Flatten(), to("schwaerzen-fertig"), 90);
        var (title, text, buttons) = Guard.Message([.. found.Where(Secrets.Grave)], false);
        Shoot(Ui.Box(null, title, Ui.Text(text), buttons, _ => { }), to("warnung"));
    }

    /// <summary>Erfundene Preisliste als Bild und das, was die echte Erkennung daraus für die Tabellenkalkulation macht.</summary>
    private static void Table(Func<string, string> to)
    {
        string[][] rows = [
            [L.T("Unterkunft", "Lodging"), L.T("Nächte", "Nights"), L.T("Preis", "Price"), L.T("Summe", "Total")],
            [L.T("Hütte am See", "Lake cabin"), "3", L.T("84,00", "84.00"), L.T("252,00", "252.00")], [L.T("Zeltplatz", "Campsite"), "3", L.T("26,50", "26.50"), L.T("79,50", "79.50")],
            [L.T("Gasthof", "Guesthouse"), "2", L.T("68,00", "68.00"), L.T("136,00", "136.00")], [L.T("Jugendherberge", "Youth hostel"), "4", L.T("31,00", "31.00"), L.T("124,00", "124.00")],
        ];
        double[] right = [0, 300, 410, 530];
        var image = Paint(560, 270, dc =>
        {
            for (var y = 0; y < rows.Length; y++)
            {
                if (y == 0) dc.DrawRectangle(B("#E7EEF3"), null, new(16, 14, 528, 46));
                for (var x = 0; x < 4; x++)
                {
                    var f = new FormattedText(rows[y][x], System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new("Segoe UI"), FontStyles.Normal, y == 0 ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), 17, B("#1A1B1E"), 1);
                    dc.DrawText(f, new(x == 0 ? 28 : right[x] - f.Width, 25 + y * 48));
                }
                dc.DrawLine(new Pen(B("#DDE2E8"), 1), new(16, 61 + y * 48), new(544, 61 + y * 48));
            }
        });
        ImageFiles.Write(image, to("tabelle-bild"), 90);
        var read = Reader.Lines(image);
        while (!read.IsCompleted) Settle();
        var cells = Tables.From(read.Result) ?? throw new InvalidOperationException("Beispieltabelle nicht erkannt");
        double[] left = [44, 214, 304, 404, 504];
        ImageFiles.Write(Paint(505, 34 + cells.Length * 36 + 1, dc =>
        {
            var line = new Pen(B("#D5D9DF"), 1);
            dc.DrawRectangle(B("#F1F3F5"), null, new(0, 0, 505, 34));
            dc.DrawRectangle(B("#F1F3F5"), null, new(0, 0, 44, 34 + cells.Length * 36));
            for (var x = 0; x < 4; x++) Write(dc, "ABCD"[x].ToString(), (left[x] + left[x + 1]) / 2 - 5, 17, 14, "#6B717B", middle: true);
            for (var y = 0; y < cells.Length; y++)
            {
                Write(dc, (y + 1).ToString(), 17, 52 + y * 36, 14, "#6B717B", middle: true);
                for (var x = 0; x < Math.Min(4, cells[y].Length); x++) Write(dc, cells[y][x], left[x] + 8, 52 + y * 36, 15, "#1A1B1E", middle: true);
            }
            for (var y = 0; y <= cells.Length; y++) dc.DrawLine(line, new(0, 34.5 + y * 36), new(505, 34.5 + y * 36));
            foreach (var x in left) dc.DrawLine(line, new(x + 0.5, 0), new(x + 0.5, 34 + cells.Length * 36));
        }), to("tabelle-fertig"), 90);
    }

    /// <summary>Zwei angeheftete Aufnahmen und der leere Schreibtisch, auf den bilder.py sie legt.</summary>
    private static void Pinned(BitmapSource desk, Func<string, string> to)
    {
        ImageFiles.Write(Desk(false), to("schreibtisch"), 90);
        foreach (var (name, r) in new[] { ("karte", new Int32Rect(1080, 220, 360, 300)), ("liste", new(720, 470, 230, 130)) })
            Shoot(new PinWindow(new Shot(Grab.Crop(desk, r), "x") { Origin = new(0, 0, r.Width, r.Height) }), to("angeheftet-" + name), 1); // Bildpunkt für Bildpunkt, vergrößert franst die Schrift aus
    }

    /// <summary>Verlauf, Papierkorb, Anleitung, Vergleich, Text im Bild und Vorlagen.</summary>
    private static void News(BitmapSource desk, string demo, Func<string, string> to)
    {
        var s = App.Settings;
        var lib = App.Library;
        (string, Int32Rect)[] more = [(L.T("Fähre", "Ferry"), new(1080, 560, 330, 220)), (L.T("Schreibtisch", "Desktop"), new(0, 0, 1600, 1000)), (L.T("Mitnehmen", "Bring along"), new(720, 470, 300, 140)), (L.T("Buchung", "Booking"), new(720, 240, 300, 90)), (L.T("Überschrift", "Heading"), new(210, 150, 480, 130))];
        for (var i = 0; i < more.Length; i++)
        {
            var f = Path.Combine(demo, "mehr", more[i].Item1 + ".png");
            ImageFiles.Write(Grab.Crop(desk, more[i].Item2), f, 90);
            lib.Add(f, more[i].Item1, new DateTime(2026, 12, 27 - i * 3, 18, 5 + i * 9, 0), more[i].Item2.Width, more[i].Item2.Height).Title = more[i].Item1;
        }
        // Diese beiden liegen im Papierkorb
        lib.Delete(lib.Entries.TakeLast(2), "own");
        var read = lib.ReadTexts();
        while (!read.IsCompleted) Settle();
        lib.Star([lib.Entries[1]], true);
        ShootSlow(new HistoryWindow { Width = 960, Height = 640 }, to("verlauf"));
        ShootSlow(new HistoryWindow { Width = 620, Height = 520 }, to("verlauf-gewaehlt"), w => ((System.Windows.Controls.ListBoxItem)w.List.Items[1]!).IsSelected = true); // schmalstes Fenster: die Knöpfe müssen Platz haben
        ShootSlow(new HistoryWindow { Width = 960, Height = 640 }, to("verlauf-suche"), w => w.Find(L.T("Regenjacke", "Rain jacket")));
        ShootSlow(new HistoryWindow(true) { Width = 960, Height = 440 }, to("papierkorb"), w => ((System.Windows.Controls.ListBoxItem)w.List.Items[0]!).IsSelected = true);

        var ferry = Grab.Crop(desk, new(1080, 560, 330, 220));
        var plan = Grab.Crop(desk, new(180, 110, 860, 560));
        List<GuideStep> steps = [];
        foreach (var c in new[] { new Click(plan, new(160, 320), false, L.T("Hütte", "Cabin"), "item"), new Click(ferry, new(92, 167), false, L.T("Hinfahrt", "Outbound"), "button"), new Click(ferry, new(122, 101), false, L.T("Jetzt buchen", "Book now"), "button") })
        {
            var step = new GuideStep([], c.At, GuideStep.Describe(c));
            step.Pack(c.Image);
            steps.Add(step);
        }
        var guide = new GuideWindow(steps) { Width = 860, Height = 700, Heading = L.T("Fähre zum See buchen", "Book the ferry to the lake") };
        guide.Write(to("anleitung").Replace(".png", ".pdf"));
        guide.Saved();
        while (!guide.Drawn.IsCompleted) Settle();
        Shoot(guide, to("anleitung"));
        var bar = new GuideBar();
        bar.AddForTest(new(ferry, new(9, 9), false, "", ""));
        bar.AddForTest(new(ferry, new(9, 9), false, "", ""));
        Settle();
        bar.CloseFreely();
        Shoot(bar, to("anleitung-leiste"));

        var after = Paint(860, 560, dc =>
        {
            dc.DrawImage(plan, new(0, 0, 860, 560));
            dc.DrawRectangle(Brushes.White, null, new(50, 94, 300, 34));
            Write(dc, L.T("Abfahrt Freitag um 9:45 Uhr", "Leaving Friday at 9:45"), 52, 100, 18, "#1A1B1E");
            dc.DrawRectangle(Brushes.White, null, new(150, 356, 260, 26));
            dc.DrawRoundedRectangle(B("#A9C7D9"), null, new(150, 358, 156, 22), 5, 5);
            Write(dc, "156 €", 316, 358, 15, "#1A1B1E", true);
        });
        var time = new DateTime(2026, 12, 28, 10, 42, 0);
        for (var v = 0; v < 3; v++)
        {
            var w = new CompareWindow(new Shot(plan, "x") { Time = time }, new Shot(after, "x") { Time = time.AddMinutes(6) }, v) { Width = 960, Height = 740 };
            Shoot(w, to("vergleich-" + v));
        }

        var words = new EditorWindow(new Shot(plan, L.T("Reiseplan", "Travel plan")) { Path = "x" }) { Width = 1040, Height = 700 };
        ShootSlow(words, to("text-im-bild"), w =>
        {
            w.Use(Tool.Words);
            for (var i = 0; i < 400 && w.Surface.Lines == null; i++) Rest(20);
            w.Surface.Press(new(60, 60));
            w.Surface.MoveTo(new(420, 145));
            w.Surface.Release();
        });

        s.Presets = [
            new() { Name = L.T("Für den Blog", "For the blog"), Effect = "shadow", Format = "png", Key = "Ctrl+Alt+B", Targets = ["file", "clip"], Folder = @"C:\Users\Alex\Pictures\Blog" },
            new() { Name = L.T("Fenster zum Herzeigen", "Window to show off"), Mode = Mode.PickWindow, Effect = "backdrop", Targets = ["editor"] },
        ];
        Shoot(new SettingsWindow("presets") { Width = 940, Height = 460 }, to("einstellungen-presets"));
        ShootSlow(new ChangelogWindow(Services.ChangelogNotes.Load()) { Width = 760, Height = 520 }, to("neuerungen"), w =>
        {
            var first = Buttons(w).First(); // die neueste Version ist aufgeklappt
            first.RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        });
        s.TrashDays = 30;
        Shoot(new SettingsWindow("history") { Width = 940, Height = 860 }, to("einstellungen-history"));
        var form = new System.Windows.Controls.Border { Padding = new(24, 18, 24, 18), Child = SettingsWindow.PresetForm(s.Presets[0]).Body }.Res(System.Windows.Controls.Border.BackgroundProperty, "Ground1");
        System.Windows.Documents.TextElement.SetForeground(form, (Brush)Application.Current.FindResource("Text1"));
        form.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        Render(form, form.DesiredSize, to("vorlage"), Scale);
    }

    /// <summary>Beispielfilm aus dem erfundenen Schreibtisch: die Maus wandert zum Knopf und klickt.</summary>
    private static void Movie(BitmapSource desk, string demo, Func<string, string> to)
    {
        static T Wait<T>(Task<T> t)
        {
            while (!t.IsCompleted) Rest(20);
            return t.GetAwaiter().GetResult();
        }
        var dir = Directory.CreateDirectory(Path.Combine(demo, "film")).FullName;
        BitmapSource At(int i) => Paint(1280, 800, dc =>
        {
            dc.DrawImage(desk, new(0, 0, 1280, 800));
            var k = Math.Clamp((i - 6) / 26.0, 0, 1);
            k = k * k * (3 - 2 * k);
            double x = 700 + 262 * k, y = 610 - 84 * k;
            if (i > 34) dc.DrawRoundedRectangle(null, new Pen(B("#F0A070"), 4), new(884, 508, 156, 42), 8, 8);
            if (i is > 34 and < 38) dc.DrawEllipse(B("#4DE88A4A"), new Pen(B("#E88A4A"), 3.3), new(x, y), 23, 23); // wie im echten Video
            dc.PushTransform(new TranslateTransform(x, y));
            dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.4), Geometry.Parse("M0,0 L0,24 L6,18.5 L10,28 L14.5,26 L10.5,17 L18,16.5 Z"));
        });
        for (var i = 0; i < 60; i++) ImageFiles.Write(At(i), Path.Combine(dir, $"{i:000}.png"), 90);
        var file = Path.Combine(dir, L.T("Fähre buchen", "Book the ferry") + ".mp4");
        Wait(Video.Ffmpeg.Run(["-y", "-framerate", "5", "-i", Path.Combine(dir, "%03d.png"), "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p", .. Video.Ffmpeg.Encoder(null, "high"), "-r", "30", file]).ContinueWith(t => { t.GetAwaiter().GetResult(); return 0; }));
        var film = Wait(Video.Film.Open(file));
        foreach (var gif in new[] { false, true })
        {
            App.Settings.VideoGif = gif;
            ShootSlow(new Video.VideoWindow(film, "", null) { Width = 980, Height = gif ? 560 : 760 }, to(gif ? "video-gif" : "video"), w =>
            {
                w.Picture(At(38));
                w.Bar.Set(1.6, 10.2);
                w.Bar.At = 7.7;
                w.Picture(At(38));
                if (!gif)
                {
                    w.Veils.Add(new(0.455, 0.281, 0.125, 0.04)); // die Buchungsnummer
                    w.Veils.Time(from: 4);
                }
                for (var i = 0; i < 60; i++) Rest(20); // Filmstreifen und Bild rechnen noch
                w.Picture(null);
            });
        }
        App.Settings.VideoGif = false;
        ShootSlow(new Video.VideoWindow(film, "", null) { Width = 980, Height = 760 }, to("video-schnitt"), w =>
        {
            w.Picture(At(38));
            w.KnowClicks([new(2.2, 0.2, 0.45), new(9.1, 0.62, 0.4)]);
            w.ZoomOn(1.5);
            w.Bar.At = 4;
            w.CutHere();
            w.Bar.At = 9;
            for (var i = 0; i < 60; i++) Rest(20);
            w.Picture(null);
        });
        var bar = new Video.VideoBar(new(100, 100, 1280, 720), "");
        bar.ShowForPicture(TimeSpan.FromSeconds(83));
        Shoot(bar, to("video-leiste"));
        bar = new(new(-20000, -20000, 1280, 720), ""); // die Zeichenfläche liegt neben allen Bildschirmen
        bar.ShowForPicture(TimeSpan.FromSeconds(83), pen: true);
        Shoot(bar, to("video-stift"));
        // Für das README: dieselbe Szene als kleines GIF
        Wait(film.Save(to("video-beispiel").Replace(".png", ".gif"), new(true, 0, film.Length, "normal", 720, 10)).ContinueWith(t => { t.GetAwaiter().GetResult(); return 0; }));
        App.Library.Add(file, L.T("Fähre buchen", "Book the ferry"), new DateTime(2026, 12, 28, 11, 3, 0), film.Width, film.Height);
        foreach (var w in new[] { 160, 400 }) Wait(Task.Run(() => HistoryWindow.Thumb(file, w))); // sonst fehlt es auf dem Bild, wenn der PC gerade viel zu tun hat
    }

    private static IEnumerable<Button> Buttons(DependencyObject o)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var c = VisualTreeHelper.GetChild(o, i);
            if (c is Button { Content: DockPanel } b) yield return b;
            else foreach (var d in Buttons(c)) yield return d;
        }
    }

    private static void Rest(int ms)
    {
        Settle();
        Thread.Sleep(ms);
    }

    /// <summary>Wie Shoot, aber mit Zeit für Bilder, die nebenher laden.</summary>
    private static void ShootSlow<T>(T w, string file, Action<T>? then = null) where T : Window
    {
        w.Loaded += (_, _) => w.Dispatcher.BeginInvoke(() =>
        {
            then?.Invoke(w);
            for (var i = 0; i < 12; i++) Rest(40);
        }, DispatcherPriority.ContextIdle);
        Shoot(w, file);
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

    private static void Shoot(Window w, string file, double scale = Scale)
    {
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = w.Top = -20000;
        w.Show();
        Settle();
        var c = (FrameworkElement)w.Content;
        var size = new Size(c.ActualWidth, c.ActualHeight);
        Save(c, size, file, scale, w.Background);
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
    private static BitmapSource Desk(bool windows = true)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            void T(string t, double x, double y, double size, string color, bool bold = false) => dc.DrawText(new FormattedText(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, B(color), 1), new(x, y));
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x24, 0x5B, 0x7A), Color.FromRgb(0xE7, 0xA9, 0x77), 60), null, new(0, 0, 1600, 1000));
            dc.DrawGeometry(B("#33224A63"), null, Geometry.Parse("M0,760 C260,600 420,700 640,640 S1100,470 1600,690 V1000 H0 Z"));
            dc.DrawGeometry(B("#55203A52"), null, Geometry.Parse("M0,880 C300,760 620,860 900,800 S1400,760 1600,840 V1000 H0 Z"));
            if (windows) Fill();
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
            void Fill()
            {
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
                Knob(0, 23, "#1F6FEB", L.T("Jetzt buchen", "Book now"), "#FFFFFF");
                Knob(1, 28, "#E5383B", "♥", "#FFFFFF");
                Knob(2, 9, "#2A9D8F", L.T("Hinfahrt", "Outbound"), "#FFFFFF");
                Knob(3, 9, "#F4A259", L.T("Rückfahrt", "Return"), "#2B1A08");
            }
            dc.DrawRectangle(B("#E61C2430"), null, new(0, 952, 1600, 48));
            for (var i = 0; i < 6; i++) dc.DrawRoundedRectangle(B(new[] { "#5AA9E6", "#F4A259", "#7FC29B", "#C6A5E8", "#F28482", "#E0E4EA" }[i]), null, new(668 + i * 46, 963, 26, 26), 6, 6);
            T("10:42", 1540, 966, 14, "#FFFFFF");
        }
        var r = new RenderTargetBitmap(1600, 1000, 96, 96, PixelFormats.Pbgra32);
        r.Render(v);
        return ImageFiles.Normal(r);
    }
}
