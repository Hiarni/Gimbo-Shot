using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;
using GimboShot.Output;
using GimboShot.Services;

namespace GimboShot.Tests;

public class MemoryTests
{
    /// <summary>Rauschen, damit die Datei viel größer ist als ihr Vorschaubild.</summary>
    private static byte[] Noise(int w, int h)
    {
        var px = new byte[w * h * 4];
        new Random(1).NextBytes(px);
        return ImageFiles.Encode(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4), "png", 100);
    }

    private static void Collect()
    {
        for (var i = 0; i < 3; i++)
        {
            LiveTests.Pump(() => false, 60);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        GC.Collect();
    }

    /// <summary>Ein Vorschaubild ist nur seine Pixel, nicht die ganze Datei dazu.</summary>
    [Fact]
    public void VorschaubildHaeltDieDateiNichtFest() => Wpf.Do(() =>
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".png");
        try
        {
            var data = Noise(1600, 1000);
            File.WriteAllBytes(file, data);
            Collect();
            var before = GC.GetTotalMemory(true);
            var kept = Enumerable.Range(0, 20).Select(_ => HistoryWindow.Thumb(file)!).ToList();
            Collect();
            var each = (GC.GetTotalMemory(true) - before) / kept.Count;
            Assert.True(each < data.Length / 3, $"{each / 1024} KB je Bild bei {data.Length / 1024} KB Datei");
            Assert.All(kept, b => Assert.True(b.IsFrozen && b.PixelWidth == 400));
        }
        finally
        {
            File.Delete(file);
        }
    });

    /// <summary>Geladen ist nur, was rund um die sichtbare Stelle liegt; nach dem Schließen nichts mehr.</summary>
    [Fact]
    public void VerlaufLaedtNurBilderInDerNaehe() => Wpf.Do(() =>
    {
        var lib = App.Library;
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".png");
        try
        {
            File.WriteAllBytes(file, ImageFiles.Encode(Wpf.Plain(500, 300, Colors.Red), "png", 100));
            App.Library = new(null);
            // Jeder Eintrag braucht seinen eigenen Pfad, gemeint ist immer dieselbe Datei
            for (var i = 0; i < 240; i++) App.Library.Add(Path.Combine(Path.GetTempPath(), string.Concat(Enumerable.Repeat("./", i)), Path.GetFileName(file)), "x" + i, DateTime.Now.AddMinutes(-i), 500, 300);
            var w = new HistoryWindow { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, Width = 940, Height = 700, ShowInTaskbar = false };
            w.Show();
            var list = Under(w).OfType<ListBox>().First();
            var items = list.Items.Cast<TileItem>().ToList();
            Assert.Equal(240, items.Count);
            LiveTests.Pump(() => Has(items[15]));
            Assert.True(Has(items[0]) && Has(items[15]) && !Has(items[^1]));
            Assert.InRange(items.Count(i => i.Content != null), 16, 60);

            // Ganz nach unten: die ersten sind wieder leer, die letzten geladen
            var scroll = Under(list).OfType<ScrollViewer>().First();
            scroll.ScrollToEnd();
            LiveTests.Pump(() => Has(items[^1]));
            Assert.True(Has(items[^1]) && !Has(items[0]) && items[0].Content == null);
            Assert.InRange(items.Count(i => i.Content != null), 4, 60);
            Assert.Equal(scroll.ExtentHeight - scroll.ViewportHeight, scroll.VerticalOffset, 1.0);
            var last = items[^1].TransformToAncestor(scroll).TransformBounds(new(items[^1].RenderSize));
            Assert.InRange(last.Bottom, 100, scroll.ActualHeight + 1);

            // Karten darüber liegen über der Suchleiste und dürfen dort nicht zu sehen sein
            Assert.Equal(new Rect(Under(scroll).OfType<ScrollContentPresenter>().First().RenderSize), VisualTreeHelper.GetClip(Under(scroll).OfType<ScrollContentPresenter>().First()).Bounds);

            // Zu einer bestimmten Karte springen
            list.ScrollIntoView(items[120]);
            LiveTests.Pump(() => Has(items[120]));
            var mid = items[120].TransformToAncestor(scroll).TransformBounds(new(items[120].RenderSize));
            Assert.True(mid.Top >= -1 && mid.Bottom <= scroll.ActualHeight + 1, mid.ToString());

            // Auswahl übersteht das Wegscrollen
            list.SelectedItems.Add(items[120]);
            scroll.ScrollToTop();
            LiveTests.Pump(() => Has(items[0]));
            Assert.True(Has(items[0]) && items[120].Content == null);
            Assert.Same(items[120], Assert.Single(list.SelectedItems));
            list.ScrollIntoView(items[120]);
            LiveTests.Pump(() => Has(items[120]));
            Assert.True(items[120].IsSelected);
            list.SelectAll();
            Assert.Equal(240, list.SelectedItems.Count);

            // Mit der Tastatur; ohne Fokus auf dem echten Fenster nimmt die Liste trotzdem den Weg über die Karten
            void Press(Key k)
            {
                // Nimmt ein anderes Programm dem Testfenster den Fokus, finge die Liste jedes Mal von vorn an; ginge er innerhalb des Fensters verloren, fiele es weiter auf
                if (Keyboard.PrimaryDevice.ActiveSource == null) (list.SelectedItem as TileItem ?? items[0]).Focus();
                (Keyboard.FocusedElement as TileItem ?? (UIElement)list).RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), 0, k) { RoutedEvent = Keyboard.KeyDownEvent });
                LiveTests.Pump(() => false, 60);
            }
            scroll.ScrollToTop();
            LiveTests.Pump(() => Has(items[0]));
            items[0].Focus();
            Press(Key.End);
            Assert.Equal(scroll.ExtentHeight - scroll.ViewportHeight, scroll.VerticalOffset, 1.0);
            Press(Key.Home);
            Assert.Equal(0, scroll.VerticalOffset);
            var path = new List<int>();
            foreach (var k in new[] { Key.Down, Key.Down, Key.Right, Key.PageDown, Key.PageDown, Key.PageDown, Key.Up })
            {
                Press(k);
                path.Add(items.IndexOf((TileItem)list.SelectedItem));
            }
            Assert.Equal([4, 8, 9], path[..3]);
            Assert.True(path[3] > 9 && path[4] > path[3] && path[5] > path[4] && path[6] == path[5] - 4 && scroll.VerticalOffset > 0, string.Join(" ", path));

            // Andere Breite, andere Spalten
            int Columns() => items.TakeWhile(i => Top(i) == Top(items[0])).Count();
            double Top(TileItem i) => i.TransformToAncestor(scroll).Transform(new()).Y;
            scroll.ScrollToTop();
            LiveTests.Pump(() => Has(items[0]) && Has(items[15]));
            var wide = Columns();
            w.Width = 700;
            LiveTests.Pump(() => false, 200);
            Assert.True(wide == 4 && Columns() == 2, $"{wide} {Columns()}");

            w.Close();
            Assert.All(items, i => Assert.Null(i.Content));
        }
        finally
        {
            App.Library = lib;
            File.Delete(file);
        }

        static bool Has(TileItem i) => i.Content is StackPanel { Children: [Grid { Children: [Border { Background: ImageBrush }, ..] }, ..] };
    });

    private static IEnumerable<DependencyObject> Under(DependencyObject o) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(o)).Select(i => VisualTreeHelper.GetChild(o, i)).SelectMany(c => Under(c).Prepend(c));

    [Theory]
    [InlineData("Verlauf")]
    [InlineData("Editor")]
    [InlineData("Einstellungen")]
    [InlineData("Vergleich")]
    public void GeschlossenesFensterWirdFrei(string which) => Wpf.Do(() =>
    {
        var lib = App.Library;
        try
        {
            App.Library = new(null);
            Ui.Answer = _ => 1; // nicht speichern
            var w = Round(which);
            Collect();
            Assert.False(w.IsAlive);
        }
        finally
        {
            (App.Library, Ui.Answer) = (lib, null);
        }
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Round(string which)
    {
        var shot = new Shot(Wpf.Plain(300, 200, Colors.White), "x");
        Window w = which switch
        {
            "Verlauf" => new HistoryWindow(),
            "Editor" => new EditorWindow(shot),
            "Einstellungen" => new SettingsWindow("save"),
            _ => new CompareWindow(shot, shot),
        };
        (w.WindowStartupLocation, w.Left, w.Top, w.ShowInTaskbar) = (WindowStartupLocation.Manual, -20000, -20000, false);
        w.Show();
        LiveTests.Pump(() => w.IsLoaded);
        LiveTests.Pump(() => false, 150);
        w.Close();
        return new(w);
    }
}
