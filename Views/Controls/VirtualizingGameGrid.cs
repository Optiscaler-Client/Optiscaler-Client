// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace OptiscalerClient.Views.Controls;

/// <summary>A viewport-driven wrap panel for the normal library view. Organize mode uses a plain WrapPanel instead.</summary>
public sealed class VirtualizingGameGrid : VirtualizingPanel
{
    internal const double CardWidth = 217;
    private const double EstimatedRowHeight = 370;
    private readonly SortedDictionary<int, Control> _containers = new();
    private readonly Dictionary<int, double> _rowHeights = new();
    private Rect _viewport;
    private double[] _offsets = [0];
    private int _firstRow, _lastRow = -1;
    private int _requestedIndex = -1;
    public int ColumnCount { get; private set; } = 1;

    public VirtualizingGameGrid() => EffectiveViewportChanged += (_, e) =>
    {
        _viewport = e.EffectiveViewport;
        var (first, last) = GetVisibleRows();
        if (first != _firstRow || last != _lastRow) InvalidateMeasure();
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : Math.Max(CardWidth, _viewport.Width);
        int columns = Math.Max(1, (int)(width / CardWidth));
        if (columns != ColumnCount)
        {
            ColumnCount = columns;
            _rowHeights.Clear();
        }
        BuildOffsets();
        var (first, last) = GetVisibleRows();
        _firstRow = first;
        _lastRow = last;
        var from = first * ColumnCount;
        var to = Math.Min(Items.Count, (last + 1) * ColumnCount);

        foreach (var index in _containers.Keys.ToArray())
        {
            var control = _containers[index];
            if ((index < from || index >= to) && index != _requestedIndex && !control.IsKeyboardFocusWithin)
                Remove(index);
        }
        for (int index = from; index < to; index++) Realize(index);
        if (_requestedIndex >= 0 && _requestedIndex < Items.Count) Realize(_requestedIndex);

        foreach (var row in _containers.GroupBy(pair => pair.Key / ColumnCount))
        {
            foreach (var pair in row) pair.Value.Measure(new Size(CardWidth, double.PositiveInfinity));
            // Only complete rows can replace the estimate. A pinned focused item alone cannot.
            if (row.Count() == Math.Min(ColumnCount, Items.Count - row.Key * ColumnCount))
                _rowHeights[row.Key] = row.Max(pair => pair.Value.DesiredSize.Height);
        }
        BuildOffsets();
        return new Size(Math.Min(width, Math.Min(ColumnCount, Items.Count) * CardWidth), _offsets[^1]);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (index, child) in _containers)
        {
            int row = index / ColumnCount;
            if (row >= _offsets.Length - 1) continue;
            var x = (index % ColumnCount) * CardWidth;
            child.Arrange(new Rect(x, _offsets[row], CardWidth, _offsets[row + 1] - _offsets[row]));
        }
        return finalSize;
    }

    private void BuildOffsets()
    {
        int rows = (Items.Count + ColumnCount - 1) / ColumnCount;
        _offsets = new double[rows + 1];
        for (int row = 0; row < rows; row++)
            _offsets[row + 1] = _offsets[row] + _rowHeights.GetValueOrDefault(row, EstimatedRowHeight);
    }

    private (int First, int Last) GetVisibleRows()
    {
        int rows = _offsets.Length - 1;
        if (rows <= 0) return (0, -1);
        var top = double.IsFinite(_viewport.Top) ? Math.Max(0, _viewport.Top) : 0;
        var bottom = _viewport.Height > 0 && double.IsFinite(_viewport.Bottom) ? _viewport.Bottom : top + EstimatedRowHeight * 2;
        int first = Math.Clamp(Array.BinarySearch(_offsets, top) is var start && start >= 0 ? start : ~start - 1, 0, rows - 1);
        int last = Math.Clamp(Array.BinarySearch(_offsets, bottom) is var end && end >= 0 ? end : ~end - 1, first, rows - 1);
        return (Math.Max(0, first - 1), Math.Min(rows - 1, last + 1));
    }

    private Control Realize(int index)
    {
        if (_containers.TryGetValue(index, out var existing)) return existing;
        var item = Items[index];
        var generator = ItemContainerGenerator!;
        var container = generator.NeedsContainer(item, index, out var recycleKey)
            ? generator.CreateContainer(item, index, recycleKey) : (Control)item!;
        generator.PrepareItemContainer(container, item, index);
        _containers[index] = container;
        int position = _containers.Keys.Count(key => key < index);
        InsertInternalChild(position, container);
        generator.ItemContainerPrepared(container, item, index);
        return container;
    }

    private void Remove(int index)
    {
        var container = _containers[index];
        _containers.Remove(index);
        ItemContainerGenerator?.ClearItemContainer(container);
        RemoveInternalChild(container);
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        foreach (var index in _containers.Keys.ToArray()) Remove(index);
        _requestedIndex = -1;
        _rowHeights.Clear();
        InvalidateMeasure();
    }

    protected override Control? ContainerFromIndex(int index) => _containers.GetValueOrDefault(index);
    protected override int IndexFromContainer(Control container) => _containers.FirstOrDefault(pair => pair.Value == container, new(-1, null!)).Key;
    protected override IEnumerable<Control> GetRealizedContainers() => _containers.Values;

    protected override Control? ScrollIntoView(int index)
    {
        if (index < 0 || index >= Items.Count) return null;
        _requestedIndex = index;
        var child = Realize(index);
        InvalidateMeasure();
        UpdateLayout();
        child.BringIntoView();
        _requestedIndex = -1;
        return child;
    }

    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        int index = from is Control control ? IndexFromContainer(control) : -1;
        var next = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => Items.Count - 1,
            NavigationDirection.Up => index - ColumnCount,
            NavigationDirection.Down => index + ColumnCount,
            NavigationDirection.Left or NavigationDirection.Previous => index - 1,
            NavigationDirection.Right or NavigationDirection.Next => index + 1,
            _ => -1
        };
        if (wrap && Items.Count > 0) next = (next + Items.Count) % Items.Count;
        return ScrollIntoView(next);
    }
}
