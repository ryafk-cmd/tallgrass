using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Tallgrass.App;

/// <summary>Task V115-7: lays the library's cover tiles out in equal columns that fill the width (no ragged right gutter): as many columns as
/// fit at <see cref="MinTileWidth"/>, the tiles stretched to share the row, one width for every tile. Each <see cref="CoverCardView"/> is
/// told its picture height from the column width, then measured at that width; V146-9: the row's tallest name sets every name box in that
/// row (chips line up, no two-line hole in a row of one-line names) and the row's tallest card sets that row's height.
/// V200-4: cards given through <see cref="SetItems"/> are virtualised: a row becomes a child of the panel (built and styled) only when it
/// comes within one screen of the visible part, and stays one until more than <see cref="MaxKept"/> cards are shown; every other row takes the height its cards had when last shown, else the
/// average shown row, so the scroll height stays right. Cards added straight to Children are all laid out, as before.</summary>
internal sealed class CoverTilePanel : Panel
{
    public const double MinTileWidth = 150;
    public const double MaxTileWidth = 260;
    /// <summary>The TgShelfGap token (Theme/Palette/Spacing.axaml; a test keeps them equal): V200-13, 12 so six covers of 128 DIP (160 px) fit at 1100.</summary>
    public const double Gap = 12;

    /// <summary>The picture box is this much of the tile's width tall: V200-10, a 2:3 cover (plans/V200-look.md rule 2). Supplied art sits
    /// whole in it over its own blurred copy; a capture sits whole in the designed cover's window.</summary>
    public const double PictureRatio = 3.0 / 2;

    /// <summary>V200-10 (look rule 4): the tile width the panel aims for, in DIP; the row fills, so the tile is the row shared out. On the owner's 125 % screen
    /// (V200-13, gap 12, measured): six of 128.7 DIP (161 px) in the 832 DIP row of a 1100 px window, seven of 161 DIP (201 px) in the 1200 DIP row of
    /// a 1600 px window; straight between, held at 112 and 220 outside.</summary>
    internal static double PreferredWidthFor(double width) => Math.Clamp(122 + (width - 820) * 34 / 400, 112, 220);

    /// <summary>V200-4: cards shown before the panel knows where the screen is (its first layout).</summary>
    internal const int FirstCards = 36;

    /// <summary>V200-4: at most this many cards stay shown; beyond it the rows farthest from the screen are let go.</summary>
    internal const int MaxKept = 120;

    /// <summary>The footer under the picture (name, chips, saved line) for a row never shown yet, until one has been measured.</summary>
    private const double FooterGuess = 96;

    private readonly List<double> _rowHeights = [];
    private readonly List<double> _rowTops = [];
    private readonly Dictionary<int, double> _measuredRows = [];
    private readonly List<Control> _items = [];
    private readonly Dictionary<Control, int> _index = [];
    private double _tileWidth = MinTileWidth;
    private int _columns = 1;
    private Rect _viewport;
    private bool _hasViewport;
    private bool _updatePosted;

    public CoverTilePanel()
    {
        EffectiveViewportChanged += (_, e) =>
        {
            if (e.EffectiveViewport.Width <= 0 || e.EffectiveViewport.Height <= 0)
            {
                return;
            }

            _viewport = e.EffectiveViewport;
            _hasViewport = true;
            UpdateRealised();
        };
    }

    /// <summary>Every card of the panel in order, shown or not.</summary>
    internal IReadOnlyList<Control> Items => Virtual ? _items : Children;

    private bool Virtual => _items.Count > 0;

    private bool _oneRow;

    /// <summary>V200-13 (plans/V200-12.md section 2): a Home shelf shows one row only: the cards that fit across the width become children,
    /// the rest wait for "See all". Off by default (every row, virtualised).</summary>
    internal bool OneRow
    {
        get => _oneRow;
        set
        {
            if (_oneRow != value)
            {
                _oneRow = value;
                _measuredRows.Clear();
                InvalidateMeasure();
                UpdateRealised();
            }
        }
    }

    /// <summary>The cards drawn now (one row: those that fit across).</summary>
    internal int ShownCount => _oneRow ? Children.Count : Items.Count;

    /// <summary>One row: the first cards that fit across become the children, in order, and nothing else.</summary>
    private void SyncOneRow()
    {
        var want = Math.Min(_columns, _items.Count);
        for (var i = Children.Count - 1; i >= 0; i--)
        {
            if (_index[Children[i]] >= want)
            {
                var gone = Children[i];
                Children.RemoveAt(i);
                (gone as CoverCardView)?.Unrealised();
            }
        }

        for (var i = 0; i < want; i++)
        {
            if (_items[i].Parent != this)
            {
                Add(_items[i]);
            }
        }
    }

    /// <summary>How many columns a row of this width holds.</summary>
    internal static int ColumnsFor(double width) => Math.Max(1, (int)Math.Floor((width + Gap) / (PreferredWidthFor(width) + Gap)));

    /// <summary>The width of one tile in a row of this width, shared by all of them.</summary>
    internal static double TileWidthFor(double width) =>
        Math.Min(MaxTileWidth, (width - Gap * (ColumnsFor(width) - 1)) / ColumnsFor(width));

    /// <summary>V200-4: the cards to show, in order; only those near the screen become children.</summary>
    internal void SetItems(IReadOnlyList<Control> items)
    {
        foreach (var child in Children.OfType<CoverCardView>())
        {
            child.Unrealised();
        }

        Children.Clear();
        _items.Clear();
        _index.Clear();
        _measuredRows.Clear();
        for (var i = 0; i < items.Count; i++)
        {
            _items.Add(items[i]);
            _index[items[i]] = i;
        }

        UpdateRealised();
        InvalidateMeasure();
    }

    /// <summary>Whether this card is a child now (built, styled, laid out).</summary>
    internal bool IsRealised(Control item) => !Virtual || item.Parent == this;

    /// <summary>Makes the card at <paramref name="index"/> a child now (with its whole row), e.g. before the keyboard focuses it.</summary>
    internal void Realise(int index)
    {
        if (!Virtual || index < 0 || index >= _items.Count || _items[index].Parent == this)
        {
            return;
        }

        var row = index / _columns;
        AddRows(row, row);
        InvalidateMeasure();
    }

    /// <summary>Where the card at <paramref name="index"/> sits in the panel (its slot, also for a card not shown).</summary>
    internal Rect SlotOf(int index)
    {
        if (!Virtual)
        {
            return index < Children.Count ? Children[index].Bounds : default;
        }

        var row = index / _columns;
        var top = row < _rowTops.Count ? _rowTops[row] : 0;
        var height = row < _rowHeights.Count ? _rowHeights[row] : 0;
        return new Rect(index % _columns * (_tileWidth + Gap), top, _tileWidth, height);
    }

    private int RowCount => _oneRow ? Math.Min(1, _items.Count) : (_items.Count + _columns - 1) / _columns;

    /// <summary>Shows the rows within one screen of the visible part and lets go of those more than two screens away.</summary>
    private void UpdateRealised()
    {
        _updatePosted = false;
        if (!Virtual || _oneRow)
        {
            return;
        }

        var changed = false;
        if (!_hasViewport || _rowTops.Count != RowCount)
        {
            if (Children.Count == 0)
            {
                // the first layout: no screen known yet
                for (var i = 0; i < Math.Min(FirstCards, _items.Count); i++)
                {
                    Add(_items[i]);
                }

                changed = true;
            }
        }
        else
        {
            var (first, last) = RowsWithin(_viewport.Height);
            changed |= AddRows(first, last);
            if (Children.Count > MaxKept)
            {
                // Shown rows stay shown (bringing a row back costs a frame: attach, style, picture) until more than MaxKept cards are
                // shown; then the rows farthest from the screen, beyond two screens, go first.
                var (keepFirst, keepLast) = RowsWithin(_viewport.Height * 2);
                var middle = (first + last) / 2.0;
                var far = Children.Where(c => _index[c] / _columns is var row && (row < keepFirst || row > keepLast))
                    .OrderByDescending(c => Math.Abs(_index[c] / _columns - middle)).Take(Children.Count - MaxKept).ToList();
                foreach (var gone in far)
                {
                    Children.Remove(gone);
                    (gone as CoverCardView)?.Unrealised();
                    changed = true;
                }
            }
        }

        if (changed)
        {
            InvalidateMeasure();
        }
    }

    /// <summary>The first and last row that come within <paramref name="margin"/> of the visible part.</summary>
    private (int First, int Last) RowsWithin(double margin)
    {
        var top = _viewport.Top - margin;
        var bottom = _viewport.Bottom + margin;
        var first = -1;
        var last = -1;
        for (var row = 0; row < _rowTops.Count; row++)
        {
            if (_rowTops[row] + _rowHeights[row] >= top && _rowTops[row] <= bottom)
            {
                if (first < 0)
                {
                    first = row;
                }

                last = row;
            }
        }

        return (first, last);
    }

    private bool AddRows(int first, int last)
    {
        if (first < 0)
        {
            return false;
        }

        var added = false;
        for (var i = first * _columns; i < Math.Min(_items.Count, (last + 1) * _columns); i++)
        {
            if (_items[i].Parent != this)
            {
                Add(_items[i]);
                added = true;
            }
        }

        return added;
    }

    private void Add(Control item)
    {
        (item as CoverCardView)?.EnsureContent();
        Children.Add(item);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 1000 : availableSize.Width;
        var columns = ColumnsFor(width);
        var tileWidth = TileWidthFor(width);
        if (columns != _columns || Math.Abs(tileWidth - _tileWidth) > 0.01)
        {
            _measuredRows.Clear();
        }

        _columns = columns;
        _tileWidth = tileWidth;
        _rowHeights.Clear();
        _rowTops.Clear();
        var tile = new Size(_tileWidth, double.PositiveInfinity);
        var pictureHeight = Math.Round(_tileWidth * PictureRatio / 4) * 4;
        if (!Virtual)
        {
            for (var start = 0; start < Children.Count; start += _columns)
            {
                _rowHeights.Add(MeasureRow(Children, start, Math.Min(Children.Count, start + _columns), tile, pictureHeight));
            }
        }
        else if (_oneRow)
        {
            SyncOneRow();
            _rowHeights.Add(MeasureRow(_items, 0, Children.Count, tile, pictureHeight));
        }
        else
        {
            // the shown rows are measured; the others keep their last measured height, else the average shown row
            var shownRows = new HashSet<int>();
            foreach (var child in Children)
            {
                shownRows.Add(_index[child] / _columns);
            }

            foreach (var row in shownRows)
            {
                var start = row * _columns;
                _measuredRows[row] = MeasureRow(_items, start, Math.Min(_items.Count, start + _columns), tile, pictureHeight);
            }

            var guess = _measuredRows.Count > 0 ? _measuredRows.Values.Average() : pictureHeight + FooterGuess;
            for (var row = 0; row < RowCount; row++)
            {
                _rowHeights.Add(_measuredRows.TryGetValue(row, out var h) ? h : guess);
            }
        }

        var top = 0.0;
        foreach (var height in _rowHeights)
        {
            _rowTops.Add(top);
            top += height + Gap;
        }

        return new Size(width, _rowHeights.Count == 0 ? 0 : top - Gap);
    }

    /// <summary>Measures one row of cards: the tallest name sets every name box, the tallest card sets the row height.</summary>
    private static double MeasureRow(IReadOnlyList<Control> cards, int start, int end, Size tile, double pictureHeight)
    {
        // V200-4: index loops, no per-row lists (the audit's per-measure allocation).
        var name = 0.0;
        for (var i = start; i < end; i++)
        {
            if (cards[i] is CoverCardView card)
            {
                card.PictureHeight = pictureHeight;
                card.NameReserve = 0;
                card.Measure(tile);
                name = Math.Max(name, card.NameHeight);
            }
        }

        var height = 0.0;
        for (var i = start; i < end; i++)
        {
            var child = cards[i];
            if (child is CoverCardView card)
            {
                card.NameReserve = name;
            }

            child.Measure(tile);
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return height;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (var at = 0; at < Children.Count; at++)
        {
            var child = Children[at];
            var index = Virtual ? _index[child] : at;
            var row = index / _columns;
            var top = row < _rowTops.Count ? _rowTops[row] : 0;
            var height = row < _rowHeights.Count ? _rowHeights[row] : 0;
            child.Arrange(new Rect(index % _columns * (_tileWidth + Gap), top, _tileWidth, height));
        }

        if (Virtual && _hasViewport && !_updatePosted)
        {
            // the rows may have moved (a resize, a first measure of a row): check what is near the screen once layout is done
            _updatePosted = true;
            Dispatcher.UIThread.Post(UpdateRealised, DispatcherPriority.Background);
        }

        return finalSize;
    }
}
