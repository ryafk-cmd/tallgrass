using Xunit;

namespace Tallgrass.Core.Tests;

public class SaveStateManagerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-savestate-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private sealed class FakeCoreState : ICoreState
    {
        public byte[] StateToSerialize = [1, 2, 3, 4];
        public byte[] ThumbnailToCapture = [9, 9, 9];
        public byte[]? LastUnserialized;
        public bool UnserializeSucceeds = true;

        public int SerializeCalls;

        public byte[] Serialize()
        {
            SerializeCalls++;
            return StateToSerialize;
        }

        public bool Unserialize(byte[] state)
        {
            LastUnserialized = state;
            return UnserializeSucceeds;
        }

        public byte[] CaptureThumbnailPng() => ThumbnailToCapture;
    }

    [Fact]
    public void SaveWritesStateAndThumbnail()
    {
        var manager = new SaveStateManager(_root);
        var core = new FakeCoreState();

        manager.Save(core, 0);

        Assert.True(manager.HasSlot(0));
        Assert.Equal(core.ThumbnailToCapture, manager.ReadThumbnail(0));
        Assert.NotNull(manager.SavedAt(0));
    }

    [Fact]
    public void LoadPassesExactlyTheSavedBytesToUnserialize()
    {
        var manager = new SaveStateManager(_root);
        var saver = new FakeCoreState { StateToSerialize = [5, 6, 7, 8, 9] };
        manager.Save(saver, 1);

        var loader = new FakeCoreState();
        var ok = manager.Load(loader, 1);

        Assert.True(ok);
        Assert.Equal(saver.StateToSerialize, loader.LastUnserialized);
    }

    [Fact]
    public void LoadReturnsFalseWhenSlotIsEmpty()
    {
        var manager = new SaveStateManager(_root);
        var core = new FakeCoreState();

        Assert.False(manager.Load(core, 2));
        Assert.Null(core.LastUnserialized);
    }

    [Fact]
    public void LoadPropagatesAnUnserializeFailure()
    {
        var manager = new SaveStateManager(_root);
        manager.Save(new FakeCoreState(), 0);
        var loader = new FakeCoreState { UnserializeSucceeds = false };

        Assert.False(manager.Load(loader, 0));
    }

    [Fact]
    public void QuickSlotIsIndependentOfTheNumberedSlots()
    {
        var manager = new SaveStateManager(_root);
        manager.Save(new FakeCoreState { StateToSerialize = [42] }, SaveStateManager.QuickSlot);

        Assert.True(manager.HasSlot(SaveStateManager.QuickSlot));
        Assert.False(manager.HasSlot(0));
    }

    [Fact]
    public void EachNumberedSlotIsIndependent()
    {
        var manager = new SaveStateManager(_root);
        manager.Save(new FakeCoreState { StateToSerialize = [1] }, 0);
        manager.Save(new FakeCoreState { StateToSerialize = [2] }, 1);

        var loadSlot0 = new FakeCoreState();
        manager.Load(loadSlot0, 0);
        var loadSlot1 = new FakeCoreState();
        manager.Load(loadSlot1, 1);

        Assert.Equal(new byte[] { 1 }, loadSlot0.LastUnserialized);
        Assert.Equal(new byte[] { 2 }, loadSlot1.LastUnserialized);
        Assert.False(manager.HasSlot(2));
        Assert.False(manager.HasSlot(3));
    }

    [Fact]
    public void SaveOverwritesWhateverWasPreviouslyInTheSameSlot()
    {
        var manager = new SaveStateManager(_root);
        manager.Save(new FakeCoreState { StateToSerialize = [1], ThumbnailToCapture = [11] }, 0);
        manager.Save(new FakeCoreState { StateToSerialize = [2], ThumbnailToCapture = [22] }, 0);

        var loader = new FakeCoreState();
        manager.Load(loader, 0);

        Assert.Equal(new byte[] { 2 }, loader.LastUnserialized);
        Assert.Equal(new byte[] { 22 }, manager.ReadThumbnail(0));
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(10)]
    [InlineData(100)]
    public void RejectsSlotsOutsideTheValidRange(int slot)
    {
        var manager = new SaveStateManager(_root);

        Assert.Throws<ArgumentOutOfRangeException>(() => manager.Save(new FakeCoreState(), slot));
    }

    [Fact]
    public void SavedAtIsNullBeforeAnySaveAndSetAfter()
    {
        var manager = new SaveStateManager(_root);

        Assert.Null(manager.SavedAt(0));

        manager.Save(new FakeCoreState(), 0);

        Assert.NotNull(manager.SavedAt(0));
    }

    [Fact]
    public void ResumeStateRoundTripsAndNeverLeavesTempFiles()
    {
        var manager = new SaveStateManager(_root);
        Assert.Equal(ResumeResult.None, manager.LoadResume(new FakeCoreState()));

        Assert.True(manager.SaveResume(new FakeCoreState { StateToSerialize = [7, 7, 7] }));
        var loader = new FakeCoreState();

        Assert.Equal(ResumeResult.Resumed, manager.LoadResume(loader));
        Assert.Equal(new byte[] { 7, 7, 7 }, loader.LastUnserialized);
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));
        Assert.True(SaveStateManager.HasResumeState(_root));
    }

    [Fact]
    public void ACoreThatGivesNoBytesNeverReplacesAGoodResumeState()
    {
        var manager = new SaveStateManager(_root);
        manager.SaveResume(new FakeCoreState { StateToSerialize = [1, 2] });

        Assert.False(manager.SaveResume(new FakeCoreState { StateToSerialize = [] }));

        var loader = new FakeCoreState();
        Assert.Equal(ResumeResult.Resumed, manager.LoadResume(loader));
        Assert.Equal(new byte[] { 1, 2 }, loader.LastUnserialized);
    }

    [Fact]
    public void ACorruptResumeStateIsMovedAsideSoTheNextStartBootsNormally()
    {
        var manager = new SaveStateManager(_root);
        manager.SaveResume(new FakeCoreState());

        Assert.Equal(ResumeResult.Corrupt, manager.LoadResume(new FakeCoreState { UnserializeSucceeds = false }));

        Assert.False(manager.HasSlot(SaveStateManager.AutoSlot));
        Assert.True(File.Exists(Path.Combine(_root, "auto.state.bad")));
        Assert.Equal(ResumeResult.None, manager.LoadResume(new FakeCoreState()));
    }

    [Fact]
    public void AZeroLengthResumeFileFallsBackToANormalBoot()
    {
        var manager = new SaveStateManager(_root);
        File.WriteAllBytes(Path.Combine(_root, "auto.state"), []);

        Assert.Equal(ResumeResult.Corrupt, manager.LoadResume(new FakeCoreState { UnserializeSucceeds = false }));
        Assert.False(manager.HasSlot(SaveStateManager.AutoSlot));
    }

    [Fact]
    public void AResumeStateRecordedAgainstTheSameSaveResumes()
    {
        var sav = Path.Combine(_root, "game.sav");
        File.WriteAllBytes(sav, [1, 2, 3]);
        var manager = new SaveStateManager(Path.Combine(_root, "states"));
        manager.SaveResume(new FakeCoreState { StateToSerialize = [9] }, sav);

        var loader = new FakeCoreState();
        Assert.Equal(ResumeResult.Resumed, manager.LoadResume(loader, null, sav));
        Assert.Equal(new byte[] { 9 }, loader.LastUnserialized);
        Assert.True(SaveStateManager.IsResumeCurrent(Path.Combine(_root, "states"), sav));
    }

    [Fact]
    public void AChangedSaveMakesTheResumeStateStaleAndTheStartANormalBoot()
    {
        // M1 (V19-6 review): session 1 quits (state written), session 2 saves in game and is killed, session 3 must not resume session 1.
        var sav = Path.Combine(_root, "game.sav");
        File.WriteAllBytes(sav, [1, 2, 3]);
        var folder = Path.Combine(_root, "states");
        var manager = new SaveStateManager(folder);
        manager.SaveResume(new FakeCoreState { StateToSerialize = [9] }, sav);
        File.WriteAllBytes(sav, [1, 2, 4]);

        var loader = new FakeCoreState();
        Assert.False(SaveStateManager.IsResumeCurrent(folder, sav));
        Assert.Equal(ResumeResult.Stale, manager.LoadResume(loader, null, sav));
        Assert.Null(loader.LastUnserialized);
        Assert.False(manager.HasSlot(SaveStateManager.AutoSlot));
        // M2: the stale state is kept aside, not deleted; everything else of the slot is gone.
        Assert.Equal([Path.Combine(folder, "auto.state.stale")], Directory.GetFiles(folder, "auto.*"));
        Assert.Equal(new byte[] { 9 }, File.ReadAllBytes(Path.Combine(folder, "auto.state.stale")));
        Assert.Equal(ResumeResult.None, manager.LoadResume(loader, null, sav));
    }

    [Fact]
    public void AStateWithNoSignatureResumesAndAnAppearingSaveIsStale()
    {
        var sav = Path.Combine(_root, "game.sav");
        var folder = Path.Combine(_root, "states");
        var manager = new SaveStateManager(folder);

        // M2: a state written by 1.6, before signatures existed, still resumes (and the Continue card still shows).
        manager.SaveResume(new FakeCoreState { StateToSerialize = [9] });
        Assert.True(SaveStateManager.IsResumeCurrent(folder, sav));
        var loader = new FakeCoreState();
        Assert.Equal(ResumeResult.Resumed, manager.LoadResume(loader, null, sav));
        Assert.Equal(new byte[] { 9 }, loader.LastUnserialized);
        Assert.Empty(Directory.GetFiles(folder, "*.stale"));

        // Written with no save yet, then a save appears.
        manager.SaveResume(new FakeCoreState { StateToSerialize = [9] }, sav);
        Assert.Equal(ResumeResult.Resumed, manager.LoadResume(new FakeCoreState(), null, sav));
        manager.SaveResume(new FakeCoreState { StateToSerialize = [9] }, sav);
        File.WriteAllBytes(sav, [5]);
        Assert.Equal(ResumeResult.Stale, manager.LoadResume(new FakeCoreState(), null, sav));
    }

    [Fact]
    public void ResumeSerialisesTheCoreOnce()
    {
        var core = new FakeCoreState { StateToSerialize = [1] };
        new SaveStateManager(_root).SaveResume(core);

        Assert.Equal(1, core.SerializeCalls);
    }

    [Fact]
    public void ResumeSaveDoesNotTouchTheQuickSlot()
    {
        var manager = new SaveStateManager(_root);
        manager.Save(new FakeCoreState { StateToSerialize = [42] }, SaveStateManager.QuickSlot);

        manager.SaveResume(new FakeCoreState { StateToSerialize = [1] });

        var loader = new FakeCoreState();
        manager.Load(loader, SaveStateManager.QuickSlot);
        Assert.Equal(new byte[] { 42 }, loader.LastUnserialized);
    }

    // V200-24 (A2): the core stamp on save, the checked load and the kept copy of a state from an older version.
    private static readonly StateStamp Stamp = new(StateStamp.CurrentFormat, "mgba_libretro.dll", "7a12d6d4b9ac", "2.0.0");
    private static readonly StateStamp OlderStamp = Stamp with { CoreId = "0123456789ab", AppVersion = "1.9.0" };

    private string FileIn(string name) => Path.Combine(_root, name);

    [Fact]
    public void SaveWritesTheStampBesideTheState()
    {
        var manager = new SaveStateManager(_root, Stamp);

        manager.Save(new FakeCoreState(), 1);
        manager.SaveResume(new FakeCoreState());

        Assert.Equal(Stamp, StateStamp.Read(_root, 1));
        Assert.Equal(Stamp, StateStamp.Read(_root, SaveStateManager.AutoSlot));
        Assert.False(manager.IsOld(1));
    }

    [Fact]
    public void TheOldConstructorWritesNoStampAndClearsAStaleOne()
    {
        new SaveStateManager(_root, Stamp).Save(new FakeCoreState(), 0);
        Assert.True(File.Exists(FileIn("slot0.stamp")));

        var manager = new SaveStateManager(_root);
        manager.Save(new FakeCoreState { StateToSerialize = [7] }, 0);

        Assert.False(File.Exists(FileIn("slot0.stamp")));
        Assert.False(manager.IsOld(0));
        Assert.Equal(StateLoadResult.Loaded, manager.LoadChecked(new FakeCoreState(), 0));
    }

    [Fact]
    public void AStateWithNoStampLoadsAsOldAndKeepsACopy()
    {
        new SaveStateManager(_root).Save(new FakeCoreState { StateToSerialize = [5, 6, 7], ThumbnailToCapture = [8] }, 2);
        var manager = new SaveStateManager(_root, Stamp);
        var loader = new FakeCoreState();

        Assert.True(manager.IsOld(2));
        Assert.Equal(StateLoadResult.OldLoaded, manager.LoadChecked(loader, 2));

        Assert.Equal(new byte[] { 5, 6, 7 }, loader.LastUnserialized);
        Assert.Equal(new byte[] { 5, 6, 7 }, File.ReadAllBytes(FileIn("slot2.state.old")));
        Assert.Equal(new byte[] { 8 }, File.ReadAllBytes(FileIn("slot2.png.old")));
        Assert.False(File.Exists(FileIn("slot2.stamp.old")));
        Assert.True(manager.HasSlot(2));
    }

    [Fact]
    public void AnOldStampStateTheCoreRefusesIsOldFailedAndTheCopyStays()
    {
        new SaveStateManager(_root, OlderStamp).Save(new FakeCoreState { StateToSerialize = [1, 1] }, 0);
        var manager = new SaveStateManager(_root, Stamp);

        var result = manager.LoadChecked(new FakeCoreState { UnserializeSucceeds = false }, 0);

        Assert.Equal(StateLoadResult.OldFailed, result);
        Assert.Equal(new byte[] { 1, 1 }, File.ReadAllBytes(FileIn("slot0.state.old")));
        Assert.Equal(OlderStamp, StateStamp.ReadFile(FileIn("slot0.stamp.old")));
        Assert.True(manager.HasSlot(0));
        Assert.Equal(OlderStamp, StateStamp.Read(_root, 0));
    }

    /// <summary>Review follow-up 3: a state from a newer build, or one whose version cannot be told (same app version, other core), is
    /// never called "older"; it gets the "Other version" words. The copy is still kept. Unstamped stays "older".</summary>
    [Theory]
    [InlineData("2.1.0", true, "Other version")]
    [InlineData("2.0.0", true, "Other version")]
    [InlineData("", true, "Other version")]
    [InlineData("1.9.0", true, "Older version")]
    [InlineData(null, true, "Older version")]
    [InlineData("2.1.0", false, "Other version")]
    public void OnlyAStateShownToBeOlderIsCalledOlder(string? savedAppVersion, bool loads, string words)
    {
        var saver = savedAppVersion is null ? new SaveStateManager(_root) : new SaveStateManager(_root, Stamp with { CoreId = "fedcba987654", AppVersion = savedAppVersion });
        saver.Save(new FakeCoreState { StateToSerialize = [6] }, 1);
        var manager = new SaveStateManager(_root, Stamp);

        var said = StateWords.ForLoad(manager.LoadChecked(new FakeCoreState { UnserializeSucceeds = loads }, 1), "Slot 2");

        Assert.Contains(words, said, StringComparison.Ordinal);
        Assert.Contains("copy kept", said, StringComparison.Ordinal);
        Assert.Equal(new byte[] { 6 }, File.ReadAllBytes(FileIn("slot1.state.old")));
    }

    [Fact]
    public void ACurrentStampLoadsWithNoCopy()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new FakeCoreState(), SaveStateManager.QuickSlot);

        Assert.Equal(StateLoadResult.Loaded, manager.LoadChecked(new FakeCoreState(), SaveStateManager.QuickSlot));
        Assert.Empty(Directory.GetFiles(_root, "*.old"));
    }

    [Fact]
    public void AFailedLoadIsNotEmpty()
    {
        var manager = new SaveStateManager(_root, Stamp);
        Assert.Equal(StateLoadResult.Empty, manager.LoadChecked(new FakeCoreState(), 3));

        manager.Save(new FakeCoreState(), 3);
        Assert.Equal(StateLoadResult.Failed, manager.LoadChecked(new FakeCoreState { UnserializeSucceeds = false }, 3));
        Assert.Equal(StateLoadResult.Failed, manager.LoadChecked(new ThrowingCore(), 3));
        Assert.True(manager.HasSlot(3));
    }

    [Fact]
    public void TheCopyIsMadeOnlyOnce()
    {
        new SaveStateManager(_root).Save(new FakeCoreState { StateToSerialize = [3] }, 1);
        var manager = new SaveStateManager(_root, Stamp);
        manager.LoadChecked(new FakeCoreState(), 1);
        var copy = FileIn("slot1.state.old");
        var first = File.GetLastWriteTimeUtc(copy);
        File.SetLastWriteTimeUtc(copy, first.AddHours(-1));

        Assert.Equal(StateLoadResult.OldLoaded, manager.LoadChecked(new FakeCoreState(), 1));

        Assert.Equal(first.AddHours(-1), File.GetLastWriteTimeUtc(copy));
        Assert.Single(Directory.GetFiles(_root, "slot1.state*.old"));
    }

    [Fact]
    public void ASecondDifferentOldStateGetsItsOwnCopyAndTheFirstIsKept()
    {
        new SaveStateManager(_root, OlderStamp).Save(new FakeCoreState { StateToSerialize = [1], ThumbnailToCapture = [11] }, 0);
        var manager = new SaveStateManager(_root, Stamp);
        Assert.Equal(StateLoadResult.OldLoaded, manager.LoadChecked(new FakeCoreState(), 0));

        new SaveStateManager(_root).Save(new FakeCoreState { StateToSerialize = [2], ThumbnailToCapture = [22] }, 0);
        Assert.Equal(StateLoadResult.OldLoaded, manager.LoadChecked(new FakeCoreState(), 0));
        Assert.Equal(StateLoadResult.OldLoaded, manager.LoadChecked(new FakeCoreState(), 0));

        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(FileIn("slot0.state.old")));
        Assert.Equal(new byte[] { 11 }, File.ReadAllBytes(FileIn("slot0.png.old")));
        Assert.Equal(OlderStamp, StateStamp.ReadFile(FileIn("slot0.stamp.old")));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(FileIn("slot0.state.2.old")));
        Assert.Equal(new byte[] { 22 }, File.ReadAllBytes(FileIn("slot0.png.2.old")));
        Assert.False(File.Exists(FileIn("slot0.stamp.2.old")));
        Assert.Equal(2, Directory.GetFiles(_root, "slot0.state*.old").Length);
    }

    [Fact]
    public void ASecondCopyThatFailsLeavesTheFirstCopyWhole()
    {
        new SaveStateManager(_root, OlderStamp).Save(new FakeCoreState { StateToSerialize = [1], ThumbnailToCapture = [11] }, 0);
        var manager = new SaveStateManager(_root, Stamp);
        manager.LoadChecked(new FakeCoreState(), 0);
        new SaveStateManager(_root).Save(new FakeCoreState { StateToSerialize = [2], ThumbnailToCapture = [22] }, 0);

        AtomicFile.BeforeReplace.Value = path => { if (path.EndsWith(".old", StringComparison.Ordinal)) throw new IOException("disk full"); };
        try
        {
            Assert.Equal(StateLoadResult.Failed, manager.LoadChecked(new FakeCoreState(), 0));
        }
        finally
        {
            AtomicFile.BeforeReplace.Value = null;
        }

        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(FileIn("slot0.state.old")));
        Assert.Equal(new byte[] { 11 }, File.ReadAllBytes(FileIn("slot0.png.old")));
        Assert.Equal(OlderStamp, StateStamp.ReadFile(FileIn("slot0.stamp.old")));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(FileIn("slot0.state")));
    }

    [Fact]
    public void ACopyThatFailsDoesNotLoad()
    {
        new SaveStateManager(_root).Save(new FakeCoreState { StateToSerialize = [4] }, 0);
        var manager = new SaveStateManager(_root, Stamp);
        var loader = new FakeCoreState();
        AtomicFile.BeforeReplace.Value = path => { if (path.EndsWith(".state.old", StringComparison.Ordinal)) throw new IOException("disk full"); };
        try
        {
            Assert.Equal(StateLoadResult.Failed, manager.LoadChecked(loader, 0));
        }
        finally
        {
            AtomicFile.BeforeReplace.Value = null;
        }

        Assert.Null(loader.LastUnserialized);
        Assert.False(File.Exists(FileIn("slot0.state.old")));
        Assert.Equal(new byte[] { 4 }, File.ReadAllBytes(FileIn("slot0.state")));
    }

    [Fact]
    public void AnOldRefusedResumeKeepsACopy()
    {
        new SaveStateManager(_root).SaveResume(new FakeCoreState { StateToSerialize = [9, 9] });
        var manager = new SaveStateManager(_root, Stamp);

        Assert.Equal(ResumeResult.Corrupt, manager.LoadResume(new FakeCoreState { UnserializeSucceeds = false }));

        Assert.Equal(new byte[] { 9, 9 }, File.ReadAllBytes(FileIn("auto.state.old")));
        Assert.True(File.Exists(FileIn("auto.state.bad")));
    }

    [Fact]
    public void SaveResumeWriteFailureLeavesStaleSignatureSoNewerSaveIsNotRolledBack()
    {
        var savePath = Path.Combine(_root, "game.sav");
        File.WriteAllBytes(savePath, [1, 2, 3, 4]);
        var manager = new SaveStateManager(_root);
        Assert.True(manager.SaveResume(new FakeCoreState { StateToSerialize = [10, 20] }, savePath));
        Assert.True(SaveStateManager.IsResumeCurrent(_root, savePath));

        AtomicFile.BeforeReplace.Value = path =>
        {
            if (path.EndsWith("auto.state", StringComparison.Ordinal))
            {
                throw new IOException("simulated write failure");
            }
        };
        try
        {
            Assert.False(manager.SaveResume(new FakeCoreState { StateToSerialize = [30, 40] }, savePath));
        }
        finally
        {
            AtomicFile.BeforeReplace.Value = null;
        }

        // Even if the save file changes (or stays the same), the failed SaveResume must leave auto.sig as "stale"
        // rather than missing, so the old auto.state never silently rolls back progress on next launch.
        File.WriteAllBytes(savePath, [5, 6, 7, 8]);
        Assert.False(SaveStateManager.IsResumeCurrent(_root, savePath));
        Assert.Equal(ResumeResult.Stale, manager.LoadResume(new FakeCoreState(), savePath: savePath));
    }

    private sealed class ThrowingCore : ICoreState
    {
        public byte[] Serialize() => throw new InvalidOperationException("no core");

        public bool Unserialize(byte[] state) => throw new InvalidOperationException("core refused");

        public byte[] CaptureThumbnailPng() => [];
    }
}
