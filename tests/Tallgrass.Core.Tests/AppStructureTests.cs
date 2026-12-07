using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-1b: the app structure's logic (play style prefs, the feature map, settings search, Continue and What's new cards).</summary>
public class AppStructureTests
{
    private static string TempDir() => Directory.CreateTempSubdirectory("tallgrass-structure-").FullName;

    private sealed class NoopCore : ICoreState
    {
        public byte[] Serialize() => [1];

        public bool Unserialize(byte[] state) => true;

        public byte[] CaptureThumbnailPng() => [];
    }

    private static LibraryEntry Entry(GameSystem system, int generation = 1, string code = "") =>
        new(system, "Game", code, "USA", generation, "game.gb", "abc", DateTimeOffset.UnixEpoch, "game.gb");

    [Fact]
    public void FreshLibraryHasNotBeenAskedAndEveryStyleSetsItsOwnSwitches()
    {
        var store = new AppPrefsStore(TempDir());
        Assert.Null(store.Read().Style);
        Assert.False(store.Read().HelperTools);

        var classic = store.Choose(PlayStyle.Classic, "1.7.0");
        Assert.Equal(PlayStyle.Classic, classic.Style);
        Assert.False(classic.HelperTools);
        Assert.False(classic.ComfortFeatures);
        Assert.Equal("1.7.0", store.Read().LastSeenVersion);

        var comfortable = store.Choose(PlayStyle.Comfortable, "");
        Assert.False(comfortable.HelperTools);
        Assert.True(comfortable.ComfortFeatures);

        var helper = store.Choose(PlayStyle.Helper, "");
        Assert.True(store.Read().HelperTools);
        Assert.True(store.Read().ComfortFeatures);
    }

    [Fact]
    public void TvModeIsOffByDefaultAndSurvivesChoosingAStyleAndResetToClassic()
    {
        var store = new AppPrefsStore(TempDir());
        Assert.False(store.Read().TvMode);

        store.SetTvMode(true);
        store.Choose(PlayStyle.Comfortable, "1.7.0");
        Assert.True(store.Read().TvMode);
        store.ResetToClassic();
        Assert.True(store.Read().TvMode);

        store.SetTvMode(false);
        Assert.False(store.Read().TvMode);
    }

    [Fact]
    public void MemoryWatchIsOffByDefaultNeverOnForClassicAndNotCarriedOverByAStyleOrReset()
    {
        var store = new AppPrefsStore(TempDir());
        Assert.False(store.Read().MemoryWatchOn);

        store.Choose(PlayStyle.Comfortable, "");
        store.Update(p => p with { MemoryWatch = true });
        Assert.True(store.Read().MemoryWatchOn);

        store.Choose(PlayStyle.Classic, "");
        Assert.False(store.Read().MemoryWatch);
        Assert.False(store.Read().MemoryWatchOn);

        store.Update(p => p with { MemoryWatch = true }); // the switch alone is not enough while the style is Classic
        Assert.False(store.Read().MemoryWatchOn);

        store.Choose(PlayStyle.Helper, "");
        Assert.False(store.Read().MemoryWatch);
        store.Update(p => p with { MemoryWatch = true });
        store.ResetToClassic();
        Assert.False(store.Read().MemoryWatch);
    }

    [Fact]
    public void CouchModeIsOffByDefaultSurvivesChoosingAStyleAndResetToClassicSwitchesItOff()
    {
        var store = new AppPrefsStore(TempDir());
        Assert.False(store.Read().CouchMode);

        store.Choose(PlayStyle.Comfortable, "1.13.0");
        store.Update(p => p with { CouchMode = true });
        store.Choose(PlayStyle.Comfortable, "1.13.0");
        Assert.True(store.ReadRaw().CouchMode); // V200-6: the raw key survives a style choice while comfort is on (old-shape read drops it under Classic)
        store.ResetToClassic();
        Assert.False(store.ReadRaw().CouchMode);
    }

    [Fact]
    public void SoulLinkIsOffByDefaultSurvivesChoosingAStyleAndResetToClassicSwitchesItOff()
    {
        var store = new AppPrefsStore(TempDir());
        Assert.False(store.Read().SoulLink);

        store.Choose(PlayStyle.Comfortable, "1.13.0");
        store.Update(p => p with { SoulLink = true });
        store.Choose(PlayStyle.Comfortable, "1.13.0");
        Assert.True(store.ReadRaw().SoulLink); // V200-6: the raw key survives a style choice while comfort is on (old-shape read drops it under Classic)
        store.ResetToClassic();
        Assert.False(store.ReadRaw().SoulLink);
    }

    [Fact]
    public void TheLastLinkPairIsEmptyByDefaultSavesLoadsIgnoresBlanksSurvivesChoosingAStyleAndResetToClassicClearsIt()
    {
        var dir = TempDir();
        var store = new AppPrefsStore(dir);
        Assert.Null(store.Read().LastLinkPair);

        store.SetLastLinkPair("Red.gb", "Blue.gb", true);
        Assert.Equal(new LinkPairMemory("Red.gb", "Blue.gb", true), new AppPrefsStore(dir).Read().LastLinkPair);

        store.SetLastLinkPair("", "Blue.gb", false);
        store.SetLastLinkPair("Red.gb", " ", false);
        Assert.Equal(new LinkPairMemory("Red.gb", "Blue.gb", true), store.Read().LastLinkPair);

        store.Choose(PlayStyle.Comfortable, "1.16.0");
        Assert.NotNull(store.Read().LastLinkPair);
        store.ResetToClassic();
        Assert.Null(store.Read().LastLinkPair);
    }

    [Fact]
    public void TheLastSoulLinkRunsAreEmptyByDefaultSaveLoadIgnoreBlanksSurviveChoosingAStyleAndResetToClassicClearsThem()
    {
        var dir = TempDir();
        var store = new AppPrefsStore(dir);
        Assert.Null(store.Read().LastSoulLinkRuns);

        store.SetLastSoulLinkRuns("7-Alpha_Game", "7-Beta_Game");
        Assert.Equal(new SoulLinkRunsMemory("7-Alpha_Game", "7-Beta_Game"), new AppPrefsStore(dir).Read().LastSoulLinkRuns);

        store.SetLastSoulLinkRuns("", "7-Beta_Game");
        Assert.Equal(new SoulLinkRunsMemory("7-Alpha_Game", "7-Beta_Game"), store.Read().LastSoulLinkRuns);

        store.Choose(PlayStyle.Comfortable, "1.16.0");
        Assert.NotNull(store.Read().LastSoulLinkRuns);
        store.ResetToClassic();
        Assert.Null(store.Read().LastSoulLinkRuns);
    }

    [Fact]
    public void ResetToClassicAndChoosingClassicSwitchOffTheHelpersInPlayerSettings()
    {
        // M4 (V17-7 review): the pause-menu helpers live in player-settings.json, not app-prefs.json.
        var root = TempDir();
        var player = new PlayerSettingsStore(root);
        var store = new AppPrefsStore(root);
        void Set() => VersionedJson.Write(player.Path, new PlayerSettings
        {
            Stereo3D = StereoSetting.Name(StereoMode.Anaglyph), LivePanel = true, QuickReset = true, StreamOverlay = true,
            GameBoyPrinter = true, BattleHelper = true, RouteHelper = true, TrainingHelper = 1, Splits = true, Rewind = true, SoulLinkPanel = true,
        });
        Set();

        store.ResetToClassic();
        AssertHelpersOff(player.Read());

        Set();
        store.Choose(PlayStyle.Comfortable, "1.7.0");
        Assert.True(player.Read().Splits); // only Classic clears them
        store.Choose(PlayStyle.Classic, "1.7.0");
        AssertHelpersOff(player.Read());

        static void AssertHelpersOff(PlayerSettings s)
        {
            Assert.False(s.LivePanel || s.QuickReset || s.StreamOverlay || s.GameBoyPrinter || s.BattleHelper || s.RouteHelper || s.TrainingHelper > 0 || s.Splits || s.Rewind || s.SoulLinkPanel);
            Assert.Equal(StereoSetting.Name(StereoMode.Anaglyph), s.Stereo3D);
            Assert.False(HelperTools.ShowRows(new AppPrefs(), s.LivePanel, false, false, s.StreamOverlay, s.GameBoyPrinter, s.BattleHelper, s.RouteHelper, s.Splits, trainingOn: s.TrainingHelper > 0));
        }
    }

    [Fact]
    public void ResetToClassicTurnsEverySwitchOffAndKeepsTheVersionSeen()
    {
        var store = new AppPrefsStore(TempDir());
        store.Choose(PlayStyle.Helper, "1.7.0");
        store.Update(p => p with { HelperTools = true });

        var after = store.ResetToClassic();

        Assert.Equal(PlayStyle.Classic, after.Style);
        Assert.False(after.HelperTools);
        Assert.False(after.ComfortFeatures);
        Assert.Equal("1.7.0", store.Read().LastSeenVersion);
    }

    [Fact]
    public void DamagedPrefsReadAsNotAskedYet()
    {
        var dir = TempDir();
        var store = new AppPrefsStore(dir);
        File.WriteAllText(store.Path, "{ not json");

        Assert.Null(store.Read().Style);
    }

    [Fact]
    public void PauseMenuHelperRowsShowOnlyForHelpersOrWhenSomethingIsRunning()
    {
        var classic = AppPrefs.For(PlayStyle.Classic);
        Assert.False(HelperTools.ShowRows(classic, panelOn: false, nuzlockeActive: false, huntActive: false));
        Assert.True(HelperTools.ShowRows(classic, panelOn: true, nuzlockeActive: false, huntActive: false));
        Assert.True(HelperTools.ShowRows(classic, panelOn: false, nuzlockeActive: true, huntActive: false));
        Assert.True(HelperTools.ShowRows(classic, panelOn: false, nuzlockeActive: false, huntActive: true));
        Assert.True(HelperTools.ShowRows(SwitchDietMigration.Plan(AppPrefs.For(PlayStyle.Helper)), false, false, false)); // V200-6: a Helper player has the helper Extras on (in memory via the migration plan)
        Assert.False(HelperTools.ShowRows(AppPrefs.For(PlayStyle.Comfortable), false, false, false));
        Assert.False(HelperTools.ShowRows(new AppPrefs(), false, false, false)); // not asked yet = Classic
    }

    [Fact]
    public void EveryFeatureHasOneHomeAndHelpersAndComfortAreOffForClassic()
    {
        Assert.Equal(FeatureCatalogue.All.Count, FeatureCatalogue.All.Select(f => f.Id).Distinct().Count());
        // V200-6 (plan V200-5 test 10): the new rule. A new player gets every entry except the Extras, which start off; the old
        // declared kind stays (OnForClassic is the retired kind rule, kept).
        var newPlayer = new AppPrefs { SwitchDiet = 1 };
        foreach (var feature in FeatureCatalogue.All)
        {
            var expected = feature.Verdict switch
            {
                FeatureVerdict.Extra or FeatureVerdict.Retired => false,
                FeatureVerdict.Merged => feature.MergedInto == FeatureVerdicts.ExtrasListId || Extras.Find(feature.MergedInto!) is null,
                _ => true,
            };
            Assert.True(expected == Extras.IsOn(newPlayer, feature.Id), feature.Id);
        }

        foreach (var feature in FeatureCatalogue.All.Where(f => f.Kind != FeatureKind.Core))
        {
            Assert.False(feature.OnForClassic, feature.Id);
        }

        foreach (var feature in FeatureCatalogue.All.Where(f => f.Kind == FeatureKind.Core))
        {
            Assert.True(feature.OnForClassic, feature.Id);
        }

        // The helpers all live in the pause menu, so a Classic player's menu is the plain one.
        Assert.All(FeatureCatalogue.All.Where(f => f.Kind == FeatureKind.Helper), f => Assert.Equal(FeatureHome.PauseMenu, f.Home));
    }

    [Fact]
    public void EveryFeatureIdIsWrittenInTheUiMap()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        var map = File.ReadAllText(Path.Combine(dir, "knowledge", "ui-map.md"));
        foreach (var feature in FeatureCatalogue.All)
        {
            Assert.Contains("`" + feature.Id + "`", map);
        }
    }

    [Fact]
    public void GamePageOffersOnlyWhatWorksForTheGame()
    {
        var red = Entry(GameSystem.GameBoy, 1);
        var gold = Entry(GameSystem.GameBoyColor, 2);
        var diamond = Entry(GameSystem.NintendoDS, 4);
        var sun = Entry(GameSystem.Nintendo3DS, 7);
        var ruby = Entry(GameSystem.GameBoyAdvance, 3, "AXVE");

        Assert.True(FeatureCatalogue.GamePageHas("copy-team", red));
        Assert.True(FeatureCatalogue.GamePageHas("copy-team", diamond));
        Assert.False(FeatureCatalogue.GamePageHas("copy-team", sun));
        Assert.False(FeatureCatalogue.GamePageHas("journey-card", sun));
        Assert.True(FeatureCatalogue.GamePageHas("link-with-another", red));
        Assert.True(FeatureCatalogue.GamePageHas("link-with-another", ruby));
        Assert.False(FeatureCatalogue.GamePageHas("link-with-another", diamond));
        Assert.False(FeatureCatalogue.GamePageHas("link-with-another", sun));
        Assert.True(FeatureCatalogue.GamePageHas("game-clock", gold));
        Assert.False(FeatureCatalogue.GamePageHas("game-clock", red));
        Assert.False(FeatureCatalogue.GamePageHas("game-clock", diamond));
        Assert.False(FeatureCatalogue.GamePageHas("game-clock", ruby));
        Assert.False(FeatureCatalogue.GamePageHas("vault", red)); // a hub feature, not a game page one
        Assert.DoesNotContain(FeatureCatalogue.For(FeatureHome.PauseMenu, diamond), f => f.Id == "party-panel");
        Assert.Contains(FeatureCatalogue.For(FeatureHome.PauseMenu, red), f => f.Id == "party-panel");
        Assert.Contains(FeatureCatalogue.For(FeatureHome.PauseMenu, sun), f => f.Id == "stereo-3d");
    }

    [Fact]
    public void SettingsSearchMatchesTitleDescriptionAndKeywordsAndEveryWord()
    {
        Assert.Equal(SettingsIndex.All.Count, SettingsIndex.Search("").Count);
        Assert.Equal(SettingsIndex.All.Count, SettingsIndex.Search(null).Count);

        var clock = Assert.Single(SettingsIndex.Search("clock"));
        Assert.Equal("game-clock", clock.Id);
        Assert.Equal(SettingScope.PerGame, clock.Scope);
        Assert.NotEmpty(clock.Where);

        Assert.Contains(SettingsIndex.Search("PARTY PANEL"), s => s.Id == "helper-tools");
        Assert.Contains(SettingsIndex.Search("gamepad"), s => s.Id == "controller-setup");
        Assert.Single(SettingsIndex.Search("controller nintendo"));
        Assert.Empty(SettingsIndex.Search("zzzz"));
        Assert.Empty(SettingsIndex.Search("clock gamepad")); // every word must match
        Assert.All(SettingsIndex.All.Where(s => s.Scope == SettingScope.Global), s => Assert.Equal("", s.Where));
    }

    /// <summary>V1141-3: library care, profiles and couch mode are findable in Settings (reviewer S7).</summary>
    [Theory]
    [InlineData("library care", "library-care", "library")]
    [InlineData("repair", "library-care", "library")]
    [InlineData("whole library backup", "library-care", "library")]
    [InlineData("profiles", "profiles", "library")]
    [InlineData("family", "profiles", "library")]
    [InlineData("couch", "couch-mode", "play")]
    [InlineData("local multiplayer", "couch-mode", "play")]
    public void SettingsSearchFindsLibraryCareProfilesAndCouchMode(string query, string id, string section)
    {
        Assert.Contains(SettingsIndex.Search(query), s => s.Id == id);
        Assert.Equal(section, SettingsIndex.SectionOf(id).Id);
    }

    [Fact]
    public void EverySettingSitsInExactlyOneSidebarSection()
    {
        foreach (var setting in SettingsIndex.All)
        {
            Assert.Single(SettingsIndex.Sections, s => s.SettingIds.Contains(setting.Id));
        }

        var inSections = SettingsIndex.Sections.SelectMany(s => s.SettingIds).ToList();
        Assert.Equal(SettingsIndex.All.Count, inSections.Count); // no id names a setting that does not exist
        Assert.Equal("controls", SettingsIndex.SectionOf("controller-setup").Id);
        Assert.Equal("play", SettingsIndex.SectionOf("game-clock").Id);
        Assert.Equal(SettingsIndex.Sections.Count, SettingsIndex.Sections.Select(s => s.Id).Distinct().Count());
    }

    /// <summary>LF3-4: Streaming sits under Advanced and Updates under About; the sidebar no longer has a Streaming or an Updates section, and
    /// every setting id is still reachable from one section (the list below names each).</summary>
    [Fact]
    public void LF34StreamingIsUnderAdvancedAndUpdatesAreUnderAbout()
    {
        Assert.DoesNotContain(SettingsIndex.Sections, s => s.Id is "streaming" or "updates");
        Assert.Equal(["play", "controls", "display", "library", "advanced", "about"], SettingsIndex.Sections.Select(s => s.Id));
        Assert.Equal("advanced", SettingsIndex.SectionOf("stream-overlay").Id);
        Assert.Equal("advanced", SettingsIndex.SectionOf("pkhex-path").Id);
        Assert.Equal("about", SettingsIndex.SectionOf("check-updates").Id);
        Assert.Equal("about", SettingsIndex.SectionOf("copy-diagnostics").Id);
        Assert.Equal("About and updates", SettingsIndex.Sections.Single(s => s.Id == "about").Title);

        var expected = new Dictionary<string, string>
        {
            ["appearance"] = "display", ["text-size"] = "display", ["tv-mode"] = "display", ["reduce-motion"] = "display", ["mica-backdrop"] = "display", ["colour-safe-marks"] = "display", ["ui-sounds"] = "display",
            ["ui-rumble"] = "controls", ["on-screen-keyboard"] = "controls",["screensaver"] = "display", ["living-covers"] = "display", ["theme-packs"] = "display", ["display-filter"] = "display", ["handheld-look"] = "display",["display-palette"] = "display", ["display-border"] = "display", ["display-smoothing"] = "display", ["quality-3ds"] = "display",
            ["extras"] = "play", ["play-style"] = "play", ["helper-tools"] = "play", ["reset-classic"] = "play", ["couch-mode"] = "play", ["game-boy-printer"] = "play",
            ["battle-helper"] = "play", ["switch-advice"] = "play", ["route-helper"] = "play", ["soul-link-panel"] = "play", ["training-helper"] = "play", ["splits"] = "play",
            ["challenges"] = "play", ["rewind"] = "play", ["sound-controls"] = "play", ["pause-in-background"] = "play", ["break-reminder"] = "play", ["play-limit"] = "play", ["battle-recap"] = "play", ["next-goal"] = "play", ["berry-timers"] = "play", ["session-summary"] = "play", ["welcome-back"] = "play", ["weekday-events"] = "play", ["today-card"] = "play", ["legendary-checklist"] = "play", ["boss-preview"] = "play", ["missing-items"] = "play",["type-chart"] = "play", ["egg-steps"] = "play",["comfort-instant-text"] = "play", ["comfort-run-anywhere"] = "play",
            ["comfort-skip-intro"] = "play", ["comfort-fast-bars"] = "play", ["comfort-battle-animations"] = "play", ["game-clock"] = "play", ["game-performance"] = "play",
            ["controller-setup"] = "controls", ["controller-setup-ds"] = "controls", ["player-shortcuts"] = "controls",
            ["save-sync"] = "library", ["library-folder"] = "library", ["library-care"] = "library", ["profiles"] = "library", ["auto-backup"] = "library",
            ["pkhex-path"] = "advanced", ["stream-overlay"] = "advanced", ["memory-watch"] = "advanced",
            ["check-updates"] = "about", ["intro-cards"] = "about", ["copy-diagnostics"] = "about",
        };
        Assert.Equal(SettingsIndex.All.Count, expected.Count);
        foreach (var (id, section) in expected)
        {
            Assert.Equal(section, SettingsIndex.SectionOf(id).Id);
        }
    }

    [Fact]
    public void ContinueCardIsTheGamePlayedLastAndNothingBeforeAnythingWasPlayed()
    {
        var dir = TempDir();
        var rom = Path.Combine(dir, "src.gb");
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        File.WriteAllBytes(rom, header);
        var library = Path.Combine(dir, "library");
        var importer = new LibraryImporter(library);
        importer.Import(rom, _ => false);
        var entries = importer.ReadManifest();
        var now = new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

        Assert.Null(ContinueCard.Pick(library, entries, now));

        var romPath = Path.Combine(library, entries[0].LibraryFileName);
        JournalRecorder.Begin(library, romPath, entries[0].Title, GameSystem.GameBoy, now.AddHours(-30)).End(now.AddHours(-29));
        JournalRecorder.Begin(library, romPath, entries[0].Title, GameSystem.GameBoy, now.AddHours(-3)).End(now.AddHours(-2));

        var card = ContinueCard.Pick(library, entries, now);
        Assert.NotNull(card);
        Assert.Equal(entries[0].Title, card.Entry.Title);
        Assert.Equal("Played 2 hours ago", card.Detail);
        Assert.False(card.CanResume);

        var states = LibrarySavePaths.SaveStateFolder(library, entries[0]);
        Directory.CreateDirectory(states);
        File.WriteAllBytes(Path.Combine(states, "quick.state"), [1]); // an F5 save is not a resume state
        Assert.False(ContinueCard.Pick(library, entries, now)!.CanResume);
        File.WriteAllBytes(Path.Combine(states, "auto.state"), [1]);
        Assert.True(ContinueCard.Pick(library, entries, now)!.CanResume); // no signature: a 1.6 state, still resumes (V17-7c2 M2)
        File.Delete(Path.Combine(states, "auto.state"));
        var sav = LibrarySavePaths.BatterySavePath(romPath);
        File.WriteAllBytes(sav, [1, 2]);
        new SaveStateManager(states).SaveResume(new NoopCore(), sav);
        Assert.True(ContinueCard.Pick(library, entries, now)!.CanResume);
        File.WriteAllBytes(sav, [1, 2, 3]); // the save moved on since the state was written
        Assert.False(ContinueCard.Pick(library, entries, now)!.CanResume);

        // L2: with the Game Boy Printer on, the Player keeps this game's states in the "-gambatte" folder, so the card looks there.
        new PlayerSettingsStore(library).SaveGameBoyPrinter(true);
        Assert.False(ContinueCard.Pick(library, entries, now)!.CanResume);
        File.WriteAllBytes(sav, [1, 2]);
        new SaveStateManager(states + "-gambatte").SaveResume(new NoopCore(), sav);
        Assert.True(ContinueCard.Pick(library, entries, now)!.CanResume);
    }

    [Theory]
    [InlineData(30, "Played just now")]
    [InlineData(600, "Played 10 minutes ago")]
    [InlineData(3600, "Played 1 hour ago")]
    [InlineData(86400 * 3, "Played 3 days ago")]
    public void ContinueCardSaysHowLongAgoInPlainWords(int seconds, string expected) =>
        Assert.Equal(expected, ContinueCard.Describe(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void ExperimentalFlagMarksExactlyTheFeaturesWithOpenRealSessionChecks()
    {
        // LF2-9: couch mode, Soul Link, randomizer setup, event writing and Pokewalker carry the "Experimental" tag; nothing is hidden or removed.
        var flagged = FeatureCatalogue.All.Where(f => f.Experimental).Select(f => f.Id).Order().ToArray();
        // V122-6: Link Room over Wi-Fi joins them (two real PCs never linked by a test).
        Assert.Equal(["couch-mode", "ds-trade", "event-gallery", "link-wifi", "pokewalker", "randomize", "soul-link"], flagged);
    }

    [Fact]
    public void WhatsNewShowsOnceAfterTheFirstRunQuestionAndOnlyForVersionsWithNotes()
    {
        var notes = new Dictionary<string, string[]> { ["1.7.0"] = ["One line."], ["1.7.1"] = [] };

        // Not asked yet: the first-run card comes first.
        Assert.Null(WhatsNewCard.For(new AppPrefs(), "1.7.0", notes));

        var asked = AppPrefs.For(PlayStyle.Classic);
        var card = WhatsNewCard.For(asked, "1.7.0", notes);
        Assert.NotNull(card);
        Assert.Equal(["One line."], card.Lines);

        // Seen, no notes, empty notes: no card.
        Assert.Null(WhatsNewCard.For(AppPrefs.For(PlayStyle.Classic, "1.7.0"), "1.7.0", notes));
        Assert.Null(WhatsNewCard.For(asked, "1.8.0", notes));
        Assert.Null(WhatsNewCard.For(asked, "1.7.1", notes));
    }
}
