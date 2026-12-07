using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V150-2: the Ability card on hand-made Pokemon. The held ability and its slot come from PKM.Ability and AbilityNumber
/// (4 = hidden), the species' abilities from the own game's personal table (form aware); an Ability Capsule swaps two different regular
/// abilities only, the Ability Patch is only named. Ability ids from PKHeX 26.8.26 (S812 probe: USUM Bulbasaur 65/65/34).</summary>
public sealed class AbilityReaderTests
{
    private const int Overgrow = 65;
    private const int Chlorophyll = 34;

    [Fact]
    public void Gen7OneRegularAbilityAndAHiddenOne()
    {
        var pk = new PK7 { Species = 1, Version = GameVersion.US, Ability = Overgrow, AbilityNumber = 1 };

        var card = AbilityReader.For(pk)!;

        Assert.Equal("Overgrow", card.Ability);
        Assert.False(card.Hidden);
        Assert.Equal("Ultra Sun/Ultra Moon", card.Game);
        Assert.Equal([new AbilityOption("Only ability", Overgrow, "Overgrow", true), new AbilityOption("Hidden ability", Chlorophyll, "Chlorophyll", false)], card.Options);
        Assert.Equal("An Ability Capsule does nothing: Bulbasaur has one regular ability.", card.Capsule);
        Assert.Contains("hidden ability Chlorophyll", card.Patch, StringComparison.Ordinal);
        Assert.Equal("", card.Note);
    }

    [Fact]
    public void Gen7HiddenAbilityIsFlaggedAndTheCapsuleCannotTouchIt()
    {
        var pk = new PK7 { Species = 1, Version = GameVersion.SN };
        pk.RefreshAbility(2);

        var card = AbilityReader.For(pk)!;

        Assert.True(card.Hidden);
        Assert.Equal("Chlorophyll", card.Ability);
        Assert.Equal("Sun/Moon", card.Game);
        Assert.True(Assert.Single(card.Options, o => o.Held).Slot == "Hidden ability");
        Assert.Equal("An Ability Capsule cannot change a hidden ability.", card.Capsule);
        Assert.Contains("already has its hidden ability", card.Patch, StringComparison.Ordinal);
    }

    [Fact]
    public void Gen6TwoRegularAbilitiesTheCapsuleGivesTheOther()
    {
        var pk = new PK6 { Species = 133, Version = GameVersion.AS, Ability = 50, AbilityNumber = 1 }; // Eevee: Run Away

        var card = AbilityReader.For(pk)!;

        Assert.Equal(["Ability 1", "Ability 2", "Hidden ability"], card.Options.Select(o => o.Slot));
        Assert.Equal(["Run Away", "Adaptability", "Anticipation"], card.Options.Select(o => o.Name));
        Assert.Equal("An Ability Capsule would give Adaptability.", card.Capsule);
        Assert.Equal("Omega Ruby/Alpha Sapphire", card.Game);
    }

    [Fact]
    public void Gen3AbilityBitPicksTheSecondAbilityAndHasNoHiddenOne()
    {
        var pk = new PK3 { Species = 74, Version = GameVersion.E, AbilityBit = true }; // Geodude: Rock Head, Sturdy

        var card = AbilityReader.For(pk)!;

        Assert.Equal("Sturdy", card.Ability);
        Assert.Equal(["Rock Head", "Sturdy"], card.Options.Select(o => o.Name));
        Assert.Equal("Sturdy", Assert.Single(card.Options, o => o.Held).Name);
        Assert.DoesNotContain(card.Options, o => o.Slot == "Hidden ability");
        Assert.Equal("Hidden abilities arrived in Black and White (Gen 5).", card.Note);
        Assert.StartsWith("An Ability Capsule would give Rock Head.", card.Capsule, StringComparison.Ordinal);
        Assert.Contains("only after a move up to Gen 6 or 7", card.Capsule, StringComparison.Ordinal);
        Assert.Equal("Ability Patch: Sword and Shield onward only, not in Gen 1-7 games.", card.Patch);
    }

    [Fact]
    public void Gen4OwnGameTableAndOneAbility()
    {
        var pk = new PK4 { Species = 94, Version = GameVersion.Pt, Ability = 26 }; // Gengar: Levitate

        var card = AbilityReader.For(pk)!;

        Assert.Equal("Platinum", card.Game);
        Assert.Equal(new AbilityOption("Only ability", 26, "Levitate", true), Assert.Single(card.Options));
        Assert.StartsWith("An Ability Capsule does nothing", card.Capsule, StringComparison.Ordinal);
    }

    [Fact]
    public void Gen2HasNoAbilities()
    {
        var card = AbilityReader.For(new PK2 { Species = 25, Version = GameVersion.C })!;

        Assert.Equal("", card.Ability);
        Assert.Empty(card.Options);
        Assert.Contains("Ruby and Sapphire", card.Note, StringComparison.Ordinal);
        Assert.Equal("", card.Capsule);
    }

    [Fact]
    public void AlolanFormReadsItsOwnAbilities()
    {
        var pk = new PK7 { Species = 37, Form = 1, Version = GameVersion.MN, Ability = 81, AbilityNumber = 1 };

        var card = AbilityReader.For(pk)!;

        Assert.Equal(["Snow Cloak", "Snow Warning"], card.Options.Select(o => o.Name));
        Assert.True(card.Options[0].Held);
    }

    [Fact]
    public void AnAbilityThatIsNotTheSpeciesOwnIsNamedNotHidden()
    {
        var pk = new PK6 { Species = 1, Version = GameVersion.X, Ability = 1, AbilityNumber = 1 }; // Stench on a Bulbasaur

        var card = AbilityReader.For(pk)!;

        Assert.Equal("Stench is not one of Bulbasaur's abilities in X/Y.", card.Note);
        Assert.DoesNotContain(card.Options, o => o.Held);
    }

    [Fact]
    public void EmptySlotAndLaterFormatsGiveNoCard()
    {
        Assert.Null(AbilityReader.For(new PK7()));
        Assert.Null(AbilityReader.For(new PK8 { Species = 1 }));
    }
}
