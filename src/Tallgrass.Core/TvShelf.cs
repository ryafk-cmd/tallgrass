using System.Text.RegularExpressions;

namespace Tallgrass.Core;

/// <summary>Task V17-4g1: the console pills of the TV screen (board HubTV). All shows every game; Hacks shows the ROM hacks.</summary>
public enum TvConsole
{
    All,
    GB,
    GBC,
    GBA,
    DS,
    ThreeDS,
    Hacks,
}

/// <summary>One card of the TV card row: the game, its accent and the board's size for it (the selected card is bigger).</summary>
public sealed record TvCard(LibraryEntry Entry, string Accent, string ShortName, bool Selected, int Width, int Height);

/// <summary>Task V17-4g1: what the TV screen shows, with no UI in it so a test drives it. Immutable: every move returns a new shelf.
/// Cards of the chosen console in library order; the selection is clamped, never wraps (the board's row slides, it does not loop);
/// the pills a controller cycles with the shoulders skip a console that has no game, so a press never lands on an empty row.</summary>
public sealed partial record TvShelf
{
    /// <summary>V200-17 (look rule 12, Big Picture): the desktop look at 2x in pixels at 1920x1080: 2:3 covers 304x456 (the rule's 300 px,
    /// rounded to the nearest 2:3 size on the 4 px grid the layout lint holds), 32 between. The selected card keeps the same layout size and
    /// the view scales it by <see cref="SelectedScale"/> (look rule 9: 1.08), so the row never reflows when the focus moves.</summary>
    public const int CardWidth = 304;
    public const int CardHeight = 456;
    public const int SelectedWidth = CardWidth;
    public const int SelectedHeight = CardHeight;
    public const double SelectedScale = 1.08;
    public const int Gap = 32;

    private static readonly TvConsole[] PillOrder = [TvConsole.All, TvConsole.GB, TvConsole.GBC, TvConsole.GBA, TvConsole.DS, TvConsole.ThreeDS, TvConsole.Hacks];

    private readonly IReadOnlyList<LibraryEntry> _library;

    /// <param name="addTile">V200-17 step 3: the All row ends with an "Add games" tile (<see cref="ShowsAddTile"/>) after the last game.</param>
    public TvShelf(IEnumerable<LibraryEntry> library, bool addTile = false)
    {
        ArgumentNullException.ThrowIfNull(library);
        _library = library.ToList();
        Games = _library;
        AddTile = addTile;
    }

    public bool AddTile { get; }

    /// <summary>Whether the row shown now ends with the Add games tile: the All row only.</summary>
    public bool ShowsAddTile => AddTile && Console == TvConsole.All;

    /// <summary>The Add games tile is focused (its place is just after the last game).</summary>
    public bool OnAddTile => ShowsAddTile && ClampedIndex == Games.Count;

    public TvConsole Console { get; private init; } = TvConsole.All;

    /// <summary>The selected game's place in <see cref="Games"/>.</summary>
    public int Index { get; private init; }

    /// <summary>The games the current pill shows.</summary>
    public IReadOnlyList<LibraryEntry> Games { get; private init; }

    /// <summary>The selected game, or null when the pill has none (an empty library).</summary>
    public LibraryEntry? Selected => ClampedIndex < Games.Count ? Games[ClampedIndex] : null;

    /// <summary>The pills to draw: All always, then each console that has a game in the library, in the board's order.</summary>
    public IReadOnlyList<TvConsole> Pills => PillOrder.Where(p => p == TvConsole.All || Matching(_library, p).Count > 0).ToList();

    /// <summary>The cards in order with the selected one flagged and enlarged.</summary>
    public IReadOnlyList<TvCard> Cards => Games.Select((g, i) =>
    {
        var on = i == ClampedIndex;
        return new TvCard(g, GameAccent.For(g.Title), ShortName(g.Title), on, on ? SelectedWidth : CardWidth, on ? SelectedHeight : CardHeight);
    }).ToList();

    /// <summary>How far the card row is slid to the left so the selected card sits at the row's start: the board moves it one
    /// small card plus one gap per step.</summary>
    public int RowOffset => ClampedIndex * (CardWidth + Gap);

    /// <summary>The places in the row: the games, and the Add games tile when it shows.</summary>
    private int Slots => Games.Count + (ShowsAddTile ? 1 : 0);

    private int ClampedIndex => Slots == 0 ? 0 : Math.Clamp(Index, 0, Slots - 1);

    /// <summary>Moves the selection by <paramref name="by"/> cards and stops at either end.</summary>
    public TvShelf Move(int by) => this with { Index = Slots == 0 ? 0 : Math.Clamp(ClampedIndex + by, 0, Slots - 1) };

    /// <summary>Picks a card by place (a click or a test); out of range is clamped.</summary>
    public TvShelf Select(int index) => Move(index - ClampedIndex);

    /// <summary>Shows one console's games and starts at the first card. A console with no game falls back to All.</summary>
    public TvShelf WithConsole(TvConsole console)
    {
        var games = Matching(_library, console);
        if (games.Count == 0 && console != TvConsole.All)
        {
            return WithConsole(TvConsole.All);
        }

        return this with { Console = console, Games = games, Index = 0 };
    }

    /// <summary>V200-17 step 2: back from a game on the same row and cover. The cover is found by its library file (the list may have
    /// changed while the game ran), else the old place is kept, clamped.</summary>
    public TvShelf Restore(TvConsole console, int index, string? libraryFileName)
    {
        var shelf = WithConsole(console);
        var found = libraryFileName is null ? -1 : shelf.Games.ToList().FindIndex(g => g.LibraryFileName == libraryFileName);
        return shelf.Select(found >= 0 ? found : index);
    }

    /// <summary>The next pill that has games, wrapping from the last back to All.</summary>
    public TvShelf NextConsole() => StepConsole(1);

    public TvShelf PreviousConsole() => StepConsole(-1);

    /// <summary>The text on a pill: "All", "GB", "GBC", "GBA", "DS", "3DS", "Hacks".</summary>
    public static string PillLabel(TvConsole console) => console switch
    {
        TvConsole.ThreeDS => "3DS",
        _ => console.ToString(),
    };

    /// <summary>What a screen reader says for a pill ("Game Boy Color" for "GBC").</summary>
    public static string PillSpokenName(TvConsole console) => console switch
    {
        TvConsole.All => "All games",
        TvConsole.GB => "Game Boy games",
        TvConsole.GBC => "Game Boy Color games",
        TvConsole.GBA => "Game Boy Advance games",
        TvConsole.DS => "Nintendo DS games",
        TvConsole.ThreeDS => "Nintendo 3DS games",
        TvConsole.Hacks => "ROM hacks",
        _ => console.ToString(),
    };

    /// <summary>The name under a small card: "Pokémon Crystal Version (Rev 1)" shows as "Crystal".</summary>
    public static string ShortName(string title)
    {
        var name = title.Trim();
        name = DropTrailingBrackets(name);
        name = VersionNumberTail().Replace(name, "").Trim();
        if (name.StartsWith("Pokémon ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Pokemon ", StringComparison.OrdinalIgnoreCase))
        {
            name = name[8..].Trim();
        }

        if (name.EndsWith(" Version", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^8].Trim();
        }

        return name.Length == 0 ? title.Trim() : name;
    }

    private TvShelf StepConsole(int by)
    {
        var pills = Pills;
        var at = Math.Max(0, pills.ToList().IndexOf(Console));
        return WithConsole(pills[(at + by + pills.Count) % pills.Count]);
    }

    public static IReadOnlyList<LibraryEntry> Matching(IReadOnlyList<LibraryEntry> library, TvConsole console) => console switch
    {
        TvConsole.All => library,
        TvConsole.Hacks => library.Where(e => e.IsHack).ToList(),
        TvConsole.GB => library.Where(e => e.System == GameSystem.GameBoy).ToList(),
        TvConsole.GBC => library.Where(e => e.System == GameSystem.GameBoyColor).ToList(),
        TvConsole.GBA => library.Where(e => e.System == GameSystem.GameBoyAdvance).ToList(),
        TvConsole.DS => library.Where(e => e.System == GameSystem.NintendoDS).ToList(),
        TvConsole.ThreeDS => library.Where(e => e.System == GameSystem.Nintendo3DS).ToList(),
        _ => library,
    };

    /// <summary>Removes "(Rev 1)", "(4.1.1 (Expanded Bag))" and the like from the end (brackets may nest), but never the whole name.</summary>
    private static string DropTrailingBrackets(string name)
    {
        var text = name.TrimEnd();
        while (text.EndsWith(')'))
        {
            var depth = 0;
            var open = -1;
            for (var i = text.Length - 1; i >= 0 && open < 0; i--)
            {
                depth += text[i] == ')' ? 1 : text[i] == '(' ? -1 : 0;
                open = depth == 0 ? i : -1;
            }

            if (open <= 0)
            {
                break;
            }

            text = text[..open].TrimEnd();
        }

        return text.Length == 0 ? name : text;
    }

    [GeneratedRegex(@"\s+v?\d+(\.\d+)+[a-z]?$", RegexOptions.IgnoreCase)]
    private static partial Regex VersionNumberTail();
}
