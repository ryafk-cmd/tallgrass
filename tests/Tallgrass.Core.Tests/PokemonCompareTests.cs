using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V145-3a: two Pokemon side by side. Same values are not marked, different ones are; a field the generation lacks
/// reads "Not in Gen N" and is never marked; moves in another order are not a difference; ribbons list the union.</summary>
public sealed class PokemonCompareTests
{
    [Fact]
    public void TwoCopiesOfOnePokemonHaveNoDifferences()
    {
        var result = PokemonCompare.Compare(Pk3(), Pk3());

        Assert.Equal(0, result.Differences);
        Assert.Equal("Charmander", result.LeftName);
        Assert.Equal(["Pokemon", "IVs", "EVs", "Moves", "Ribbons"], result.Groups.Select(g => g.Key));
        Assert.Equal("Adamant", Get(result, "Nature").Left);
        Assert.Equal("Scratch", Get(result, "Move 1").Left);
        Assert.Equal("MAY", Get(result, "Original trainer").Left);
        Assert.Equal("12345", Get(result, "Trainer ID").Left);
    }

    [Fact]
    public void DifferentIvsEvsNatureAndLevelAreMarked()
    {
        var right = Pk3();
        right.IV_SPE = 3;
        right.EV_ATK = 252;
        right.PID = 10; // Gen 3 nature is PID % 25: Timid
        right.CurrentLevel = 30;

        var result = PokemonCompare.Compare(Pk3(), right);

        var speed = result.Rows.Single(r => r.Group == PokemonCompare.Ivs && r.Label == "Speed");
        Assert.True(speed.Differs);
        Assert.Equal(("0", "3"), (speed.Left, speed.Right));
        Assert.True(result.Rows.Single(r => r.Group == PokemonCompare.Evs && r.Label == "Attack").Differs);
        Assert.False(result.Rows.Single(r => r.Group == PokemonCompare.Ivs && r.Label == "HP").Differs);
        Assert.Equal(("Adamant", "Timid"), (Get(result, "Nature").Left, Get(result, "Nature").Right));
        Assert.True(Get(result, "Level").Differs);
        Assert.True(Get(result, "Hidden Power").Differs); // its type follows the IVs
        Assert.Equal(5, result.Differences);
    }

    [Fact]
    public void TheSameMovesInAnotherOrderAreNotADifferenceButANewMoveIs()
    {
        var right = Pk3();
        right.Move1 = 45; // Growl
        right.Move2 = 10; // Scratch

        var swapped = PokemonCompare.Compare(Pk3(), right);
        Assert.DoesNotContain(swapped.Rows, r => r.Group == PokemonCompare.Moves && r.Differs);

        right.Move3 = 52; // Ember instead of empty
        var learned = PokemonCompare.Compare(Pk3(), right);
        var slot3 = Get(learned, "Move 3");
        Assert.Equal(("None", "Ember"), (slot3.Left, slot3.Right));
        Assert.True(slot3.Differs);
        Assert.Single(learned.Rows, r => r.Group == PokemonCompare.Moves && r.Differs);
    }

    [Fact]
    public void AGen1PokemonReadsNotInGenForNewerFieldsAndIsNotMarkedForThem()
    {
        var gen1 = new PK1 { Species = 4, OriginalTrainerName = "RED", TID16 = 111, CurrentLevel = 5 };

        var right = Pk3();
        right.RibbonChampionG3 = true;

        var result = PokemonCompare.Compare(gen1, right);

        foreach (var label in new[] { "Nature", "Ability", "Held item", "Ball", "Friendship", "Pokerus", "Hidden Power", "Ribbon count" })
        {
            var row = Get(result, label);
            Assert.Equal("Not in Gen 1", row.Left);
            Assert.False(row.Differs, label);
        }

        Assert.True(Get(result, "Original trainer").Differs);
        var champion = result.Rows.Last(r => r.Group == PokemonCompare.Ribbons);
        Assert.Equal(("Not in Gen 1", "Yes"), (champion.Left, champion.Right));
        Assert.False(champion.Differs);
    }

    [Fact]
    public void RibbonsListEveryRibbonEitherHoldsWithTheDifferenceMarked()
    {
        var right = Pk3();
        right.RibbonChampionG3 = true;
        right.RibbonCountG3Cool = 2;

        var result = PokemonCompare.Compare(Pk3(), right);

        var ribbons = result.Rows.Where(r => r.Group == PokemonCompare.Ribbons).ToList();
        Assert.Equal(("0", "2"), (ribbons[0].Left, ribbons[0].Right));
        Assert.Equal(3, ribbons.Count);
        Assert.All(ribbons, r => Assert.True(r.Differs));
        Assert.Contains(ribbons, r => r.Left == "No" && r.Right == "Yes");
        Assert.Contains(ribbons, r => r.Left == "No" && r.Right == "2");
    }

    private static CompareRow Get(PokemonComparison result, string label) => result.Rows.First(r => r.Label == label);

    private static PK3 Pk3()
    {
        var pk = new PK3
        {
            Species = 4,
            OriginalTrainerName = "MAY",
            TID16 = 12345,
            PID = 3, // Adamant
            Move1 = 10,
            Move2 = 45,
            Ball = 4,
            CurrentLevel = 5,
        };
        pk.IV_HP = 31;
        pk.IV_ATK = 20;
        return pk;
    }
}
