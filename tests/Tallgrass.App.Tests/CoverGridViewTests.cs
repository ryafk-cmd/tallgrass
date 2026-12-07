using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.TvViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-6c3a: the library cover grid alone, on hand-built rows. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class CoverGridViewTests : HeadlessTestBase
{
    private static CoverGridView NewCoverGrid() => new(Path.Combine(Path.GetTempPath(), "tallgrass-no-library"));

    [Fact]
    public async Task TheCoverGridShowsPillsForTheConsolesPresentAndOneCardPerGame()
    {
        await Session.Dispatch(() =>
        {
            var grid = NewCoverGrid();
            grid.SetGames(TvLibrary);

            Assert.Equal(["All", "GBA", "DS"], grid.PillLabels);
            Assert.Equal("All", grid.CheckedPill);
            Assert.Equal(3, grid.CardViews.Count);
            Assert.Equal("LibraryCard0", grid.CardViews[0].Name);

            grid.ChoosePill(TvConsole.DS);
            Assert.Equal("DS", grid.CheckedPill);
            Assert.Equal(["Pokémon Platinum Version"], grid.CardTitles);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheCoverGridSortsByTitleAndConsoleAndPicksThenPlaysOnASecondClick()
    {
        await Session.Dispatch(() =>
        {
            var picked = new List<string?>();
            var played = new List<string>();
            var grid = NewCoverGrid();
            grid.Selected += e => picked.Add(e?.Title);
            grid.Activated += e => played.Add(e.Title);
            grid.SetGames(TvLibrary);

            grid.ChooseSort(LibrarySort.Title);
            Assert.Equal(LibrarySort.Title, grid.Sort);
            Assert.Equal(["Pokémon Emerald Version", "Pokémon FireRed Version", "Pokémon Platinum Version"], grid.CardTitles);

            grid.Click(1);
            Assert.Equal(["Pokémon FireRed Version"], picked);
            Assert.Contains("sel", grid.CardViews[1].Classes);
            Assert.Empty(played);
            grid.Click(1);
            Assert.Equal(["Pokémon FireRed Version"], played);

            grid.ChoosePill(TvConsole.DS);
            Assert.Null(grid.SelectedEntry);
            Assert.Equal(["Pokémon FireRed Version", null], picked);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
