using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V141-4: the Team builder's report card: shared weaknesses, types nobody hits hard, the verdict and members read from real Pokemon.</summary>
public class TeamReportTests
{
    private const int Normal = 0, Flying = 2, Poison = 3, Ground = 4, Rock = 5, Fire = 9, Water = 10, Grass = 11, Electric = 12, Ice = 14, Dragon = 15;

    private static TeamReportMember Mon(string name, int type1, int type2, int generation = 3, params int[] moves) =>
        new(name, generation, type1, type2, [.. new[] { type1, type2 }.Concat(moves).Distinct()]);

    [Fact]
    public void ASharedWeaknessNeedsHalfTheTeamAndListsWhoResists()
    {
        var team = new[]
        {
            Mon("Charmander", Fire, Fire), Mon("Vulpix", Fire, Fire), Mon("Growlithe", Fire, Fire),
            Mon("Squirtle", Water, Water), Mon("Bulbasaur", Grass, Poison), Mon("Pidgey", Normal, Flying),
        };

        var card = TeamReport.Build(team);

        Assert.Equal(TypeChartEra.Gen2To5, card.Era);
        var worst = card.SharedWeaknesses[0];
        Assert.Equal(Rock, worst.Type);
        Assert.Equal(["Charmander", "Vulpix", "Growlithe", "Pidgey"], worst.Weak);
        Assert.Empty(worst.Resist);
        var water = card.SharedWeaknesses.Single(s => s.Type == Water);
        Assert.Equal(3, water.Weak.Count);
        Assert.Equal(["Squirtle", "Bulbasaur"], water.Resist);
        var ground = card.SharedWeaknesses.Single(s => s.Type == Ground);
        Assert.Contains("Pidgey", ground.Resist); // immune counts as resisting
        Assert.Equal("Watch out for Rock: 4 of 6 weak, nobody resists it.", card.Verdict);
        Assert.DoesNotContain(card.SharedWeaknesses, s => s.Type == Electric); // only Squirtle and Pidgey: 2 of 6 is under the bar

        Assert.Equal(3, TeamReport.SharedThreshold(6));
        Assert.Equal(3, TeamReport.SharedThreshold(5));
        Assert.Equal(2, TeamReport.SharedThreshold(4));
        Assert.Equal(2, TeamReport.SharedThreshold(2));
    }

    [Fact]
    public void UncoveredTypesComeFromOwnTypesAndDamagingMoves()
    {
        var fireOnly = TeamReport.Build([Mon("Charmander", Fire, Fire), Mon("Vulpix", Fire, Fire)]);
        Assert.Equal(13, fireOnly.Uncovered.Count); // Fire hits Grass, Ice, Bug and Steel hard; 17 types in the Gen 2-5 chart
        Assert.Contains(Water, fireOnly.Uncovered);
        Assert.DoesNotContain(Grass, fireOnly.Uncovered);

        var withSurf = TeamReport.Build([Mon("Charmander", Fire, Fire, 3, Water), Mon("Vulpix", Fire, Fire)]);
        Assert.DoesNotContain(Fire, withSurf.Uncovered);
        Assert.DoesNotContain(Rock, withSurf.Uncovered);
    }

    [Fact]
    public void TheNewestMemberPicksTheChartAndFairyArrivesInGen6()
    {
        var old = TeamReport.Build([Mon("Dragonite", Dragon, Flying), Mon("Lapras", Water, Ice)]);
        Assert.Equal(TypeChartEra.Gen2To5, old.Era);
        Assert.DoesNotContain(TypeChart.Fairy, old.Uncovered);

        var modern = TeamReport.Build([Mon("Dragonite", Dragon, Flying), Mon("Sylveon", TypeChart.Fairy, TypeChart.Fairy, 6)]);
        Assert.Equal(TypeChartEra.Gen6Plus, modern.Era);
        Assert.DoesNotContain(Dragon, modern.Uncovered); // Dragon and Fairy attacks both hit Dragon hard
        Assert.Contains(TypeChart.Fairy, modern.Uncovered); // nothing on the team hits Fairy super-effectively
    }

    [Fact]
    public void TheVerdictCoversEmptyAndSingleTeams()
    {
        Assert.Equal("Add Pokémon to the team to see its report card.", TeamReport.Build([]).Verdict);
        Assert.Empty(TeamReport.Build([]).Uncovered);

        var one = TeamReport.Build([Mon("Pikachu", Electric, Electric)]);
        Assert.Empty(one.SharedWeaknesses);
        Assert.Equal(15, one.Uncovered.Count); // Electric hits Water and Flying hard
        Assert.Equal("No shared weakness. Nobody hits 15 types super-effectively.", one.Verdict);
    }

    [Fact]
    public void AMemberIsReadFromARealPokemonWithItsDamagingMovesOnly()
    {
        var pikachu = new PK3 { Species = 25, Move1 = 57, Move2 = 86 }; // Surf, Thunder Wave
        var member = TeamReport.Member(pikachu);
        Assert.Equal(("Pikachu", 3, Electric, Electric), (member.Name, member.Generation, member.Type1, member.Type2));
        Assert.Equal([Electric, Water], member.AttackTypes);

        var clefairy = TeamReport.Member(new PK1 { Species = 35, Move1 = 55 }); // Gen 1 Clefairy is Normal; Water Gun
        Assert.Equal((1, Normal, Normal), (clefairy.Generation, clefairy.Type1, clefairy.Type2));
        Assert.Equal([Normal, Water], clefairy.AttackTypes);
        Assert.Equal(TypeChartEra.Gen1, TeamReport.EraOf([clefairy]));
    }

    private static TeamReportMember Caster(string name, int type, int generation, params int[] moveTypes) =>
        new(name, generation, type, type, [.. new[] { type }.Concat(moveTypes).Distinct()], moveTypes);

    // V151-1: move coverage counts the chosen moves only, not the Pokemon's own types.
    [Fact]
    public void MoveCoverageCountsOnlyTheChosenMovesAndNamesWhoHitsEachType()
    {
        var card = TeamReport.Build([Caster("Pikachu", Electric, 3, Water), Caster("Onix", Rock, 3, Rock)]);

        Assert.Equal(2, card.MembersWithMoves);
        Assert.Equal(["Pikachu", "Onix"], card.MovesHit.Single(c => c.Type == Fire).By); // Water and Rock both hit Fire
        Assert.Equal(["Onix"], card.MovesHit.Single(c => c.Type == Flying).By); // Pikachu's own Electric type would hit Flying, but it is not a chosen move
        Assert.Equal(["Pikachu"], card.MovesHit.Single(c => c.Type == Ground).By);
        Assert.Contains(Electric, card.MovesMiss);
    }

    [Fact]
    public void MoveCoverageIgnoresTheOwnTypeOfAMemberWithNoDamagingMove()
    {
        var noMoves = new TeamReportMember("Pikachu", 3, Electric, Electric, [Electric], []);
        var card = TeamReport.Build([noMoves]);

        Assert.Equal(0, card.MembersWithMoves);
        Assert.Empty(card.MovesHit);
        Assert.Equal(TypeChart.Types(card.Era).Count, card.MovesMiss.Count);
        Assert.Equal(15, card.Uncovered.Count); // the older own-type card still counts Electric
    }

    [Fact]
    public void MoveCoverageSplitsEveryTypeIntoHitOrMissedAndUsesTheTeamChart()
    {
        var old = TeamReport.Build([Caster("Dragonite", Dragon, 3, Dragon)]);
        Assert.Equal([Dragon], old.MovesHit.Select(c => c.Type));
        Assert.Equal(old.MovesHit.Count + old.MovesMiss.Count, TypeChart.Types(old.Era).Count);

        var modern = TeamReport.Build([Caster("Sylveon", TypeChart.Fairy, 6, TypeChart.Fairy)]);
        Assert.Equal(TypeChartEra.Gen6Plus, modern.Era);
        Assert.Equal([1, Dragon, TypeChart.Dark], modern.MovesHit.Select(c => c.Type).Order()); // Fairy hits Fighting, Dragon, Dark
        Assert.DoesNotContain(TypeChart.Fairy, modern.MovesHit.Select(c => c.Type));
        Assert.Contains(TypeChart.Fairy, modern.MovesMiss);
    }

    [Fact]
    public void AMemberReadFromARealPokemonKeepsTheMoveTypesWithoutItsOwn()
    {
        var pikachu = TeamReport.Member(new PK3 { Species = 25, Move1 = 57, Move2 = 86, Move3 = 84 }); // Surf, Thunder Wave, Thunder Shock
        Assert.Equal([Water, Electric], pikachu.MoveTypes);

        var nothing = TeamReport.Member(new PK3 { Species = 25, Move1 = 86 }); // Thunder Wave only
        Assert.Empty(nothing.MoveTypes!);
    }

    private static TeamReportMember Runner(string name, int baseSpeed, int speed = 0) =>
        new(name, 3, Normal, Normal, [Normal], [], baseSpeed, speed);

    // V152-2: speed order.
    [Fact]
    public void SpeedOrderListsTheTeamFastestFirstWithWhoItOutspeeds()
    {
        var card = TeamReport.Build([Runner("Snorlax", 30), Runner("Alakazam", 120), Runner("Pikachu", 90)]);

        Assert.Equal("base Speed", card.SpeedBasis);
        Assert.Equal(["Alakazam", "Pikachu", "Snorlax"], card.SpeedOrder.Select(e => e.Name));
        Assert.Equal([1, 2, 3], card.SpeedOrder.Select(e => e.Rank));
        Assert.Equal([2, 1, 0], card.SpeedOrder.Select(e => e.Outspeeds));
        Assert.Equal("Alakazam (120) outspeeds the other 2; Snorlax (30) is outspeeded by all 2 others.", card.SpeedLine);
    }

    [Fact]
    public void SpeedOrderMarksTiesAndSharesTheRank()
    {
        var card = TeamReport.Build([Runner("A", 100), Runner("B", 100), Runner("C", 50), Runner("D", 50), Runner("E", 20)]);

        Assert.Equal([1, 1, 3, 3, 5], card.SpeedOrder.Select(e => e.Rank));
        Assert.Equal([true, true, true, true, false], card.SpeedOrder.Select(e => e.Tied));
        Assert.Equal([3, 3, 1, 1, 0], card.SpeedOrder.Select(e => e.Outspeeds));
        Assert.Equal("A and B tie for fastest (100) and outspeed the other 3; E (20) is outspeeded by all 4 others.", card.SpeedLine);

        var all = TeamReport.Build([Runner("A", 60), Runner("B", 60)]);
        Assert.Equal("All 2 tie at 60: nobody outspeeds anybody.", all.SpeedLine);
        Assert.All(all.SpeedOrder, e => Assert.Equal(0, e.Outspeeds));
    }

    [Fact]
    public void SpeedLineForTwoMembersSaysTheOtherOneNotAllOneOthers()
    {
        var card = TeamReport.Build([Runner("Fast", 100), Runner("Slow", 40)]);
        Assert.Equal("Fast (100) outspeeds the other one; Slow (40) is outspeeded by the other one.", card.SpeedLine);

        var tied = TeamReport.Build([Runner("A", 100), Runner("B", 100), Runner("C", 40)]);
        Assert.Equal("A and B tie for fastest (100) and outspeed the other one; C (40) is outspeeded by all 2 others.", tied.SpeedLine);
    }

    [Fact]
    public void SpeedOrderNumbersMembersThatShareAName()
    {
        var card = TeamReport.Build([Runner("Pikachu", 90), Runner("Pikachu", 90), Runner("Snorlax", 30)]);

        Assert.Equal(["Pikachu #1", "Pikachu #2", "Snorlax"], card.SpeedOrder.Select(e => e.Name));
        Assert.Equal("Pikachu #1 and Pikachu #2 tie for fastest (90) and outspeed the other one; Snorlax (30) is outspeeded by all 2 others.", card.SpeedLine);
    }

    [Fact]
    public void ASharedNameIsNumberedOnlyAmongMembersThatAreRanked()
    {
        var card = TeamReport.Build([Runner("Pikachu", 90), Runner("Pikachu", 0, 0), Runner("Snorlax", 30)]);

        Assert.Equal(["Pikachu", "Snorlax"], card.SpeedOrder.Select(e => e.Name));
    }

    [Fact]
    public void AGenerationOneAndTwoMemberCarriesItsBaseSpeed()
    {
        Assert.Equal(90, TeamReport.Member(new PK1 { Species = 25, CurrentLevel = 50 }).BaseSpeed);
        Assert.Equal(90, TeamReport.Member(new PK2 { Species = 25, CurrentLevel = 50 }).BaseSpeed);
    }

    [Fact]
    public void SpeedOrderUsesTheStatOnlyWhenEveryMemberHasOne()
    {
        var stats = TeamReport.Build([Runner("Slow", 130, 40), Runner("Fast", 50, 150)]);
        Assert.Equal("Speed", stats.SpeedBasis);
        Assert.Equal(["Fast", "Slow"], stats.SpeedOrder.Select(e => e.Name)); // the stat, not the base figure
        Assert.Equal([150, 40], stats.SpeedOrder.Select(e => e.Value));

        var mixed = TeamReport.Build([Runner("Slow", 130, 40), Runner("Fast", 50)]);
        Assert.Equal("base Speed", mixed.SpeedBasis);
        Assert.Equal(["Slow", "Fast"], mixed.SpeedOrder.Select(e => e.Name)); // never a mix of the two figures
    }

    [Fact]
    public void SpeedOrderIsEmptyForNoMembersOneMemberOrNoFigures()
    {
        Assert.Empty(TeamReport.Build([]).SpeedOrder);
        Assert.Empty(TeamReport.Build([Runner("Solo", 80)]).SpeedOrder);
        Assert.Empty(TeamReport.Build([Runner("A", 0), Runner("B", 0)]).SpeedOrder);
        Assert.Empty(TeamReport.Build([Runner("A", 0), Runner("B", 90)]).SpeedOrder); // one ranked member is no order
        Assert.Equal("", TeamReport.Build([Runner("Solo", 80)]).SpeedLine);
    }

    [Fact]
    public void AMemberReadFromARealPokemonCarriesItsBaseSpeedAndSpeedStat()
    {
        var pk = new PK3 { Species = 25, CurrentLevel = 50, Stat_Level = 50 }; // Pikachu, base Speed 90
        var member = TeamReport.Member(pk);

        Assert.Equal(90, member.BaseSpeed);
        Assert.True(member.Speed > 0);
        Assert.Equal(0, pk.Stat_SPE); // the original is not touched
    }

    [Fact]
    public void TheCatalogueListsSpeedOrderAsAComfortOnTheCollection()
    {
        var feature = FeatureCatalogue.Find("team-speed-order");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.Pokemon, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    [Fact]
    public void TheCatalogueListsTryAMoveAsAComfortOnTheCollectionThatIsOffForClassic()
    {
        var feature = FeatureCatalogue.Find("damage-try-move");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.Pokemon, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic);
    }

    [Fact]
    public void TheCatalogueListsCountAbilitiesAndItemsAsAComfortOnTheCollectionThatIsOffForClassic()
    {
        var feature = FeatureCatalogue.Find("damage-abilities-items");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.Pokemon, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic);
    }

    [Fact]
    public void TheCatalogueListsBattleConditionsAsAComfortOnTheCollectionThatIsOffForClassic()
    {
        var feature = FeatureCatalogue.Find("damage-battle-conditions");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.Pokemon, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic);
    }

    [Fact]
    public void TheCatalogueListsMoveCoverageAsAComfortOnTheCollection()
    {
        var feature = FeatureCatalogue.Find("team-move-coverage");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.Pokemon, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }
}
