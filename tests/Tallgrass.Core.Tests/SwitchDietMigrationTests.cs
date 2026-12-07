using System.Diagnostics;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-6: the switch-diet prefs migration (plans/V200-5.md "Tests V200-6 must add", tests 1-10 and 12; test 11 is in the App suite).</summary>
public class SwitchDietMigrationTests
{
    private static readonly string[] ComfortRows =
        ["year-in-review", "ribbon-checklist", "ds-trade", "link-wifi", "run-recipes", "couch-tournament", "ui-sounds", "screensaver", "theme-packs", "macro-input", "input-recording", "game-cheats"];

    private static readonly string[] HelperRows =
        ["party-panel", "stream-overlay", "game-boy-printer", "nuzlocke", "shiny-hunt", "battle-helper", "route-helper", "training-helper", "splits", "challenges"];

    private static readonly string[] SwitchExtras = ["session-summary", "memory-watch", "couch-mode", "soul-link"];

    private static string TempDir() => Directory.CreateTempSubdirectory("tallgrass-switchdiet-").FullName;

    private static LibraryEntry Game(string file = "red.gb") =>
        new(GameSystem.GameBoy, "Red", "", "USA", 1, file, "sha", DateTimeOffset.UnixEpoch, file);

    private static AppPrefs Upgrade(string root, params LibraryEntry[] games) =>
        new AppPrefsStore(root).UpgradeSwitchDiet(new PlayerSettingsStore(root), new GameSettingsStore(root), games, "2.0.0");

    private static void AssertNoExtraOn(AppPrefs prefs) =>
        Assert.All(Extras.All, e => Assert.False(Extras.IsOn(prefs, e.Id), e.Id));

    /// <summary>The 1.x shape of app-prefs.json (the keys a 1.x app knows), for the rollback test.</summary>
    private sealed record AppPrefsV1
    {
        public PlayStyle? Style { get; init; }
        public bool HelperTools { get; init; }
        public bool ComfortFeatures { get; init; }
        public ThemeChoice Theme { get; init; } = ThemeChoice.Dark;
        public bool SessionSummary { get; init; }
    }

    [Fact]
    public void Test1NoFileIsANewPlayerWithNoExtraOn()
    {
        var root = TempDir();
        var prefs = Upgrade(root);
        Assert.Equal(1, prefs.SwitchDiet);
        Assert.Empty(prefs.ExtrasOn);
        Assert.Equal(PlayStyle.Comfortable, prefs.Style);
        AssertNoExtraOn(prefs);
        var read = new AppPrefsStore(root).Read();
        Assert.Equal(1, read.SwitchDiet);
        AssertNoExtraOn(read);
        Assert.Equal("2.0.0", read.LastSeenVersion); // an empty library marks the version seen, as Choose did
        Assert.False(File.Exists(Path.Combine(root, AppPrefsStore.BackupFileName))); // nothing to back up
    }

    [Fact]
    public void Test2StyleNullIsANewPlayerAndKeepsThemeAndTextSize()
    {
        var root = TempDir();
        new AppPrefsStore(root).Save(new AppPrefs { Theme = ThemeChoice.Light, TextSize = TextSizeChoice.Larger });
        var prefs = Upgrade(root);
        Assert.Equal(1, prefs.SwitchDiet);
        Assert.Empty(prefs.ExtrasOn);
        Assert.Equal(PlayStyle.Comfortable, prefs.Style);
        Assert.Equal(ThemeChoice.Light, prefs.Theme);
        Assert.Equal(TextSizeChoice.Larger, prefs.TextSize);
        AssertNoExtraOn(prefs);
    }

    [Fact]
    public void Test3ClassicGetsNoExtraAndItsUnappliedGameSwitchesAreClearedWithABackup()
    {
        var root = TempDir();
        var store = new AppPrefsStore(root);
        store.Choose(PlayStyle.Classic, "1.70.0");
        store.Update(p => p with { SessionSummary = true, MemoryWatch = true, CouchMode = true, SoulLink = true, Display = p.Display with { PaletteGameBoy = "Pocket" } });
        var games = new GameSettingsStore(root);
        var romPath = Path.Combine(root, "red.gb");
        games.SaveComfort(romPath, new ComfortSwitches(true, false, false, false, false));
        var settingsPath = games.PathFor(romPath);

        var prefs = Upgrade(root, Game());
        // Plan fix: rule 3 keeps the two Core-kind rows a Classic player already saw (randomize, pokewalker); every other Extra is off.
        Assert.All(Extras.All.Where(e => e.Id is not ("randomize" or "pokewalker")), e => Assert.False(Extras.IsOn(prefs, e.Id), e.Id));
        Assert.Equal(["randomize", "pokewalker"], prefs.ExtrasOn);
        Assert.False(prefs.SessionSummary);
        Assert.False(prefs.MemoryWatch);
        Assert.False(prefs.CouchMode);
        Assert.False(prefs.SoulLink);
        Assert.Null(prefs.Display.PaletteGameBoy); // the Player ignored it for Classic, so the game looks the same
        Assert.False(games.Read(romPath).ComfortInstantText);
        var backup = Path.ChangeExtension(settingsPath, ".v1-backup");
        Assert.True(File.Exists(backup));
        Assert.Contains("\"ComfortInstantText\": true", File.ReadAllText(backup), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(root, AppPrefsStore.BackupFileName)));
        Assert.Equal(PlayStyle.Classic, prefs.Style); // kept for rollback
    }

    [Fact]
    public void Test4ComfortableGetsTheComfortRowsAndKeepsItsOwnSessionSummaryChoice()
    {
        foreach (var summary in new[] { true, false })
        {
            var root = TempDir();
            var store = new AppPrefsStore(root);
            store.Choose(PlayStyle.Comfortable, "");
            store.Update(p => p with { SessionSummary = summary });
            var games = new GameSettingsStore(root);
            var romPath = Path.Combine(root, "red.gb");
            games.SaveComfort(romPath, new ComfortSwitches(true, false, false, false, false));

            var prefs = Upgrade(root, Game());
            Assert.Equal(Extras.Ordered([.. ComfortRows, "randomize", "pokewalker"]), prefs.ExtrasOn);
            Assert.All(ComfortRows, id => Assert.True(Extras.IsOn(prefs, id), id));
            Assert.True(Extras.IsOn(prefs, "randomize"));
            Assert.True(Extras.IsOn(prefs, "pokewalker"));
            Assert.All(HelperRows, id => Assert.False(Extras.IsOn(prefs, id), id));
            Assert.Equal(summary, prefs.SessionSummary);
            Assert.True(games.Read(romPath).ComfortInstantText); // the Player applied it before, so it stays
        }
    }

    [Fact]
    public void Test5HelperGetsAll24RowExtras()
    {
        var root = TempDir();
        new AppPrefsStore(root).Choose(PlayStyle.Helper, "");
        var prefs = Upgrade(root);
        Assert.Equal(24, prefs.ExtrasOn.Count);
        Assert.All(Extras.All.Where(e => e.Kind == ExtraKind.Row), e => Assert.True(Extras.IsOn(prefs, e.Id), e.Id));
    }

    [Fact]
    public void Test6ClassicWithAPanelOnOrANuzlockeRunKeepsThatRow()
    {
        var root = TempDir();
        new AppPrefsStore(root).Choose(PlayStyle.Classic, "");
        new PlayerSettingsStore(root).SaveLivePanel(true);
        new NuzlockeStore(root).Save(new NuzlockeState { GameId = "red" });

        var prefs = Upgrade(root, Game());
        Assert.True(Extras.IsOn(prefs, "party-panel"));
        Assert.True(Extras.IsOn(prefs, "nuzlocke"));
        Assert.Equal(["randomize", "pokewalker", "party-panel", "nuzlocke"], prefs.ExtrasOn); // randomize and pokewalker: Core kind, seen before (rule 3)
    }

    [Fact]
    public void Test7AMigratedFileReadByThe1xShapeKeepsTheOldStyleKeys()
    {
        var root = TempDir();
        new AppPrefsStore(root).Choose(PlayStyle.Helper, "");
        Upgrade(root);
        var path = Path.Combine(root, AppPrefsStore.FileName);
        Assert.Contains("\"SwitchDiet\": 1", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Contains("\"ExtrasOn\"", File.ReadAllText(path), StringComparison.Ordinal);

        string? quarantined = null;
        var old = ManifestRecovery.ReadOrQuarantine(path, new AppPrefsV1(), msg => quarantined = msg);
        Assert.Null(quarantined); // 1.x reads the file (unknown members are ignored), so no first-run question after a rollback
        Assert.True(File.Exists(path));
        Assert.Equal(PlayStyle.Helper, old.Style);
        Assert.True(old.ComfortFeatures);
        Assert.True(old.HelperTools);
    }

    [Fact]
    public void Test8RunningTheUpgradeTwiceChangesNothingAndTheBackupIsWrittenOnce()
    {
        var root = TempDir();
        var store = new AppPrefsStore(root);
        store.Choose(PlayStyle.Classic, "");
        var games = new GameSettingsStore(root);
        var romPath = Path.Combine(root, "red.gb");
        games.SaveComfort(romPath, new ComfortSwitches(true, true, false, false, false));
        var backup = Path.Combine(root, AppPrefsStore.BackupFileName);

        Upgrade(root, Game());
        var prefsAfterFirst = File.ReadAllText(store.Path);
        var backupAfterFirst = File.ReadAllText(backup);
        var gameAfterFirst = File.ReadAllText(games.PathFor(romPath));
        var gameBackup = Path.ChangeExtension(games.PathFor(romPath), ".v1-backup");
        var gameBackupAfterFirst = File.ReadAllText(gameBackup);

        Upgrade(root, Game());
        Assert.Equal(prefsAfterFirst, File.ReadAllText(store.Path));
        Assert.Equal(backupAfterFirst, File.ReadAllText(backup));
        Assert.Equal(gameAfterFirst, File.ReadAllText(games.PathFor(romPath)));
        Assert.Equal(gameBackupAfterFirst, File.ReadAllText(gameBackup));

        // A later re-run from scratch (marker cleared by hand) never overwrites the first backup.
        store.Save(store.ReadRaw() with { SwitchDiet = 0, Theme = ThemeChoice.Light });
        Upgrade(root, Game());
        Assert.Equal(backupAfterFirst, File.ReadAllText(backup));
    }

    [Fact]
    public void Test9TurnAllOnAndHideAllSetExactlyThe28()
    {
        var root = TempDir();
        var store = new AppPrefsStore(root);
        Upgrade(root);
        new PlayerSettingsStore(root).SaveLivePanel(true);

        var on = store.TurnAllExtrasOn();
        Assert.Equal(28, Extras.All.Count);
        Assert.Equal(24, on.ExtrasOn.Count);
        Assert.All(Extras.All, e => Assert.True(Extras.IsOn(on, e.Id), e.Id));
        Assert.All(SwitchExtras, id => Assert.Equal(ExtraKind.Switch, Extras.Find(id)!.Kind));
        Assert.True(on.SessionSummary && on.MemoryWatch && on.CouchMode && on.SoulLink);

        var off = store.HideAllExtras();
        Assert.Empty(off.ExtrasOn);
        AssertNoExtraOn(off);
        Assert.False(off.SessionSummary || off.MemoryWatch || off.CouchMode || off.SoulLink);
        Assert.False(new PlayerSettingsStore(root).ReadLivePanel()); // the pause-menu helpers are cleared, as Reset to classic did
        Assert.True(Extras.IsOn(off, "pins")); // always on stays on
        Assert.True(Extras.IsOn(off, "next-goal"));

        store.SetExtra("nuzlocke", true);
        Assert.Equal(["nuzlocke"], store.Read().ExtrasOn);
    }

    [Fact]
    public void Test10EveryCatalogueEntryHasExactlyOneVerdictAndEveryIdIsReal()
    {
        var ids = FeatureCatalogue.All.Select(f => f.Id).ToHashSet();
        Assert.All(Extras.All, e => Assert.Contains(e.Id, ids));
        Assert.Equal(28, Extras.All.Select(e => e.Id).Distinct().Count());
        foreach (var (id, target) in FeatureVerdicts.Merged)
        {
            Assert.Contains(id, ids);
            Assert.True(target == FeatureVerdicts.ExtrasListId || ids.Contains(target), $"{id} -> {target}");
            Assert.NotEqual(FeatureVerdict.Merged, target == FeatureVerdicts.ExtrasListId ? FeatureVerdict.AlwaysOn : FeatureVerdicts.Of(target)); // one hop
            Assert.Null(Extras.Find(id));
        }

        Assert.All(FeatureVerdicts.Retired, id => Assert.Contains(id, ids));
        var counts = FeatureCatalogue.All.GroupBy(f => f.Verdict).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(99, counts[FeatureVerdict.AlwaysOn]); // V200-5's 94 + V200-15's add-folder, library-folder, game-storage + V200-23's player-shortcuts + V200-25's handheld-look
        Assert.Equal(62, counts[FeatureVerdict.Merged]);
        Assert.Equal(28, counts[FeatureVerdict.Extra]);
        Assert.Equal(3, counts[FeatureVerdict.Retired]);
        Assert.Equal(FeatureCatalogue.All.Count, counts.Values.Sum());

        var fresh = new AppPrefs { SwitchDiet = 1 };
        Assert.All(FeatureCatalogue.All, f => Assert.Equal(f.Verdict == FeatureVerdict.AlwaysOn, Extras.IsOn(fresh, f.Id) && f.Verdict != FeatureVerdict.Merged));
        Assert.All(FeatureVerdicts.Retired, id => Assert.False(Extras.IsOn(fresh, id)));
    }

    [Fact]
    public void Test12EveryCatalogueEntryHasAVerdictInThePlan()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        var start = new ProcessStartInfo("node") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine("tools", "v200-5-features.js"));
        start.ArgumentList.Add("--check");
        start.ArgumentList.Add(Path.Combine("plans", "V200-5.md"));
        using var node = Process.Start(start)!;
        var output = node.StandardOutput.ReadToEnd() + node.StandardError.ReadToEnd();
        Assert.True(node.WaitForExit(60_000));
        Assert.True(node.ExitCode == 0, output);
        Assert.Contains("missing 0, extra 0, duplicate 0", output, StringComparison.Ordinal);
    }
}
