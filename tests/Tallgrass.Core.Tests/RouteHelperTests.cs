using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V110-2: the route helper's embedded encounter tables, species names, panel lines, pause menu row, saved setting and catalogue entry.</summary>
public class RouteHelperTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-route-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static RouteEncounter Enc(string kind, int species, string name, int lo, int hi, double p, string? time = null, string? version = null)
        => new(kind, species, name, lo, hi, p, time, version);

    [Fact]
    public void EveryGameHasATableAndEverySpeciesResolves()
    {
        var games = RouteHelper.GameIds.OrderBy(g => g, StringComparer.Ordinal).ToList();
        Assert.Equal(["pokecrystal", "pokeemerald", "pokefirered", "pokegold", "pokered", "pokeruby", "pokeyellow"], games);
        foreach (var game in games)
        {
            Assert.NotEmpty(RouteHelper.AreaKeys(game));
            foreach (var key in RouteHelper.AreaKeys(game))
            {
                var area = RouteHelper.For(game, key)!;
                foreach (var e in area.Encounters)
                {
                    Assert.True(e.Species > 0, $"{game} {key}: species {e.Name} does not resolve");
                    Assert.True(e.MinLevel >= 1 && e.MaxLevel >= e.MinLevel && e.MaxLevel <= 100, $"{game} {key}: bad levels for {e.Name}");
                    Assert.True(e.Percent > 0 && e.Percent <= 100, $"{game} {key}: bad chance for {e.Name}");
                }
            }
        }
    }

    [Fact]
    public void ChancesNeverAddUpToMoreThanAHundredPercentForOneGameAndTime()
    {
        foreach (var game in RouteHelper.GameIds)
        {
            foreach (var key in RouteHelper.AreaKeys(game))
            {
                var encounters = RouteHelper.For(game, key)!.Encounters;
                var versions = encounters.Select(e => e.Version).Distinct().ToList();
                foreach (var version in versions)
                {
                    foreach (var time in new string?[] { null, "morning", "day", "night" })
                    {
                        foreach (var kind in encounters.Select(e => e.Kind).Distinct())
                        {
                            var sum = encounters
                                .Where(e => e.Kind == kind && (e.Version is null || e.Version == version) && (e.Time is null || e.Time == time))
                                .Sum(e => e.Percent);
                            Assert.True(sum <= 100.5, $"{game} {key} {kind} {version} {time}: chances add up to {sum}");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void GoldAndSilverTablesAreKeptApart()
    {
        // Route 41 (group 22 map 2): Gold has Mantine, Silver has a second Tentacool level.
        var area = RouteHelper.For("pokegold", "22:2")!;
        Assert.Contains(area.Encounters, e => e.Name == "Mantine" && e.Version == "Gold");
        Assert.DoesNotContain(area.Encounters, e => e.Name == "Mantine" && e.Version != "Gold");
        Assert.Contains(area.Encounters, e => e.Name == "Tentacool" && e.Version == "Silver" && e.MinLevel == 15);
        Assert.Contains(area.Encounters, e => e.Name == "Tentacruel" && e.Version is null);
    }

    [Theory]
    [InlineData("NIDORAN_F", 29)]
    [InlineData("NIDORAN_M", 32)]
    [InlineData("MR_MIME", 122)]
    [InlineData("FARFETCH_D", 83)]
    [InlineData("RATTATA", 19)]
    [InlineData("NOT_A_POKEMON", 0)]
    public void SpeciesConstantsMapToNationalNumbers(string constant, int expected) => Assert.Equal(expected, RouteHelper.SpeciesNumber(constant));

    [Fact]
    public void RedRoute1HasPidgeyAndRattata()
    {
        var area = RouteHelper.For("pokered", "0:12");
        Assert.NotNull(area);
        var species = area.Encounters.Select(e => e.Name).Distinct().Order().ToList();
        Assert.Equal(["Pidgey", "Rattata"], species);
        Assert.Null(RouteHelper.For("pokered", "0:0"));
        Assert.Null(RouteHelper.For("nosuchgame", "0:12"));
        Assert.Null(RouteHelper.For(null, "0:12"));
        Assert.True(RouteHelper.Has("pokered"));
        Assert.False(RouteHelper.Has(null));
    }

    [Fact]
    public void MergeCollapsesSlotsAndTheThreeGen2Times()
    {
        var slots = RouteHelperPanelModel.Merge([Enc("grass", 16, "Pidgey", 2, 3, 20), Enc("grass", 16, "Pidgey", 4, 5, 30)]);
        var one = Assert.Single(slots);
        Assert.Equal((2, 5, 50), (one.MinLevel, one.MaxLevel, (int)one.Percent));

        var times = RouteHelperPanelModel.Merge([
            Enc("grass", 19, "Rattata", 3, 3, 30, "morning"),
            Enc("grass", 19, "Rattata", 3, 3, 30, "day"),
            Enc("grass", 19, "Rattata", 3, 3, 30, "night")]);
        var merged = Assert.Single(times);
        Assert.Null(merged.Time);

        var split = RouteHelperPanelModel.Merge([
            Enc("grass", 19, "Rattata", 3, 3, 30, "morning"),
            Enc("grass", 19, "Rattata", 3, 3, 30, "day"),
            Enc("grass", 19, "Rattata", 3, 3, 10, "night")]);
        Assert.Equal(3, split.Count);
    }

    private static Func<int, RouteOwned> Lookup(params (int Species, DexState State)[] states)
        => RouteHelperPanelModel.OwnedLookup(states.ToDictionary(s => s.Species, s => s.State), []);

    private static readonly RouteArea Route = new([
        Enc("grass", 16, "Pidgey", 2, 5, 50),
        Enc("grass", 19, "Rattata", 2, 4, 40),
        Enc("water", 129, "Magikarp", 5, 10, 100),
        Enc("grass", 21, "Spearow", 3, 5, 10)]);

    [Fact]
    public void NewSpeciesComeFirstWithACountHeader()
    {
        var lines = RouteHelperPanelModel.Lines(true, "Route 1", Route, Lookup((16, DexState.Owned), (19, DexState.CaughtGone), (129, DexState.Missing)), 12);
        Assert.Equal("ROUTE HELPER", lines[0].Text);
        Assert.Equal(RouteLineKind.Header, lines[0].Kind);
        Assert.Equal("Route 1", lines[1].Text);
        Assert.Equal("2 of 4 here are NEW", lines[2].Text);
        Assert.StartsWith("NEW", lines[3].Text, StringComparison.Ordinal);
        Assert.StartsWith("NEW", lines[4].Text, StringComparison.Ordinal);
        Assert.StartsWith("had Rattata", lines[5].Text, StringComparison.Ordinal);
        Assert.StartsWith("own Pidgey", lines[6].Text, StringComparison.Ordinal);
        Assert.Contains("L2-5 50% gr", lines[6].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void PartySpeciesCountAsOwned()
    {
        var owned = RouteHelperPanelModel.OwnedLookup(new Dictionary<int, DexState> { [16] = DexState.Missing }, [16]);
        Assert.Equal(RouteOwned.Owned, owned(16));
        Assert.Equal(RouteOwned.New, owned(19));
    }

    [Fact]
    public void AllOwnedSaysSo()
    {
        var lines = RouteHelperPanelModel.Lines(true, null, Route, _ => RouteOwned.Owned, 12);
        Assert.Equal("All 4 here are owned", lines[1].Text);
    }

    [Fact]
    public void NoAreaAndNoMapAreExplained()
    {
        Assert.Contains(RouteHelperPanelModel.Lines(true, "Pallet Town", null, _ => RouteOwned.New, 12), l => l.Text == "No wild Pokémon here");
        Assert.Contains(RouteHelperPanelModel.Lines(false, null, null, _ => RouteOwned.New, 12), l => l.Text == "Waiting for the game");
    }

    [Fact]
    public void UnknownDexJustCountsTheSpecies()
    {
        var lines = RouteHelperPanelModel.Lines(true, "Route 1", Route, RouteHelperPanelModel.OwnedLookup(null, []), 12);
        Assert.Equal("4 Pokémon here", lines[2].Text);
        Assert.All(lines.Skip(3), l => Assert.StartsWith("   ", l.Text, StringComparison.Ordinal));
    }

    [Fact]
    public void LongListsAreCutWithAMoreLine()
    {
        var lines = RouteHelperPanelModel.Lines(true, "Route 1", Route, _ => RouteOwned.New, 6);
        Assert.Equal(6, lines.Count);
        Assert.Equal("+2 more", lines[^1].Text);
        Assert.Equal(RouteLineKind.Dim, lines[^1].Kind);
    }

    [Fact]
    public void AHackGetsAHint()
    {
        var lines = RouteHelperPanelModel.Lines(true, "Route 1", Route, _ => RouteOwned.New, 12, hack: true);
        Assert.Contains(lines, l => l.Text == "Hack: list may differ");
    }

    [Fact]
    public void EveryRealLineFitsTheColumn()
    {
        foreach (var game in RouteHelper.GameIds)
        {
            foreach (var key in RouteHelper.AreaKeys(game))
            {
                var lines = RouteHelperPanelModel.Lines(true, "A rather long map name that goes on and on", RouteHelper.For(game, key), _ => RouteOwned.New, 40, hack: true);
                Assert.All(lines, l => Assert.True(l.Text.Length <= RouteHelperPanelModel.MaxChars, $"{game} {key}: '{l.Text}' is too long"));
            }
        }
    }

    [Fact]
    public void VersionAndTimeTagsShowOnTheRow()
    {
        Assert.Equal("NEW Ekans L5 20% gr/Rd", RouteHelperPanelModel.Row(Enc("grass", 23, "Ekans", 5, 5, 20, null, "Red"), RouteOwned.New));
        Assert.Equal("had Hoothoot L2 30% gr/nit", RouteHelperPanelModel.Row(Enc("grass", 163, "Hoothoot", 2, 2, 30, "night"), RouteOwned.Caught));
    }

    [Fact]
    public void PauseMenuHasARouteHelperRow()
    {
        var setting = new RouteHelperSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), route: setting);
        Assert.Contains("Route helper: Off", menu.Labels());
        while (menu.Selected != MenuRow.RouteHelper)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.RouteHelperChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Route helper: On", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.RouteHelperChanged, menu.Handle(MenuInput.Left));
        Assert.False(setting.On);
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.StartsWith("Route helper", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingDefaultsToOffAndIsRemembered()
    {
        var store = new PlayerSettingsStore(root);
        Assert.False(store.ReadRouteHelper());
        store.SaveRouteHelper(true);
        Assert.True(new PlayerSettingsStore(root).ReadRouteHelper());
        store.SaveRouteHelper(false);
        Assert.False(store.ReadRouteHelper());
    }

    [Fact]
    public void TheHelperIsAHelperFeatureWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "route-helper");
        Assert.Equal(FeatureKind.Helper, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("wild pokemon"), s => s.Id == "route-helper");
        Assert.False(new RouteHelperSetting().On);
    }
}
