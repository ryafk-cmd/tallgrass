using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-4g1: the TV screen's shelf model (console pills, selection, card sizes).</summary>
public sealed class TvShelfTests
{
    private static LibraryEntry Game(GameSystem system, string title, bool hack = false) =>
        new(system, title, "CODE", "USA", 3, title + ".rom", "00", DateTimeOffset.UnixEpoch, title + ".rom", hack);

    private static TvShelf Shelf() => new(
    [
        Game(GameSystem.GameBoyAdvance, "Pokémon Emerald Version"),
        Game(GameSystem.GameBoyAdvance, "Pokémon FireRed Version"),
        Game(GameSystem.NintendoDS, "Pokémon Platinum Version"),
        Game(GameSystem.GameBoy, "Pokémon Red Version"),
        Game(GameSystem.GameBoyAdvance, "Radical Red", hack: true),
    ]);

    [Fact]
    public void PillsListAllThenOnlyConsolesWithGames()
    {
        Assert.Equal([TvConsole.All, TvConsole.GB, TvConsole.GBA, TvConsole.DS, TvConsole.Hacks], Shelf().Pills);
    }

    [Fact]
    public void SelectionStopsAtBothEndsAndNeverWraps()
    {
        var shelf = Shelf();
        Assert.Equal("Pokémon Emerald Version", shelf.Move(-1).Selected!.Title);
        Assert.Equal("Radical Red", shelf.Move(99).Selected!.Title);
        Assert.Equal("Pokémon Platinum Version", shelf.Move(1).Move(1).Selected!.Title);
        Assert.Equal("Pokémon Red Version", shelf.Select(3).Selected!.Title);
    }

    [Fact]
    public void SelectedCardKeepsTheTileSizeAndTheRowSlidesOneCardAndGapPerStep()
    {
        var shelf = Shelf().Move(2);
        var cards = shelf.Cards;
        Assert.Equal(5, cards.Count);
        Assert.Equal([false, false, true, false, false], cards.Select(c => c.Selected));
        // V200-17 (look rule 12): 2:3 covers about 300 px wide at 1920x1080 (304x456: on the 4 px grid), 32 apart; the focused one grows 1.08 (rule 9).
        Assert.Equal((304, 456), (cards[2].Width, cards[2].Height));
        Assert.Equal((304, 456), (cards[0].Width, cards[0].Height));
        Assert.Equal(cards[0].Width * 3, cards[0].Height * 2);
        Assert.Equal(0, cards[0].Width % 4 + cards[0].Height % 4);
        Assert.Equal(1.08, TvShelf.SelectedScale);
        Assert.Equal(2 * (304 + 32), shelf.RowOffset);
        Assert.Equal(GameAccent.For("Pokémon Platinum Version"), cards[2].Accent);
    }

    [Fact]
    public void ConsolePillFiltersAndRestartsAtTheFirstCard()
    {
        var gba = Shelf().Move(3).WithConsole(TvConsole.GBA);
        Assert.Equal(TvConsole.GBA, gba.Console);
        Assert.Equal(3, gba.Games.Count);
        Assert.Equal(0, gba.Index);
        Assert.Equal("Pokémon Emerald Version", gba.Selected!.Title);
        Assert.Equal(["Radical Red"], Shelf().WithConsole(TvConsole.Hacks).Games.Select(g => g.Title));
    }

    [Fact]
    public void NextAndPreviousConsoleSkipEmptyConsolesAndWrap()
    {
        var shelf = Shelf();
        Assert.Equal(TvConsole.GB, shelf.NextConsole().Console);
        Assert.Equal(TvConsole.GBA, shelf.NextConsole().NextConsole().Console);
        Assert.Equal(TvConsole.Hacks, shelf.PreviousConsole().Console);
        Assert.Equal(TvConsole.All, shelf.PreviousConsole().NextConsole().Console);
    }

    [Fact]
    public void ConsoleWithNoGamesFallsBackToAll()
    {
        var shelf = Shelf().WithConsole(TvConsole.ThreeDS);
        Assert.Equal(TvConsole.All, shelf.Console);
        Assert.Equal(5, shelf.Games.Count);
    }

    [Fact]
    public void EmptyLibraryHasNoSelectionAndDoesNotThrow()
    {
        var shelf = new TvShelf([]);
        Assert.Null(shelf.Selected);
        Assert.Empty(shelf.Cards);
        Assert.Equal(0, shelf.Move(1).Index);
        Assert.Equal(TvConsole.All, shelf.NextConsole().Console);
        Assert.Equal(0, shelf.RowOffset);
    }

    [Theory]
    [InlineData("Pokémon Crystal Version (Rev 1)", "Crystal")]
    [InlineData("Pokémon Black 2", "Black 2")]
    [InlineData("POKEMON RED", "RED")]
    [InlineData("Pokémon X", "X")]
    [InlineData("Radical Red", "Radical Red")]
    [InlineData("Odyssey (4.1.1 (Expanded Bag))", "Odyssey")]
    [InlineData("R.O.W.E. (unknown (as supplied))", "R.O.W.E.")]
    [InlineData("Pokémon Ambrosia 2.9.0", "Ambrosia")]
    [InlineData("Crystal Legacy v1.3", "Crystal Legacy")]
    [InlineData("(Unnamed)", "(Unnamed)")]
    public void ShortNameDropsPrefixVersionAndRevision(string title, string expected)
    {
        Assert.Equal(expected, TvShelf.ShortName(title));
    }

    /// <summary>V200-17 step 2: back from a game on the same row and cover, found by its file even when the list changed meanwhile.</summary>
    [Fact]
    public void RestoreFindsTheSameRowAndCoverByItsFile()
    {
        var left = Shelf().WithConsole(TvConsole.GBA).Move(1);
        var back = Shelf().Restore(left.Console, left.Index, left.Selected!.LibraryFileName);
        Assert.Equal(TvConsole.GBA, back.Console);
        Assert.Equal("Pokémon FireRed Version", back.Selected!.Title);

        var grown = new TvShelf([Game(GameSystem.GameBoyAdvance, "Pokémon Sapphire Version"), .. Shelf().WithConsole(TvConsole.All).Games]);
        Assert.Equal("Pokémon FireRed Version", grown.Restore(TvConsole.GBA, 1, "Pokémon FireRed Version.rom").Selected!.Title);
        Assert.Equal("Pokémon Emerald Version", grown.Restore(TvConsole.GBA, 1, "gone.rom").Selected!.Title); // gone: the old place
        Assert.Equal(TvConsole.All, Shelf().Restore(TvConsole.ThreeDS, 9, null).Console); // an emptied row falls back to All, clamped
    }

    [Theory]
    [InlineData(TvConsole.All, "All")]
    [InlineData(TvConsole.ThreeDS, "3DS")]
    [InlineData(TvConsole.Hacks, "Hacks")]
    public void PillLabelsMatchTheBoard(TvConsole console, string label)
    {
        Assert.Equal(label, TvShelf.PillLabel(console));
    }

    [Fact]
    public void EveryPillHasAScreenReaderNameLongerThanItsLabel()
    {
        foreach (var console in Enum.GetValues<TvConsole>())
        {
            Assert.True(TvShelf.PillSpokenName(console).Length > TvShelf.PillLabel(console).Length, console.ToString());
        }
    }
}
