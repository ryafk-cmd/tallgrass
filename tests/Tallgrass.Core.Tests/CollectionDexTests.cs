using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-4e1: the Collection page's read model (filters, boxes of 30, detail lines) over a hand-built Living Dex input.</summary>
public class CollectionDexTests
{
    private static readonly int[] Boundaries = [1, 151, 152, 251, 252, 386, 387, 493, 494, 649];

    private static readonly int[] Generations = [1, 1, 2, 2, 3, 3, 4, 4, 5, 5];

    private static DexHolding H(int species, string where = "RED", bool shiny = false, int level = 10, string spot = "Box 1, slot 1") =>
        new(species, shiny, true, where, level, null, "ASH", spot);

    private static LivingDexInput Input(IEnumerable<DexHolding> holdings, params (string Where, int Max, int[] Caught)[] saves) =>
        new([.. holdings], [.. saves.Select(s => new DexCaught(s.Where, s.Caught.ToHashSet(), s.Max))]);

    private static CollectionFilter Filter(int[]? gens = null, string? save = null, bool shiny = false, bool missing = false) =>
        new((gens ?? []).ToHashSet(), save, shiny, missing);

    [Fact]
    public void NoFilterListsTheWholeNationalDexInBoxesOf30()
    {
        var view = CollectionDex.Build(Input([H(25)], ("RED", 151, [25])), CollectionFilter.None);

        Assert.Equal(649, view.Total);
        Assert.Equal(1, view.Caught);
        Assert.Equal(649, view.List.Count);
        Assert.Equal(22, view.PageCount); // 649 / 30 rounded up
        var first = view.Page(0);
        Assert.Equal(("Box 1", "#001 to #030", "1 of 22"), (first.Name, first.Range, first.Of));
        Assert.Equal(30, first.Entries.Count);
        var last = view.Page(99);
        Assert.Equal(("Box 22", "#631 to #649"), (last.Name, last.Range));
        Assert.Equal(19, last.Entries.Count);
    }

    [Fact]
    public void GenerationFilterKeepsOnlyThoseSpecies()
    {
        var view = CollectionDex.Build(Input([H(25), H(152)], ("RED", 251, [])), Filter(gens: [2, 3]));

        Assert.Equal(100 + 135, view.Total);
        Assert.Equal(1, view.Caught); // only the Chikorita; the Pikachu is Gen 1
        Assert.Equal(152, view.List[0].Species);
        Assert.All(view.List, e => Assert.InRange(e.Generation, 2, 3));
    }

    [Fact]
    public void AllFiveGenerationsPickedIsNotAFilter()
    {
        Assert.False(Filter(gens: [1, 2, 3, 4, 5]).Active);
        Assert.False(CollectionFilter.None.Active);
        Assert.True(Filter(gens: [1]).Active);
        Assert.True(Filter(save: "RED").Active);
        Assert.True(Filter(shiny: true).Active);
        Assert.True(Filter(missing: true).Active);
    }

    [Fact]
    public void OneSaveOnlyCountsItsOwnPokemonAndSpeciesRange()
    {
        var input = Input([H(25, "RED"), H(25, "EMERALD"), H(252, "EMERALD")], ("RED", 151, [25, 19]), ("EMERALD", 386, [25, 252]));

        var red = CollectionDex.Build(input, Filter(save: "RED"));
        Assert.Equal(151, red.Total);
        Assert.Equal(1, red.Caught);
        Assert.Equal(DexState.CaughtGone, red.List.Single(e => e.Species == 19).State);

        var emerald = CollectionDex.Build(input, Filter(save: "EMERALD"));
        Assert.Equal(386, emerald.Total);
        Assert.Equal(2, emerald.Caught);
    }

    [Fact]
    public void ShinyOnlyAndMissingOnlyFilterTheListButNotTheScopeCount()
    {
        var input = Input([H(25, shiny: true), H(4)], ("RED", 151, [25, 4, 19]));

        var shiny = CollectionDex.Build(input, Filter(shiny: true));
        Assert.Equal([25], shiny.List.Select(e => e.Species));
        Assert.Equal(649, shiny.Total);
        Assert.Equal(2, shiny.Caught);
        Assert.Single(shiny.Page(0).Entries);

        var missing = CollectionDex.Build(input, Filter(missing: true));
        Assert.Equal(647, missing.List.Count);
        Assert.DoesNotContain(missing.List, e => e.Species is 25 or 4);
        Assert.Contains(missing.List, e => e.Species == 19 && e.State == DexState.CaughtGone);
    }

    [Fact]
    public void NothingMatchingLeavesOneEmptyBox()
    {
        var view = CollectionDex.Build(Input([H(25)], ("RED", 151, [25])), Filter(shiny: true));

        Assert.Empty(view.List);
        var page = view.Page(0);
        Assert.Equal(("Box 1", "Empty", "1 of 1"), (page.Name, page.Range, page.Of));
    }

    [Fact]
    public void HoldingsListShinyFirstThenHighestLevelAndOthersNamesTheOtherGames()
    {
        var input = Input(
            [H(25, "RED", level: 30), H(25, "EMERALD", shiny: true, level: 5), H(25, "Vault", level: 50), H(25, "RED", level: 8)],
            ("RED", 151, [25]), ("EMERALD", 386, [25]));

        var pikachu = CollectionDex.Build(input, CollectionFilter.None).List[24];

        Assert.Equal(25, pikachu.Species);
        Assert.Equal(["EMERALD", "Vault", "RED", "RED"], pikachu.Holdings.Select(h => h.Where));
        Assert.True(pikachu.Shiny);
        Assert.Equal("Also in Vault, RED", pikachu.Others);
        var single = CollectionDex.Build(Input([H(4)], ("RED", 151, [4])), CollectionFilter.None).List[3];
        Assert.Equal("", single.Others);
        Assert.Equal("", CollectionDex.Build(input, CollectionFilter.None).List[0].Others);
    }

    [Fact]
    public void SpeciesCarryNamesNumbersAndModernTypes()
    {
        var list = CollectionDex.Build(Input([], ("RED", 151, [])), CollectionFilter.None).List;

        Assert.Equal(("Charizard", "006", 1), (list[5].Name, list[5].Number, list[5].Generation));
        Assert.Equal(["Fire", "Flying"], list[5].Types);
        Assert.Equal(["Normal"], list[18].Types); // Rattata
        Assert.Equal(["Normal"], CollectionDex.TypesOf(35)); // Clefairy: Fairy only exists from Gen 6
    }

    [Fact]
    public void GenerationBoundaries()
    {
        Assert.Equal(Generations, Boundaries.Select(CollectionDex.GenerationOf));
    }

    [Fact]
    public void SavesListsEveryReadGameOnce()
    {
        var input = Input([], ("RED", 151, []), ("emerald", 386, []), ("RED", 151, []));

        Assert.Equal(["emerald", "RED"], CollectionDex.Saves(input));
    }
}
