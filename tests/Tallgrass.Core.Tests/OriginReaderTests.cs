using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V150-3: the Where it came from card on hand-made Pokemon. Place names come from the list the place number belongs to
/// (S814 probe, plans/V150-3.md: Emerald 16 Route 101, Gen 4 55 Pal Park and 233 Pokéwalker, Gen 5 30001 Poké Transfer and 64 Skyarrow
/// Bridge, Gen 7 30013 the Kanto region); a move up rewrites place and level, so the card says so and names each step.</summary>
public sealed class OriginReaderTests
{
    private static string Row(OriginCard card, string label) => Assert.Single(card.Rows, r => r.Label == label).Value;

    [Fact]
    public void EmeraldCatchShowsPlaceLevelBallAndNoRoute()
    {
        var pk = new PK3 { Species = 252, Version = GameVersion.E, MetLocation = 16, MetLevel = 5, Ball = (byte)Ball.Great };

        var card = OriginReader.For(pk)!;

        Assert.Equal("Emerald", card.Game);
        Assert.Equal("Route 101", Row(card, "Met at"));
        Assert.Equal("Level 5", Row(card, "Met at level"));
        Assert.Equal("Great Ball", Row(card, "Ball"));
        Assert.Empty(card.Route);
        Assert.Equal("", card.Note);
        Assert.Equal(3, card.ListGeneration);
    }

    [Fact]
    public void Gen3MetLevelZeroIsAHatch()
    {
        var pk = new PK3 { Species = 252, Version = GameVersion.E, MetLocation = 32, MetLevel = 0, Ball = (byte)Ball.Poke };

        var card = OriginReader.For(pk)!;

        Assert.Equal("Route 117", Row(card, "Hatched at"));
        Assert.DoesNotContain(card.Rows, r => r.Label == "Met at level");
    }

    [Fact]
    public void PalParkThenPokeTransferNamesBothStepsFromTheGen5List()
    {
        var pk3 = new PK3 { Species = 252, Version = GameVersion.E, MetLocation = 16, MetLevel = 5, Ball = (byte)Ball.Poke };
        var inGen4 = pk3.ConvertToPK4();
        var inGen5 = inGen4.ConvertToPK5();

        var gen4 = OriginReader.For(inGen4)!;
        var gen5 = OriginReader.For(inGen5)!;

        Assert.Equal("Pal Park", Row(gen4, "Met at"));
        Assert.Equal([OriginReader.PalPark], gen4.Route);
        Assert.Equal("Poké Transfer", Row(gen5, "Met at"));
        Assert.Equal([OriginReader.PalPark, OriginReader.PokeTransfer], gen5.Route);
        Assert.Equal("Emerald", gen5.Game);
        Assert.Equal(5, gen5.ListGeneration);
        Assert.StartsWith("A move up from an older game", gen5.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Gen4PokemonInGen7KeepsThePokeTransferPlaceNotAGen6Name()
    {
        // The trap from the probe: the file's own format would name 30001 "a Link Trade (NPC)".
        // As PK4 -> PK5 -> PK6 -> PK7 leaves it (probe: the Poké Transfer place is kept); built directly, the converters need names.
        var pk = new PK7 { Species = 387, Version = GameVersion.Pt, MetLocation = Locations.Transfer4, MetLevel = 30, Ball = (byte)Ball.Poke };

        var card = OriginReader.For(pk)!;

        Assert.Equal("Poké Transfer", Row(card, "Met at"));
        Assert.Equal([OriginReader.PokeTransfer, OriginReader.Transporter, OriginReader.Bank], card.Route);
        Assert.Equal("Platinum", card.Game);
    }

    [Fact]
    public void Gen5PlaceIsKeptAfterTheMoveToGen6()
    {
        var pk = new PK5 { Species = 1, Version = GameVersion.B, MetLocation = 64, MetLevel = 5, Ball = (byte)Ball.Poke }.ConvertToPK6();

        var card = OriginReader.For(pk)!;

        Assert.Equal("Skyarrow Bridge", Row(card, "Met at"));
        Assert.Equal("Level 5", Row(card, "Met at level"));
        Assert.Equal([OriginReader.Transporter, OriginReader.Bank], card.Route);
        Assert.Equal("", card.Note);
    }

    [Fact]
    public void PokewalkerAndEventAreMarked()
    {
        var walker = new PK4 { Species = 25, Version = GameVersion.HG, MetLocation = Locations.PokeWalker4, MetLevel = 8, Ball = (byte)Ball.Poke };
        var gift = new PK4 { Species = 151, Version = GameVersion.D, MetLocation = Locations.Faraway4, MetLevel = 5, Ball = (byte)Ball.Poke, FatefulEncounter = true };

        var walkerCard = OriginReader.For(walker)!;
        var giftCard = OriginReader.For(gift)!;

        Assert.Equal("Pokéwalker", Row(walkerCard, "Met at"));
        Assert.Equal([OriginReader.Pokewalker], walkerCard.Route);
        Assert.Equal("Faraway place", Row(giftCard, "Met at"));
        Assert.Equal([OriginReader.EventOrGift], giftCard.Route);
        Assert.Equal("", giftCard.Note);
    }

    [Fact]
    public void Gen4EggShowsWhereTheEggCameFromAndTheDate()
    {
        var pk = new PK4 { Species = 387, Version = GameVersion.Pt, Ball = (byte)Ball.Poke };
        pk.EggLocation = Locations.Daycare4;
        pk.MetLocation = 16;
        pk.MetLevel = 1;
        pk.MetDate = new DateOnly(2009, 3, 22);

        var card = OriginReader.For(pk)!;

        Assert.Equal("Day-Care Couple", Row(card, "Egg from"));
        Assert.Equal("Route 201", Row(card, "Hatched at"));
        Assert.Equal("22 Mar 2009", Row(card, "Date"));
    }

    [Fact]
    public void VirtualConsolePokemonInGen7NamesTheRegionAndTheSteps()
    {
        var pk = new PK7 { Species = 25, Version = GameVersion.YW, MetLocation = Locations.Transfer1, MetLevel = 20, Ball = (byte)Ball.Poke };

        var card = OriginReader.For(pk)!;

        Assert.Equal("Yellow (Virtual Console)", card.Game);
        Assert.Equal("the Kanto region", Row(card, "Met at"));
        Assert.Equal([OriginReader.VirtualConsole, OriginReader.Transporter, OriginReader.Bank], card.Route);
        Assert.Equal(7, card.ListGeneration);
    }

    [Fact]
    public void GameBoyFilesSayWhatIsNotRecorded()
    {
        var red = OriginReader.For(new PK1 { Species = 25 })!;
        var gold = OriginReader.For(new PK2 { Species = 152 })!;
        var crystal = new PK2 { Species = 152 };
        crystal.MetLocation = 5;
        crystal.MetLevel = 5;

        var crystalCard = OriginReader.For(crystal)!;

        Assert.Empty(red.Rows);
        Assert.Contains("do not record", red.Note, StringComparison.Ordinal);
        Assert.Empty(gold.Rows);
        Assert.Equal("Crystal", crystalCard.Game);
        Assert.Equal("Route 31", Row(crystalCard, "Met at"));
        Assert.Equal("Level 5", Row(crystalCard, "Met at level"));
    }

    [Fact]
    public void AnUnnamedPlaceShowsTheNumberOnly()
    {
        // Probe: Gen 4 place 0 is "(None)", Gen 5 place 40000 has no name.
        var none = OriginReader.For(new PK4 { Species = 25, Version = GameVersion.Pt, MetLocation = 0, MetLevel = 5 })!;
        var unnamed = OriginReader.For(new PK5 { Species = 25, Version = GameVersion.B, MetLocation = 40000, MetLevel = 5 })!;

        Assert.Equal("Place 0", Row(none, "Met at"));
        Assert.Equal("Place 40000", Row(unnamed, "Met at"));
        Assert.Equal("Not recorded", Row(unnamed, "Ball"));
    }
}
