using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V149-4: the move reminder on hand-made Pokemon. Level-up moves at or below the level are relearned (missed in Gen 1-2),
/// higher ones come by levelling up, then TMs/HMs, tutors and the family's egg moves; known moves and repeats never show. Levels come from
/// PKHeX 26.8.26's learnsets (dumped by the S801 probe in artifacts/V149-4/probe.txt).</summary>
public sealed class MoveReminderTests
{
    private const ushort ThunderShock = 84;
    private const ushort Growl = 45;
    private const ushort TailWhip = 39;
    private const ushort QuickAttack = 98;
    private const ushort Swift = 129;
    private const ushort ThunderWave = 86;
    private const ushort Agility = 97;
    private const ushort Thunder = 87;
    private const ushort PlayNice = 589;
    private const ushort ElectroBall = 486;
    private const ushort LowKick = 67;
    private const ushort Leer = 43;
    private const ushort Meditate = 96;

    private static ReminderMove Find(MoveReminderCard card, ushort move) => Assert.Single(card.Moves, m => m.MoveId == move);

    private static void AssertClean(MoveReminderCard card, params ushort[] known)
    {
        Assert.Equal(card.Moves.Count, card.Moves.Select(m => m.MoveId).Distinct().Count());
        Assert.DoesNotContain(card.Moves, m => known.Contains((ushort)m.MoveId));
        Assert.DoesNotContain(card.Moves, m => m.MoveId == 0 || string.IsNullOrEmpty(m.Move));
    }

    [Fact]
    public void Gen1BaseMovesComeBackAsMissedAndATmTakesOverAMissedMove()
    {
        var pk = new PK1 { Species = 25, Version = GameVersion.RD, Move1 = ThunderShock, Move2 = QuickAttack, Move3 = Swift };
        pk.CurrentLevel = 30;

        var card = MoveReminder.For(pk)!;

        Assert.Equal("Red/Blue", card.Game);
        Assert.Equal(1, card.Generation);
        AssertClean(card, ThunderShock, QuickAttack, Swift);
        Assert.Equal(new ReminderMove(Growl, "Growl", ReminderWay.Missed, "Lv 1"), Find(card, Growl));
        Assert.Equal(ReminderWay.Machine, Find(card, ThunderWave).Way);
        Assert.Equal("TM45", Find(card, ThunderWave).Detail);
        Assert.Equal(new ReminderMove(Agility, "Agility", ReminderWay.LevelUp, "Lv 33"), Find(card, Agility));
        Assert.Equal("Lv 43", Find(card, Thunder).Detail);
        Assert.DoesNotContain(card.Moves, m => m.Way is ReminderWay.Relearn or ReminderWay.Egg);
        Assert.Equal("", card.EggFamily);
    }

    [Fact]
    public void Gen2HasNoMoveReminderButHasEggMoves()
    {
        var pk = new PK2 { Species = 66, Version = GameVersion.C, Move1 = LowKick };
        pk.CurrentLevel = 20;

        var card = MoveReminder.For(pk)!;

        Assert.Equal("Crystal", card.Game);
        AssertClean(card, LowKick);
        Assert.Equal(ReminderWay.Missed, Find(card, Leer).Way);
        Assert.DoesNotContain(card.Moves, m => m.Way == ReminderWay.Relearn);
        Assert.Equal("Machop", card.EggFamily);
        Assert.Equal(new ReminderMove(Meditate, "Meditate", ReminderWay.Egg, "Egg"), Find(card, Meditate));
    }

    [Fact]
    public void Gen3UsesItsOwnGameAndListsRelearnLevelUpTutorAndEggMoves()
    {
        var pk = new PK3 { Species = 66, Version = GameVersion.E, Move1 = LowKick };
        pk.CurrentLevel = 20;

        var card = MoveReminder.For(pk)!;

        Assert.Equal("Emerald", card.Game);
        Assert.Equal("Emerald", card.MachineGame);
        AssertClean(card, LowKick);
        Assert.Equal(new ReminderMove(Leer, "Leer", ReminderWay.Relearn, "Lv 1"), Find(card, Leer));
        static int At(ReminderMove m) => int.Parse(m.Detail[3..], System.Globalization.CultureInfo.InvariantCulture);
        Assert.All(card.Of(ReminderWay.Relearn), m => Assert.True(At(m) <= 20, m.Detail));
        Assert.All(card.Of(ReminderWay.LevelUp), m => Assert.True(At(m) > 20, m.Detail));
        Assert.NotEmpty(card.Of(ReminderWay.LevelUp));
        Assert.All(card.Of(ReminderWay.Machine), m => Assert.Matches("^(TM|HM)[0-9]{2}$", m.Detail));
        Assert.NotEmpty(card.Of(ReminderWay.Machine));
        Assert.NotEmpty(card.Of(ReminderWay.Tutor));
        Assert.Equal("Machop", card.EggFamily);
        Assert.Equal(ReminderWay.Egg, Find(card, Meditate).Way);
    }

    [Fact]
    public void AGen3SnorlaxUsesItsOwnEggMovesBecauseMunchlaxComesLater()
    {
        var pk = new PK3 { Species = 143, Version = GameVersion.FR };
        pk.CurrentLevel = 30;

        var card = MoveReminder.For(pk)!;

        Assert.Equal("FireRed", card.Game);
        Assert.Equal("Snorlax", card.EggFamily);
        Assert.NotEmpty(card.Of(ReminderWay.Egg));
    }

    [Fact]
    public void Gen7PikachuRelearnsBelowItsLevelAndEggMovesComeFromPichu()
    {
        var pk = new PK7 { Species = 25, Version = GameVersion.SN, Move1 = ThunderShock, Move2 = TailWhip, Move3 = QuickAttack };
        pk.CurrentLevel = 10;

        var card = MoveReminder.For(pk)!;

        Assert.Equal("Sun/Moon", card.Game);
        AssertClean(card, ThunderShock, TailWhip, QuickAttack);
        Assert.Equal(new ReminderMove(Growl, "Growl", ReminderWay.Relearn, "Lv 5"), Find(card, Growl));
        Assert.Equal("Lv 7", Find(card, PlayNice).Detail);
        Assert.Equal(new ReminderMove(ElectroBall, "Electro Ball", ReminderWay.LevelUp, "Lv 13"), Find(card, ElectroBall));
        Assert.Equal(ReminderWay.LevelUp, Find(card, ThunderWave).Way); // level-up wins over its TM
        Assert.Equal("Pichu", card.EggFamily);
        Assert.NotEmpty(card.Of(ReminderWay.Egg));
        Assert.StartsWith("2 to relearn, ", card.Summary);
    }

    [Fact]
    public void AnUnknownGameFallsBackToTheGenerationsStandIn()
    {
        var pk = new PK4 { Species = 25 };
        pk.CurrentLevel = 10;

        Assert.Equal("HeartGold/SoulSilver", MoveReminder.For(pk)!.Game);
    }

    [Fact]
    public void EmptySlotsAndLaterFormatsHaveNoCard()
    {
        Assert.Null(MoveReminder.For(new PK3()));
        Assert.Null(MoveReminder.For(new PK8 { Species = 25 }));
        Assert.Null(MoveReminder.For(new PK1 { Species = 152 }));
    }

    [Fact]
    public void AnEmptyListSaysNothingLeftToLearn()
    {
        var card = new MoveReminderCard(25, "Pikachu", 3, 100, "Emerald", "Emerald", [], [], "");

        Assert.Equal("Nothing left to learn", card.Summary);
    }
}
