using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V161-2: the last five finder searches (plans/V161-2.md).</summary>
public class RecentFinderSearchesTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tg-recent-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }

    private static int IdOf(int generation, FinderKind kind, string name) =>
        ReferenceFinder.Options(generation, kind).First(o => o.Name == name).Id;

    private static RecentFinderSearch Type(string name, FinderSort sort = FinderSort.Number, string? second = null) =>
        RecentFinderSearches.Make(FinderKind.Type, IdOf(3, FinderKind.Type, name), second is null ? 0 : IdOf(3, FinderKind.Type, second), sort);

    [Fact]
    public void AddPutsTheNewestFirst()
    {
        var list = RecentFinderSearches.Add(RecentFinderSearches.Add(null, Type("Fire")), Type("Water"));

        Assert.Equal([Type("Water"), Type("Fire")], list);
    }

    [Fact]
    public void AddMovesARepeatedSearchUpInsteadOfListingItTwice()
    {
        var list = RecentFinderSearches.Add(RecentFinderSearches.Add(RecentFinderSearches.Add(null, Type("Fire")), Type("Water")), Type("Fire"));

        Assert.Equal([Type("Fire"), Type("Water")], list);
    }

    [Fact]
    public void ADifferentSortOrSecondTypeIsADifferentSearch()
    {
        var list = RecentFinderSearches.Add(RecentFinderSearches.Add(RecentFinderSearches.Add(null, Type("Fire")), Type("Fire", FinderSort.Speed)), Type("Fire", second: "Flying"));

        Assert.Equal(3, list.Count);
    }

    [Fact]
    public void ThereAreNeverMoreThanFiveAndTheOldestDrops()
    {
        IReadOnlyList<RecentFinderSearch> list = [];
        foreach (var name in new[] { "Fire", "Water", "Grass", "Electric", "Ice", "Rock" })
        {
            list = RecentFinderSearches.Add(list, Type(name));
        }

        Assert.Equal(5, list.Count);
        Assert.Equal(Type("Rock"), list[0]);
        Assert.DoesNotContain(Type("Fire"), list);
    }

    [Fact]
    public void AddDoesNotChangeTheListItWasGiven()
    {
        IReadOnlyList<RecentFinderSearch> before = [Type("Fire")];

        _ = RecentFinderSearches.Add(before, Type("Water"));

        Assert.Equal([Type("Fire")], before);
    }

    [Fact]
    public void OnlyATypeSearchKeepsASecondType()
    {
        var ability = RecentFinderSearches.Make(FinderKind.Ability, IdOf(3, FinderKind.Ability, "Intimidate"), 5, FinderSort.Number);

        Assert.Equal(0, ability.SecondType);
    }

    [Fact]
    public void ResolveNamesTheSearchWithTheKindTheSecondTypeAndTheSort()
    {
        Assert.Equal("Type: Fire", RecentFinderSearches.Resolve(3, false, Type("Fire"))?.Label);
        Assert.Equal("Type: Fire + Flying", RecentFinderSearches.Resolve(3, false, Type("Fire", second: "Flying"))?.Label);
        Assert.Equal("Type: Fire · Speed", RecentFinderSearches.Resolve(3, false, Type("Fire", FinderSort.Speed))?.Label);
        Assert.Equal("Ability: Intimidate", RecentFinderSearches.Resolve(3, false, RecentFinderSearches.Make(FinderKind.Ability, IdOf(3, FinderKind.Ability, "Intimidate"), 0, FinderSort.Number))?.Label);
    }

    [Fact]
    public void ResolveGivesBackWhatToPutInTheBoxes()
    {
        var fire = IdOf(3, FinderKind.Type, "Fire");
        var flying = IdOf(3, FinderKind.Type, "Flying");

        var resolved = RecentFinderSearches.Resolve(3, false, Type("Fire", FinderSort.Speed, "Flying"));

        Assert.NotNull(resolved);
        Assert.Equal(FinderKind.Type, resolved.Kind);
        Assert.Equal(fire, resolved.Value);
        Assert.Equal(flying, resolved.SecondType);
        Assert.Equal(FinderSort.Speed, resolved.Sort);
    }

    [Fact]
    public void ResolveSkipsASearchThisGameCannotRun()
    {
        var fairy = IdOf(6, FinderKind.Type, "Fairy");
        var fairySearch = RecentFinderSearches.Make(FinderKind.Type, fairy, 0, FinderSort.Number);

        Assert.Null(RecentFinderSearches.Resolve(3, false, fairySearch)); // Emerald has no Fairy
        Assert.NotNull(RecentFinderSearches.Resolve(6, false, fairySearch));
        Assert.Null(RecentFinderSearches.Resolve(3, false, new RecentFinderSearch("Teleport", 1, 0, "Number"))); // unknown kind
        Assert.Null(RecentFinderSearches.Resolve(3, false, new RecentFinderSearch("Type", 1, 0, "Charm"))); // unknown sort
        Assert.Null(RecentFinderSearches.Resolve(3, false, new RecentFinderSearch("7", 1, 0, "Number"))); // a bare number is not a kind name
        Assert.Null(RecentFinderSearches.Resolve(3, false, new RecentFinderSearch("Type", 9999, 0, "Number"))); // a choice the game lacks
        Assert.Null(RecentFinderSearches.Resolve(3, false, null));
    }

    [Fact]
    public void AMoveSearchNeedsSpoilersOn()
    {
        var move = RecentFinderSearches.Make(FinderKind.Move, IdOf(3, FinderKind.Move, "Aerial Ace"), 0, FinderSort.Number);

        Assert.Null(RecentFinderSearches.Resolve(3, false, move));
        Assert.Equal("Move: Aerial Ace", RecentFinderSearches.Resolve(3, true, move)?.Label);
    }

    [Fact]
    public void ASecondTypeEqualToTheFirstIsNotAValidSearch()
    {
        var fire = IdOf(3, FinderKind.Type, "Fire");

        Assert.Null(RecentFinderSearches.Resolve(3, false, new RecentFinderSearch("Type", fire, fire, "Number")));
    }

    [Fact]
    public void TheListIsRememberedPerGameAndRestoredInOrder()
    {
        var store = new GameSettingsStore(Path.Combine(root, "library"));
        var a = Path.Combine(root, "library", "a.gba");
        var b = Path.Combine(root, "library", "b.gba");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        File.WriteAllBytes(a, [1, 2, 3]);
        File.WriteAllBytes(b, [4, 5, 6]);

        Assert.Null(store.Read(a).FinderRecent);
        store.SaveFinderRecent(a, [Type("Water", FinderSort.Speed), Type("Fire", second: "Flying")]);

        Assert.Equal([Type("Water", FinderSort.Speed), Type("Fire", second: "Flying")], store.Read(a).FinderRecent);
        Assert.Null(store.Read(b).FinderRecent);
    }

    // V161-RL minor 3: a hand-edited or damaged settings file must not break the chips.
    [Fact]
    public void ANullEntryInTheStoredListReadsBackAndIsDroppedByResolveAndAdd()
    {
        var store = new GameSettingsStore(Path.Combine(root, "library"));
        var a = Path.Combine(root, "library", "a.gba");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        File.WriteAllBytes(a, [1, 2, 3]);
        var written = store.Read(a);
        written.FinderRecent = [null!, Type("Fire")];
        store.Save(a, written); // SaveFinderRecent tidies the list; a hand-edited file can still hold a null

        var read = store.Read(a).FinderRecent!;

        Assert.Equal(2, read.Count);
        Assert.Null(RecentFinderSearches.Resolve(3, false, read[0]));
        Assert.NotNull(RecentFinderSearches.Resolve(3, false, read[1]));
        Assert.Equal(Type("Water"), RecentFinderSearches.Add(read, Type("Water"))[0]);
    }

    [Fact]
    public void AWrongTypedListInTheSettingsFileReadsAsNoRecentSearchesAndNeverThrows()
    {
        var store = new GameSettingsStore(Path.Combine(root, "library"));
        var a = Path.Combine(root, "library", "a.gba");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        File.WriteAllBytes(a, [1, 2, 3]);
        store.SaveFinderRecent(a, [Type("Fire")]);
        var path = store.PathFor(a);
        var damaged = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "(?is)(\"finderRecent\"\\s*:\\s*)\\[.*?\\](?=\\s*[,}])", "$1\"oops\"");
        Assert.NotEqual(File.ReadAllText(path), damaged);
        File.WriteAllText(path, damaged);

        Assert.Null(store.Read(a).FinderRecent);
    }

    [Fact]
    public void SavingTheListLeavesTheOtherGameSettingsAlone()
    {
        var store = new GameSettingsStore(Path.Combine(root, "library"));
        var a = Path.Combine(root, "library", "a.gba");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        File.WriteAllBytes(a, [1, 2, 3]);
        store.SaveReferenceSpoilers(a, true);

        store.SaveFinderRecent(a, [Type("Fire")]);

        Assert.True(store.Read(a).ReferenceSpoilers);
    }

    [Fact]
    public void AnEmptyListIsNotWritten()
    {
        var store = new GameSettingsStore(Path.Combine(root, "library"));
        var a = Path.Combine(root, "library", "a.gba");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        File.WriteAllBytes(a, [1, 2, 3]);
        store.SaveFinderRecent(a, [Type("Fire")]);

        store.SaveFinderRecent(a, []);

        Assert.Null(store.Read(a).FinderRecent);
    }

    // Task V162-2: pins (plans/V162-2.md).
    private static RecentFinderSearch Pinned(RecentFinderSearch s) => s with { Pinned = true };

    private static IReadOnlyList<RecentFinderSearch> Searches(params string[] types)
    {
        IReadOnlyList<RecentFinderSearch> list = [];
        foreach (var t in types)
        {
            list = RecentFinderSearches.Add(list, Type(t));
        }

        return list;
    }

    [Fact]
    public void APinnedSearchGoesFirstAndSurvivesMoreThanFiveNewSearches()
    {
        var list = RecentFinderSearches.TogglePin(Searches("Fire"), Type("Fire"));
        foreach (var name in new[] { "Water", "Grass", "Electric", "Ice", "Rock", "Ghost" })
        {
            list = RecentFinderSearches.Add(list, Type(name));
        }

        Assert.Equal(Pinned(Type("Fire")), list[0]);
        Assert.Equal(1 + RecentFinderSearches.Max, list.Count);
        Assert.Equal(Type("Ghost"), list[1]);
        Assert.DoesNotContain(Type("Water"), list); // the oldest plain one dropped, not the pin
    }

    [Fact]
    public void SearchingAPinnedSearchAgainKeepsItWhereItIsAndDoesNotRepeatIt()
    {
        var list = RecentFinderSearches.TogglePin(Searches("Fire", "Water"), Type("Fire"));
        list = RecentFinderSearches.Add(list, Type("Grass"));

        var again = RecentFinderSearches.Add(list, Type("Fire"));

        Assert.Equal([Pinned(Type("Fire")), Type("Grass"), Type("Water")], again);
    }

    [Fact]
    public void UnpinningPutsTheSearchFirstAmongTheOthersAndAFivePlusPinCapStillHolds()
    {
        var list = Searches("Fire", "Water", "Grass", "Electric", "Ice", "Rock"); // Rock newest, Fire already dropped
        list = RecentFinderSearches.TogglePin(list, Type("Water"));
        Assert.Equal([Pinned(Type("Water")), Type("Rock"), Type("Ice"), Type("Electric"), Type("Grass")], list);

        list = RecentFinderSearches.TogglePin(list, Type("Water"));

        Assert.Equal([Type("Water"), Type("Rock"), Type("Ice"), Type("Electric"), Type("Grass")], list);
        Assert.All(list, s => Assert.False(s.Pinned));
    }

    [Fact]
    public void AtMostThreeSearchesCanBePinnedAndAFourthPinIsRefused()
    {
        var list = Searches("Fire", "Water", "Grass", "Electric");
        foreach (var name in new[] { "Fire", "Water", "Grass" })
        {
            Assert.True(RecentFinderSearches.CanPin(list, Type(name)));
            list = RecentFinderSearches.TogglePin(list, Type(name));
        }

        Assert.Equal(3, list.Count(s => s.Pinned));
        Assert.False(RecentFinderSearches.CanPin(list, Type("Electric")));
        Assert.Equal(list, RecentFinderSearches.TogglePin(list, Type("Electric")));
        Assert.True(RecentFinderSearches.CanPin(list, Type("Fire"))); // a pinned one can always be unpinned
        Assert.Equal([Pinned(Type("Fire")), Pinned(Type("Water")), Pinned(Type("Grass")), Type("Electric")], list);
    }

    [Fact]
    public void ASearchNotInTheListCannotBePinned()
    {
        var list = Searches("Fire");

        Assert.Equal(list, RecentFinderSearches.TogglePin(list, Type("Water")));
    }

    [Fact]
    public void TidyDemotesPinsBeyondThreeAndRepeatsAndMovesPinsFirst()
    {
        RecentFinderSearch?[] raw = [Type("Fire"), Pinned(Type("Water")), null, Pinned(Type("Grass")), Pinned(Type("Electric")), Pinned(Type("Ice")), Pinned(Type("Water")), Type("Fire")];

        var tidy = RecentFinderSearches.Tidy(raw);

        Assert.Equal([Pinned(Type("Water")), Pinned(Type("Grass")), Pinned(Type("Electric")), Type("Fire"), Type("Ice")], tidy);
    }

    [Fact]
    public void ThePinIsNotPartOfWhatMakesTwoSearchesTheSame()
    {
        Assert.True(RecentFinderSearches.Same(Type("Fire"), Pinned(Type("Fire"))));
        Assert.False(RecentFinderSearches.Same(Type("Fire"), Type("Fire", FinderSort.Speed)));
        Assert.False(RecentFinderSearches.Same(null, Type("Fire")));
    }

    [Fact]
    public void PinsAreKeptInTheSettingsFileAndAFileFromBeforePinsStillLoads()
    {
        var store = new GameSettingsStore(Path.Combine(root, "library"));
        var a = Path.Combine(root, "library", "a.gba");
        Directory.CreateDirectory(Path.GetDirectoryName(a)!);
        File.WriteAllBytes(a, [1, 2, 3]);
        store.SaveFinderRecent(a, RecentFinderSearches.TogglePin(Searches("Fire", "Water"), Type("Fire")));

        Assert.Equal([Pinned(Type("Fire")), Type("Water")], store.Read(a).FinderRecent);

        // A V161 file has no "pinned" key at all.
        var path = store.PathFor(a);
        var old = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), @"(?i),\s*""pinned""\s*:\s*(true|false)", "");
        Assert.DoesNotContain("pinned", old, StringComparison.OrdinalIgnoreCase);
        File.WriteAllText(path, old);

        Assert.Equal([Type("Fire"), Type("Water")], store.Read(a).FinderRecent);
    }

    [Fact]
    public void TheCatalogueListsRecentSearchesAsAComfortOnTheGamePageOffForClassic()
    {
        var feature = FeatureCatalogue.Find("reference-finder-recent");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
        Assert.False(feature.OnForClassic);
    }
}
