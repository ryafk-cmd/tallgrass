using Avalonia;
using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>V148-5: a Vault party or box grid that keeps the game's box shape (6 columns, 5 for a 20-slot Gen 1-2 box) and fits its card.
/// Each cell is the card's width divided by the columns, at most <see cref="MaxCell"/>; below <see cref="CompactBelow"/> the panel takes
/// the "compact" class, so the theme swaps each slot's wide body (icon beside name, level, types) for the compact one (icon above name).
/// The old fixed 840-wide WrapPanel cut the 5th and 6th columns off at 1100 and 1280 px on a 125 % display.
/// V175-3V: the slot icon is 2x (up to 64 epx), so cells are 104 tall (was 80) and the wide body needs a 160 cell (was 128) to keep
/// ~75 epx beside the icon for the name, level and types.</summary>
internal sealed class BoxGridPanel : Panel
{
    public const double MaxCell = 168;
    public const double CompactBelow = 160;
    public const double CellHeight = 104;

    /// <summary>V200-19 LF3 F2 (look rule 11): a Vault party slot holds the trimmed front at the party size in its fixed
    /// <see cref="SpriteImages.PartyFrontSlot"/> (160) above its name and level: 160 + 4 + a small line (20) + 4 + a tiny line (16), the
    /// slot's 6 px padding and 1 px edge (218), in a 220 card with its 4 px margins.</summary>
    public const double PartyCellHeight = 228;

    /// <summary>LF3 F2: the least party cell: the 160 picture slot, the slot's 8 px padding and edge, and its 4 px margins (186, on the grid).</summary>
    public const double PartyMinCell = 188;

    /// <summary>LF3 F2: the widest party cell (a party of three per row at 1100 wide would otherwise stretch each card to ~230).</summary>
    public const double PartyMaxCell = 200;

    /// <summary>The height of each row (the box grids' <see cref="CellHeight"/>, or <see cref="PartyCellHeight"/> for the party).</summary>
    public double RowHeight { get; init; } = CellHeight;

    /// <summary>LF3 F2: the party grid: six cells a row where each is at least <see cref="PartyMinCell"/>, else three (two rows of three),
    /// two or one, so the party always wraps into even rows instead of shrinking its pictures under 96 epx.</summary>
    public bool Party { get; init; }

    private double _cell = MaxCell;

    private int _columns = 6;

    public int Columns { get; init; } = 6;

    protected override Size MeasureOverride(Size availableSize)
    {
        _columns = Party ? PartyColumns(availableSize.Width) : Columns;
        var cell = Party ? PartyCell(availableSize.Width, _columns) : Cell(availableSize.Width);
        var compact = cell < CompactBelow;
        if (compact != Classes.Contains("compact"))
        {
            if (compact)
            {
                Classes.Add("compact");
            }
            else
            {
                Classes.Remove("compact");
            }
        }

        var kids = Children.Where(c => c.IsVisible).ToList();
        foreach (var kid in kids)
        {
            kid.Measure(new Size(cell, RowHeight));
        }

        _cell = cell;
        var rows = (int)Math.Ceiling(kids.Count / (double)_columns);
        return new Size(cell * _columns, rows * RowHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cell = _cell;
        var i = 0;
        foreach (var kid in Children.Where(c => c.IsVisible))
        {
            kid.Arrange(new Rect(i % _columns * cell, i / _columns * RowHeight, cell, RowHeight));
            i++;
        }

        return finalSize;
    }

    /// <summary>Test-only: the columns of the last measure (the party's 6, 3, 2 or 1; a box grid's own <see cref="Columns"/>).</summary>
    internal int ColumnsShown => _columns;

    private double Cell(double width) => double.IsInfinity(width) || double.IsNaN(width) ? MaxCell : Math.Min(MaxCell, Math.Floor(width / Columns));

    private static readonly int[] PartyColumnChoices = [6, 3, 2];

    private static int PartyColumns(double width) =>
        double.IsInfinity(width) || double.IsNaN(width) ? 6 : PartyColumnChoices.FirstOrDefault(c => Math.Floor(width / c) >= PartyMinCell, 1);

    private static double PartyCell(double width, int columns) =>
        double.IsInfinity(width) || double.IsNaN(width) ? PartyMaxCell : Math.Min(PartyMaxCell, Math.Floor(width / columns));
}
