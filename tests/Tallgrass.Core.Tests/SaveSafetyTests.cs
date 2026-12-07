using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1-7: schema-versioned manifests, library backups and the migrate-or-roll-back runner.</summary>
public class SaveSafetyTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-safety-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string P(params string[] parts) => Path.Combine([_root, .. parts]);

    private static readonly JsonSerializerOptions Bare = new() { WriteIndented = true };

    /// <summary>A library with legacy (version 1, bare) manifests plus saves, states and history.</summary>
    private void SeedLegacyLibrary()
    {
        var entry = new LibraryEntry(GameSystem.GameBoy, "Red", "DMG-APAE", "USA", 1, "red.gb", "abc", DateTimeOffset.UnixEpoch, "red.zip");
        File.WriteAllText(P("library.json"), JsonSerializer.Serialize(new List<LibraryEntry> { entry }, Bare));
        File.WriteAllText(P("controllers.json"), "{}");
        File.WriteAllBytes(P("red.sav"), [1, 2, 3, 4]);
        File.WriteAllBytes(P("gold.rtc"), [9, 9]);
        Directory.CreateDirectory(P("red.states"));
        File.WriteAllBytes(P("red.states", "quick.state"), [7, 7, 7]);
        Directory.CreateDirectory(P("red.history"));
        var v = new SaveVersion("red-1.sav", DateTimeOffset.UnixEpoch, "h", 4);
        File.WriteAllText(P("red.history", "history.json"), JsonSerializer.Serialize(new List<SaveVersion> { v }, Bare));
        File.WriteAllBytes(P("red.history", "red-1.sav"), [1, 2, 3, 4]);
        File.WriteAllBytes(P("red.gb"), [0, 0]); // ROM copy: deliberately not backed up
    }

    [Fact]
    public void LegacyBareFileReadsAsVersionOneAndRewritesAsCurrent()
    {
        File.WriteAllText(P("m.json"), "[1,2,3]");
        Assert.Equal(1, VersionedJson.ReadVersion(P("m.json")));
        Assert.Equal([1, 2, 3], VersionedJson.Read<List<int>>(P("m.json"), []));

        Assert.True(VersionedJson.UpgradeInPlace(P("m.json")));
        Assert.Equal(VersionedJson.Current, VersionedJson.ReadVersion(P("m.json")));
        Assert.Equal([1, 2, 3], VersionedJson.Read<List<int>>(P("m.json"), []));
        Assert.False(VersionedJson.UpgradeInPlace(P("m.json")));
    }

    [Fact]
    public void MissingFileGivesFallbackAndNoVersion()
    {
        Assert.Null(VersionedJson.ReadVersion(P("nope.json")));
        Assert.Equal([5], VersionedJson.Read<List<int>>(P("nope.json"), [5]));
        Assert.False(VersionedJson.UpgradeInPlace(P("nope.json")));
    }

    [Fact]
    public void ForwardMigrationRunsForTheOldVersionOnly()
    {
        File.WriteAllText(P("m.json"), "[1,2]");
        var migrations = new Dictionary<int, Func<JsonNode?, JsonNode?>>
        {
            [1] = n => new JsonArray([.. n!.AsArray().Select(x => (JsonNode?)JsonValue.Create(x!.GetValue<int>() * 10))]),
        };
        Assert.Equal([10, 20], VersionedJson.Read<List<int>>(P("m.json"), [], migrations));

        VersionedJson.Write(P("cur.json"), new List<int> { 1, 2 });
        Assert.Equal([1, 2], VersionedJson.Read<List<int>>(P("cur.json"), [], migrations));
    }

    [Fact]
    public void NewerFileIsRefusedAndLeftUntouched()
    {
        var text = "{\"schemaVersion\": 99, \"data\": [1]}";
        File.WriteAllText(P("m.json"), text);
        Assert.Throws<NewerSchemaException>(() => VersionedJson.Read<List<int>>(P("m.json"), []));
        Assert.Throws<NewerSchemaException>(() => VersionedJson.UpgradeInPlace(P("m.json")));
        Assert.Equal(text, File.ReadAllText(P("m.json")));
    }

    [Fact]
    public void WriteIsAtomicNoTempFileLeftBehind()
    {
        VersionedJson.Write(P("sub", "m.json"), new List<int> { 1 });
        Assert.False(File.Exists(P("sub", "m.json.tmp")));
        Assert.Equal(VersionedJson.Current, VersionedJson.ReadVersion(P("sub", "m.json")));
    }

    [Fact]
    public void RealStoresReadLegacyFilesAndWriteCurrent()
    {
        SeedLegacyLibrary();
        var importer = new LibraryImporter(_root);
        var entries = importer.ReadManifest();
        Assert.Equal("Red", Assert.Single(entries).Title);

        var history = new SaveHistory(P("red.history"));
        Assert.Equal("red-1.sav", Assert.Single(history.ListVersions()).FileName);

        // ControllerProfileStore: save (current layout), convert the file to the legacy bare layout by hand, read it back.
        var store = new ControllerProfileStore(_root);
        store.SaveMapping("dev-1", GameSystem.GameBoy, ControllerMapping.DefaultFor(GamepadKind.Xbox));
        Assert.Equal(VersionedJson.Current, VersionedJson.ReadVersion(P("controllers.json")));
        var data = JsonNode.Parse(File.ReadAllText(P("controllers.json")))!["data"]!.ToJsonString();
        File.WriteAllText(P("controllers.json"), data);
        Assert.Equal(1, VersionedJson.ReadVersion(P("controllers.json")));
        Assert.True(store.HasSavedMapping("dev-1", GameSystem.GameBoy));
    }

    [Fact]
    public void BackupCopiesSavesStatesAndManifestsButNotRoms()
    {
        SeedLegacyLibrary();
        var dir = LibraryBackup.Create(_root, "1.0.0-rc.1");
        Assert.Equal(P("backups", "1.0.0-rc.1"), dir);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Path.Combine(dir, "red.sav")));
        Assert.Equal([9, 9], File.ReadAllBytes(Path.Combine(dir, "gold.rtc")));
        Assert.Equal([7, 7, 7], File.ReadAllBytes(Path.Combine(dir, "red.states", "quick.state")));
        Assert.True(File.Exists(Path.Combine(dir, "red.history", "history.json")));
        Assert.True(File.Exists(Path.Combine(dir, "library.json")));
        Assert.True(File.Exists(Path.Combine(dir, "controllers.json")));
        Assert.False(File.Exists(Path.Combine(dir, "red.gb")));
    }

    /// <summary>Found in V12-5: the importer puts games (and so their saves) in one folder per system, and the backup only
    /// looked at the top folder, so an app update backed up no save at all. Backup folders themselves are not re-copied.</summary>
    [Fact]
    public void BackupFindsSavesInTheSystemFoldersWhereTheImporterPutsThem()
    {
        Directory.CreateDirectory(P("GameBoyAdvance", "emerald.states"));
        File.WriteAllBytes(P("GameBoyAdvance", "emerald.gba"), [0xAA]);
        File.WriteAllBytes(P("GameBoyAdvance", "emerald.sav"), [5, 6]);
        File.WriteAllBytes(P("GameBoyAdvance", "emerald.states", "auto.state"), [8]);
        Directory.CreateDirectory(P("GameBoyColor", "crystal.history"));
        File.WriteAllText(P("GameBoyColor", "crystal.history", "history.json"), "[]");
        File.WriteAllBytes(P("GameBoyColor", "crystal.rtc"), [3]);
        Directory.CreateDirectory(P(HackUpdates.BackupFolderName, "old"));
        File.WriteAllBytes(P(HackUpdates.BackupFolderName, "old", "hack.sav"), [1]);
        LibraryBackup.Create(_root, "earlier");

        var dir = LibraryBackup.Create(_root, "1.2.0");

        Assert.Equal([5, 6], File.ReadAllBytes(Path.Combine(dir, "GameBoyAdvance", "emerald.sav")));
        Assert.Equal([8], File.ReadAllBytes(Path.Combine(dir, "GameBoyAdvance", "emerald.states", "auto.state")));
        Assert.Equal([3], File.ReadAllBytes(Path.Combine(dir, "GameBoyColor", "crystal.rtc")));
        Assert.True(File.Exists(Path.Combine(dir, "GameBoyColor", "crystal.history", "history.json")));
        Assert.False(File.Exists(Path.Combine(dir, "GameBoyAdvance", "emerald.gba")));
        Assert.False(Directory.Exists(Path.Combine(dir, HackUpdates.BackupFolderName)));
        Assert.False(Directory.Exists(Path.Combine(dir, LibraryBackup.FolderName)));

        File.WriteAllBytes(P("GameBoyAdvance", "emerald.sav"), [0xFF]);
        LibraryBackup.Restore(_root, dir);
        Assert.Equal([5, 6], File.ReadAllBytes(P("GameBoyAdvance", "emerald.sav")));
    }

    [Fact]
    public void BackupKeepsOnlyTheLastThree()
    {
        SeedLegacyLibrary();
        var t = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var label in new[] { "a", "b", "c", "d", "e" })
        {
            var dir = LibraryBackup.Create(_root, label);
            Directory.SetLastWriteTimeUtc(dir, t);
            t = t.AddHours(1);
        }

        var kept = LibraryBackup.List(_root).Select(Path.GetFileName).ToList();
        Assert.Equal(["e", "d", "c"], kept);
    }

    [Fact]
    public void BackupsFolderIsNotBackedUpIntoItself()
    {
        SeedLegacyLibrary();
        LibraryBackup.Create(_root, "one");
        var second = LibraryBackup.Create(_root, "two");
        Assert.False(Directory.Exists(Path.Combine(second, "backups")));
    }

    [Fact]
    public void RestoreBringBackOverwrittenAndDeletedSaves()
    {
        SeedLegacyLibrary();
        var dir = LibraryBackup.Create(_root, "1.0.0");
        File.WriteAllBytes(P("red.sav"), [0xFF]);
        File.Delete(P("red.states", "quick.state"));
        LibraryBackup.Restore(_root, dir);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(P("red.sav")));
        Assert.Equal([7, 7, 7], File.ReadAllBytes(P("red.states", "quick.state")));
    }

    [Fact]
    public void IncompleteBackupIsRefused()
    {
        var dir = P("backups", "half");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "red.sav"), [1]);
        Assert.Throws<InvalidOperationException>(() => LibraryBackup.Restore(_root, dir));
    }

    [Fact]
    public void MigrationUpgradesEveryManifestAfterABackupAndLeavesSavesAlone()
    {
        SeedLegacyLibrary();
        var result = LibraryMigrator.Migrate(_root, "migrate-1.0.1");
        Assert.Equal(MigrationOutcome.Migrated, result.Outcome);
        Assert.NotNull(result.BackupFolder);
        foreach (var m in LibraryMigrator.ManifestPaths(_root))
        {
            Assert.Equal(VersionedJson.Current, VersionedJson.ReadVersion(m));
        }

        Assert.Equal("Red", Assert.Single(new LibraryImporter(_root).ReadManifest()).Title);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(P("red.sav")));
        // The backup holds the pre-migration (legacy) manifests.
        Assert.Equal(1, VersionedJson.ReadVersion(Path.Combine(result.BackupFolder!, "library.json")));
    }

    [Fact]
    public void MigrationReachesHistoriesInSystemFoldersButNotInBackups()
    {
        // V12-7 review M6: the importer keeps a game and its .history in GameBoyColor\ etc., not the library root.
        SeedLegacyLibrary();
        var legacy = File.ReadAllText(P("red.history", "history.json"));
        Directory.CreateDirectory(P("GameBoyColor", "crystal.history"));
        File.WriteAllText(P("GameBoyColor", "crystal.history", "history.json"), legacy);
        Directory.CreateDirectory(P("hack-backups", "old (before update)", "x.history"));
        File.WriteAllText(P("hack-backups", "old (before update)", "x.history", "history.json"), legacy);

        Assert.Contains(P("GameBoyColor", "crystal.history", "history.json"), LibraryMigrator.ManifestPaths(_root));
        Assert.DoesNotContain(LibraryMigrator.ManifestPaths(_root), m => m.Contains("hack-backups"));

        var result = LibraryMigrator.Migrate(_root, "migrate-x");

        Assert.Equal(MigrationOutcome.Migrated, result.Outcome);
        Assert.Equal(VersionedJson.Current, VersionedJson.ReadVersion(P("GameBoyColor", "crystal.history", "history.json")));
        Assert.Equal(legacy, File.ReadAllText(P("hack-backups", "old (before update)", "x.history", "history.json")));
    }

    [Fact]
    public void MigrationIsANoOpWhenAlreadyCurrent()
    {
        SeedLegacyLibrary();
        LibraryMigrator.Migrate(_root, "first");
        var again = LibraryMigrator.Migrate(_root, "second");
        Assert.Equal(MigrationOutcome.UpToDate, again.Outcome);
        Assert.Null(again.BackupFolder);
        Assert.Single(LibraryBackup.List(_root));
    }

    [Fact]
    public void FailedMigrationRestoresTheBackup()
    {
        SeedLegacyLibrary();
        var before = File.ReadAllText(P("library.json"));
        var beforeHistory = File.ReadAllText(P("red.history", "history.json"));
        var boom = new Dictionary<int, Func<JsonNode?, JsonNode?>>
        {
            // Fails only for the history manifest, so library.json and controllers.json have already been upgraded by then.
            [1] = n => n is JsonArray a && a.Count > 0 && a[0] is JsonObject o && o.ContainsKey("FileName")
                ? throw new InvalidOperationException("cannot migrate history")
                : n,
        };
        var result = LibraryMigrator.Migrate(_root, "migrate-bad", boom);
        Assert.Equal(MigrationOutcome.RolledBack, result.Outcome);
        Assert.Contains("cannot migrate history", result.Error);
        Assert.Equal(before, File.ReadAllText(P("library.json")));
        Assert.Equal(beforeHistory, File.ReadAllText(P("red.history", "history.json")));
        Assert.Equal(1, VersionedJson.ReadVersion(P("library.json")));
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(P("red.sav")));
    }

    [Fact]
    public void NewerManifestBlocksMigrationWithoutTouchingAnything()
    {
        SeedLegacyLibrary();
        File.WriteAllText(P("controllers.json"), "{\"schemaVersion\": 7, \"data\": {}}");
        var result = LibraryMigrator.Migrate(_root, "x");
        Assert.Equal(MigrationOutcome.NewerThanSupported, result.Outcome);
        Assert.Equal(1, VersionedJson.ReadVersion(P("library.json")));
        Assert.Empty(LibraryBackup.List(_root));
    }

    [Fact]
    public void EmptyLibraryMigratesToNothing()
    {
        Assert.Equal(MigrationOutcome.UpToDate, LibraryMigrator.Migrate(_root, "x").Outcome);
        Assert.Equal(MigrationOutcome.UpToDate, LibraryMigrator.Migrate(P("does-not-exist"), "x").Outcome);
    }
}
