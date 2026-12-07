using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V143-2a: TM, HM and tutor compatibility read from PKHeX.Core's learn sources. Expected values were re-read from PKHeX 26.8.26
/// with a probe on 15 Oct 2026 (S659), not from memory.</summary>
public class TeachableMovesTests
{
    private const int Bulbasaur = 1;
    private const int Venusaur = 3;
    private const int Charizard = 6;
    private const int Pikachu = 25;
    private const int Mudkip = 258;

    [Fact]
    public void EmeraldBulbasaurHasSolarBeamCutAndTutorsButNotSurf()
    {
        var set = TeachableMoves.For(3, Bulbasaur);

        Assert.NotNull(set);
        Assert.Equal("Emerald", set.Game);
        Assert.Contains(new MachineMove("TM22", (int)Move.SolarBeam, "Solar Beam"), set.Machines);
        Assert.Contains(set.Machines, m => m is { Label: "HM01", Move: "Cut" });
        Assert.Contains(set.Machines, m => m is { Label: "HM06", Move: "Rock Smash" });
        Assert.DoesNotContain(set.Machines, m => m.Move == "Surf");
        Assert.Contains("Swords Dance", set.Tutors);
        Assert.Contains("Body Slam", set.Tutors);
        Assert.Equal(set.Tutors.Order(StringComparer.Ordinal), set.Tutors);
    }

    [Fact]
    public void RedBluePikachuHasThunderboltAndFlashAndNoTutors()
    {
        var set = TeachableMoves.For(1, Pikachu)!;

        Assert.Contains(set.Machines, m => m is { Label: "TM24", Move: "Thunderbolt" });
        Assert.Contains(set.Machines, m => m is { Label: "HM05", Move: "Flash" });
        Assert.DoesNotContain(set.Machines, m => m.Move == "Surf");
        Assert.Empty(set.Tutors);
    }

    [Fact]
    public void CrystalPikachuTutorIsThunderboltOnly()
    {
        var set = TeachableMoves.For(2, Pikachu)!;

        Assert.Equal(["Thunderbolt"], set.Tutors);
        Assert.Contains(set.Machines, m => m is { Label: "HM05", Move: "Flash" });
    }

    [Fact]
    public void HeartGoldTutorsIncludeBlastBurnAndHeadbutt()
    {
        Assert.Contains("Blast Burn", TeachableMoves.For(4, Charizard)!.Tutors);
        var pikachu = TeachableMoves.For(4, Pikachu)!.Tutors;
        Assert.Contains("Thunder Punch", pikachu);
        Assert.Contains("Headbutt", pikachu);
    }

    [Fact]
    public void LaterGenerationsReadTypeAndMoveTutors()
    {
        Assert.Contains("Covet", TeachableMoves.For(5, Pikachu)!.Tutors);
        var venusaur = TeachableMoves.For(6, Venusaur)!.Tutors;
        Assert.Contains("Frenzy Plant", venusaur);
        Assert.Contains("Grass Pledge", venusaur);
        Assert.Contains("Volt Tackle", TeachableMoves.For(7, Pikachu)!.Tutors);
    }

    [Fact]
    public void UltraSunHasNoHiddenMachines()
    {
        var set = TeachableMoves.For(7, Pikachu)!;

        Assert.Contains(set.Machines, m => m is { Label: "TM24", Move: "Thunderbolt" });
        Assert.DoesNotContain(set.Machines, m => m.Label.StartsWith("HM", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(3, (int)Move.Surf, "HM03")]
    [InlineData(4, (int)Move.RockSmash, "HM06")]
    [InlineData(5, (int)Move.RockSmash, "TM94")]
    [InlineData(6, (int)Move.Dive, "HM07")]
    [InlineData(7, (int)Move.Thunderbolt, "TM24")]
    [InlineData(7, (int)Move.Tackle, null)]
    [InlineData(0, (int)Move.Surf, null)]
    public void MachineLabelNumbersTmsThenHms(int generation, int move, string? label) =>
        Assert.Equal(label, TeachableMoves.MachineLabel(generation, move));

    [Fact]
    public void CanLearnAnswersPerSpecies()
    {
        Assert.True(TeachableMoves.CanLearn(3, Mudkip, (int)Move.Surf));
        Assert.False(TeachableMoves.CanLearn(3, Bulbasaur, (int)Move.Surf));
        Assert.True(TeachableMoves.CanLearn(4, Charizard, (int)Move.BlastBurn));
        Assert.False(TeachableMoves.CanLearn(3, 0, (int)Move.Surf));
    }

    private static TeamPoolMon Held(int species, string extension, string where) =>
        new($"{where}|{species}", new DexHolding(species, false, true, where, 10, Spot: "Party 1", Extension: extension));

    [Fact]
    public void WhoCanLearnChecksEachPokemonInItsOwnGeneration()
    {
        const int Squirtle = 7;
        const int Charmander = 4;
        TeamPoolMon[] pool =
        [
            Held(Squirtle, "pk1", "POKEMON BLUE"),
            Held(Charmander, "pk1", "POKEMON RED"),
            Held(Mudkip, "pk3", "POKEMON EMER"),
            Held(Pikachu, "pb7", "LETS GO"), // Let's Go format: outside the Gen 1-7 tables
        ];

        var surf = TeachableMoves.WhoCanLearn(pool, "  surf ");

        Assert.NotNull(surf);
        Assert.Equal("Surf", surf.Move);
        Assert.Equal([Squirtle, Mudkip], surf.Learners.Select(m => m.Species));
        Assert.Equal(["HM03 in Red/Blue", "HM03 in Emerald"], surf.Machines);
        Assert.Equal(1, surf.Skipped);
        Assert.Null(TeachableMoves.WhoCanLearn(pool, "Sur"));
        Assert.Empty(TeachableMoves.WhoCanLearn([], "Surf")!.Learners);
    }

    [Fact]
    public void MoveNamesMatchExactlyOrSuggestByPrefix()
    {
        Assert.Equal((int)Move.Thunderbolt, TeachableMoves.FindMove("THUNDERBOLT"));
        Assert.Equal(0, TeachableMoves.FindMove("Thunderbol"));
        Assert.Equal(0, TeachableMoves.FindMove(" "));
        Assert.Contains("Surf", TeachableMoves.MovesStartingWith("su", 50));
        Assert.Equal(3, TeachableMoves.MovesStartingWith("s", 3).Count);
        Assert.Empty(TeachableMoves.MovesStartingWith("", 3));
    }

    [Fact]
    public void SpeciesOutsideTheGenerationHasNoSet()
    {
        Assert.Null(TeachableMoves.For(1, 152));
        Assert.Null(TeachableMoves.For(8, Pikachu));
    }
}
