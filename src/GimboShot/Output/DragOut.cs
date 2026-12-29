using System.Windows;
using System.Windows.Input;

namespace GimboShot.Output;

/// <summary>Aufnahmen als Datei in andere Programme ziehen: Chat, E-Mail, Ordner.</summary>
public static class DragOut
{
    /// <param name="files">Erst gefragt, wenn wirklich gezogen wird; leer heißt: hier gibt es nichts zu ziehen.</param>
    /// <param name="done">Nach dem Ablegen in einem anderen Programm.</param>
    public static void From(UIElement e, Func<string[]> files, Action? done = null)
    {
        Point? start = null;
        e.PreviewMouseLeftButtonDown += (_, a) => start = a.GetPosition(e);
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
            string[] list;
            try
            {
                list = [.. files().Where(File.Exists)];
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                App.Log(x);
                Toast.Show(null, L.T("Das lässt sich nicht hinausziehen", "Can't drag this out"), x.Message, null, error: true);
                return;
            }
            if (list.Length == 0) return;
            try
            {
                // Nur Kopieren: im selben Laufwerk verschöbe der Explorer sonst die Aufnahme
                _source = e;
                if (DragDrop.DoDragDrop(e, Data(list), DragDropEffects.Copy) != DragDropEffects.None) done?.Invoke();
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
    }

    private static UIElement? _source;

    /// <summary>Wird gerade aus diesem Fenster gezogen?</summary>
    public static bool Within(Window w) => _source != null && Window.GetWindow(_source) == w;

    internal static bool Far(Point a, Point b) =>
        Math.Abs(a.X - b.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(a.Y - b.Y) >= SystemParameters.MinimumVerticalDragDistance;

    internal static DataObject Data(string[] files) => new(DataFormats.FileDrop, files);
}
