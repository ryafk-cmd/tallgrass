using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class QuickJumpTests
{
    private static LibraryEntry Game(string title, string file) =>
        new(GameSystem.GameBoy, title, "", "USA", 1, file, "abc", DateTimeOffset.UnixEpoch, file);

    private static VaultEntry Mon(string id, string species, string nickname = "", bool shiny = false) =>
        new() { Id = id, SpeciesName = species, Nickname = nickname, Level = 30, IsShiny = shiny, OriginalTrainer = "RED", FromGame = "Pokemon Red" };

    private static QuickJumpIndex Index(Func<string, bool>? pageAvailable = null) =>
        QuickJumpIndex.Build(
            [Game("Pokemon Red", "red.gb"), Game("Pokemon Crystal", "crystal.gbc"), Game("Redwood Hack", "redwood.gba")],
            _ => "Game Boy",
            [Mon("m1", "Pikachu", "Sparky", shiny: true), Mon("m2", "Charmander")],
            pageAvailable);

    [Fact]
    public void EveryPageIdResolvesToARow()
    {
        foreach (var id in QuickJumpIndex.PageIds.Where(i => !i.StartsWith("hub:", StringComparison.Ordinal)))
        {
            Assert.NotNull(FeatureCatalogue.Find(id));
        }

        Assert.All(QuickJumpIndex.PageIds, id => Assert.Equal(id, QuickJumpIndex.PageItem(id).Key));
        Assert.Throws<ArgumentException>(() => QuickJumpIndex.PageItem("nonsense"));
    }

    [Fact]
    public void TheOldHubIdsStillResolveToTheRenamedHubs()
    {
        Assert.Equal("hub:home", QuickJumpIndex.PageId("hub:play"));
        Assert.Equal("hub:pokemon", QuickJumpIndex.PageId("hub:collection"));
        Assert.Equal("hub:home", QuickJumpIndex.PageId("hub:tools")); // V200-14 step 2.7: the Tools page is gone
        Assert.Equal(QuickJumpIndex.PageItem("hub:home"), QuickJumpIndex.PageItem("hub:tools"));
        Assert.DoesNotContain("hub:tools", QuickJumpIndex.PageIds);
        Assert.Equal(QuickJumpIndex.PageItem("hub:home"), QuickJumpIndex.PageItem("hub:play"));
        Assert.Equal(QuickJumpIndex.PageItem("hub:pokemon"), QuickJumpIndex.PageItem("hub:collection"));
        Assert.Equal("Pokémon", QuickJumpIndex.PageItem("hub:collection").Title);
        Assert.DoesNotContain("hub:play", QuickJumpIndex.PageIds);
        Assert.DoesNotContain("hub:collection", QuickJumpIndex.PageIds);
        Assert.Equal("Pokémon page", QuickJumpIndex.PageItem("vault").Detail);
    }

    [Fact]
    public void NothingTypedListsThePagesAndAFilterListsItsGroupByName()
    {
        var index = Index();
        var open = index.Search("");
        Assert.Equal(QuickJumpIndex.MaxRows, open.Count);
        Assert.All(open, h => Assert.Equal(QuickJumpKind.Page, h.Item.Kind));
        Assert.Equal("Home", open[0].Item.Title);
        Assert.Equal("hub:home", open[0].Item.Key);

        var games = index.Search(null, QuickJumpKind.Game);
        Assert.Equal(["Pokemon Crystal", "Pokemon Red", "Redwood Hack"], games.Select(h => h.Item.Title));
    }

    [Fact]
    public void PrefixBeatsWordStartBeatsSubstringAndGroupsKeepTheirOrder()
    {
        var index = QuickJumpIndex.Build(
            [Game("Pokemon Red", "a"), Game("Red Hack", "b"), Game("Tired Hack", "c")],
            _ => "",
            []);
        var games = index.Search("red", QuickJumpKind.Game).Select(h => h.Item.Key);
        Assert.Equal(["b", "a", "c"], games);
    }

    [Fact]
    public void MatchedPositionsAreTheTypedLettersInTheTitle()
    {
        var hit = Index().Search("cry", QuickJumpKind.Game).Single();
        Assert.Equal("Pokemon Crystal", hit.Item.Title);
        Assert.Equal([8, 9, 10], hit.Matched);

        var words = Index().Search("red pok", QuickJumpKind.Game).Single();
        Assert.Equal("Pokemon Red", words.Item.Title);
        Assert.Equal([0, 1, 2, 8, 9, 10], words.Matched);
    }

    [Fact]
    public void ResultsAreShownGameThenPageThenSettingThenVault()
    {
        var hits = Index().Search("e");
        Assert.True(hits.Count <= QuickJumpIndex.MaxRows);
        var kinds = hits.Select(h => h.Item.Kind).ToList();
        Assert.Equal(kinds.OrderBy(k => k), kinds);
    }

    [Fact]
    public void TabFilterKeepsOneGroup()
    {
        var hits = Index().Search("p", QuickJumpKind.Vault);
        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.Equal(QuickJumpKind.Vault, h.Item.Kind));
    }

    [Fact]
    public void VaultIsFoundByNicknameAndBySpecies()
    {
        var index = Index();
        var byNick = index.Search("spark", QuickJumpKind.Vault).Single();
        Assert.Equal("m1", byNick.Item.Key);
        Assert.Contains("shiny", byNick.Item.Detail);

        var bySpecies = index.Search("pika", QuickJumpKind.Vault).Single();
        Assert.Equal("m1", bySpecies.Item.Key);
        Assert.All(bySpecies.Matched, i => Assert.True(i < bySpecies.Item.Title.Length));
        Assert.Equal("m2", index.Search("char", QuickJumpKind.Vault).Single().Item.Key);
    }

    [Fact]
    public void SettingsAreFoundByKeywordAndPointToTheirSection()
    {
        // "Screen colours" (display-palette) also matches "colours"; appearance must still be found.
        var hit = Index().Search("colours", QuickJumpKind.Setting).Single(h => h.Item.Key == "appearance");
        Assert.StartsWith("Settings, ", hit.Item.Detail);
    }

    [Fact]
    public void AHiddenSettingIsLeftOut()
    {
        // V200-25a review: a Settings row the page does not offer must not be a Quick jump hit (it would land on "no match").
        var without = QuickJumpIndex.Build([], _ => "", [], settingAvailable: id => id != "handheld-look");
        Assert.DoesNotContain(without.Search("blending", QuickJumpKind.Setting, 50), h => h.Item.Key == "handheld-look");
        Assert.Contains(QuickJumpIndex.Build([], _ => "", []).Search("blending", QuickJumpKind.Setting, 50), h => h.Item.Key == "handheld-look");
    }

    [Fact]
    public void AUnavailablePageIsLeftOut()
    {
        var all = Index();
        var without = Index(id => id != "pokewalker");
        Assert.DoesNotContain(without.Search("", QuickJumpKind.Page, 50), h => h.Item.Key == "pokewalker");
        Assert.Contains(all.Search("", QuickJumpKind.Page, 50), h => h.Item.Key == "pokewalker");
    }

    [Fact]
    public void NoMatchAndMaxAreRespected()
    {
        var index = Index();
        Assert.Empty(index.Search("zzzzqx"));
        Assert.Equal(3, index.Search("a", max: 3).Count);
    }
}
