using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V147-3: stat and IV card. Numbers checked by hand against the Gen 3+ and Gen 1/2 stat formulas.</summary>
public sealed class StatCardTests
{
    /// <summary>Bulbapedia's worked example: Garchomp Lv 78, Adamant, IVs 24/12/30/16/23/5, EVs 74/190/91/48/84/23.</summary>
    private static PK7 Garchomp()
    {
        var pk = new PK7 { Species = 445, Nature = Nature.Adamant };
        pk.CurrentLevel = 78;
        (pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE) = (24, 12, 30, 16, 23, 5);
        (pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE) = (74, 190, 91, 48, 84, 23);
        return pk;
    }

    [Fact]
    public void Gen7StatsMatchTheWorkedExampleWithNatureAndEvs()
    {
        var card = StatCards.For(Garchomp())!;
        Assert.Equal(78, card.Level);
        Assert.Equal("Adamant", card.NatureName);
        Assert.Equal([289, 278, 193, 135, 171, 171], card.Lines.Select(l => l.Value));
        Assert.Equal(["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"], card.Lines.Select(l => l.Name));
        var attack = card.Lines[1];
        Assert.Equal((268, 294), (attack.Min, attack.Max)); // IV 0 and IV 31, Adamant +10%, 190 EVs
        Assert.Equal(16, attack.BelowBest);
        Assert.Equal([0, 1, 0, -1, 0, 0], card.Lines.Select(l => l.Nature));
        Assert.Equal([StatVerdict.Good, StatVerdict.Low, StatVerdict.Good, StatVerdict.Low, StatVerdict.Good, StatVerdict.Low], card.Lines.Select(l => l.Verdict));
        Assert.Equal("3 good, 3 low", card.Summary);
        Assert.Equal("IV", card.IvWord);
    }

    /// <summary>V151-2: Bulbapedia's Garchomp example has one top IV (Defense 30; 30 mod 5 = 0), so the line is Defense's first: "Sturdy body".
    /// Hyper training does not change it.</summary>
    [Fact]
    public void TheCharacteristicIsTheTopIvsLine()
    {
        var pk = Garchomp();
        Assert.Equal("Sturdy body", StatCards.For(pk)!.Characteristic);
        pk.HT_ATK = true;
        Assert.Equal("Sturdy body", StatCards.For(pk)!.Characteristic);
        pk.IV_SPA = 29; // top is now 30 (Defense) still; 29 does not tie
        Assert.Equal("Sturdy body", StatCards.Characteristic(pk));
        pk.IV_SPE = 31; // Speed now the top: 31 mod 5 = 1
        Assert.Equal("Alert to sounds", StatCards.Characteristic(pk));
    }

    /// <summary>V151-2: with every IV tied the encryption constant mod 6 picks the stat, in the order HP, Attack, Defense, Speed, Sp. Atk, Sp. Def
    /// (Gen 6+); every result agrees with PKHeX's own PKM.Characteristic.</summary>
    [Theory]
    [InlineData(0u, "Often dozes off")]
    [InlineData(1u, "Likes to thrash about")]
    [InlineData(2u, "Capable of taking hits")]
    [InlineData(3u, "Alert to sounds")]
    [InlineData(4u, "Mischievous")]
    [InlineData(5u, "Somewhat vain")]
    [InlineData(13u, "Likes to thrash about")]
    public void TiedIvsStartAtTheEncryptionConstantModSix(uint ec, string line)
    {
        var pk = new PK7 { Species = 445, EncryptionConstant = ec };
        (pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE) = (31, 31, 31, 31, 31, 31);
        Assert.Equal(line, StatCards.Characteristic(pk));
        Assert.Equal((int)(ec % 6) * 5 + 1, pk.Characteristic);
    }

    /// <summary>V151-2: a tie that does not include the first stat walks on: PID 0 with HP low and Attack, Speed tied picks Attack; PID 2 picks Speed.</summary>
    [Fact]
    public void ATieWalksOnToTheNextTiedStat()
    {
        var pk = new PK7 { Species = 445, EncryptionConstant = 0 };
        (pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE) = (3, 28, 10, 5, 7, 28);
        Assert.Equal("Likes to fight", StatCards.Characteristic(pk)); // Attack row, 28 mod 5 = 3
        pk.EncryptionConstant = 2;
        Assert.Equal("Somewhat of a clown", StatCards.Characteristic(pk)); // Speed row, 28 mod 5 = 3
        Assert.Equal(3 * 5 + 3, pk.Characteristic);
    }

    /// <summary>V151-2: Gen 4 and 5 read the PID, Gen 3 and older have no Characteristic.</summary>
    [Fact]
    public void GenerationsBeforeFourHaveNoneAndGenFourUsesThePid()
    {
        var gen3 = new PK3 { Species = 252 };
        Assert.Null(StatCards.Characteristic(gen3));
        Assert.Null(StatCards.For(gen3)!.Characteristic);
        var gen4 = new PK4 { Species = 252, PID = 8 }; // 8 mod 6 = 2: Defense row
        (gen4.IV_HP, gen4.IV_ATK, gen4.IV_DEF, gen4.IV_SPA, gen4.IV_SPD, gen4.IV_SPE) = (20, 20, 20, 20, 20, 20);
        Assert.Equal("Sturdy body", StatCards.Characteristic(gen4));
        Assert.Equal(2 * 5, gen4.Characteristic);
    }

    [Fact]
    public void TheRangeKeepsLevelNatureAndEvsAndOnlyMovesTheIv()
    {
        var pk = Garchomp();
        pk.IV_ATK = 31;
        var top = StatCards.For(pk)!.Lines[1];
        Assert.Equal((294, 294, StatVerdict.Max, 1.0), (top.Value, top.Max, top.Verdict, top.Fill));
        pk.IV_ATK = 0;
        pk.EV_ATK = 0;
        var bottom = StatCards.For(pk)!.Lines[1];
        Assert.Equal((bottom.Min, 0.0), (bottom.Value, bottom.Fill));
        Assert.True(bottom.Max < 294); // fewer EVs, a lower best
        pk.IV_ATK = 24;
        pk.CurrentLevel = 5; // V147-6: at a low level the range is a point or two wide; the bar still shows 24 of 31
        Assert.Equal(24 / 31.0, StatCards.For(pk)!.Lines[1].Fill, 6);
        pk.CurrentLevel = 100;
        Assert.True(StatCards.For(pk)!.Lines[1].Min > bottom.Min);
    }

    [Fact]
    public void NeutralAndOtherNaturesRaiseAndLowerTheRightStats()
    {
        Assert.All(Enumerable.Range(0, 6), i => Assert.Equal(0, StatCards.NatureEffect((int)Nature.Hardy, i)));
        Assert.Equal((1, -1), (StatCards.NatureEffect((int)Nature.Timid, 5), StatCards.NatureEffect((int)Nature.Timid, 1)));
        Assert.Equal((1, -1), (StatCards.NatureEffect((int)Nature.Modest, 3), StatCards.NatureEffect((int)Nature.Modest, 1)));
        Assert.Equal((1, -1), (StatCards.NatureEffect((int)Nature.Calm, 4), StatCards.NatureEffect((int)Nature.Calm, 1)));
        Assert.Equal(0, StatCards.NatureEffect((int)Nature.Timid, 0)); // HP never changes
        var pk = Garchomp();
        pk.Nature = Nature.Timid;
        var card = StatCards.For(pk)!;
        Assert.Equal((-1, 1), (card.Lines[1].Nature, card.Lines[5].Nature));
        Assert.True(card.Lines[1].Value < 278); // Attack loses Adamant's boost
    }

    [Theory]
    [InlineData(31, 31, StatVerdict.Max)]
    [InlineData(21, 31, StatVerdict.Good)]
    [InlineData(20, 31, StatVerdict.Low)]
    [InlineData(0, 31, StatVerdict.Low)]
    [InlineData(15, 15, StatVerdict.Max)]
    [InlineData(10, 15, StatVerdict.Good)]
    [InlineData(9, 15, StatVerdict.Low)]
    public void VerdictIsMaxGoodOrLow(int iv, int max, StatVerdict expected) => Assert.Equal(expected, StatCards.Verdict(iv, max));

    [Fact]
    public void Gen1HasFiveStatsWithOneSpecialAndDvsUpTo15()
    {
        var pk = new PK1 { Species = 25 };
        pk.CurrentLevel = 50;
        (pk.IV_ATK, pk.IV_DEF, pk.IV_SPE, pk.IV_SPC) = (15, 15, 15, 15);
        var card = StatCards.For(pk)!;
        Assert.Equal(["HP", "Attack", "Defense", "Special", "Speed"], card.Lines.Select(l => l.Name));
        Assert.True(card.OldStyle);
        Assert.Equal(("DV", "stat exp", (string?)null), (card.IvWord, card.EffortWord, card.NatureName));
        var hp = card.Lines[0];
        Assert.Equal((95, 110, 110, 15), (hp.Min, hp.Max, hp.Value, hp.Iv)); // Pikachu base HP 35, level 50, no stat exp
        Assert.All(card.Lines, l => Assert.Equal((15, StatVerdict.Max, 0), (l.MaxIv, l.Verdict, l.Nature)));
        Assert.Equal("5 at max", card.Summary);
    }

    [Fact]
    public void Gen2KeepsSixStatsWithTheSharedSpecialDv()
    {
        var pk = new PK2 { Species = 152 };
        pk.CurrentLevel = 20;
        (pk.IV_ATK, pk.IV_DEF, pk.IV_SPE, pk.IV_SPC) = (8, 4, 2, 12);
        var card = StatCards.For(pk)!;
        Assert.Equal(6, card.Lines.Count);
        Assert.Equal((12, 12), (card.Lines[3].Iv, card.Lines[4].Iv));
        Assert.Contains("share one DV", card.Note, StringComparison.Ordinal);
        Assert.All(card.Lines, l => Assert.InRange(l.Value, l.Min, l.Max));
    }

    [Fact]
    public void EggsAndEmptySlotsHaveNoCardAndShedinjaHpIsAlwaysOne()
    {
        Assert.Null(StatCards.For(new PK3()));
        var egg = new PK3 { Species = 263, IsEgg = true };
        Assert.Null(StatCards.For(egg));
        var shedinja = new PK3 { Species = 292 };
        shedinja.CurrentLevel = 30;
        var hp = StatCards.For(shedinja)!.Lines[0];
        Assert.Equal((1, 1, 1, 0.0), (hp.Value, hp.Min, hp.Max, hp.Fill)); // the bar shows its IV (0 here), not the fixed 1 HP
    }

    /// <summary>V149-2: a Bottle Cap on Attack. Lv 100 Adamant Garchomp, Attack IV 12 and 190 EVs: (260 + 31 + 47 + 5) x 1.1 = 377 trained,
    /// 356 with its own IV 12, 343 with IV 0.</summary>
    [Fact]
    public void AHyperTrainedStatCountsAsTheTopIvAndKeepsItsOwnIv()
    {
        var pk = Garchomp();
        pk.CurrentLevel = 100;
        Assert.Equal(356, StatCards.For(pk)!.Lines[1].Value);
        pk.HT_ATK = true;
        var card = StatCards.For(pk)!;
        var attack = card.Lines[1];
        Assert.True(card.HyperTrainable);
        Assert.Equal((377, 343, 377, 0), (attack.Value, attack.Min, attack.Max, attack.BelowBest)); // range drops the flag
        Assert.Equal((12, 31, 1.0), (attack.Iv, attack.EffectiveIv, attack.Fill));
        Assert.Equal((StatVerdict.Max, "Trained"), (attack.Verdict, attack.VerdictText));
        Assert.Equal([false, true, false, false, false, false], card.Lines.Select(l => l.HyperTrained));
        Assert.Equal(["HP", "Defense", "Sp. Atk", "Sp. Def", "Speed"], card.Liftable.Select(l => l.Name));
        Assert.Equal("Hyper trained: Attack counts as 31. A Bottle Cap could lift HP, Defense, Sp. Atk, Sp. Def and Speed to 31.", card.BottleCapNote);
        Assert.Equal("1 at max, 3 good, 2 low", card.Summary); // was 3 good, 3 low before the cap
    }

    /// <summary>V149-2: each flag lands on its own stat (Speed: (204 + 31 + 5 + 5) = 245 trained, 219 with IV 5), and the note says when
    /// the Pokemon is below the Bottle Cap level or has nothing left to lift.</summary>
    [Fact]
    public void TheBottleCapNoteNamesTrainedAndLiftableStatsAndTheLevel()
    {
        var pk = Garchomp();
        pk.CurrentLevel = 100;
        pk.HT_SPE = true;
        pk.HT_HP = true;
        var card = StatCards.For(pk)!;
        Assert.Equal((245, 5), (card.Lines[5].Value, card.Lines[5].Iv));
        Assert.Equal([true, false, false, false, false, true], card.Lines.Select(l => l.HyperTrained));
        Assert.StartsWith("Hyper trained: HP and Speed count as 31. ", card.BottleCapNote, StringComparison.Ordinal);

        pk.HyperTrainClear();
        pk.CurrentLevel = 78;
        Assert.Equal("A Bottle Cap could lift HP, Attack, Defense, Sp. Atk, Sp. Def and Speed to 31 once it reaches level 100.", StatCards.For(pk)!.BottleCapNote);

        pk.CurrentLevel = 100;
        (pk.IV_HP, pk.IV_DEF) = (31, 31);
        (pk.HT_ATK, pk.HT_SPA, pk.HT_SPD, pk.HT_SPE) = (true, true, true, true);
        card = StatCards.For(pk)!;
        Assert.Empty(card.Liftable);
        Assert.Equal("Hyper trained: Attack, Sp. Atk, Sp. Def and Speed count as 31. No stat left for a Bottle Cap: every IV is 31 or hyper trained.", card.BottleCapNote);
        Assert.Equal("6 at max", card.Summary);
    }

    /// <summary>V149-2: before Gen 7 there is no Hyper Training, so no note and nothing liftable.</summary>
    [Fact]
    public void Gen3To6PokemonHaveNoBottleCapNote()
    {
        var pk6 = new PK6 { Species = 445, Nature = Nature.Adamant };
        pk6.CurrentLevel = 100;
        var card = StatCards.For(pk6)!;
        Assert.False(card.HyperTrainable);
        Assert.Null(card.BottleCapNote);
        Assert.Empty(card.Liftable);
        Assert.All(card.Lines, l => Assert.False(l.HyperTrained));
        Assert.Null(StatCards.For(new PK3 { Species = 263 })!.BottleCapNote);
    }

    /// <summary>V150-1 (1.49 review minor 5): PK8 and PK9 keep hyper-training flags too (IHyperTrain), but the Bottle Cap plan is a Gen 7
    /// card; a Gen 8 Pokemon in the Vault gets no note and nothing liftable, while its trained stat still reads as trained.</summary>
    [Fact]
    public void OnlyGen7PokemonAreHyperTrainable()
    {
        var pk8 = new PK8 { Species = 445, Nature = Nature.Adamant, HT_ATK = true };
        pk8.CurrentLevel = 100;
        var card = StatCards.For(pk8)!;
        Assert.False(card.HyperTrainable);
        Assert.Null(card.BottleCapNote);
        Assert.Empty(card.Liftable);
        Assert.True(card.Lines[1].HyperTrained);

        var pk7 = Garchomp();
        pk7.CurrentLevel = 100;
        Assert.True(StatCards.For(pk7)!.HyperTrainable);
    }

    [Fact]
    public void TheCatalogueListsTheCharacteristicLineAsAComfortOnTheCollection()
    {
        var feature = FeatureCatalogue.Find("stat-characteristic");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.Pokemon, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
