using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1-11: damaged manifests, the separate auto-resume state slot, save-history limits, smaller backups and the
/// faster battery flush (fixes for reviews/v1.md B3, S1, S4, S5).</summary>
public sealed class SaveFixTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-savefix-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string P(params string[] parts) => Path.Combine([_root, .. parts]);

    private sealed class FakeSaveRam : ISaveRamCore
    {
        public byte[] Current = [];

        public byte[] GetSaveRam() => Current;

        public void SetSaveRam(byte[] data) => Current = data;
    }

    private sealed class FakeState : ICoreState
    {
        public byte[] Data = [];

        public byte[] Serialize() => Data;

        public bool Unserialize(byte[] state)
        {
            Data = state;
            return true;
        }

        public byte[] CaptureThumbnailPng() => [1];
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{\"schemaVersion\": 2, \"data\": [")]
    [InlineData("not json at all")]
    public void DamagedManifestThrowsCorruptManifestNotARawJsonError(string content)
    {
        File.WriteAllText(P("library.json"), content);

        var ex = Assert.Throws<CorruptManifestException>(() => new LibraryImporter(_root).ReadManifest());
        Assert.Equal(P("library.json"), ex.ManifestPath);
        Assert.Throws<CorruptManifestException>(() => VersionedJson.ReadVersion(P("library.json")));
        Assert.True(File.Exists(P("library.json"))); // reading never touches the file
    }

    [Fact]
    public void ZeroLengthManifestIsReportedAsUnreadableByTheMigratorAndLeftAlone()
    {
        File.WriteAllBytes(P("library.json"), []);

        var result = LibraryMigrator.Migrate(_root, "x");

        Assert.Equal(MigrationOutcome.Unreadable, result.Outcome);
        Assert.Null(result.BackupFolder);
        Assert.Equal(0, new FileInfo(P("library.json")).Length);
        Assert.Contains("damaged", DiagnosticsReport.DescribeMigration(result));
    }

    [Fact]
    public void QuarantineMovesTheBadFileAsideAndOffersTheNewestReadableBackupThenRestoreBringsItBack()
    {
        var entry = new LibraryEntry(GameSystem.GameBoy, "Red", "DMG-APAE", "USA", 1, "red.gb", "abc", DateTimeOffset.UnixEpoch, "red.zip");
        VersionedJson.Write(P("library.json"), new List<LibraryEntry> { entry });
        LibraryBackup.Create(_root, "1.0.0");

        File.WriteAllBytes(P("library.json"), []); // the power cut
        Assert.Throws<CorruptManifestException>(() => new LibraryImporter(_root).ReadManifest());

        var offer = ManifestRecovery.Quarantine(_root, P("library.json"));

        Assert.Equal(P("library.json.corrupt"), offer.CorruptCopyPath);
        Assert.False(File.Exists(P("library.json")));
        Assert.True(File.Exists(P("library.json.corrupt")));
        Assert.NotNull(offer.BackupManifestPath);
        Assert.Equal("1.0.0", offer.BackupLabel);
        Assert.Empty(new LibraryImporter(_root).ReadManifest()); // empty library while nothing is restored

        ManifestRecovery.Restore(P("library.json"), offer.BackupManifestPath);
        Assert.Equal("Red", Assert.Single(new LibraryImporter(_root).ReadManifest()).Title);

        // A second damage keeps every earlier bad copy.
        File.WriteAllText(P("library.json"), "{");
        ManifestRecovery.Quarantine(_root, P("library.json"));
        Assert.True(File.Exists(P("library.json.corrupt2")));
    }

    [Fact]
    public void QuarantineWithoutAnyBackupStillMovesTheFileAside()
    {
        File.WriteAllText(P("library.json"), "nope");

        var offer = ManifestRecovery.Quarantine(_root, P("library.json"));

        Assert.Null(offer.BackupManifestPath);
        Assert.NotNull(offer.CorruptCopyPath);
        Assert.False(File.Exists(P("library.json")));
    }

    [Fact]
    public void ReadOrQuarantineReturnsTheFallbackForADamagedControllersFile()
    {
        File.WriteAllText(P("controllers.json"), "");
        var notes = new List<string>();

        var value = ManifestRecovery.ReadOrQuarantine(P("controllers.json"), new List<int> { 1 }, notes.Add);

        Assert.Equal([1], value);
        Assert.Single(notes);
        Assert.True(File.Exists(P("controllers.json.corrupt")));
        Assert.False(File.Exists(P("controllers.json")));
    }

    [Fact]
    public void DamagedSaveHistoryManifestDoesNotBreakTheNextSnapshot()
    {
        var history = new SaveHistory(P("red.history"));
        File.WriteAllBytes(P("red.sav"), [1, 2, 3]);
        history.SnapshotSaveEnd(P("red.sav"));
        File.WriteAllBytes(P("red.history", "history.json"), []);

        File.WriteAllBytes(P("red.sav"), [4, 5, 6]);
        var snap = history.SnapshotSaveEnd(P("red.sav"));

        Assert.NotNull(snap);
        Assert.Single(history.ListVersions());
    }

    [Fact]
    public void ManifestWritesLeaveNoTempFileAndAreReadable()
    {
        VersionedJson.Write(P("m.json"), new List<int> { 1, 2 });
        AtomicFile.WriteAllBytes(P("x.sav"), [1, 2, 3]);

        Assert.False(File.Exists(P("m.json.tmp")));
        Assert.False(File.Exists(P("x.sav.tmp")));
        Assert.Equal([1, 2], VersionedJson.Read<List<int>>(P("m.json"), []));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(P("x.sav")));
    }

    [Fact]
    public void AutoResumeStateHasItsOwnSlotSoAQuickSaveSurvivesQuitting()
    {
        var states = new SaveStateManager(P("red.states"));
        states.Save(new FakeState { Data = [1, 1] }, SaveStateManager.QuickSlot); // the player's F5
        states.Save(new FakeState { Data = [2, 2] }, SaveStateManager.AutoSlot); // written on quit

        var quick = new FakeState();
        var auto = new FakeState();
        Assert.True(states.Load(quick, SaveStateManager.QuickSlot));
        Assert.True(states.Load(auto, SaveStateManager.AutoSlot));
        Assert.Equal([1, 1], quick.Data);
        Assert.Equal([2, 2], auto.Data);
        Assert.True(File.Exists(SaveStateManager.ThumbnailPath(P("red.states"), SaveStateManager.AutoSlot)));
    }

    [Fact]
    public void HistorySkipsACopyWhenTheSaveIsUnchangedAndKeepsAtMostTwentyVersions()
    {
        var history = new SaveHistory(P("red.history"));
        File.WriteAllBytes(P("red.sav"), [1]);
        var first = history.SnapshotSaveEnd(P("red.sav"));
        var again = history.SnapshotSaveEnd(P("red.sav"));
        Assert.Equal(first!.FileName, again!.FileName);
        Assert.Single(history.ListVersions());

        for (var i = 2; i <= 30; i++)
        {
            File.WriteAllBytes(P("red.sav"), [(byte)i]);
            history.SnapshotSaveEnd(P("red.sav"));
        }

        var versions = history.ListVersions();
        Assert.Equal(SaveHistory.MaxVersions, versions.Count);
        Assert.Equal(SaveHistory.MaxVersions, Directory.GetFiles(P("red.history"), "*.sav").Length);
        Assert.DoesNotContain(versions, v => v.FileName == first.FileName); // the oldest went first
        Assert.Equal(30, File.ReadAllBytes(Path.Combine(P("red.history"), versions[0].FileName))[0]);
    }

    [Fact]
    public void BackupsKeepOnlyTheHistoryManifestNotEveryHistoryCopy()
    {
        Directory.CreateDirectory(P("red.history"));
        File.WriteAllText(P("red.history", "history.json"), "[]");
        File.WriteAllBytes(P("red.history", "20260101-000000-abcd.sav"), new byte[32 * 1024]);
        Directory.CreateDirectory(P("red.states"));
        File.WriteAllBytes(P("red.states", "auto.state"), [5]);

        var backup = LibraryBackup.Create(_root, "1.0.0");

        Assert.True(File.Exists(Path.Combine(backup, "red.history", "history.json")));
        Assert.False(File.Exists(Path.Combine(backup, "red.history", "20260101-000000-abcd.sav")));
        Assert.True(File.Exists(Path.Combine(backup, "red.states", "auto.state")));
    }

    [Fact]
    public void BatterySaveFlushesTwoSecondsAfterTheFirstChangeByDefault()
    {
        var now = new DateTimeOffset(2026, 9, 28, 12, 0, 0, TimeSpan.Zero);
        var core = new FakeSaveRam { Current = [9, 9, 9] };
        var manager = new BatterySaveManager(core, P("red.sav"), clock: () => now);

        Assert.False(manager.Tick());
        now = now.AddSeconds(1);
        Assert.False(manager.Tick());
        now = now.AddSeconds(1);
        Assert.True(manager.Tick());
        Assert.Equal([9, 9, 9], File.ReadAllBytes(P("red.sav")));
        Assert.False(File.Exists(P("red.sav.tmp")));
        Assert.Equal(TimeSpan.FromSeconds(2), BatterySaveManager.DefaultFlushInterval);
    }

    [Fact]
    public void JsonExceptionsFromAWrongShapeAreAlsoReportedAsCorrupt()
    {
        File.WriteAllText(P("library.json"), "{\"schemaVersion\": 2, \"data\": {\"not\": \"a list\"}}");

        Assert.Throws<CorruptManifestException>(() => new LibraryImporter(_root).ReadManifest());
    }
}
