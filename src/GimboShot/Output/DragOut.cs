using System.Windows;
using System.Windows.Input;

namespace GimboShot.Output;

/// <summary>Aufnahmen als Datei in andere Programme ziehen: Chat, E-Mail, Ordner.</summary>
public static class DragOut
{
    /// <param name="files">Erst gefragt, wenn wirklich gezogen wird; leer heißt: hier gibt es nichts zu ziehen.</param>
    /// <param name="done">Nach dem Ablegen in einem anderen Programm.</param>
    /// <returns>Für Tests: ob ein Druck angenommen ist.</returns>
    public static Func<bool> From(UIElement e, Func<string[]> files, Action? done = null)
    {
        Point? start = null;
        // Auch wenn den Druck schon jemand für sich nahm: der Verlauf hält damit seine Auswahl fest
        e.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, a) => start = a.GetPosition(e)), true);
        e.PreviewMouseLeftButtonUp += (_, _) => start = null;
        e.PreviewMouseMove += (_, a) =>
        {
            if (start is not { } from) return;
            if (a.LeftButton != MouseButtonState.Pressed)
            {
                start = null;
                return;
            }
            if (!Far(from, a.GetPosition(e))) return;
            start = null;
            a.Handled = true;
            var list = Get(files);
            if (list.Length == 0) return;
            _kept = false;
            try
            {
                // Nur Kopieren: im selben Laufwerk verschöbe der Explorer sonst die Aufnahme
                _source = e;
                if (DragDrop.DoDragDrop(e, Data(list), DragDropEffects.Copy) is var got && Left(got)) done?.Invoke();
            }
            catch (System.Runtime.InteropServices.COMException x)
            {
                App.Log(x); // das Ziel hat sich verschluckt
            }
            finally
            {
                _source = null;
            }
        };
        return () => start != null;
    }

    internal static string[] Get(Func<string[]> files)
    {
        try
        {
            return [.. files().Where(File.Exists)];
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            App.Log(x);
            Toast.Show(null, L.T("Das lässt sich nicht hinausziehen", "Can't drag this out"), x.Message, null, error: true);
            return [];
        }
    }

    private static bool _kept;

    /// <summary>In einem anderen Programm angekommen.</summary>
    internal static bool Left(DragDropEffects got) => got != DragDropEffects.None && !_kept;

    /// <summary>In einem eigenen Fenster abgelegt: damit ist noch nichts gespeichert.</summary>
    public static void Kept() => _kept = true;

    private static UIElement? _source;

    /// <summary>Wird gerade aus diesem Fenster gezogen?</summary>
    public static bool Within(Window w) => _source != null && Window.GetWindow(_source) == w;

    internal static bool Far(Point a, Point b) =>
        Math.Abs(a.X - b.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(a.Y - b.Y) >= SystemParameters.MinimumVerticalDragDistance;

    internal static DataObject Data(string[] files) => new(DataFormats.FileDrop, files);
}
