using Avalonia;
using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>Task LF2-2: the Settings page's rows flow into two columns once the page is wide enough (a row 1250 px wide with a 1130 px hint
/// line is not a composition). Children with the "settingcard" class go into the shorter column; every other visible child (headings, the
/// Play style block, the empty text) spans the full width and starts a new band below both columns. Under <see cref="TwoColumnWidth"/> it
/// is one column, exactly the StackPanel it replaces. Tab order stays the child order.</summary>
internal class FlowColumnsPanel : Panel
{
    /// <summary>Two columns need this much width (each is then at least 420 px with a 24 px gap).</summary>
    public const double TwoColumnWidth = 864;
    public const double ColumnGap = 24;

    /// <summary>V123-5b: the form pages (Transfer, Event gallery, Trainer card, Team builder) go to two columns from this width: a 1100 window
    /// stays one column, while 1600x900 at 125% (1200 DIP inner width) and wider get two.</summary>
    public const double FormTwoColumnMin = 1120;

    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<FlowColumnsPanel, double>(nameof(Spacing));

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>LF2-5 step c: the game page caps this at 1 under its 1200-px split, so its sections stack while the party does.</summary>
    public static readonly StyledProperty<int> MaxColumnsProperty = AvaloniaProperty.Register<FlowColumnsPanel, int>(nameof(MaxColumns), 2);

    public int MaxColumns
    {
        get => GetValue(MaxColumnsProperty);
        set => SetValue(MaxColumnsProperty, value);
    }

    /// <summary>V123-5b: the width from which two columns show. Settings keeps <see cref="TwoColumnWidth"/>; the form pages (Transfer, Event
    /// gallery, Trainer card, Team builder) set a higher one so a 1100 or 1280 window keeps one column and a wide window uses its width.</summary>
    public static readonly StyledProperty<double> TwoColumnMinProperty = AvaloniaProperty.Register<FlowColumnsPanel, double>(nameof(TwoColumnMin), TwoColumnWidth);

    public double TwoColumnMin
    {
        get => GetValue(TwoColumnMinProperty);
        set => SetValue(TwoColumnMinProperty, value);
    }

    static FlowColumnsPanel()
    {
        AffectsMeasure<FlowColumnsPanel>(SpacingProperty, MaxColumnsProperty, TwoColumnMinProperty, FlowPageCardsProperty);
    }

    /// <summary>V124-1: true on the form pages, whose <see cref="Ui.PageCard"/> sections flow into columns. Off elsewhere, so a PageCard
    /// placed in the Settings or game-page panel stays a full-width child as before V123-5b.</summary>
    public static readonly StyledProperty<bool> FlowPageCardsProperty = AvaloniaProperty.Register<FlowColumnsPanel, bool>(nameof(FlowPageCards));

    public bool FlowPageCards
    {
        get => GetValue(FlowPageCardsProperty);
        set => SetValue(FlowPageCardsProperty, value);
    }

    /// <summary>V173-3: a "widesection" card (the game page's Pokémon reference) spans the width like a heading.</summary>
    internal static bool IsColumnItem(Control c, bool flowPageCards = false) => !c.Classes.Contains("widesection")
        && (c.Classes.Contains("settingcard") || c.Classes.Contains("gamesection") || (flowPageCards && c.Classes.Contains("pagecard")));

    /// <summary>How many columns a panel of this width shows.</summary>
    internal static int ColumnsFor(double width) => ColumnsFor(width, TwoColumnWidth);

    internal static int ColumnsFor(double width, double twoColumnMin) => width >= twoColumnMin ? 2 : 1;

    private readonly Dictionary<Control, Rect> _slots = [];
    private double _total;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 640 : availableSize.Width;
        var columns = Math.Min(ColumnsFor(width, TwoColumnMin), Math.Max(1, MaxColumns));
        var colWidth = columns == 1 ? width : (width - ColumnGap) / 2;
        _slots.Clear();
        // Where the next child in each column goes (the spacing is added after a child, so both columns of a band start level:
        // LF2-5 found the right column 12 px low when no heading opened the first band).
        var colNext = new double[columns];
        var any = false;
        Control? bandFirst = null;
        var lone = columns > 1 ? LoneColumnItems() : [];
        var oddBandClosers = columns > 1 ? OddBandClosers(lone) : [];

        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            if (columns > 1 && IsColumnItem(child, FlowPageCards) && !lone.Contains(child))
            {
                child.Measure(new Size(colWidth, double.PositiveInfinity));
                var col = colNext[0] <= colNext[1] ? 0 : 1;
                // V131-4: the last card of an odd band that would leave one column far shorter spans the width instead.
                var gapBefore = Math.Abs(colNext[0] - colNext[1]);
                var gapAfter = Math.Abs(colNext[col] + child.DesiredSize.Height + Spacing - colNext[1 - col]);
                if (!oddBandClosers.Contains(child) || gapAfter <= UnevenColumnGap || gapBefore >= gapAfter)
                {
                    var slot = new Rect(col * (colWidth + ColumnGap), colNext[col], colWidth, child.DesiredSize.Height);
                    // V132-5b: two cards that start level sit side by side as one row, so their bottom hairlines meet (a 24 px stagger
                    // read as two unrelated rows); a difference over UnevenColumnGap is left staggered, the shorter card is not padded out.
                    if (bandFirst is { } first && Math.Abs(slot.Height - _slots[first].Height) <= UnevenColumnGap
                        && Math.Abs(slot.Y - _slots[first].Y) < 0.5)
                    {
                        var h = Math.Max(slot.Height, _slots[first].Height);
                        slot = slot.WithHeight(h);
                        _slots[first] = _slots[first].WithHeight(h);
                        colNext[1 - col] = slot.Y + h + Spacing;
                    }

                    _slots[child] = slot;
                    colNext[col] = slot.Y + slot.Height + Spacing;
                    bandFirst = bandFirst is null && columns > 1 ? child : null;
                    any = true;
                    continue;
                }
            }

            bandFirst = null;
            // A full-width child sits below everything placed so far, then both columns restart under it.
            child.Measure(new Size(width, double.PositiveInfinity));
            var y = colNext.Max();
            _slots[child] = new Rect(0, y, width, child.DesiredSize.Height);
            for (var i = 0; i < colNext.Length; i++) colNext[i] = y + child.DesiredSize.Height + Spacing;
            any = true;
        }

        _total = any ? colNext.Max() - Spacing : 0;
        return new Size(width, _total);
    }

    /// <summary>V131-4: one column may end this much below the other before the last card of an odd band spans instead (a card is 100 px or more, a
    /// 24-px stagger is what two columns of different text always leave).</summary>
    private const double UnevenColumnGap = 48;

    /// <summary>The last card of every band of three or more cards that has an odd count (the one that decides which column ends short).</summary>
    private HashSet<Control> OddBandClosers(HashSet<Control> lone)
    {
        var closers = new HashSet<Control>();
        Control? last = null;
        var count = 0;
        void EndBand()
        {
            if (count >= 3 && count % 2 == 1) closers.Add(last!);
            last = null;
            count = 0;
        }

        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            if (IsColumnItem(child, FlowPageCards) && !lone.Contains(child))
            {
                last = child;
                count++;
            }
            else
            {
                EndBand();
            }
        }

        EndBand();
        return closers;
    }

    /// <summary>A card alone between two full-width children (or the ends) would sit in the left half of an empty band, so it spans instead.</summary>
    private HashSet<Control> LoneColumnItems()
    {
        var lone = new HashSet<Control>();
        Control? first = null;
        var count = 0;
        void EndBand()
        {
            if (count == 1) lone.Add(first!);
            first = null;
            count = 0;
        }

        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            if (IsColumnItem(child, FlowPageCards))
            {
                first ??= child;
                count++;
            }
            else
            {
                EndBand();
            }
        }

        EndBand();
        return lone;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            if (_slots.TryGetValue(child, out var slot)) child.Arrange(slot);
            else child.Arrange(default);
        }

        // finalSize, not the used height: a smaller return would be centred vertically in a stretched cell (the 36 px drop seen at 1100).
        return finalSize;
    }
}
