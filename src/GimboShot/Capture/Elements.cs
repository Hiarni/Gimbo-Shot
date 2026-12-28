using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

namespace GimboShot.Capture;

/// <summary>Elemente unter einem Punkt, vom größten zum kleinsten; Start ist das, was man meistens meint (der Knopf, nicht seine Aufschrift).</summary>
public sealed record Chain(int X, int Y, Int32Rect[] Rects, int Start);

/// <summary>
/// Fragt Windows nach den Bedienelementen eines Fensters, auch wenn der Auswahlbildschirm darüber liegt.
/// Läuft in einem eigenen Thread: ein hängendes Programm hält so nie die Auswahl auf.
/// </summary>
public sealed class Elements : IDisposable
{
    private sealed record Node(AutomationElement Element, Int32Rect Rect, ControlType Type);

    private static readonly HashSet<ControlType> Whole =
    [
        ControlType.Button, ControlType.SplitButton, ControlType.CheckBox, ControlType.RadioButton, ControlType.ComboBox, ControlType.Edit, ControlType.Hyperlink, ControlType.ListItem,
        ControlType.TabItem, ControlType.MenuItem, ControlType.TreeItem, ControlType.DataItem, ControlType.Slider, ControlType.Spinner, ControlType.ProgressBar, ControlType.ScrollBar, ControlType.ToolTip, ControlType.HeaderItem,
    ];

    private readonly Action<Chain> _found;
    private readonly Action<IntPtr, Int32Rect[]>? _alike;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Dictionary<AutomationElement, (long At, List<Node> Nodes)> _children = [];
    private readonly CacheRequest _cache = new() { TreeFilter = Automation.ControlViewCondition, AutomationElementMode = AutomationElementMode.Full };
    private readonly Lock _lock = new();
    private (IntPtr Window, int X, int Y)? _ask;
    private (IntPtr Window, int X, int Y, Int32Rect Rect)? _like;
    private volatile bool _stop;

    public Elements(Action<Chain> found, Action<IntPtr, Int32Rect[]>? alike = null)
    {
        _found = found;
        _alike = alike;
        _cache.Add(AutomationElement.BoundingRectangleProperty);
        _cache.Add(AutomationElement.ControlTypeProperty);
        _cache.Add(AutomationElement.IsOffscreenProperty);
        _cache.Add(AutomationElement.ClassNameProperty);
        new Thread(Work) { IsBackground = true, Name = "Elemente" }.Start();
    }

    public void Ask(IntPtr window, int x, int y)
    {
        lock (_lock) _ask = (window, x, y);
        _wake.Set();
    }

    /// <summary>Alle Elemente desselben Fensters suchen, die so sind wie das an dieser Stelle.</summary>
    public void AskAlike(IntPtr window, int x, int y, Int32Rect rect)
    {
        lock (_lock) _like = (window, x, y, rect);
        _wake.Set();
    }

    private void Work()
    {
        while (!_stop)
        {
            // Auch ohne Mausbewegung ab und zu nachsehen: Browser legen ihre Elemente erst nach der ersten Frage an
            _wake.WaitOne(400);
            (IntPtr Window, int X, int Y)? ask;
            (IntPtr Window, int X, int Y, Int32Rect Rect)? like;
            lock (_lock) (ask, like, _like) = (_ask, _like, null);
            if (!_stop && like is { } l)
            {
                var same = Alike(l.Window, l.X, l.Y, l.Rect);
                if (!_stop) _alike?.Invoke(l.Window, same);
            }
            if (_stop || ask is not { } a) continue;
            var chain = Find(a.Window, a.X, a.Y);
            if (!_stop) _found(chain);
        }
    }

    /// <summary>Gleiche Art, gleiche Klasse und gleiche Höhe; die Breite hängt meist nur an der Aufschrift.</summary>
    public Int32Rect[] Alike(IntPtr window, int x, int y, Int32Rect rect)
    {
        try
        {
            Node? model = null;
            for (var i = 0; i < 5 && !_stop; i++)
            {
                var path = Path(window, x, y);
                // Von gleich großen Hüllen das eigentliche Bedienelement nehmen
                model = path.LastOrDefault(n => n.Rect.Equals(rect) && Whole.Contains(n.Type)) ?? path.LastOrDefault(n => n.Rect.Equals(rect));
                if (model != null) break;
                Again();
            }
            if (model == null) return [];
            var name = model.Element.Cached.ClassName;
            var found = new HashSet<Int32Rect>();
            for (var i = 0; i < 3 && !_stop; i++)
            {
                var hidden = false;
                using (_cache.Activate())
                    foreach (AutomationElement e in AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, model.Type)))
                    {
                        var r = ToPixels(e.Cached.BoundingRectangle);
                        if (e.Cached.ClassName != name || r.Width < 6 || Math.Abs(r.Height - rect.Height) > 3) continue;
                        if (!e.Cached.IsOffscreen) found.Add(r);
                        else if (!found.Contains(r)) hidden = true;
                    }
                if (!hidden) break;
                Again();
            }
            return [.. found.Take(300)];
        }
        catch (Exception e) when (Gone(e))
        {
            return [];
        }
    }

    /// <summary>Windows meldet Sichtbares manchmal für einen Augenblick als „nicht im Bild“: kurz warten und neu fragen.</summary>
    private void Again()
    {
        _children.Clear();
        Thread.Sleep(120);
    }

    private static Int32Rect ToPixels(Rect r)
    {
        if (r.IsEmpty || double.IsInfinity(r.Width)) return default;
        int l = (int)Math.Round(r.Left), t = (int)Math.Round(r.Top);
        return new(l, t, (int)Math.Round(r.Right) - l, (int)Math.Round(r.Bottom) - t);
    }

    private List<Node> Path(IntPtr window, int x, int y)
    {
        var path = new List<Node>();
        try
        {
            if (window != 0)
            {
                var root = AutomationElement.FromHandle(window);
                Descend(root, x, y, path, 0);
            }
        }
        catch (Exception e) when (Gone(e))
        {
            // Fenster eben geschlossen oder antwortet nicht: es bleibt bei dem, was schon da ist
        }
        return path;
    }

    public Chain Find(IntPtr window, int x, int y)
    {
        var path = Path(window, x, y);
        // Gleich große Hüllen übereinander sind für den Nutzer ein Element
        var list = new List<(Int32Rect Rect, bool Whole)>();
        foreach (var n in path)
            if (list.Count > 0 && list[^1].Rect.Equals(n.Rect)) list[^1] = (n.Rect, list[^1].Whole || Whole.Contains(n.Type));
            else list.Add((n.Rect, Whole.Contains(n.Type)));
        var start = list.Count - 1;
        for (var i = list.Count - 1; i >= Math.Max(0, list.Count - 4); i--)
            if (list[i].Whole)
            {
                start = i;
                break;
            }
        return new(x, y, [.. list.Select(n => n.Rect)], start);
    }

    private void Descend(AutomationElement parent, int x, int y, List<Node> path, int depth)
    {
        if (depth > 60 || _stop) return;
        var hits = Children(parent).Where(n => n.Rect.Width > 0 && x >= n.Rect.X && y >= n.Rect.Y && x < n.Rect.X + n.Rect.Width && y < n.Rect.Y + n.Rect.Height)
            .OrderBy(n => (long)n.Rect.Width * n.Rect.Height);
        if (hits.FirstOrDefault() is not { } hit) return;
        if (hit.Rect is { Width: >= 6, Height: >= 6 }) path.Add(hit);
        Descend(hit.Element, x, y, path, depth + 1);
    }

    private List<Node> Children(AutomationElement parent)
    {
        if (_children.TryGetValue(parent, out var known) && Environment.TickCount64 - known.At < 1500) return known.Nodes;
        var nodes = new List<Node>();
        try
        {
            using (_cache.Activate())
                foreach (AutomationElement e in parent.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition))
                {
                    var r = ToPixels(e.Cached.BoundingRectangle);
                    if (!e.Cached.IsOffscreen && r.Width > 0) nodes.Add(new(e, r, e.Cached.ControlType));
                }
        }
        catch (Exception e) when (Gone(e))
        {
            // dieses Element ist inzwischen weg
        }
        _children[parent] = (Environment.TickCount64, nodes);
        return nodes;
    }

    private static bool Gone(Exception e) => e is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException or ArgumentException or UnauthorizedAccessException;

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
    }
}
