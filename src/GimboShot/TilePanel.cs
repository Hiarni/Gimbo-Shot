using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace GimboShot;

/// <summary>Karte in einer langen Liste. Ihren Inhalt bekommt sie erst, wenn sie in die Nähe des sichtbaren Teils kommt.</summary>
/// <param name="make">Baut den Inhalt; das Zeichen fällt, sobald er nicht mehr gebraucht wird.</param>
public sealed class TileItem(Func<CancellationToken, UIElement> make) : ListBoxItem
{
    private CancellationTokenSource? _filled;

    internal void Fill()
    {
        if (_filled == null) Content = make((_filled = new()).Token);
    }

    internal void Empty()
    {
        if (_filled == null) return;
        _filled.Cancel();
        _filled = null;
        Content = null;
    }
}

/// <summary>
/// Raster aus gleich großen Karten, das nur die Karten rund um den sichtbaren Teil enthält.
/// Mit einem WrapPanel lägen bei langem Verlauf alle Bilder im Speicher, und jede Änderung ginge alle Karten durch.
/// </summary>
public sealed class TilePanel : VirtualizingPanel, IScrollInfo
{
    private const double Wide = 222;
    private double _high = 194;
    private bool _known;
    private int _columns = 1;
    private Size _extent, _view;
    private double _offset;

    protected override Size MeasureOverride(Size space)
    {
        var n = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;
        _ = InternalChildren; // erst danach gibt es den Generator
        _view = new(double.IsInfinity(space.Width) ? Wide : space.Width, double.IsInfinity(space.Height) ? _high : space.Height);
        _columns = Math.Max(1, (int)(_view.Width / Wide));
        int first = 0, last = -1;
        for (var again = true; again;)
        {
            again = false;
            _extent = new(_columns * Wide, Math.Ceiling(n / (double)_columns) * _high);
            _offset = Math.Clamp(_offset, 0, Math.Max(0, _extent.Height - _view.Height));
            first = Math.Max(0, (int)((_offset - _view.Height) / _high)) * _columns;
            last = Math.Min(n, ((int)((_offset + 2 * _view.Height) / _high) + 1) * _columns) - 1;
            if (last < first) break;
            var high = Realize(first, last);
            // Karten mit Fundstelle sind höher: die höchste zählt, kleiner wird es erst mit einer neuen Liste, sonst spränge das Scrollen
            if (high < 1 || (_known ? high <= _high + 0.5 : Math.Abs(high - _high) <= 0.5)) _known |= high >= 1;
            else
            {
                (_high, _known, again) = (high, true, true);
            }
        }
        Remove(first, last);
        ScrollOwner?.InvalidateScrollInfo();
        return _view;
    }

    private double Realize(int first, int last)
    {
        var gen = ItemContainerGenerator;
        var at = gen.GeneratorPositionFromIndex(first);
        var child = at.Offset == 0 ? at.Index : at.Index + 1;
        double high = 0;
        using (gen.StartAt(at, GeneratorDirection.Forward, true))
            for (var i = first; i <= last; i++, child++)
            {
                if (gen.GenerateNext(out var fresh) is not UIElement e) break;
                if (fresh)
                {
                    if (child >= InternalChildren.Count) AddInternalChild(e);
                    else InsertInternalChild(child, e);
                    gen.PrepareItemContainer(e);
                }
                (e as TileItem)?.Fill();
                e.Measure(new(Wide, double.PositiveInfinity));
                high = Math.Max(high, e.DesiredSize.Height);
            }
        return high;
    }

    private void Remove(int first, int last)
    {
        var gen = ItemContainerGenerator;
        for (var i = InternalChildren.Count - 1; i >= 0; i--)
        {
            var at = new GeneratorPosition(i, 0);
            var index = gen.IndexFromGeneratorPosition(at);
            var e = InternalChildren[i];
            if (index >= first && index <= last || e.IsKeyboardFocusWithin) continue; // sonst fiele der Fokus aus der Liste
            gen.Remove(at, 1);
            RemoveInternalChildRange(i, 1);
            (e as TileItem)?.Empty();
        }
    }

    protected override Size ArrangeOverride(Size size)
    {
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var index = ItemContainerGenerator.IndexFromGeneratorPosition(new(i, 0));
            if (index >= 0) InternalChildren[i].Arrange(new(index % _columns * Wide, index / _columns * _high - _offset, Wide, _high));
        }
        return size;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move && e.ItemUICount > 0) RemoveInternalChildRange(e.Position.Index, e.ItemUICount);
        if (e.Action == NotifyCollectionChangedAction.Reset) _known = false;
        InvalidateMeasure();
    }

    protected override void BringIndexIntoView(int index)
    {
        Show(index);
        UpdateLayout();
    }

    private void Show(int index)
    {
        var y = index / _columns * _high;
        if (y < _offset) SetVerticalOffset(y);
        else if (y + _high > _offset + _view.Height) SetVerticalOffset(y + _high - _view.Height);
    }

    // ---- Scrollen

    public ScrollViewer? ScrollOwner { get; set; }
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public double ExtentWidth => _extent.Width;
    public double ExtentHeight => _extent.Height;
    public double ViewportWidth => _view.Width;
    public double ViewportHeight => _view.Height;
    public double HorizontalOffset => 0;
    public double VerticalOffset => _offset;

    public void SetVerticalOffset(double y)
    {
        y = Math.Clamp(double.IsNaN(y) ? 0 : y, 0, Math.Max(0, _extent.Height - _view.Height));
        if (y == _offset) return;
        _offset = y;
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateMeasure();
    }

    public Rect MakeVisible(Visual what, Rect area)
    {
        for (var i = 0; i < InternalChildren.Count; i++)
            if (InternalChildren[i] is var e && (e == what || e.IsAncestorOf(what)))
            {
                var index = ItemContainerGenerator.IndexFromGeneratorPosition(new(i, 0));
                Show(index);
                return new(index % _columns * Wide, index / _columns * _high - _offset, Wide, _high);
            }
        return area;
    }

    public void SetHorizontalOffset(double x) { }
    public void LineUp() => SetVerticalOffset(_offset - 16);
    public void LineDown() => SetVerticalOffset(_offset + 16);
    public void MouseWheelUp() => SetVerticalOffset(_offset - 48);
    public void MouseWheelDown() => SetVerticalOffset(_offset + 48);
    public void PageUp() => SetVerticalOffset(_offset - _view.Height);
    public void PageDown() => SetVerticalOffset(_offset + _view.Height);
    public void LineLeft() { }
    public void LineRight() { }
    public void PageLeft() { }
    public void PageRight() { }
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }
}
