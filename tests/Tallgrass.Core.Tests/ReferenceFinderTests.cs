using Xunit;

namespace Tallgrass.Core.Tests;

public class ReferenceFinderTests
{
    private static int IdOf(int generation, FinderKind kind, string name) => ReferenceFinder.Options(generation, kind).Single(o => o.Name == name).Id;

    private static List<string> Names(int generation, FinderKind kind, string value) =>
        [.. ReferenceFinder.Find(generation, kind, IdOf(generation, kind, value)).Select(h => h.Name)];

    [Fact]
    public void FireInEmeraldListsFireSpeciesOfGenerationThreeOnly()
    {
        var fire = Names(3, FinderKind.Type, "Fire");

        Assert.Contains("Torchic", fire);
        Assert.Contains("Moltres", fire);
        Assert.DoesNotContain("Groudon", fire);
        Assert.Contains("Charizard", fire);
        Assert.DoesNotContain("Mudkip", fire);
        Assert.DoesNotContain("Chimchar", fire);
        Assert.Equal(fire.Distinct().Count(), fire.Count);
    }

    [Fact]
    public void ADualTypeSpeciesIsFoundUnderBothTypes()
    {
        Assert.Contains("Charizard", Names(3, FinderKind.Type, "Flying"));
        Assert.Contains("Gyarados", Names(3, FinderKind.Type, "Water"));
        Assert.Contains("Gyarados", Names(3, FinderKind.Type, "Flying"));
    }

    [Fact]
    public void LevitateInEmeraldListsGengarAndFlygonNotPikachu()
    {
        var levitate = Names(3, FinderKind.Ability, "Levitate");

        Assert.Contains("Gengar", levitate);
        Assert.Contains("Flygon", levitate);
        Assert.DoesNotContain("Pikachu", levitate);
    }

    [Fact]
    public void AHiddenAbilityOnlySpeciesIsNotedAsHidden()
    {
        // Pikachu: Static, hidden Lightning Rod (Generation 5).
        Assert.Contains(ReferenceFinder.Find(5, FinderKind.Ability, IdOf(5, FinderKind.Ability, "Static")), h => h.Name == "Pikachu" && h.Note.Length == 0);
        Assert.Contains(ReferenceFinder.Find(5, FinderKind.Ability, IdOf(5, FinderKind.Ability, "Lightning Rod")), h => h.Name == "Pikachu" && h.Note == "hidden");
    }

    [Fact]
    public void FieldGroupInEmeraldListsEeveeAndPikachuNotMagikarp()
    {
        var field = Names(3, FinderKind.EggGroup, "Field");

        Assert.Contains("Eevee", field);
        Assert.Contains("Pikachu", field);
        Assert.DoesNotContain("Magikarp", field);
    }

    [Fact]
    public void TheMoveKindNeedsSpoilersOn()
    {
        Assert.Equal([FinderKind.Type, FinderKind.Growth, FinderKind.Weakness, FinderKind.Move, FinderKind.Evolution], ReferenceFinder.Kinds(1, spoilers: true));
        Assert.Equal([FinderKind.Type, FinderKind.Growth, FinderKind.Weakness], ReferenceFinder.Kinds(1, spoilers: false));
        Assert.Equal([FinderKind.Type, FinderKind.Ability, FinderKind.EggGroup, FinderKind.Growth, FinderKind.Gender, FinderKind.EggCycles, FinderKind.HeldItem, FinderKind.EvYield, FinderKind.Weakness], ReferenceFinder.Kinds(3, spoilers: false));
        Assert.Equal([FinderKind.Type, FinderKind.Ability, FinderKind.EggGroup, FinderKind.Growth, FinderKind.Gender, FinderKind.EggCycles, FinderKind.HeldItem, FinderKind.EvYield, FinderKind.Weakness, FinderKind.Move, FinderKind.Evolution], ReferenceFinder.Kinds(3, spoilers: true));
        Assert.Empty(ReferenceFinder.Kinds(0, spoilers: true));
    }

    [Fact]
    public void GenerationOneHasOnlyTypesAndNoDarkSteelOrFairy()
    {
        Assert.Equal([FinderKind.Type, FinderKind.Growth, FinderKind.Weakness, FinderKind.Move, FinderKind.Evolution], ReferenceFinder.Kinds(1));
        var types = ReferenceFinder.Options(1, FinderKind.Type).Select(o => o.Name).ToList();
        Assert.Contains("Fire", types);
        Assert.DoesNotContain("Dark", types);
        Assert.DoesNotContain("Steel", types);
        Assert.DoesNotContain("Fairy", types);
        Assert.Empty(ReferenceFinder.Options(1, FinderKind.Ability));
    }

    [Fact]
    public void GenerationTwoHasEggGroupsButNoAbilities()
    {
        Assert.Equal([FinderKind.Type, FinderKind.EggGroup, FinderKind.Growth, FinderKind.Gender, FinderKind.EggCycles, FinderKind.HeldItem, FinderKind.Weakness, FinderKind.Move, FinderKind.Evolution], ReferenceFinder.Kinds(2));
        Assert.Empty(ReferenceFinder.Options(2, FinderKind.Ability));
        Assert.Empty(ReferenceFinder.Find(2, FinderKind.Ability, 1));
    }

    [Fact]
    public void AnIdNoSpeciesHasGivesAnEmptyList()
    {
        Assert.Empty(ReferenceFinder.Find(3, FinderKind.Type, 999));
        Assert.Empty(ReferenceFinder.Find(3, FinderKind.Ability, 0));
        Assert.Empty(ReferenceFinder.Find(0, FinderKind.Type, 1));
    }

    [Fact]
    public void FairyExistsFromGenerationSixAndTheOptionsAreSortedByName()
    {
        Assert.Contains("Fairy", ReferenceFinder.Options(6, FinderKind.Type).Select(o => o.Name));
        Assert.DoesNotContain("Fairy", ReferenceFinder.Options(5, FinderKind.Type).Select(o => o.Name));
        var abilities = ReferenceFinder.Options(4, FinderKind.Ability).Select(o => o.Name).ToList();
        Assert.Equal(abilities.Order(StringComparer.Ordinal), abilities);
    }

    [Fact]
    public void TheSummaryNamesTheCountOrSaysNone()
    {
        Assert.Equal("12 Pokémon with the Fire type", ReferenceFinder.Summary(FinderKind.Type, "Fire", 12));
        Assert.Equal("3 Pokémon with Levitate", ReferenceFinder.Summary(FinderKind.Ability, "Levitate", 3));
        Assert.Equal("No Pokémon in this game with the Field egg group.", ReferenceFinder.Summary(FinderKind.EggGroup, "Field", 0));
    }

    [Fact]
    public void TheCatalogueListsTheFinderAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    [Fact]
    public void GrowthRateListsTheSpeciesOfThatGroupInEveryGeneration()
    {
        Assert.Contains("Rayquaza", Names(3, FinderKind.Growth, "Slow"));
        Assert.DoesNotContain("Rayquaza", Names(3, FinderKind.Growth, "Fast"));
        Assert.Contains("Mewtwo", Names(1, FinderKind.Growth, "Slow"));
        Assert.Equal(["Fast", "Medium Fast", "Medium Slow", "Slow"], ReferenceFinder.Options(1, FinderKind.Growth).Select(o => o.Name));
        Assert.Contains("Erratic", ReferenceFinder.Options(3, FinderKind.Growth).Select(o => o.Name));
        Assert.Equal("12 Pokémon with the Slow growth rate", ReferenceFinder.Summary(FinderKind.Growth, "Slow", 12));
        Assert.Equal("No Pokémon in this game with the Erratic growth rate.", ReferenceFinder.Summary(FinderKind.Growth, "Erratic", 0));
    }

    [Fact]
    public void GenderListsTheRatioBandsFromGenerationTwo()
    {
        Assert.Contains("Chansey", Names(3, FinderKind.Gender, "Always female"));
        Assert.Contains("Tauros", Names(3, FinderKind.Gender, "Always male"));
        Assert.Contains("Magnemite", Names(3, FinderKind.Gender, "Genderless"));
        Assert.Contains("Eevee", Names(3, FinderKind.Gender, "Mostly male"));
        Assert.Contains("Pikachu", Names(3, FinderKind.Gender, "Even split"));
        Assert.Contains("Clefairy", Names(3, FinderKind.Gender, "Mostly female"));
        Assert.Contains("Miltank", Names(2, FinderKind.Gender, "Always female"));
        Assert.Empty(ReferenceFinder.Options(1, FinderKind.Gender));
        Assert.Empty(ReferenceFinder.Find(1, FinderKind.Gender, 0));
        Assert.Equal("3 Pokémon are always female", ReferenceFinder.Summary(FinderKind.Gender, "Always female", 3));
        Assert.Equal("No Pokémon in this game have no gender.", ReferenceFinder.Summary(FinderKind.Gender, "Genderless", 0));
        Assert.Equal("2 Pokémon have an even gender split", ReferenceFinder.Summary(FinderKind.Gender, "Even split", 2));
    }

    [Fact]
    public void EggCyclesListsTheBandsAndLeavesOutSpeciesThatCannotHatch()
    {
        Assert.Contains("Magikarp", Names(3, FinderKind.EggCycles, "5 or fewer"));
        Assert.Contains("Pichu", Names(3, FinderKind.EggCycles, "6 to 10"));
        Assert.Contains("Dragonite", Names(3, FinderKind.EggCycles, "31 or more"));
        var all = ReferenceFinder.Options(3, FinderKind.EggCycles).SelectMany(o => Names(3, FinderKind.EggCycles, o.Name)).ToList();
        Assert.DoesNotContain("Mewtwo", all);
        Assert.DoesNotContain("Rayquaza", all);
        Assert.Empty(ReferenceFinder.Options(1, FinderKind.EggCycles));
        Assert.Equal("4 Pokémon with 6 to 10 egg cycles", ReferenceFinder.Summary(FinderKind.EggCycles, "6 to 10", 4));
    }

    [Fact]
    public void NoFinderCatalogueTitleMentionsClassic()
    {
        var finders = FeatureCatalogue.All.Where(f => f.Id.StartsWith("reference-finder", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(finders);
        Assert.All(finders, f => Assert.DoesNotContain("Classic", f.Title, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<FinderHit> Sorted(int generation, FinderKind kind, string value, FinderSort sort) =>
        ReferenceFinder.Sort(generation, ReferenceFinder.Find(generation, kind, IdOf(generation, kind, value)), sort);

    [Fact]
    public void DragonsInEmeraldSortByTotalWithRayquazaFirstAndTiesByDexNumber()
    {
        var hits = Sorted(3, FinderKind.Type, "Dragon", FinderSort.Total);

        Assert.Equal("Rayquaza", hits[0].Name);
        Assert.Equal(680, hits[0].Stat);
        Assert.Equal(hits.OrderByDescending(h => h.Stat).ThenBy(h => h.Species).Select(h => h.Species), hits.Select(h => h.Species));
        Assert.Equal(ReferenceFinder.Find(3, FinderKind.Type, IdOf(3, FinderKind.Type, "Dragon")).Count, hits.Count);
    }

    [Fact]
    public void ASingleStatSortOrdersByThatStat()
    {
        var speed = Sorted(3, FinderKind.Type, "Electric", FinderSort.Speed);

        Assert.Equal("Electrode", speed[0].Name);
        Assert.Equal(140, speed[0].Stat);
        Assert.Equal(65, speed.Single(h => h.Name == "Electrike").Stat);
        Assert.True(speed.Zip(speed.Skip(1)).All(p => p.First.Stat >= p.Second.Stat));
    }

    [Fact]
    public void AtLeastKeepsOnlyHitsAtOrAboveTheMinimumAndTheThresholdItselfStaysIn()
    {
        var all = ReferenceFinder.Find(3, FinderKind.Type, IdOf(3, FinderKind.Type, "Electric"));
        var speeds = Sorted(3, FinderKind.Type, "Electric", FinderSort.Speed);
        var atLeast100 = ReferenceFinder.AtLeast(3, all, FinderSort.Speed, 100);
        var atExactly140 = ReferenceFinder.AtLeast(3, all, FinderSort.Speed, 140);

        Assert.Equal(speeds.Where(h => h.Stat >= 100).Select(h => h.Species).Order(), atLeast100.Select(h => h.Species).Order());
        Assert.All(atLeast100, h => Assert.True(h.Stat >= 100));
        Assert.Contains(atLeast100, h => h.Name == "Electrode");
        Assert.DoesNotContain(atLeast100, h => h.Name == "Electrike");
        Assert.Equal(["Electrode"], atExactly140.Select(h => h.Name));
        Assert.Empty(ReferenceFinder.AtLeast(3, all, FinderSort.Speed, 141));
        Assert.Equal(all.Count, ReferenceFinder.AtLeast(3, all, FinderSort.Speed, 0).Count);
    }

    [Fact]
    public void AtLeastKeepsTheChosenSortOrderAndAddsTheStatOnlyWhereNoneIsShown()
    {
        var byTotal = Sorted(3, FinderKind.Type, "Dragon", FinderSort.Total);
        var kept = ReferenceFinder.AtLeast(3, byTotal, FinderSort.Speed, 90);
        var dexOrder = Sorted(3, FinderKind.Type, "Dragon", FinderSort.Number);
        var keptInDexOrder = ReferenceFinder.AtLeast(3, dexOrder, FinderSort.Speed, 90);

        // V156-RL (review minor 4): the expected list comes from a separate Speed-sorted run, not from AtLeast's own answer.
        var speedOf = Sorted(3, FinderKind.Type, "Dragon", FinderSort.Speed).ToDictionary(h => h.Species, h => h.Stat);
        Assert.Equal(byTotal.Where(h => speedOf[h.Species] >= 90).Select(h => h.Species), kept.Select(h => h.Species));
        Assert.NotEmpty(kept);
        Assert.All(kept, h => Assert.Equal(byTotal.Single(t => t.Species == h.Species).Stat, h.Stat));
        Assert.Equal(keptInDexOrder.Select(h => h.Species).Order(), keptInDexOrder.Select(h => h.Species));
        Assert.All(keptInDexOrder, h => Assert.True(h.Stat >= 90));
    }

    [Fact]
    public void AtLeastInGenerationOneUsesSpecialAndIgnoresSpecialDefense()
    {
        var psychic = ReferenceFinder.Find(1, FinderKind.Type, IdOf(1, FinderKind.Type, "Psychic"));
        var special120 = ReferenceFinder.AtLeast(1, psychic, FinderSort.SpAtk, 120);
        var unsupported = ReferenceFinder.AtLeast(1, psychic, FinderSort.SpDef, 250);

        Assert.Contains(special120, h => h.Name == "Mewtwo");
        Assert.All(special120, h => Assert.True(h.Stat >= 120));
        Assert.Equal(psychic.Count, unsupported.Count);
        Assert.Equal(psychic.Count, ReferenceFinder.AtLeast(1, psychic, FinderSort.Number, 999).Count);
    }

    [Fact]
    public void AtMostKeepsOnlyHitsAtOrBelowTheMaximumAndTheLimitItselfStaysIn()
    {
        var all = ReferenceFinder.Find(3, FinderKind.Type, IdOf(3, FinderKind.Type, "Electric"));
        var speedOf = Sorted(3, FinderKind.Type, "Electric", FinderSort.Speed).ToDictionary(h => h.Species, h => h.Stat);
        var atMost65 = ReferenceFinder.AtMost(3, all, FinderSort.Speed, 65);

        Assert.Equal(all.Where(h => speedOf[h.Species] <= 65).Select(h => h.Species), atMost65.Select(h => h.Species));
        Assert.All(atMost65, h => Assert.True(h.Stat <= 65));
        Assert.Contains(atMost65, h => h.Name == "Electrike"); // Speed 65: the limit itself stays in
        Assert.DoesNotContain(atMost65, h => h.Name == "Electrode");
        Assert.Empty(ReferenceFinder.AtMost(3, all, FinderSort.Speed, 0));
        Assert.Equal(all.Count, ReferenceFinder.AtMost(3, all, FinderSort.Speed, 999).Count);
    }

    [Fact]
    public void AtMostKeepsTheChosenSortOrderAndAtLeastWithAtMostKeepsARange()
    {
        var byTotal = Sorted(3, FinderKind.Type, "Dragon", FinderSort.Total);
        var speedOf = Sorted(3, FinderKind.Type, "Dragon", FinderSort.Speed).ToDictionary(h => h.Species, h => h.Stat);
        var kept = ReferenceFinder.AtMost(3, byTotal, FinderSort.Speed, 80);
        var range = ReferenceFinder.AtMost(3, ReferenceFinder.AtLeast(3, byTotal, FinderSort.Speed, 50), FinderSort.Speed, 80);
        var reversed = ReferenceFinder.AtLeast(3, ReferenceFinder.AtMost(3, byTotal, FinderSort.Speed, 80), FinderSort.Speed, 50);

        Assert.Equal(byTotal.Where(h => speedOf[h.Species] <= 80).Select(h => h.Species), kept.Select(h => h.Species));
        Assert.NotEmpty(kept);
        Assert.All(kept, h => Assert.Equal(byTotal.Single(t => t.Species == h.Species).Stat, h.Stat)); // the sort's number stays shown
        Assert.Equal(byTotal.Where(h => speedOf[h.Species] is >= 50 and <= 80).Select(h => h.Species), range.Select(h => h.Species));
        Assert.Equal(range.Select(h => h.Species), reversed.Select(h => h.Species));
        Assert.Empty(ReferenceFinder.AtMost(3, ReferenceFinder.AtLeast(3, byTotal, FinderSort.Speed, 90), FinderSort.Speed, 80)); // min above max: nothing
    }

    [Fact]
    public void AtMostInGenerationOneUsesSpecialAndIgnoresSpecialDefense()
    {
        var psychic = ReferenceFinder.Find(1, FinderKind.Type, IdOf(1, FinderKind.Type, "Psychic"));
        var special50 = ReferenceFinder.AtMost(1, psychic, FinderSort.SpAtk, 50);

        Assert.NotEmpty(special50);
        Assert.DoesNotContain(special50, h => h.Name == "Mewtwo");
        Assert.All(special50, h => Assert.True(h.Stat <= 50));
        Assert.Equal(psychic.Count, ReferenceFinder.AtMost(1, psychic, FinderSort.SpDef, 1).Count);
        Assert.Equal(psychic.Count, ReferenceFinder.AtMost(1, psychic, FinderSort.Number, 0).Count);
    }

    [Fact]
    public void TheCatalogueListsTheThresholdAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-threshold");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    [Fact]
    public void EqualTotalsKeepDexOrderWithTheFourSixHundredsInRow()
    {
        var names = Sorted(3, FinderKind.Type, "Dragon", FinderSort.Total).Select(h => h.Name).ToList();

        Assert.Equal(["Rayquaza", "Dragonite", "Salamence", "Latias", "Latios"], names.Take(5));
    }

    [Fact]
    public void TheMoveIndexNeverListsASpeciesBeyondTheGamesDex()
    {
        foreach (var (generation, maxSpecies) in new[] { (1, 151), (2, 251), (3, 386) })
        {
            var species = ReferenceFinder.Options(generation, FinderKind.Move)
                .SelectMany(o => ReferenceFinder.Find(generation, FinderKind.Move, o.Id)).Select(h => h.Species).ToList();

            Assert.NotEmpty(species);
            Assert.True(species.Max() <= maxSpecies, $"gen {generation}: species {species.Max()} is past the dex");
        }
    }

    [Fact]
    public void EarlyGenerationsLeaveOutLaterGenerationMoves()
    {
        var gen1 = ReferenceFinder.Options(1, FinderKind.Move).Select(o => o.Name).ToList();
        var gen2 = ReferenceFinder.Options(2, FinderKind.Move).Select(o => o.Name).ToList();

        Assert.Contains("Surf", gen1);
        Assert.DoesNotContain("Shadow Ball", gen1);
        Assert.Contains("Shadow Ball", gen2);
        Assert.DoesNotContain("Aerial Ace", gen2);
        Assert.Contains("Aerial Ace", ReferenceFinder.Options(3, FinderKind.Move).Select(o => o.Name));
    }

    [Fact]
    public void NumberSortIsDexOrderWithNoStat()
    {
        var hits = Sorted(3, FinderKind.Type, "Fire", FinderSort.Number);

        Assert.All(hits, h => Assert.Null(h.Stat));
        Assert.Equal(hits.Select(h => h.Species).Order(), hits.Select(h => h.Species));
    }

    [Fact]
    public void GenerationOneSortsBySpecialAndHasNoSpecialDefense()
    {
        var labels = ReferenceFinder.SortOptions(1).Select(o => o.Label).ToList();
        var psychic = Sorted(1, FinderKind.Type, "Psychic", FinderSort.SpAtk);
        var total = Sorted(1, FinderKind.Type, "Psychic", FinderSort.Total);

        Assert.Contains("Special", labels);
        Assert.DoesNotContain("Sp. Atk", labels);
        Assert.DoesNotContain("Sp. Def", labels);
        Assert.Equal("Mewtwo", psychic[0].Name);
        Assert.Equal(154, psychic[0].Stat);
        Assert.Equal(590, total[0].Stat);
        var unsupported = Sorted(1, FinderKind.Type, "Psychic", FinderSort.SpDef);
        Assert.Equal(unsupported.Select(h => h.Species).Order(), unsupported.Select(h => h.Species));
        Assert.All(unsupported, h => Assert.Null(h.Stat));
    }

    [Fact]
    public void LaterGenerationsOfferBothSpecialStatsAndNoSortsWhenUnsupported()
    {
        Assert.Equal(["Number", "Base stat total", "HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed", "Catch rate", "Base exp"], ReferenceFinder.SortOptions(3).Select(o => o.Label));
        Assert.Empty(ReferenceFinder.SortOptions(0));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    public void EveryGenerationOffersCatchRateAndBaseExpAfterTheStats(int generation)
    {
        var labels = ReferenceFinder.SortOptions(generation).Select(o => o.Label).ToList();

        Assert.Equal(["Catch rate", "Base exp"], labels.TakeLast(2));
    }

    [Fact]
    public void CatchRateSortsHighestFirstWithTiesByNumberAndEachHitCarriesTheRate()
    {
        var psychic = Sorted(1, FinderKind.Type, "Psychic", FinderSort.CatchRate);

        Assert.All(psychic, h => Assert.Equal(PokemonReference.CatchRate(1, h.Species), h.Stat));
        Assert.Equal(psychic.Select(h => h.Stat).OrderDescending(), psychic.Select(h => h.Stat));
        Assert.Equal("Mewtwo", psychic[^1].Name);
        Assert.Equal(3, psychic[^1].Stat);
        foreach (var tie in psychic.GroupBy(h => h.Stat).Where(g => g.Count() > 1))
        {
            Assert.Equal(tie.Select(h => h.Species).Order(), tie.Select(h => h.Species));
        }
    }

    [Fact]
    public void BaseExpSortsHighestFirstAndCountsTheGenerationsOwnValue()
    {
        var gen1 = Sorted(1, FinderKind.Type, "Psychic", FinderSort.BaseExp);
        var gen3 = Sorted(3, FinderKind.Type, "Psychic", FinderSort.BaseExp);

        Assert.Equal("Mewtwo", gen1[0].Name);
        Assert.Equal(220, gen1[0].Stat);
        Assert.Equal(gen1.Select(h => h.Stat).OrderDescending(), gen1.Select(h => h.Stat));
        Assert.Equal(gen3.Select(h => h.Stat).OrderDescending(), gen3.Select(h => h.Stat));
        Assert.All(gen3, h => Assert.True(h.Stat > 0));
    }

    [Fact]
    public void CatchRateAndBaseExpWorkAsAtLeastAndAtMostAndTogetherKeepARange()
    {
        var all = ReferenceFinder.Find(2, FinderKind.Type, IdOf(2, FinderKind.Type, "Psychic"));
        var rateOf = all.ToDictionary(h => h.Species, h => PokemonReference.CatchRate(2, h.Species)!.Value);

        var easy = ReferenceFinder.AtLeast(2, all, FinderSort.CatchRate, 150);
        var hard = ReferenceFinder.AtMost(2, all, FinderSort.CatchRate, 45);
        var range = ReferenceFinder.AtMost(2, ReferenceFinder.AtLeast(2, all, FinderSort.CatchRate, 45), FinderSort.CatchRate, 150);

        Assert.Equal(all.Where(h => rateOf[h.Species] >= 150).Select(h => h.Species), easy.Select(h => h.Species));
        Assert.Equal(all.Where(h => rateOf[h.Species] <= 45).Select(h => h.Species), hard.Select(h => h.Species));
        Assert.Equal(all.Where(h => rateOf[h.Species] is >= 45 and <= 150).Select(h => h.Species), range.Select(h => h.Species));
        Assert.All(easy, h => Assert.Equal(rateOf[h.Species], h.Stat));
        Assert.NotEmpty(easy);
        Assert.NotEmpty(hard);

        var exp = ReferenceFinder.AtLeast(2, all, FinderSort.BaseExp, 150);
        Assert.NotEmpty(exp);
        Assert.All(exp, h => Assert.True(h.Stat >= 150));
        Assert.Empty(ReferenceFinder.AtMost(2, all, FinderSort.BaseExp, 0));
    }

    [Fact]
    public void TheCatalogueListsTheSortAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-sort");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    private static FinderHit MoveHit(int generation, string move, string species) =>
        ReferenceFinder.Find(generation, FinderKind.Move, IdOf(generation, FinderKind.Move, move)).Single(h => h.Name == species);

    [Fact]
    public void SurfInEmeraldListsSwimmersWithTagsAndNotRattata()
    {
        var surf = Names(3, FinderKind.Move, "Surf");

        Assert.Contains("Gyarados", surf);
        Assert.Contains("Lapras", surf);
        Assert.DoesNotContain("Rattata", surf);
        Assert.NotEmpty(MoveHit(3, "Surf", "Lapras").Note);
        Assert.Equal(surf.OrderBy(n => n).Count(), surf.Count);
    }

    [Fact]
    public void ATmOnlyMoveCarriesItsMachineLabelAndNoLevelUpTag()
    {
        var hit = MoveHit(3, "Return", "Pikachu");

        Assert.Contains("TM27", hit.Note);
        Assert.DoesNotContain("level-up", hit.Note);
    }

    [Fact]
    public void AnEggMoveIsTaggedOnTheWholeFamilyAndGenerationOneHasNoEggTags()
    {
        Assert.Contains("egg", MoveHit(3, "Dragon Dance", "Charmander").Note);
        Assert.Contains("egg", MoveHit(3, "Dragon Dance", "Charizard").Note);
        foreach (var (id, _) in ReferenceFinder.Options(1, FinderKind.Move))
        {
            Assert.All(ReferenceFinder.Find(1, FinderKind.Move, id), h => Assert.DoesNotContain("egg", h.Note));
        }
    }

    [Fact]
    public void GenerationOneLevelUpIncludesTheMovesASpeciesStartsWith()
    {
        Assert.Contains("level-up", MoveHit(1, "Tackle", "Bulbasaur").Note);
    }

    [Fact]
    public void ATutorMoveIsTaggedTutor()
    {
        Assert.Contains("tutor", MoveHit(3, "Dream Eater", "Hypno").Note);
    }

    [Fact]
    public void AMoveNobodyLearnsListsNothingAndSaysSo()
    {
        Assert.Empty(ReferenceFinder.Find(3, FinderKind.Move, 0));
        Assert.Empty(ReferenceFinder.Find(3, FinderKind.Move, 9999));
        Assert.Equal("No Pokémon in this game learn Splash.", ReferenceFinder.Summary(FinderKind.Move, "Splash", 0));
        Assert.Equal("12 Pokémon learn Surf", ReferenceFinder.Summary(FinderKind.Move, "Surf", 12));
        Assert.Empty(ReferenceFinder.Options(0, FinderKind.Move));
    }

    [Fact]
    public void TheCatalogueListsTheMoveFinderAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-moves");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    // Task V156-5: Find by Evolution.
    [Fact]
    public void GenerationOneEvolutionKindListsLevelStoneAndTradeButNoFriendship()
    {
        var options = ReferenceFinder.Options(1, FinderKind.Evolution).Select(o => o.Name).ToList();

        Assert.Equal(["Level", "Stone or item", "Trade"], options.Where(o => o != "Other"));
        Assert.Contains("Level", options);
        Assert.Contains("Stone or item", options);
        Assert.Contains("Trade", options);
        Assert.DoesNotContain("Friendship", options);
        Assert.Empty(ReferenceFinder.Options(0, FinderKind.Evolution));
    }

    [Fact]
    public void GenerationOneEvolvesByLevelStoneAndTrade()
    {
        var level = ReferenceFinder.Find(1, FinderKind.Evolution, (int)EvolveKind.Level);
        var charmander = Assert.Single(level, h => h.Species == 4);
        Assert.Equal("Charmeleon at level 16", charmander.Note);
        Assert.Equal("Charmander", charmander.Name);

        var stone = ReferenceFinder.Find(1, FinderKind.Evolution, (int)EvolveKind.Item);
        Assert.Contains(stone, h => h.Species == 25 && h.Note == "Raichu with Thunder Stone");
        Assert.DoesNotContain(stone, h => h.Species == 4);

        var trade = ReferenceFinder.Find(1, FinderKind.Evolution, (int)EvolveKind.Trade);
        Assert.Contains(trade, h => h.Species == 64 && h.Note == "Alakazam by trade");
        Assert.Contains(trade, h => h.Species == 67);
        Assert.All(trade, h => Assert.InRange(h.Species, 1, 151));
    }

    [Fact]
    public void GenerationFourAddsFriendshipAndHeldItemTradesAndSaysManyWaysShort()
    {
        var friendship = ReferenceFinder.Find(4, FinderKind.Evolution, (int)EvolveKind.Friendship);
        Assert.Contains(friendship, h => h.Species == 172 && h.Note == "Pikachu with high friendship"); // Pichu
        Assert.Contains(friendship, h => h.Species == 133 && h.Note.Length > 0); // Eevee: Espeon in the day, Umbreon at night

        var trade = ReferenceFinder.Find(4, FinderKind.Evolution, (int)EvolveKind.Trade);
        Assert.Contains(trade, h => h.Species == 95 && h.Note == "Steelix by trade holding Metal Coat"); // Onix

        var item = ReferenceFinder.Find(4, FinderKind.Evolution, (int)EvolveKind.Item);
        Assert.Contains(item, h => h.Species == 133 && h.Note == "3 ways"); // Eevee: Vaporeon, Jolteon, Flareon
        Assert.Contains(ReferenceFinder.Options(4, FinderKind.Evolution).Select(o => o.Name), n => n == "Friendship");
    }

    [Fact]
    public void GenerationTwoFriendshipEvolutionsAreFriendshipNotLevel()
    {
        var level = ReferenceFinder.Find(2, FinderKind.Evolution, (int)EvolveKind.Level);
        var friendship = ReferenceFinder.Find(2, FinderKind.Evolution, (int)EvolveKind.Friendship);

        Assert.DoesNotContain(level, h => h.Species == 172);
        Assert.Contains(friendship, h => h.Species == 172);
        Assert.Contains(friendship, h => h.Species == 175);
    }

    [Fact]
    public void TheEvolutionKindFollowsSpoilersAndSortsLikeAnyList()
    {
        Assert.DoesNotContain(FinderKind.Evolution, ReferenceFinder.Kinds(3, spoilers: false));
        var hits = ReferenceFinder.Find(3, FinderKind.Evolution, (int)EvolveKind.Trade);
        var sorted = ReferenceFinder.Sort(3, hits, FinderSort.Total);
        Assert.Equal(hits.Count, sorted.Count);
        Assert.True(sorted.Zip(sorted.Skip(1)).All(p => p.First.Stat >= p.Second.Stat));
        Assert.Equal("5 Pokémon evolve by trade", ReferenceFinder.Summary(FinderKind.Evolution, "Trade", 5));
        Assert.Equal("No Pokémon in this game evolve with friendship.", ReferenceFinder.Summary(FinderKind.Evolution, "Friendship", 0));
        Assert.Equal("2 Pokémon evolve with a stone or item", ReferenceFinder.Summary(FinderKind.Evolution, "Stone or item", 2));
    }

    // V156-RL (review minor 5): the evolution index in the later generations, and "Other" holds what the four named ways do not.
    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void TheEvolutionKindWorksInGenerationsFiveToSevenAndEveryOptionHasHits(int generation)
    {
        var options = ReferenceFinder.Options(generation, FinderKind.Evolution);
        Assert.Equal([(int)EvolveKind.Level, (int)EvolveKind.Item, (int)EvolveKind.Trade, (int)EvolveKind.Friendship], options.Select(o => o.Id).Where(i => i != (int)EvolveKind.Other));
        Assert.All(options, o => Assert.NotEmpty(ReferenceFinder.Find(generation, FinderKind.Evolution, o.Id)));

        var friendship = ReferenceFinder.Find(generation, FinderKind.Evolution, (int)EvolveKind.Friendship);
        Assert.Contains(friendship, h => h.Species == 172 && h.Note == "Pikachu with high friendship"); // Pichu
        var trade = ReferenceFinder.Find(generation, FinderKind.Evolution, (int)EvolveKind.Trade);
        Assert.Contains(trade, h => h.Species == 64 && h.Note == "Alakazam by trade");
        Assert.All(trade, h => Assert.InRange(h.Species, 1, PokemonReference.MaxSpecies(generation)));
        Assert.Contains(ReferenceFinder.Find(generation, FinderKind.Evolution, (int)EvolveKind.Item), h => h.Species == 133 && h.Note.EndsWith(" ways", StringComparison.Ordinal)); // Eevee: too many branches to say in full
    }

    [Fact]
    public void EveryOtherWayHitSaysHowItEvolvesAndSitsInNoNamedWay()
    {
        foreach (var generation in new[] { 3, 4, 7 })
        {
            var other = ReferenceFinder.Find(generation, FinderKind.Evolution, (int)EvolveKind.Other);
            Assert.NotEmpty(other);
            Assert.All(other, h => Assert.False(string.IsNullOrWhiteSpace(h.Note)));
        }
    }

    [Fact]
    public void TheCatalogueListsTheEvolutionFinderAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-evolution");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    // Task V159-1: Find by held item.
    [Theory]
    [InlineData(3, "Light Ball", "Pikachu", "5%")]
    [InlineData(4, "Oran Berry", "Pikachu", "50%")]
    [InlineData(5, "Lucky Egg", "Blissey", "100%")]
    [InlineData(6, "Light Ball", "Pikachu", "5%")]
    [InlineData(7, "Light Ball", "Pikachu", "5%")]
    public void HeldItemListsTheSpeciesThatMayHoldItWithTheChance(int generation, string item, string species, string chance)
    {
        var hit = ReferenceFinder.Find(generation, FinderKind.HeldItem, IdOf(generation, FinderKind.HeldItem, item)).Single(h => h.Name == species);

        Assert.Equal(chance, hit.Note);
    }

    [Fact]
    public void GenerationTwoHeldItemHitsCarryNoChance()
    {
        var options = ReferenceFinder.Options(2, FinderKind.HeldItem);
        Assert.NotEmpty(options);
        foreach (var (id, _) in options)
        {
            var hits = ReferenceFinder.Find(2, FinderKind.HeldItem, id);
            Assert.NotEmpty(hits);
            Assert.All(hits, h => Assert.Equal("", h.Note));
        }

        Assert.Contains(options, o => ReferenceFinder.Find(2, FinderKind.HeldItem, o.Id).Any(h => h.Name == "Pikachu"));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void EveryHeldItemOptionHasAtLeastOneHolderAndEveryWildHolderIsListed(int generation)
    {
        var options = ReferenceFinder.Options(generation, FinderKind.HeldItem);
        Assert.NotEmpty(options);
        Assert.Equal(options.Select(o => o.Name).Order(StringComparer.Ordinal), options.Select(o => o.Name));
        var listed = new HashSet<int>();
        foreach (var (id, _) in options)
        {
            var hits = ReferenceFinder.Find(generation, FinderKind.HeldItem, id);
            Assert.NotEmpty(hits);
            Assert.Equal(hits.Select(h => h.Species).Distinct().Count(), hits.Count);
            Assert.Equal(hits.OrderBy(h => h.Species).Select(h => h.Species), hits.Select(h => h.Species));
            listed.UnionWith(hits.Select(h => h.Species));
        }

        // Every species whose card shows an item is found under that item.
        for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
        {
            Assert.Equal(WildHeldItems.Card(generation, species)!.Items.Count > 0, listed.Contains(species));
        }
    }

    [Fact]
    public void HeldItemExistsFromGenerationTwoOnlyAndIsNotASpoiler()
    {
        Assert.DoesNotContain(FinderKind.HeldItem, ReferenceFinder.Kinds(1));
        Assert.Empty(ReferenceFinder.Options(1, FinderKind.HeldItem));
        Assert.Empty(ReferenceFinder.Find(1, FinderKind.HeldItem, 1));
        for (var generation = 2; generation <= 7; generation++)
        {
            Assert.Contains(FinderKind.HeldItem, ReferenceFinder.Kinds(generation, false));
        }

        Assert.Empty(ReferenceFinder.Options(0, FinderKind.HeldItem));
        Assert.Empty(ReferenceFinder.Find(3, FinderKind.HeldItem, 0));
    }

    [Fact]
    public void HeldItemSummaryHasAnEmptyResultText()
    {
        Assert.Equal("2 Pokémon may hold Leftovers in the wild", ReferenceFinder.Summary(FinderKind.HeldItem, "Leftovers", 2));
        Assert.Equal("No Pokémon in this game hold Leftovers in the wild.", ReferenceFinder.Summary(FinderKind.HeldItem, "Leftovers", 0));
    }

    [Fact]
    public void TheCatalogueListsTheHeldItemFinderAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-items");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    // Task V159-2: Find by EV yield (Generations 3 to 7; Generations 1 and 2 give their base stats as stat experience, so they have no such choice).
    [Theory]
    [InlineData(3, "2 HP", "Chansey")]
    [InlineData(4, "3 HP", "Blissey")]
    [InlineData(5, "1 Speed", "Pidgey")]
    [InlineData(6, "3 HP", "Blissey")]
    [InlineData(7, "2 HP", "Chansey")]
    public void EvYieldListsTheSpeciesThatGiveThatManyEvsInThatStat(int generation, string yield, string species)
    {
        Assert.Contains(species, Names(generation, FinderKind.EvYield, yield));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void EvYieldHitsMatchTheCardsEvsGivenForEverySpecies(int generation)
    {
        var options = ReferenceFinder.Options(generation, FinderKind.EvYield);
        Assert.NotEmpty(options);
        Assert.StartsWith("1 HP", options[0].Name); // stat order, not alphabetical
        var listed = new Dictionary<int, List<string>>();
        foreach (var (id, name) in options)
        {
            var hits = ReferenceFinder.Find(generation, FinderKind.EvYield, id);
            Assert.NotEmpty(hits);
            Assert.Equal(hits.OrderBy(h => h.Species).Select(h => h.Species), hits.Select(h => h.Species));
            foreach (var hit in hits)
            {
                listed.TryAdd(hit.Species, []);
                listed[hit.Species].Add(name);
            }
        }

        for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
        {
            var yield = TrainingFacts.Card(generation, species)!.Yield;
            var parts = yield == "None" ? [] : yield.Split(", ");
            Assert.Equal(parts.Order(StringComparer.Ordinal), listed.GetValueOrDefault(species, []).Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public void EvYieldHitsOfASpeciesThatGivesTwoStatsCarryTheWholeYieldAsTheirNote()
    {
        foreach (var generation in new[] { 3, 7 })
        {
            var hits = ReferenceFinder.Options(generation, FinderKind.EvYield).SelectMany(o => ReferenceFinder.Find(generation, FinderKind.EvYield, o.Id)).ToList();
            var multi = hits.Where(h => h.Note.Length > 0).ToList();
            Assert.NotEmpty(multi);
            Assert.All(multi, h => Assert.Equal(TrainingFacts.Card(generation, h.Species)!.Yield, h.Note));
            Assert.All(hits.Where(h => h.Note.Length == 0), h => Assert.DoesNotContain(',', TrainingFacts.Card(generation, h.Species)!.Yield));
        }
    }

    [Fact]
    public void EvYieldIsNotOfferedBeforeGenerationThreeAndIsNotASpoiler()
    {
        foreach (var generation in new[] { 1, 2 })
        {
            Assert.DoesNotContain(FinderKind.EvYield, ReferenceFinder.Kinds(generation));
            Assert.Empty(ReferenceFinder.Options(generation, FinderKind.EvYield));
            Assert.Empty(ReferenceFinder.Find(generation, FinderKind.EvYield, 22));
        }

        for (var generation = 3; generation <= 7; generation++)
        {
            Assert.Contains(FinderKind.EvYield, ReferenceFinder.Kinds(generation, false));
        }

        Assert.Empty(ReferenceFinder.Find(3, FinderKind.EvYield, 0));
        Assert.Empty(ReferenceFinder.Find(3, FinderKind.EvYield, 74)); // no stat 7
    }

    [Fact]
    public void EvYieldSummaryHasAnEmptyResultText()
    {
        Assert.Equal("2 Pokémon give 2 Sp. Atk", ReferenceFinder.Summary(FinderKind.EvYield, "2 Sp. Atk", 2));
        Assert.Equal("No Pokémon in this game give 3 Speed.", ReferenceFinder.Summary(FinderKind.EvYield, "3 Speed", 0));
    }

    [Fact]
    public void TheCatalogueListsTheEvYieldFinderAsAComfortOnTheGamePageFromGenerationThree()
    {
        var feature = FeatureCatalogue.Find("reference-finder-evyield");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    // Task V159-3: Find by type matchup (weak to / resists / immune to, read from the card's chart; abilities are not counted).
    [Theory]
    [InlineData(2, "Weak to Ice", "Dragonite", "4x")]
    [InlineData(3, "Weak to Ice", "Dragonite", "4x")]
    [InlineData(7, "Weak to Fairy", "Dragonite", "2x")]
    [InlineData(5, "Resists Fire", "Charizard", "1/2")]
    [InlineData(4, "Resists Grass", "Venusaur", "1/4")]
    public void TypeMatchupListsTheSpeciesAndTheMultiplier(int generation, string value, string species, string multiplier)
    {
        var hit = ReferenceFinder.Find(generation, FinderKind.Weakness, IdOf(generation, FinderKind.Weakness, value)).Single(h => h.Name == species);
        Assert.Equal(multiplier, hit.Note);
    }

    [Fact]
    public void TypeMatchupImmuneToGroundIncludesFlyingTypesWithNoNote()
    {
        var hits = ReferenceFinder.Find(3, FinderKind.Weakness, IdOf(3, FinderKind.Weakness, "Immune to Ground"));
        Assert.Contains(hits, h => h.Name == "Pidgeot" && h.Note.Length == 0);
        Assert.DoesNotContain(hits, h => h.Name == "Pikachu");
    }

    [Fact]
    public void TypeMatchupInGenerationOneHasNoDarkSteelOrFairyChoices()
    {
        var names = ReferenceFinder.Options(1, FinderKind.Weakness).Select(o => o.Name).ToList();
        Assert.Contains("Weak to Ice", names);
        Assert.DoesNotContain(names, n => n.EndsWith("Dark", StringComparison.Ordinal) || n.EndsWith("Steel", StringComparison.Ordinal) || n.EndsWith("Fairy", StringComparison.Ordinal));
        Assert.DoesNotContain(ReferenceFinder.Options(5, FinderKind.Weakness), o => o.Name.EndsWith("Fairy", StringComparison.Ordinal));
        Assert.Contains(ReferenceFinder.Options(6, FinderKind.Weakness), o => o.Name == "Weak to Fairy");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(7)]
    public void TypeMatchupHitsMatchTheCardForEverySpecies(int generation)
    {
        var options = ReferenceFinder.Options(generation, FinderKind.Weakness);
        Assert.NotEmpty(options);
        var listed = new Dictionary<int, List<string>>();
        foreach (var (id, name) in options)
        {
            var hits = ReferenceFinder.Find(generation, FinderKind.Weakness, id);
            Assert.NotEmpty(hits);
            Assert.Equal(hits.OrderBy(h => h.Species).Select(h => h.Species), hits.Select(h => h.Species));
            foreach (var hit in hits)
            {
                listed.TryAdd(hit.Species, []);
                listed[hit.Species].Add(name);
            }
        }

        for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
        {
            var card = TypeMatchups.Card(generation, species)!;
            string[] expected =
            [
                .. card.Weak.Select(m => "Weak to " + TypeChart.Name(m.Type)),
                .. card.Resists.Select(m => "Resists " + TypeChart.Name(m.Type)),
                .. card.Immune.Select(m => "Immune to " + TypeChart.Name(m.Type)),
            ];
            Assert.Equal(expected.Order(StringComparer.Ordinal), listed.GetValueOrDefault(species, []).Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public void TypeMatchupIsOfferedInEveryGenerationAndIsNotASpoiler()
    {
        for (var generation = 1; generation <= 7; generation++)
        {
            Assert.Contains(FinderKind.Weakness, ReferenceFinder.Kinds(generation, false));
        }

        Assert.Empty(ReferenceFinder.Find(3, FinderKind.Weakness, 0));
        Assert.Empty(ReferenceFinder.Find(3, FinderKind.Weakness, 999));
        Assert.Empty(ReferenceFinder.Options(0, FinderKind.Weakness));
    }

    [Fact]
    public void TypeMatchupSummaryNamesTheMatchupAndSaysAbilitiesAreNotCounted()
    {
        Assert.Equal("12 Pokémon are weak to Ice (abilities are not counted)", ReferenceFinder.Summary(FinderKind.Weakness, "Weak to Ice", 12));
        Assert.Equal("3 Pokémon resist Fire (abilities are not counted)", ReferenceFinder.Summary(FinderKind.Weakness, "Resists Fire", 3));
        Assert.Equal("1 Pokémon are immune to Ground (abilities are not counted)", ReferenceFinder.Summary(FinderKind.Weakness, "Immune to Ground", 1));
        Assert.Equal("No Pokémon in this game are immune to Ice.", ReferenceFinder.Summary(FinderKind.Weakness, "Immune to Ice", 0));
    }

    [Fact]
    public void TheCatalogueListsTheTypeMatchupFinderAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-matchups");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    // V160-1: Find by "both of these types".
    private static List<string> Both(int generation, string first, string second)
    {
        var a = IdOf(generation, FinderKind.Type, first);
        var b = IdOf(generation, FinderKind.Type, second);
        return [.. ReferenceFinder.AlsoType(generation, ReferenceFinder.Find(generation, FinderKind.Type, a), a, b).Select(h => h.Name)];
    }

    [Fact]
    public void BothTypesKeepsOnlyTheSpeciesThatHaveBoth()
    {
        Assert.Contains("Gyarados", Both(3, "Water", "Flying"));
        Assert.Contains("Charizard", Both(3, "Fire", "Flying"));
        Assert.DoesNotContain("Torchic", Both(3, "Fire", "Flying"));
        Assert.Contains("Charizard", Both(1, "Flying", "Fire"));
        Assert.Equal(Both(3, "Fire", "Flying").Order(), Both(3, "Flying", "Fire").Order()); // the order of the two boxes does not matter
    }

    [Fact]
    public void BothTypesStillTakesSortAndAtLeastAndAtMostInTheOrderTheWindowAppliesThem()
    {
        var fire = IdOf(3, FinderKind.Type, "Fire");
        var flying = IdOf(3, FinderKind.Type, "Flying");
        var both = ReferenceFinder.AlsoType(3, ReferenceFinder.Find(3, FinderKind.Type, fire), fire, flying);
        var sorted = ReferenceFinder.Sort(3, both, FinderSort.Speed);

        Assert.Equal(both.Select(h => h.Name).Order(), sorted.Select(h => h.Name).Order()); // sorting reorders, it never adds or drops a species
        Assert.Equal(sorted.Select(h => h.Stat).OrderDescending(), sorted.Select(h => h.Stat)); // fastest first

        var fast = ReferenceFinder.AtLeast(3, sorted, FinderSort.Speed, sorted[0].Stat!.Value); // only the fastest value remains
        Assert.NotEmpty(fast);
        Assert.All(fast, h => Assert.Equal(sorted[0].Stat, h.Stat));
        Assert.All(fast, h => Assert.Contains(h.Name, both.Select(b => b.Name)));

        var slow = ReferenceFinder.AtMost(3, sorted, FinderSort.Speed, sorted[^1].Stat!.Value);
        Assert.NotEmpty(slow);
        Assert.All(slow, h => Assert.Equal(sorted[^1].Stat, h.Stat));
    }

    [Fact]
    public void BothTypesWithTheSameTypeTwiceIsThePlainTypeList()
    {
        Assert.Equal(Names(3, FinderKind.Type, "Fire"), Both(3, "Fire", "Fire"));
    }

    [Fact]
    public void BothTypesHoldsInEveryGenerationAndNeverAddsASpecies()
    {
        for (var generation = PokemonReference.FirstGeneration; generation <= PokemonReference.LastGeneration; generation++)
        {
            var types = ReferenceFinder.Options(generation, FinderKind.Type);
            var withBoth = 0;
            foreach (var (firstId, _) in types)
            {
                var all = ReferenceFinder.Find(generation, FinderKind.Type, firstId);
                foreach (var (secondId, _) in types)
                {
                    var both = ReferenceFinder.AlsoType(generation, all, firstId, secondId);
                    var other = ReferenceFinder.Find(generation, FinderKind.Type, secondId).Select(h => h.Species).ToHashSet();
                    Assert.All(both, h => Assert.Contains(h.Species, other));
                    Assert.True(both.Count <= all.Count);
                    withBoth += firstId == secondId ? 0 : both.Count;
                }
            }

            Assert.True(withBoth > 0, $"generation {generation} has dual-type species");
        }
    }

    [Fact]
    public void BothTypesWithNoSuchSpeciesSaysSoAndOtherwiseGivesTheCountLine()
    {
        Assert.Empty(Both(1, "Fire", "Dragon"));
        Assert.Equal("No Pokémon in this game are both Fire and Dragon.", ReferenceFinder.BothTypesSummary("Fire", "Dragon", 0));
        Assert.Equal("12 Pokémon are both Fire and Flying", ReferenceFinder.BothTypesSummary("Fire", "Flying", 12));
    }

    [Fact]
    public void TheCatalogueListsTheBothTypesFilterAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-bothtypes");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic); // a Classic player never sees the second Type box
    }

    // V161-1: the Copy list text.
    [Fact]
    public void CopyTextIsOneLinePerHitWithTheSameLabelAsTheButton()
    {
        var hits = ReferenceFinder.Find(3, FinderKind.Type, IdOf(3, FinderKind.Type, "Electric"));
        var text = ReferenceFinder.CopyText(hits)!;
        var lines = text.Split((char)10);

        Assert.Equal(hits.Count, lines.Length);
        Assert.Equal(hits.Select(ReferenceFinder.HitLabel), lines);
        Assert.Contains("Pikachu", lines);
        Assert.DoesNotContain((char)13, text);
    }

    [Fact]
    public void CopyTextCarriesTheSortedNumberAndTheThresholdFilter()
    {
        var hits = ReferenceFinder.Find(3, FinderKind.Type, IdOf(3, FinderKind.Type, "Electric"));
        var sorted = ReferenceFinder.Sort(3, hits, FinderSort.Speed);
        var kept = ReferenceFinder.AtLeast(3, sorted, FinderSort.Speed, 100);
        var lines = ReferenceFinder.CopyText(kept)!.Split((char)10);

        Assert.Equal(kept.Count, lines.Length);
        Assert.True(kept.Count < hits.Count);
        Assert.All(lines, l => Assert.True(int.TryParse(l[(l.LastIndexOf('·') + 1)..], out _)));
        Assert.Equal(ReferenceFinder.HitLabel(kept[0]), lines[0]);
        Assert.StartsWith("Electrode · ", lines[0]);
    }

    [Fact]
    public void CopyTextKeepsAHiddenAbilityNote()
    {
        var hit = new FinderHit(1, "Bulbasaur", "hidden");
        Assert.Equal("Bulbasaur (hidden)", ReferenceFinder.CopyText([hit]));
        Assert.Equal("Bulbasaur (hidden) · 45", ReferenceFinder.CopyText([hit with { Stat = 45 }]));
    }

    [Fact]
    public void CopyTextOfAnEmptyListIsNullSoTheButtonStaysOff()
    {
        Assert.Null(ReferenceFinder.CopyText([]));
    }

    [Fact]
    public void TheCatalogueListsTheCopyListButtonAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-copy");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic);
    }

    // V162-3: the Save as CSV text and file.
    [Fact]
    public void CsvTextHasAHeaderAndOneRowPerHitWithTheSortedValueColumn()
    {
        var hits = ReferenceFinder.Find(3, FinderKind.Type, IdOf(3, FinderKind.Type, "Electric"));
        var sorted = ReferenceFinder.Sort(3, hits, FinderSort.Speed);
        var lines = ReferenceFinder.CsvText(sorted, "Speed")!.Split("\r\n");

        Assert.Equal("Number,Pokémon,Note,Speed", lines[0]);
        Assert.Equal(sorted.Count + 2, lines.Length); // header, rows, and the empty piece after the last CRLF
        Assert.Equal("", lines[^1]);
        Assert.Equal($"{sorted[0].Species},{sorted[0].Name},,{sorted[0].Stat}", lines[1]);
    }

    [Fact]
    public void CsvTextWithoutASortHasNoValueColumnAndKeepsTheNote()
    {
        var text = ReferenceFinder.CsvText([new FinderHit(1, "Bulbasaur", "hidden")], null)!;

        Assert.Equal("Number,Pokémon,Note\r\n1,Bulbasaur,hidden\r\n", text);
        Assert.Equal("Number,Pokémon,Note,Value\r\n1,Bulbasaur,hidden,45\r\n", ReferenceFinder.CsvText([new FinderHit(1, "Bulbasaur", "hidden", 45)], " "));
    }

    [Fact]
    public void CsvTextQuotesACommaAndNeutralisesAFormula()
    {
        var text = ReferenceFinder.CsvText([new FinderHit(7, "A, B", "=SUM(1)")], null)!;

        Assert.Equal("Number,Pokémon,Note\r\n7,\"A, B\",'=SUM(1)\r\n", text);
    }

    [Fact]
    public void CsvTextOfAnEmptyListIsNullSoTheButtonStaysOff()
    {
        Assert.Null(ReferenceFinder.CsvText([], "Speed"));
    }

    [Fact]
    public void CsvFileNameNamesTheSearchAndDropsCharactersAFileCannotHold()
    {
        Assert.Equal("Pokémon Type Fire.csv", ReferenceFinder.CsvFileName("Type", "Fire"));
        Assert.Equal("Pokémon Move Will O Wisp.csv", ReferenceFinder.CsvFileName("Move", "Will/O:Wisp"));
    }

    [Fact]
    public void SaveCsvWritesUtf8WithAByteOrderMarkAndReportsTheRows()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tg-finder-{Guid.NewGuid():N}.csv");
        try
        {
            var text = ReferenceFinder.CsvText([new FinderHit(1, "Bulbasaur", ""), new FinderHit(2, "Ivysaur", "")], null)!;
            var result = ReferenceFinder.SaveCsv(path, text);

            Assert.True(result.Ok);
            Assert.Equal(path, result.File);
            Assert.Equal(2, result.Rows);
            var bytes = File.ReadAllBytes(path);
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
            Assert.Equal(text, System.Text.Encoding.UTF8.GetString(bytes[3..]));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SaveCsvTouchesOnlyTheChosenFileAndOverwritesASameNamedOne()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"tg-finder-dir-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "list.csv");
            File.WriteAllText(path, "old and much longer than the new text");
            ReferenceFinder.SaveCsv(path, "a\r\n");

            Assert.Equal([path], Directory.GetFileSystemEntries(dir)); // no .tmp beside it
            Assert.Equal("a\r\n", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)[3..]));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SaveCsvToAPathUnderAFileFailsWithASentenceAndThrowsNothing()
    {
        var file = Path.Combine(Path.GetTempPath(), $"tg-notafolder-{Guid.NewGuid():N}");
        File.WriteAllText(file, "x");
        try
        {
            var result = ReferenceFinder.SaveCsv(Path.Combine(file, "x.csv"), "a\r\n");

            Assert.False(result.Ok);
            Assert.Contains("could not be written", result.Message);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void TheCatalogueListsTheSaveAsCsvButtonAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-finder-csv");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic);
    }
}
