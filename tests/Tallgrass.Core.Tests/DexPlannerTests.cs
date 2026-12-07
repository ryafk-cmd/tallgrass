using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V121-3: the Dex planner Core. Known cases are checked against PKHeX's encounter data: Growlithe is a FireRed exclusive,
/// Machamp a trade evolution, Groudon a Gen 3 species Platinum lacks (Pal Park), Chingling a Gen 4 species Black lacks (Poke Transfer).</summary>
public class DexPlannerTests
{
    private static readonly LivingDexInput Nothing = new([], []);

    private static DexPlannerGame G(string title, GameVersion v) => new(title, v);

    private static DexSupply Of(DexPlan plan, int species) => plan.Supplies.Single(s => s.Species == species);

    [Fact]
    public void ASupersededPlanStopsWhenANewerRequestReplacesIt()
    {
        Assert.Throws<OperationCanceledException>(() => DexPlanner.Plan(Nothing, [G("FireRed", GameVersion.FR)], superseded: () => true));
    }

    [Fact]
    public void TicketIslandPokemonAreNotCountedAsSomethingTheCartridgeGives()
    {
        var plan = DexPlanner.Plan(Nothing, [G("FireRed", GameVersion.FR), G("Emerald", GameVersion.E)]);
        foreach (var species in new[] { 151, 249, 250, 386 })
        {
            Assert.Empty(Of(plan, species).Games);
        }

        Assert.Equal(["FireRed"], Of(plan, 150).Games);
    }

    [Fact]
    public void VersionExclusiveNamesOnlyTheVersionThatHasIt()
    {
        var plan = DexPlanner.Plan(Nothing, [G("FireRed", GameVersion.FR), G("LeafGreen", GameVersion.LG)], revealHow: true);
        var growlithe = Of(plan, 58);
        Assert.Equal(["FireRed"], growlithe.Games);
        Assert.Equal(DexReason.VersionExclusive, growlithe.Reason);
    }

    [Fact]
    public void TradeEvolutionNeedsTheEarlierFormsGameAndATrade()
    {
        var plan = DexPlanner.Plan(Nothing, [G("FireRed", GameVersion.FR)], revealHow: true);
        var machamp = Of(plan, 68);
        Assert.Equal(["FireRed"], machamp.Games);
        Assert.Equal(DexReason.TradeEvolution, machamp.Reason);
        Assert.True(machamp.NeedsTrade);
        Assert.False(Of(plan, 58).NeedsTrade);
    }

    [Fact]
    public void AGen3SpeciesNoGen4GameHasGoesThroughPalPark()
    {
        var plan = DexPlanner.Plan(Nothing, [G("Emerald", GameVersion.E), G("Platinum", GameVersion.Pt)], revealHow: true);
        var groudon = Of(plan, 383);
        Assert.Equal(["Emerald"], groudon.Games);
        Assert.Equal(DexReason.PalPark, groudon.Reason);
    }

    [Fact]
    public void ALibraryWithGen3AndGen5ButNoGen4GameIsNotOfferedPalPark()
    {
        var plan = DexPlanner.Plan(Nothing, [G("Emerald", GameVersion.E), G("Black", GameVersion.B)], revealHow: true);
        Assert.NotEqual(DexReason.PalPark, Of(plan, 383).Reason);
    }

    [Fact]
    public void AGen4SpeciesNoGen5GameHasGoesThroughPokeTransfer()
    {
        var plan = DexPlanner.Plan(Nothing, [G("Platinum", GameVersion.Pt), G("Black", GameVersion.B)], revealHow: true);
        var chingling = Of(plan, 433);
        Assert.Equal(["Platinum"], chingling.Games);
        Assert.Equal(DexReason.PokeTransfer, chingling.Reason);
    }

    [Fact]
    public void ABlackWhiteDreamWorldOnlySpeciesIsNotCalledANativeGen5Pokemon()
    {
        var alone = DexPlanner.Plan(Nothing, [G("White", GameVersion.W)], revealHow: true);
        Assert.Empty(Of(alone, 1).Games);

        var withKanto = DexPlanner.Plan(Nothing, [G("FireRed", GameVersion.FR), G("White", GameVersion.W)], revealHow: true);
        var bulbasaur = Of(withKanto, 1);
        Assert.Equal(["FireRed"], bulbasaur.Games);
        Assert.NotEqual(DexReason.PalPark, bulbasaur.Reason); // no Gen 4 game in this library, so no route (review v1.21 #4)
        Assert.NotEqual(DexReason.VersionExclusive, bulbasaur.Reason);
    }

    [Fact]
    public void ReasonsAndElsewhereStayHiddenUntilAsked()
    {
        var games = new[] { G("FireRed", GameVersion.FR) };
        var hidden = DexPlanner.Plan(Nothing, games);
        var shown = DexPlanner.Plan(Nothing, games, revealHow: true);
        Assert.All(hidden.Supplies, s => Assert.Equal(DexReason.Hidden, s.Reason));
        Assert.All(hidden.Supplies, s => Assert.Empty(s.Elsewhere));
        Assert.Equal(shown.Counts, hidden.Counts);
        Assert.Equal(shown.Supplies.Select(s => s.Games), hidden.Supplies.Select(s => s.Games));
    }

    [Fact]
    public void ASpeciesNoLibraryGameHasListsTheGamesThatWould()
    {
        var plan = DexPlanner.Plan(Nothing, [G("Red", GameVersion.RD)], revealHow: true);
        var chikorita = Of(plan, 152);
        Assert.Empty(chikorita.Games);
        Assert.Equal(DexReason.None, chikorita.Reason);
        Assert.Contains("Crystal", chikorita.Elsewhere);
        Assert.Equal(plan.Counts.Missing, plan.Counts.CanSupply + plan.Counts.NeedTrade + plan.Counts.NoGame);
    }

    [Fact]
    public void EmptyLibraryMeansNoGameCanSupplyAnything()
    {
        var plan = DexPlanner.Plan(Nothing, []);
        Assert.Equal(new DexPlanCounts(649, 0, 0, 649), plan.Counts);
        Assert.Empty(plan.Groups);
    }

    [Fact]
    public void OwnedSpeciesAreNotPlannedAndEveryPlannedOneGoesToOneGame()
    {
        var held = new LivingDexInput([new DexHolding(25, false, true, "Vault")], []);
        var plan = DexPlanner.Plan(held, [G("Yellow", GameVersion.YW), G("Red", GameVersion.RD)], LivingDex.Scopes[0]);
        Assert.DoesNotContain(plan.Supplies, s => s.Species == 25);
        Assert.Equal(150, plan.Counts.Missing);
        var grouped = plan.Groups.SelectMany(g => g.Species).ToList();
        Assert.Equal(grouped.Count, grouped.Distinct().Count());
        Assert.Equal(plan.Counts.CanSupply + plan.Counts.NeedTrade, grouped.Count);
    }

    [Fact]
    public void LibraryEntriesMapToOfficialVersionsAndHacksAreLeftOut()
    {
        LibraryEntry E(GameSystem sys, string title, string code, bool hack = false) =>
            new(sys, title, code, "USA", 3, title + ".gba", "x", DateTimeOffset.UnixEpoch, title, hack);
        var games = DexPlanner.Games(
        [
            E(GameSystem.GameBoyAdvance, "Pokemon FireRed", "BPRE"), E(GameSystem.GameBoyAdvance, "Pokemon Emerald hack", "BPEE", hack: true),
            E(GameSystem.NintendoDS, "Pokemon Black 2", "IREO"), E(GameSystem.GameBoy, "POKEMON BLUE", ""), E(GameSystem.Nintendo3DS, "Pokemon X", "EKJA"),
        ]);
        Assert.Equal(["POKEMON BLUE:GN", "Pokemon Black 2:B2", "Pokemon FireRed:FR"], games.Select(g => g.Title + ":" + g.Version).OrderBy(t => t, StringComparer.Ordinal).ToArray());
    }
}
