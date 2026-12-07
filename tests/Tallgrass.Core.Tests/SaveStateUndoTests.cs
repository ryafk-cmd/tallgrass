using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-24 (A3): undo load (in memory, one level) and undo save (on disk, one level).</summary>
public class SaveStateUndoTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-stateundo-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static readonly StateStamp Stamp = new(StateStamp.CurrentFormat, "mgba_libretro.dll", "7a12d6d4b9ac", "2.0.0");

    /// <summary>A core whose running state is just bytes: Serialize gives them, Unserialize replaces them.</summary>
    private sealed class BytesCore(params byte[] running) : ICoreState
    {
        public byte[] Running = running;
        public byte[] Thumbnail = [7];
        public bool Refuse;
        public bool ThrowOnSerialize;

        /// <summary>This many loads take the bytes half-way (the running state changes) and then report failure.</summary>
        public int HalfLoads;

        public byte[] Serialize() => ThrowOnSerialize ? throw new InvalidOperationException("core gone") : [.. Running];

        public bool Unserialize(byte[] state)
        {
            if (Refuse)
            {
                return false;
            }

            if (HalfLoads > 0)
            {
                HalfLoads--;
                Running = [.. state.Take(1)];
                return false;
            }

            Running = [.. state];
            return true;
        }

        public byte[] CaptureThumbnailPng() => Thumbnail;
    }

    private string FileIn(string name) => Path.Combine(_root, name);

    [Fact]
    public void UndoLoadRestoresTheExactBytesFromBeforeTheLoad()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(9, 9, 9), 0);
        var core = new BytesCore(1, 2, 3);
        Assert.False(manager.CanUndoLoad);

        Assert.Equal(StateLoadResult.Loaded, manager.LoadChecked(core, 0));
        Assert.Equal(new byte[] { 9, 9, 9 }, core.Running);
        Assert.True(manager.CanUndoLoad);

        Assert.True(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 1, 2, 3 }, core.Running);
        Assert.True(manager.CanUndoLoad); // 24b: the load can be redone
        Assert.True(manager.UndoLoadIsRedo);
    }

    [Fact]
    public void UndoLoadIsOneLevel()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(10), 0);
        manager.Save(new BytesCore(20), 1);
        var core = new BytesCore(1);

        manager.LoadChecked(core, 0);
        manager.LoadChecked(core, 1);

        Assert.True(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 10 }, core.Running);
        Assert.True(manager.UndoLoad(core)); // 24b: the second press redoes the last load, never the one before
        Assert.Equal(new byte[] { 20 }, core.Running);
        Assert.True(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 10 }, core.Running);
    }

    [Fact]
    public void UndoRowsShowOnlyWhilePending()
    {
        var menu = new PauseMenu(new PlaySpeed());
        var plain = menu.Labels();
        Assert.DoesNotContain(plain, l => l.Contains("undo", StringComparison.OrdinalIgnoreCase) || l.Contains("redo", StringComparison.OrdinalIgnoreCase));

        menu.SetUndo(StateWords.UndoLoadRow(false), StateWords.UndoSaveRow("Slot 3", redo: false));
        Assert.Equal(["Resume", "Save state: Quick", "Load state: Quick", "Undo load", "Undo save (Slot 3)"], menu.Labels().Take(5));
        Assert.Equal(plain.Count + 2, menu.Labels().Count);

        menu.SetUndo(null, StateWords.UndoSaveRow("Slot 3", redo: true));
        Assert.Equal("Redo save (Slot 3)", menu.Labels()[3]);
        Assert.Equal(plain.Count + 1, menu.Labels().Count);

        menu.SetUndo(null, null);
        Assert.Equal(plain, menu.Labels());
    }

    [Fact]
    public void SelectionStaysOnItsRowWhenUndoRowsAppear()
    {
        var menu = new PauseMenu(new PlaySpeed());
        menu.Handle(MenuInput.Down);
        menu.Handle(MenuInput.Down);
        menu.Handle(MenuInput.Down); // Fast-forward
        Assert.Equal(MenuRow.FastForward, menu.Selected);

        menu.SetUndo(StateWords.UndoLoadRow(false), null);
        Assert.Equal(MenuRow.FastForward, menu.Selected);

        menu.Handle(MenuInput.Up);
        Assert.Equal(MenuRow.UndoLoad, menu.Selected);
        Assert.Equal(MenuAction.UndoLoad, menu.Handle(MenuInput.Accept));

        menu.SetUndo(StateWords.UndoLoadRow(true), StateWords.UndoSaveRow("Quick", redo: false));
        Assert.Equal(MenuRow.UndoLoad, menu.Selected);
        Assert.Equal("Redo load", menu.Labels()[menu.SelectedIndex]);

        menu.SetUndo(null, StateWords.UndoSaveRow("Quick", redo: false)); // the selected row goes: Load state
        Assert.Equal(MenuRow.LoadState, menu.Selected);
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.UndoSave, menu.Handle(MenuInput.Accept));
    }

    [Fact]
    public void UndoLoadTwiceRedoes()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(9), 0);
        var core = new BytesCore(1);
        manager.LoadChecked(core, 0);
        Assert.False(manager.UndoLoadIsRedo);

        Assert.True(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 1 }, core.Running);
        Assert.True(manager.UndoLoadIsRedo);

        Assert.True(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 9 }, core.Running);
        Assert.False(manager.UndoLoadIsRedo);
        Assert.True(manager.CanUndoLoad);
    }

    [Fact]
    public void ASaveClearsThePendingLoadUndo()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(9), 0);
        var core = new BytesCore(1);
        manager.LoadChecked(core, 0);
        manager.SaveWithUndo(core, 1);
        Assert.False(manager.CanUndoLoad);

        manager.LoadChecked(core, 0);
        manager.Save(core, 3);
        Assert.False(manager.CanUndoLoad);

        manager.LoadChecked(core, 0);
        manager.SaveResume(core); // quitting is not a save the player made: the undo stays for the session's end
        Assert.True(manager.CanUndoLoad);
    }

    [Fact]
    public void AFailedUndoLoadPutsTheCoreBack()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(9, 9), 0);
        var core = new BytesCore(1, 2);
        manager.LoadChecked(core, 0);
        core.Running = [5, 5, 5]; // played on

        core.HalfLoads = 1;
        Assert.False(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 5, 5, 5 }, core.Running);
        Assert.True(manager.CanUndoLoad);
        Assert.False(manager.UndoLoadIsRedo);

        core.ThrowOnSerialize = true; // no moment can be taken: nothing is tried
        Assert.False(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 5, 5, 5 }, core.Running);
        Assert.True(manager.CanUndoLoad);

        core.ThrowOnSerialize = false;
        Assert.True(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 1, 2 }, core.Running);
    }

    [Fact]
    public void UndoLoadAfterAFailedLoadStillWorks()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(10), 0);
        manager.Save(new BytesCore(20), 1);
        var core = new BytesCore(1);
        manager.LoadChecked(core, 0);

        core.Refuse = true;
        Assert.Equal(StateLoadResult.Failed, manager.LoadChecked(core, 1));
        core.Refuse = false;

        Assert.True(manager.CanUndoLoad);
        Assert.True(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 1 }, core.Running);
    }

    [Fact]
    public void AFailedLoadPutsTheCoreBackAsItWas()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(9, 9, 9), 0);
        var core = new BytesCore(1, 2, 3) { HalfLoads = 1 };

        Assert.Equal(StateLoadResult.Failed, manager.LoadChecked(core, 0));

        Assert.Equal(new byte[] { 1, 2, 3 }, core.Running);
        Assert.False(manager.CanUndoLoad);

        // the start-up load (no undo kept) is put back the same way
        core.HalfLoads = 1;
        Assert.Equal(StateLoadResult.Failed, manager.LoadChecked(core, 0, keepUndo: false));
        Assert.Equal(new byte[] { 1, 2, 3 }, core.Running);
    }

    [Fact]
    public void AnOldResumeStateSaysOlderVersion()
    {
        new SaveStateManager(_root).SaveResume(new BytesCore(4, 4)); // an unstamped resume state, as every build before V200-24 wrote
        var manager = new SaveStateManager(_root, Stamp);
        var core = new BytesCore(1);

        Assert.Equal(ResumeResult.OldResumed, manager.LoadResume(core));

        Assert.Equal(new byte[] { 4, 4 }, core.Running);
        Assert.Equal(new byte[] { 4, 4 }, File.ReadAllBytes(FileIn("auto.state" + SaveStateManager.OldSuffix)));
        Assert.Contains("Older version", StateWords.ForLoad(StateLoadResult.OldLoaded, "Resume point"), StringComparison.Ordinal);

        // once re-saved with this build's stamp it is current again
        manager.SaveResume(core);
        Assert.Equal(ResumeResult.Resumed, manager.LoadResume(new BytesCore(1)));
    }

    [Fact]
    public void ALoadWithoutKeepUndoKeepsNoUndo()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(10), 0);
        var core = new BytesCore(1);

        Assert.Equal(StateLoadResult.Loaded, manager.LoadChecked(core, 0, keepUndo: false));

        Assert.False(manager.CanUndoLoad);
        Assert.False(manager.UndoLoad(core));
        Assert.Equal(new byte[] { 10 }, core.Running);
    }

    [Fact]
    public void UndoSaveBringsBackTheOverwrittenSlot()
    {
        var olderStamp = Stamp with { CoreId = "0123456789ab" };
        new SaveStateManager(_root, olderStamp).Save(new BytesCore(1, 1) { Thumbnail = [5] }, 2, "Route 1");
        var savedAt = File.ReadAllText(FileIn("slot2.meta"));
        var manager = new SaveStateManager(_root, Stamp);

        manager.SaveWithUndo(new BytesCore(2, 2) { Thumbnail = [6] }, 2);
        Assert.Equal(new byte[] { 2, 2 }, File.ReadAllBytes(FileIn("slot2.state")));
        Assert.Null(manager.LabelOf(2));
        Assert.True(manager.CanUndoSave);

        Assert.Equal(2, manager.UndoSave());

        Assert.Equal(new byte[] { 1, 1 }, File.ReadAllBytes(FileIn("slot2.state")));
        Assert.Equal(new byte[] { 5 }, manager.ReadThumbnail(2));
        Assert.Equal("Route 1", manager.LabelOf(2));
        Assert.Equal(savedAt, File.ReadAllText(FileIn("slot2.meta")));
        Assert.Equal(olderStamp, StateStamp.Read(_root, 2));
        Assert.True(manager.CanUndoSave); // 24b: the newer state is kept for redo
        Assert.Equal((2, true), manager.PendingUndoSave);
        Assert.Equal(new byte[] { 2, 2 }, File.ReadAllBytes(FileIn("undo-save.state")));
        Assert.Empty(Directory.GetFiles(_root, "undo-swap.*"));
    }

    [Fact]
    public void UndoSaveTwiceRedoes()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(1) { Thumbnail = [5] }, 0, "Route 1");
        manager.SaveWithUndo(new BytesCore(2) { Thumbnail = [6] }, 0, "Route 2");
        Assert.Equal((0, false), manager.PendingUndoSave);

        Assert.Equal(0, manager.UndoSave());
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(FileIn("slot0.state")));
        Assert.Equal((0, true), manager.PendingUndoSave);

        Assert.Equal(0, manager.UndoSave());
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(FileIn("slot0.state")));
        Assert.Equal(new byte[] { 6 }, manager.ReadThumbnail(0));
        Assert.Equal("Route 2", manager.LabelOf(0));
        Assert.Equal((0, false), manager.PendingUndoSave);
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(FileIn("undo-save.state")));
    }

    [Fact]
    public void UndoSaveOfAnEmptySlotKeepsTheNewerStateForRedo()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.SaveWithUndo(new BytesCore(3), 4, "Pallet Town");

        Assert.Equal(4, manager.UndoSave());
        Assert.False(manager.HasSlot(4));
        Assert.Equal((4, true), manager.PendingUndoSave);

        Assert.Equal(4, manager.UndoSave());
        Assert.Equal(new byte[] { 3 }, File.ReadAllBytes(FileIn("slot4.state")));
        Assert.Equal("Pallet Town", manager.LabelOf(4));
        Assert.Equal((4, false), manager.PendingUndoSave);

        Assert.Equal(4, manager.UndoSave()); // and empty again
        Assert.False(manager.HasSlot(4));
    }

    [Fact]
    public void APlainSaveToTheSameSlotClearsThePendingUndo()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(1), 0);
        manager.SaveWithUndo(new BytesCore(2), 0);

        manager.Save(new BytesCore(7), 1); // another slot leaves it
        Assert.Equal((0, false), manager.PendingUndoSave);

        manager.LoadChecked(new BytesCore(0), 0); // loads never clear it
        Assert.True(manager.CanUndoSave);

        manager.Save(new BytesCore(3), 0);
        Assert.False(manager.CanUndoSave);
        Assert.Null(manager.UndoSave());
        Assert.Equal(new byte[] { 3 }, File.ReadAllBytes(FileIn("slot0.state")));
    }

    [Fact]
    public void ASwapThatFailsLeavesSlotAndUndoAsTheyWere()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(1) { Thumbnail = [5] }, 0, "Route 1");
        manager.SaveWithUndo(new BytesCore(2) { Thumbnail = [6] }, 0, "Route 2");
        File.WriteAllBytes(FileIn("undo-swap.state"), [99]); // an orphan from a crash: ignored, then deleted
        var before = Directory.GetFiles(_root).Where(p => !Path.GetFileName(p).StartsWith("undo-swap.", StringComparison.Ordinal))
            .Order().Select(p => (Path.GetFileName(p), File.ReadAllBytes(p))).ToList();

        // The slot's state cannot be read (another program holds it): nothing changes.
        using (new FileStream(FileIn("slot0.state"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => manager.UndoSave());
        }

        AssertFolderIs(before);
        Assert.Equal((0, false), manager.PendingUndoSave);

        // The undo set cannot take the newer state back (its picture is held): the slot and the undo come back whole.
        using (new FileStream(FileIn("undo-save.png"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(() => manager.UndoSave());
        }

        AssertFolderIs(before);
        Assert.Equal(0, manager.UndoSave());
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(FileIn("slot0.state")));
    }

    [Fact]
    public void UndoSaveOfAnEmptySlotEmptiesItAgain()
    {
        var manager = new SaveStateManager(_root, Stamp);

        manager.SaveWithUndo(new BytesCore(3), SaveStateManager.QuickSlot, "Pallet Town");
        Assert.True(manager.HasSlot(SaveStateManager.QuickSlot));

        Assert.Equal(SaveStateManager.QuickSlot, manager.UndoSave());

        Assert.False(manager.HasSlot(SaveStateManager.QuickSlot));
        Assert.All(Directory.GetFiles(_root), p => Assert.StartsWith("undo-save.", Path.GetFileName(p), StringComparison.Ordinal)); // 24b: kept for redo
    }

    [Fact]
    public void TheNextSaveWithUndoReplacesTheUndo()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(1), 0);
        manager.SaveWithUndo(new BytesCore(2), 0);
        manager.SaveWithUndo(new BytesCore(3), 1);

        Assert.Equal(1, manager.UndoSave());

        Assert.False(manager.HasSlot(1));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(FileIn("slot0.state")));
        Assert.Equal((1, true), manager.PendingUndoSave); // 24b: slot 2's undo can be redone; slot 1's was replaced
    }

    [Fact]
    public void ASaveThatThrowsLeavesTheSlotAsItWas()
    {
        new SaveStateManager(_root).Save(new BytesCore(4, 4) { Thumbnail = [8] }, 0, "Viridian");
        var before = Directory.GetFiles(_root).Order().Select(p => (Path.GetFileName(p), File.ReadAllBytes(p))).ToList();
        var manager = new SaveStateManager(_root, Stamp);

        Assert.Throws<InvalidOperationException>(() => manager.SaveWithUndo(new BytesCore(5) { ThrowOnSerialize = true }, 0));
        AssertFolderIs(before);

        AtomicFile.BeforeReplace.Value = path => { if (path.EndsWith("slot0.png", StringComparison.Ordinal)) throw new IOException("disk full"); };
        try
        {
            Assert.Throws<IOException>(() => manager.SaveWithUndo(new BytesCore(5), 0));
        }
        finally
        {
            AtomicFile.BeforeReplace.Value = null;
        }

        AssertFolderIs(before);
        Assert.False(manager.CanUndoSave);
    }

    /// <summary>Review follow-up 1: the undo marker survives but the kept state is gone: the slot is never emptied, and the orphan marker goes.</summary>
    [Fact]
    public void UndoSaveWithItsKeptStateGoneChangesNothing()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(1) { Thumbnail = [5] }, 0, "Route 1");
        manager.SaveWithUndo(new BytesCore(2) { Thumbnail = [6] }, 0, "Route 2");
        File.Delete(FileIn("undo-save.state"));
        var before = Directory.GetFiles(_root).Where(p => !Path.GetFileName(p).StartsWith("undo-save.", StringComparison.Ordinal))
            .Order().Select(p => (Path.GetFileName(p), File.ReadAllBytes(p))).ToList();

        Assert.Null(manager.UndoSave());

        AssertFolderIs(before);
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(FileIn("slot0.state")));
        Assert.Equal("Route 2", manager.LabelOf(0));
        Assert.False(manager.CanUndoSave);
    }

    /// <summary>Review follow-up 2: setting the old files aside fails part way (a picture another program holds): the slot keeps its whole
    /// old set (state, picture, time, name, stamp) and no undo is left.</summary>
    [Fact]
    public void ASaveWhoseUndoCopyFailsPartWayLeavesTheSlotWhole()
    {
        new SaveStateManager(_root, Stamp).Save(new BytesCore(4, 4) { Thumbnail = [8] }, 0, "Viridian");
        var before = Directory.GetFiles(_root).Order().Select(p => (Path.GetFileName(p), File.ReadAllBytes(p))).ToList();
        var manager = new SaveStateManager(_root, Stamp);

        using (new FileStream(FileIn("slot0.png"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => manager.SaveWithUndo(new BytesCore(5), 0));
        }

        AssertFolderIs(before);
        Assert.False(manager.CanUndoSave);
    }

    /// <summary>Review follow-up 3: the new state is already in place when the picture write fails (another program holds the picture):
    /// the rollback still puts the whole old set back (state, picture, time, name, stamp), not the new state under the old picture.</summary>
    [Fact]
    public void ASaveWhosePictureWriteFailsAfterTheStateRollsBackWhole()
    {
        new SaveStateManager(_root, Stamp).Save(new BytesCore(4, 4) { Thumbnail = [8] }, 0, "Viridian");
        var before = Directory.GetFiles(_root).Order().Select(p => (Path.GetFileName(p), File.ReadAllBytes(p))).ToList();
        var manager = new SaveStateManager(_root, Stamp);
        FileStream? held = null;

        AtomicFile.BeforeReplace.Value = path =>
        {
            if (path.EndsWith("slot0.png", StringComparison.Ordinal))
            {
                held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
        };
        try
        {
            Assert.ThrowsAny<Exception>(() => manager.SaveWithUndo(new BytesCore(5) { Thumbnail = [9] }, 0, "Pewter"));
        }
        finally
        {
            AtomicFile.BeforeReplace.Value = null;
            held?.Dispose();
        }

        Assert.NotNull(held);
        AssertFolderIs(before);
        Assert.False(manager.CanUndoSave);
    }

    /// <summary>Review follow-up 4: a leftover temp file that cannot be deleted does not stop the rollback.</summary>
    [Fact]
    public void ASaveWhoseTempFileCannotBeDeletedStillRollsBack()
    {
        new SaveStateManager(_root, Stamp).Save(new BytesCore(4, 4) { Thumbnail = [8] }, 0, "Viridian");
        var before = Directory.GetFiles(_root).Order().Select(p => (Path.GetFileName(p), File.ReadAllBytes(p))).ToList();
        var manager = new SaveStateManager(_root, Stamp);
        Directory.CreateDirectory(FileIn("slot0.png.tmp")); // leftover temp path that cannot be deleted during rollback
        AtomicFile.BeforeReplace.Value = path =>
        {
            if (path.EndsWith("slot0.png", StringComparison.Ordinal))
            {
                throw new IOException("simulated picture write failure");
            }
        };
        try
        {
            Assert.ThrowsAny<Exception>(() => manager.SaveWithUndo(new BytesCore(5) { Thumbnail = [9] }, 0, "Pewter"));
        }
        finally
        {
            AtomicFile.BeforeReplace.Value = null;
        }

        AssertFolderIs(before);
        Assert.False(manager.CanUndoSave);
    }

    private void AssertFolderIs(List<(string, byte[])> expected)
    {
        var now = Directory.GetFiles(_root).Order().Select(p => (Path.GetFileName(p), File.ReadAllBytes(p))).ToList();
        Assert.Equal(expected.Select(e => e.Item1), now.Select(n => n.Item1));
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].Item2, now[i].Item2);
        }
    }

    [Fact]
    public void GameSlotsIgnoresUndoAndOldFiles()
    {
        var manager = new SaveStateManager(_root, Stamp);
        manager.Save(new BytesCore(1), 0);
        manager.SaveWithUndo(new BytesCore(2), 0);
        File.Copy(FileIn("slot0.state"), FileIn("slot1.state.old"));
        File.Copy(FileIn("slot0.png"), FileIn("auto.png.old"));

        var slots = GameSlots.Numbered(_root, DateTimeOffset.Now);

        Assert.Equal(0, Assert.Single(slots).Slot);
        Assert.Null(GameSlots.Auto(_root, DateTimeOffset.Now));
    }
}
