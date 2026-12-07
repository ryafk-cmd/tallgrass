using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V120-3: the Pokemon reference card's lookup (types, base stats read from PKHeX, spoiler-safe evolutions and moves) and the
/// per-game spoiler switch.</summary>
public class PokemonReferenceTests : IDisposable
{
    private const int Mudkip = 258;
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-reference-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void MudkipInGenThreeIsWaterWithPkhexStats()
    {
        var card = PokemonReference.Lookup(3, "mudkip", revealSpoilers: false);

        Assert.NotNull(card);
        Assert.Equal(Mudkip, card.Species);
        Assert.Equal("Mudkip", card.Name);
        Assert.Equal(["Water"], card.Types);
        var info = PersonalTable.E.GetFormEntry(Mudkip, 0);
        Assert.Equal([info.HP, info.ATK, info.DEF, info.SPA, info.SPD, info.SPE], card.Stats.Select(s => s.Value));
        Assert.Equal(["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"], card.Stats.Select(s => s.Label));
        Assert.Equal(card.Stats.Sum(s => s.Value), card.StatTotal);
    }

    [Fact]
    public void ASpeciesTheGenerationLacksIsNotFound()
    {
        Assert.Null(PokemonReference.Lookup(1, "Mudkip", revealSpoilers: false));
        Assert.Null(PokemonReference.Card(1, Mudkip, revealSpoilers: false));
        Assert.Empty(PokemonReference.Search(1, "Mudk", 8));
        Assert.Null(PokemonReference.Lookup(3, "", revealSpoilers: false));
        Assert.Null(PokemonReference.Lookup(3, "Nothingmon", revealSpoilers: false));
        Assert.Null(PokemonReference.Card(3, 0, revealSpoilers: false));
        Assert.Equal(151, PokemonReference.MaxSpecies(1));
        Assert.Equal(0, PokemonReference.MaxSpecies(8));
    }

    [Fact]
    public void SpoilersAreNullWhenOffAndFilledWhenOn()
    {
        var off = PokemonReference.Lookup(3, "Mudkip", revealSpoilers: false)!;
        Assert.Null(off.Evolutions);
        Assert.Null(off.Moves);

        var on = PokemonReference.Lookup(3, "Mudkip", revealSpoilers: true)!;
        Assert.NotNull(on.Evolutions);
        Assert.NotNull(on.Moves);
        Assert.InRange(on.Moves.Count, 1, PokemonReference.MoveCount);
        Assert.All(on.Moves, m => Assert.False(string.IsNullOrWhiteSpace(m.Name)));
        Assert.Contains(on.Evolutions, line => line.StartsWith("Marshtomp ", StringComparison.Ordinal) && line.Contains("16", StringComparison.Ordinal));
        Assert.Contains(on.Evolutions, line => line.StartsWith("Swampert ", StringComparison.Ordinal) && line.Contains("36", StringComparison.Ordinal));
    }

    [Fact]
    public void EvolutionTextsAreReadable()
    {
        var eevee = PokemonReference.Lookup(3, "Eevee", revealSpoilers: true)!.Evolutions!;
        Assert.Contains(eevee, l => l.StartsWith("Vaporeon ", StringComparison.Ordinal) && l.Contains("Water Stone", StringComparison.Ordinal));
        Assert.DoesNotContain(eevee, l => l.StartsWith("Espeon", StringComparison.Ordinal) && l.Contains("level", StringComparison.Ordinal) && !l.Contains("friend", StringComparison.Ordinal));

        var magikarp = PokemonReference.Lookup(1, "Magikarp", revealSpoilers: true)!.Evolutions!;
        Assert.Equal(["Gyarados at level 20"], magikarp);

        var machoke = PokemonReference.Lookup(3, "Machoke", revealSpoilers: true)!.Evolutions!;
        Assert.Contains(machoke, l => l.StartsWith("Machamp ", StringComparison.Ordinal) && l.Contains("trade", StringComparison.Ordinal));
    }

    [Fact]
    public void GenOneStonesUseGenOneItemNumbers()
    {
        // V144-3: Gen 1 trees number items the Gen 1 way; Pikachu read "Raichu with Moomoo Milk" before the fix.
        Assert.Equal(["Raichu with Thunder Stone"], PokemonReference.Lookup(1, "Pikachu", revealSpoilers: true)!.Evolutions!);
        Assert.Equal(["Clefable with Moon Stone"], PokemonReference.Lookup(1, "Clefairy", revealSpoilers: true)!.Evolutions!);
        Assert.Equal(["Vileplume with Leaf Stone"], PokemonReference.Lookup(1, "Gloom", revealSpoilers: true)!.Evolutions!);
        var eevee = PokemonReference.Lookup(1, "Eevee", revealSpoilers: true)!.Evolutions!;
        Assert.Equal(["Flareon with Fire Stone", "Jolteon with Thunder Stone", "Vaporeon with Water Stone"], eevee.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void GenOneHasOneSpecialAndNoLaterPokemon()
    {
        var card = PokemonReference.Lookup(1, "Pikachu", revealSpoilers: false)!;
        Assert.Equal(["HP", "Attack", "Defense", "Speed", "Special"], card.Stats.Select(s => s.Label));
        Assert.Equal(["Electric"], card.Types);
        Assert.Null(PokemonReference.Lookup(1, "Togepi", revealSpoilers: false));
    }

    [Fact]
    public void SearchIsPrefixOrderedCappedAndIgnoresCaseAndAccents()
    {
        var m = PokemonReference.Search(3, "ma", 8);
        Assert.Equal(8, m.Count);
        Assert.Equal(m.Select(x => x.Species).Order(), m.Select(x => x.Species));
        Assert.All(m, x => Assert.StartsWith("Ma", x.Name, StringComparison.Ordinal));
        Assert.Single(PokemonReference.Search(3, "MUDK", 8));
        Assert.Equal(3, PokemonReference.Search(3, "ma", 3).Count);
        Assert.Empty(PokemonReference.Search(3, "  ", 8));
        Assert.Empty(PokemonReference.Search(3, "ma", 0));

        var flabebe = PokemonReference.Search(6, "flabebe", 8);
        Assert.Single(flabebe);
        Assert.Equal(669, flabebe[0].Species);
        Assert.Equal("Mr. Mime", PokemonReference.Lookup(3, "mr mime", revealSpoilers: false)!.Name);
    }

    [Fact]
    public void SupportsOnlyGenerationsOneToSeven()
    {
        static LibraryEntry E(int generation) => new(GameSystem.GameBoyAdvance, "t", "BPEE", "USA", generation, "f", "s", DateTimeOffset.UnixEpoch, "src");
        Assert.True(PokemonReference.Supports(E(1)));
        Assert.True(PokemonReference.Supports(E(7)));
        Assert.False(PokemonReference.Supports(E(0)));
        Assert.False(PokemonReference.Supports(E(8)));
    }

    [Fact]
    public void SpoilerSwitchIsRememberedPerGameAndOffByDefault()
    {
        var store = new GameSettingsStore(Path.Combine(root, "library"));
        var a = Path.Combine(root, "library", "a.gba");
        var b = Path.Combine(root, "library", "b.gba");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        File.WriteAllBytes(a, [1, 2, 3]);
        File.WriteAllBytes(b, [4, 5, 6]);

        Assert.False(store.Read(a).ReferenceSpoilers);
        store.SaveReferenceSpoilers(a, true);
        Assert.True(store.Read(a).ReferenceSpoilers);
        Assert.False(store.Read(b).ReferenceSpoilers);
        store.SaveReferenceSpoilers(a, false);
        Assert.False(store.Read(a).ReferenceSpoilers);
    }

    [Fact]
    public void AHackSaysTheTablesAreTheStandardOnesAndWarmingChangesNoAnswer()
    {
        Assert.Contains("hack", PokemonReference.Caption(true), StringComparison.Ordinal);
        Assert.DoesNotContain("hack", PokemonReference.Caption(false), StringComparison.Ordinal);
        var before = PokemonReference.Search(3, "mudk", 8);
        PokemonReference.Warm();
        Assert.Equal(before, PokemonReference.Search(3, "mudk", 8));
        Assert.Single(before);
    }

    [Fact]
    public void TheCatalogueListsTheReferenceCardOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("pokemon-reference");
        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        var teachable = FeatureCatalogue.Find("reference-teachable");
        Assert.NotNull(teachable);
        Assert.Equal(FeatureHome.GamePage, teachable.Home);
        Assert.Equal(FeatureKind.Comfort, teachable.Kind);
    }
}
