using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V132-1: the generation-correct type chart and the weakness lines for the pause-menu card.</summary>
public sealed class TypeChartTests
{
    private const int Normal = 0, Fighting = 1, Flying = 2, Poison = 3, Ground = 4, Rock = 5, Bug = 6, Ghost = 7, Steel = 8, Fire = 9, Water = 10,
        Grass = 11, Electric = 12, Psychic = 13, Ice = 14, Dragon = 15, Dark = 16, Fairy = 17;

    [Theory]
    [InlineData(1, TypeChartEra.Gen1)]
    [InlineData(2, TypeChartEra.Gen2To5)]
    [InlineData(3, TypeChartEra.Gen2To5)]
    [InlineData(5, TypeChartEra.Gen2To5)]
    [InlineData(6, TypeChartEra.Gen6Plus)]
    [InlineData(7, TypeChartEra.Gen6Plus)]
    public void EraFollowsTheGeneration(int generation, TypeChartEra era) => Assert.Equal(era, TypeChart.EraFor(generation));

    [Fact]
    public void EachEraHasItsOwnTypes()
    {
        var gen1 = TypeChart.Types(TypeChartEra.Gen1);
        Assert.Equal(15, gen1.Count);
        Assert.DoesNotContain(Steel, gen1);
        Assert.DoesNotContain(Dark, gen1);
        Assert.DoesNotContain(Fairy, gen1);

        var middle = TypeChart.Types(TypeChartEra.Gen2To5);
        Assert.Equal(17, middle.Count);
        Assert.Contains(Steel, middle);
        Assert.Contains(Dark, middle);
        Assert.DoesNotContain(Fairy, middle);

        var modern = TypeChart.Types(TypeChartEra.Gen6Plus);
        Assert.Equal(18, modern.Count);
        Assert.Contains(Fairy, modern);
    }

    [Fact]
    public void EveryCellIsOneOfTheFiveMultipliers()
    {
        foreach (var era in Enum.GetValues<TypeChartEra>())
        {
            foreach (var a in TypeChart.Types(era))
            {
                foreach (var d in TypeChart.Types(era))
                {
                    Assert.Contains(TypeChart.Multiplier(era, a, d), new[] { 0d, 0.5, 1, 2 });
                }
            }
        }
    }

    [Fact]
    public void Gen1DiffersFromGen2WhereTheGamesDid()
    {
        Assert.Equal(0, TypeChart.Multiplier(TypeChartEra.Gen1, Ghost, Psychic));
        Assert.Equal(2, TypeChart.Multiplier(TypeChartEra.Gen2To5, Ghost, Psychic));
        Assert.Equal(1, TypeChart.Multiplier(TypeChartEra.Gen1, Ice, Fire));
        Assert.Equal(0.5, TypeChart.Multiplier(TypeChartEra.Gen2To5, Ice, Fire));
        Assert.Equal(2, TypeChart.Multiplier(TypeChartEra.Gen1, Bug, Poison));
        Assert.Equal(0.5, TypeChart.Multiplier(TypeChartEra.Gen2To5, Bug, Poison));
    }

    [Fact]
    public void TypesThatDoNotExistInAnEraAreNeutral()
    {
        Assert.Equal(1, TypeChart.Multiplier(TypeChartEra.Gen1, Fighting, Steel));
        Assert.Equal(1, TypeChart.Multiplier(TypeChartEra.Gen1, Dark, Ghost));
        Assert.Equal(1, TypeChart.Multiplier(TypeChartEra.Gen2To5, Fairy, Dragon));
        Assert.Equal(2, TypeChart.Multiplier(TypeChartEra.Gen2To5, Fighting, Steel));
        Assert.Equal(2, TypeChart.Multiplier(TypeChartEra.Gen2To5, Fighting, Dark));
    }

    [Fact]
    public void SteelStoppedResistingGhostAndDarkInGen6()
    {
        Assert.Equal(0.5, TypeChart.Multiplier(TypeChartEra.Gen2To5, Ghost, Steel));
        Assert.Equal(0.5, TypeChart.Multiplier(TypeChartEra.Gen2To5, Dark, Steel));
        Assert.Equal(1, TypeChart.Multiplier(TypeChartEra.Gen6Plus, Ghost, Steel));
        Assert.Equal(1, TypeChart.Multiplier(TypeChartEra.Gen6Plus, Dark, Steel));
        Assert.Equal(0.5, TypeChart.Multiplier(TypeChartEra.Gen6Plus, Rock, Steel));
    }

    [Fact]
    public void FairyMatchupsInGen6()
    {
        var era = TypeChartEra.Gen6Plus;
        Assert.Equal(0, TypeChart.Multiplier(era, Dragon, Fairy));
        Assert.Equal(2, TypeChart.Multiplier(era, Poison, Fairy));
        Assert.Equal(2, TypeChart.Multiplier(era, Steel, Fairy));
        Assert.Equal(0.5, TypeChart.Multiplier(era, Fighting, Fairy));
        Assert.Equal(0.5, TypeChart.Multiplier(era, Bug, Fairy));
        Assert.Equal(0.5, TypeChart.Multiplier(era, Dark, Fairy));
        Assert.Equal(2, TypeChart.Multiplier(era, Fairy, Fighting));
        Assert.Equal(2, TypeChart.Multiplier(era, Fairy, Dragon));
        Assert.Equal(2, TypeChart.Multiplier(era, Fairy, Dark));
        Assert.Equal(0.5, TypeChart.Multiplier(era, Fairy, Poison));
        Assert.Equal(0.5, TypeChart.Multiplier(era, Fairy, Steel));
        Assert.Equal(0.5, TypeChart.Multiplier(era, Fairy, Fire));
        Assert.Equal(1, TypeChart.Multiplier(era, Fairy, Fairy));
    }

    [Fact]
    public void DualTypesMultiplyAndImmunityWins()
    {
        // Gyarados (Water / Flying): Electric hits 4x, Ground cannot hit it.
        var matchups = TypeChart.Matchups(TypeChartEra.Gen2To5, Water, Flying);
        Assert.Equal(4, matchups.First(x => x.Type == Electric).Multiplier);
        Assert.Equal(0, matchups.First(x => x.Type == Ground).Multiplier);
        Assert.Equal(0.5, matchups.First(x => x.Type == Bug).Multiplier);
        Assert.Equal(4, matchups[0].Multiplier);
    }

    [Fact]
    public void SingleTypeCountsOnce()
    {
        var matchups = TypeChart.Matchups(TypeChartEra.Gen2To5, Fire, Fire);
        Assert.DoesNotContain(matchups, x => x.Multiplier is 4 or 0.25);
        Assert.Equal(2, matchups.First(x => x.Type == Water).Multiplier);
    }

    [Fact]
    public void WeaknessLinesGroupAndLeaveOutEmptyGroups()
    {
        var lines = TypeChart.WeaknessLines(TypeChartEra.Gen2To5, Water, Flying);
        Assert.StartsWith("Weak to: Electric 4x", lines[0], StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith("Resists: ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l == "Immune to: Ground");

        var plain = TypeChart.WeaknessLines(TypeChartEra.Gen1, Normal, Normal);
        Assert.Equal("Weak to: Fighting 2x", plain[0]);
        Assert.Equal("Immune to: Ghost", plain[^1]);
        Assert.DoesNotContain(plain, l => l.StartsWith("Resists", StringComparison.Ordinal));
    }

    [Fact]
    public void GenerationFallsBackToTheConsoleForUnknownDumps()
    {
        Assert.Equal(4, TypeChart.GenerationFor(GameSystem.NintendoDS, 4));
        Assert.Equal(1, TypeChart.GenerationFor(GameSystem.GameBoy, 0));
        Assert.Equal(2, TypeChart.GenerationFor(GameSystem.GameBoyColor, 0));
        Assert.Equal(3, TypeChart.GenerationFor(GameSystem.GameBoyAdvance, 0));
        Assert.Equal(7, TypeChart.GenerationFor(GameSystem.Nintendo3DS, 0));
    }

    [Fact]
    public void CardShowsOnlyWhatTheLiveReaderGave()
    {
        Assert.Empty(TypeChartCard.Subjects(3, null, null));

        var foe = new LiveFoe(16, "Pidgey", 4, false);
        var subjects = TypeChartCard.Subjects(3, foe, null);
        var only = Assert.Single(subjects);
        Assert.Equal("Foe", only.Role);
        Assert.Equal(Normal, only.Type1);
        Assert.Equal(Flying, only.Type2);
    }

    [Fact]
    public void YourPokemonLineIsNotCalledTheLeadBecauseItFollowsTheOneOut()
    {
        var mon = new LivePartyMon(16, "Pidgey", 4, 20, 20, [], []);
        var subjects = TypeChartCard.Subjects(3, null, mon);
        var only = Assert.Single(subjects);
        Assert.Equal("Your Pokémon", only.Role);
    }

    [Fact]
    public void RowIsForComfortPlayersOnly()
    {
        Assert.True(TypeChartCard.ShowRow(new AppPrefs())); // V200-6: always on
        Assert.True(TypeChartCard.ShowRow(new AppPrefs { ComfortFeatures = true }));
    }

    [Fact]
    public void MenuRowSitsBeforeControlsAndEnterOpensIt()
    {
        var menu = new PauseMenu(new PlaySpeed());
        Assert.DoesNotContain("Type chart", menu.Labels());
        menu.AddTypeChart();
        menu.AddTypeChart();
        menu.AddControls();
        Assert.Equal(["Type chart", "Controls", "Back to library"], menu.Labels().TakeLast(3));
        while (menu.Selected != MenuRow.TypeChart)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.TypeChart, menu.Handle(MenuInput.Accept));
    }

    [Fact]
    public void FeatureIsComfortInThePauseMenu()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "type-chart");
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.Contains(SettingsIndex.Search("weakness"), s => s.Id == "type-chart");
    }
}
