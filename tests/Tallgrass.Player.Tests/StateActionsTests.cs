using Tallgrass.Core;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>Task V200-24 (24b, S1): the Player's save and load actions over a fake core: the words each result shows, the kept copy of
/// an older state, and what the play session may reset.</summary>
public sealed class StateActionsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-stateactions-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static readonly StateStamp Stamp = new(StateStamp.CurrentFormat, "mgba_libretro.dll", "7a12d6d4b9ac", "2.0.0");

    private sealed class BytesCore(params byte[] running) : ICoreState
    {
        public byte[] Running = running;
        public bool Refuse;

        public byte[] Serialize() => [.. Running];

        public bool Unserialize(byte[] state)
        {
            if (Refuse)
            {
                return false;
            }

            Running = [.. state];
            return true;
        }

        public byte[] CaptureThumbnailPng() => [7];
    }

    private string OldCopy(int slot) => Path.Combine(_root, $"slot{slot}.state{SaveStateManager.OldSuffix}");

    [Fact]
    public void AnOldStampStateLoadsWithTheOlderVersionWordsAndKeepsACopy()
    {
        new SaveStateManager(_root).Save(new BytesCore(5, 5), 1); // unstamped: every state before V200-24
        var states = new SaveStateManager(_root, Stamp);
        var core = new BytesCore(1);

        var outcome = StateActions.Load(states, core, 1);

        Assert.Equal(StateLoadResult.OldLoaded, outcome.Result);
        Assert.True(outcome.Loaded);
        Assert.Equal("Older version: loaded, copy kept", outcome.Toast);
        Assert.Equal(new byte[] { 5, 5 }, File.ReadAllBytes(OldCopy(1)));
        Assert.Equal(new byte[] { 5, 5 }, core.Running);
    }

    [Fact]
    public void AnOldStampStateTheCoreRefusesSaysOlderAndKeepsACopy()
    {
        new SaveStateManager(_root, Stamp with { AppVersion = "1.9.0", CoreId = "0123456789ab" }).Save(new BytesCore(5, 5), 0);
        var states = new SaveStateManager(_root, Stamp);
        var core = new BytesCore(1) { Refuse = true };

        var outcome = StateActions.Load(states, core, 0);

        Assert.Equal(StateLoadResult.OldFailed, outcome.Result);
        Assert.False(outcome.Loaded);
        Assert.Equal(StateWords.OlderVersionNotLoaded, outcome.Toast);
        Assert.True(File.Exists(OldCopy(0)));
        Assert.Equal(new byte[] { 1 }, core.Running);
    }

    [Fact]
    public void AFailedLoadSaysStateCouldNotBeLoaded()
    {
        var states = new SaveStateManager(_root, Stamp);
        states.Save(new BytesCore(5), 2);

        var outcome = StateActions.Load(states, new BytesCore(1) { Refuse = true }, 2);

        Assert.Equal(StateLoadResult.Failed, outcome.Result);
        Assert.Equal("State could not be loaded", outcome.Toast);
        Assert.DoesNotContain("No saved state", outcome.Toast, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptySlotSaysNoSavedState()
    {
        var outcome = StateActions.Load(new SaveStateManager(_root, Stamp), new BytesCore(1), SaveStateManager.QuickSlot);

        Assert.Equal(StateLoadResult.Empty, outcome.Result);
        Assert.Equal("No saved state in Quick", outcome.Toast);
        Assert.False(outcome.Loaded);
        Assert.False(outcome.ResetCore);
    }

    [Fact]
    public void AMenuSaveCanBeUndone()
    {
        var states = new SaveStateManager(_root, Stamp);
        states.Save(new BytesCore(3, 3), 0);

        Assert.Equal("State saved (Slot 1)", StateActions.Save(states, new BytesCore(4, 4), 0, null));

        Assert.True(states.CanUndoSave);
        Assert.Equal(0, states.UndoSave());
        var core = new BytesCore(1);
        Assert.Equal(StateLoadResult.Loaded, states.LoadChecked(core, 0));
        Assert.Equal(new byte[] { 3, 3 }, core.Running);
    }

    [Fact]
    public void AFailedLoadAsksForNoComfortOrRewindReset()
    {
        var states = new SaveStateManager(_root, Stamp);
        states.Save(new BytesCore(5), 0);
        new SaveStateManager(_root).Save(new BytesCore(6), 1);

        foreach (var slot in new[] { 0, 1, 3 })
        {
            var outcome = StateActions.Load(states, new BytesCore(1) { Refuse = true }, slot);
            Assert.False(outcome.Loaded); // the session resets comfort and rewind, and resumes, only when Loaded
        }

        Assert.True(StateActions.Load(states, new BytesCore(1), 0).Loaded);
    }

    [Fact]
    public void UndoLoadSaysLoadUndone()
    {
        var states = new SaveStateManager(_root, Stamp);
        states.Save(new BytesCore(5), 0);
        var core = new BytesCore(1);
        Assert.Equal(StateWords.NothingToUndo, StateActions.UndoLoad(states, core).Toast);
        StateActions.Load(states, core, 0);

        var menu = new PauseMenu(new PlaySpeed());
        StateActions.ShowUndo(menu, states);
        Assert.Contains("Undo load", menu.Labels());

        Assert.Equal(new StateActions.UndoOutcome(true, "Load undone"), StateActions.UndoLoad(states, core));
        Assert.Equal(new byte[] { 1 }, core.Running);
        StateActions.ShowUndo(menu, states);
        Assert.Contains("Redo load", menu.Labels());

        Assert.Equal(new StateActions.UndoOutcome(true, "Load redone"), StateActions.UndoLoad(states, core));
        Assert.Equal(new byte[] { 5 }, core.Running);
    }

    [Fact]
    public void AFailedUndoLoadSaysCouldNotLoad()
    {
        var states = new SaveStateManager(_root, Stamp);
        states.Save(new BytesCore(5), 0);
        var core = new BytesCore(1);
        StateActions.Load(states, core, 0);

        core.Refuse = true;
        var outcome = StateActions.UndoLoad(states, core);

        Assert.Equal(new StateActions.UndoOutcome(false, StateWords.CouldNotLoad), outcome); // not Done: no comfort or rewind reset
        Assert.Equal(new byte[] { 5 }, core.Running);
        Assert.True(states.CanUndoLoad);
    }

    [Fact]
    public void UndoSaveSaysSaveUndoneAndThePictureComesBack()
    {
        var states = new SaveStateManager(_root, Stamp);
        states.Save(new PictureCore(3, [0x31]), 1);
        StateActions.Save(states, new PictureCore(4, [0x32]), 1, null);
        var menu = new PauseMenu(new PlaySpeed());
        StateActions.ShowUndo(menu, states);
        Assert.Contains("Undo save (Slot 2)", menu.Labels());

        Assert.Equal(new StateActions.UndoOutcome(true, "Save undone"), StateActions.UndoSave(states));
        Assert.Equal(new byte[] { 0x31 }, states.ReadThumbnail(1));
        StateActions.ShowUndo(menu, states);
        Assert.Contains("Redo save (Slot 2)", menu.Labels());

        Assert.Equal(new StateActions.UndoOutcome(true, "Save redone"), StateActions.UndoSave(states));
        Assert.Equal(new byte[] { 0x32 }, states.ReadThumbnail(1));
    }

    private sealed class PictureCore(byte state, byte[] picture) : ICoreState
    {
        public byte[] Serialize() => [state];

        public bool Unserialize(byte[] bytes) => true;

        public byte[] CaptureThumbnailPng() => picture;
    }

    [Fact]
    public void AFailedStartLoadResetsTheCoreAndGivesTheNotice()
    {
        var states = new SaveStateManager(_root, Stamp);
        states.Save(new BytesCore(5), 0);

        var failed = StateActions.StartLoad(states, new BytesCore(1) { Refuse = true }, 0, null);

        Assert.True(failed.ResetCore);
        Assert.Equal(StateWords.CouldNotLoad, StateActions.StartNotice(failed));
        Assert.False(states.CanUndoLoad);

        var ok = StateActions.StartLoad(states, new BytesCore(1), 0, null);
        Assert.False(ok.ResetCore);
        Assert.True(ok.Loaded);
        Assert.Null(StateActions.StartNotice(ok));
        Assert.False(states.CanUndoLoad); // a start load keeps no undo

        var empty = StateActions.StartLoad(states, new BytesCore(1), 2, null);
        Assert.False(empty.ResetCore);
        Assert.Null(StateActions.StartNotice(empty));
    }

    [Fact]
    public void LegacyDsCoreRefusalUsesDsWordsAndPreservesOldCopy()
    {
        var legacyStamp = new StateStamp(StateStamp.CurrentFormat, SystemCores.MelonDsFileName, "legacy123456", "1.9.0");
        new SaveStateManager(_root, legacyStamp).Save(new BytesCore(9, 8), 0);
        new SaveStateManager(_root).Save(new BytesCore(7, 6), 1); // unstamped legacy DS state

        var newDsStamp = new StateStamp(StateStamp.CurrentFormat, SystemCores.MelonDsDsFileName, "newds999999", "2.0.0");
        var states = new SaveStateManager(_root, newDsStamp);

        var legacyFailed = StateActions.Load(states, new BytesCore(1) { Refuse = true }, 0, oldDsCoreStates: _root);
        Assert.Equal(StateLoadResult.OldFailed, legacyFailed.Result);
        Assert.Equal(StateWords.DsOldCoreSlotToast, legacyFailed.Toast);
        Assert.Equal(new byte[] { 9, 8 }, File.ReadAllBytes(OldCopy(0)));

        var unstampedFailed = StateActions.StartLoad(states, new BytesCore(1) { Refuse = true }, 1, null, oldDsCoreStates: _root);
        Assert.Equal(StateLoadResult.OldFailed, unstampedFailed.Result);
        Assert.Equal(StateWords.DsOldCoreSlotToast, unstampedFailed.Toast);
        Assert.Equal(new byte[] { 7, 6 }, File.ReadAllBytes(OldCopy(1)));

        // Without oldDsCoreStates (e.g. non-DS session), the same slot gets the standard older-version toast (no static leak).
        var nonDsFailed = StateActions.Load(states, new BytesCore(1) { Refuse = true }, 0, oldDsCoreStates: null);
        Assert.Equal(StateWords.OlderVersionNotLoaded, nonDsFailed.Toast);
    }

    [Fact]
    public void PlaySessionInitCreateStateManagerWritesCoreAndAppStamp()
    {
        var fakeCorePath = Path.Combine(_root, "mgba_libretro.dll");
        File.WriteAllBytes(fakeCorePath, [1, 2, 3, 4]);

        var states = PlaySessionInit.CreateStateManager(_root, fakeCorePath, "0.10.3", "2.0.0");
        states.Save(new BytesCore(42), 0);

        var stamp = StateStamp.Read(_root, 0);
        Assert.NotNull(stamp);
        Assert.Equal("mgba_libretro.dll", stamp!.CoreFile);
        Assert.Equal("2.0.0", stamp.AppVersion);
    }
}
