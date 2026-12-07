using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-24 (A6): the load and undo words.</summary>
public class StateWordsTests
{
    [Theory]
    [InlineData(StateLoadResult.Empty, "No saved state in Slot 3")]
    [InlineData(StateLoadResult.Loaded, "State loaded (Slot 3)")]
    [InlineData(StateLoadResult.Failed, "State could not be loaded")]
    [InlineData(StateLoadResult.OldLoaded, "Older version: loaded, copy kept")]
    [InlineData(StateLoadResult.OldFailed, "Older version: not loaded, copy kept")]
    [InlineData(StateLoadResult.DifferentLoaded, "Other version: loaded, copy kept")]
    [InlineData(StateLoadResult.DifferentFailed, "Other version: not loaded, copy kept")]
    public void EachLoadResultHasItsSentence(StateLoadResult result, string expected)
    {
        Assert.Equal(expected, StateWords.ForLoad(result, "Slot 3"));
    }

    /// <summary>V200-24 (24b review): the in-game toast is SDL's 8 px font centred in a view 304 to 608 px wide
    /// (PlaySession.Render.cs DrawOverlays: scale = min(w / 304, h / 130)), so a toast over 304 / 8 = 38 characters is cut at both
    /// ends. Every load, undo and start toast for every slot name fits.</summary>
    [Fact]
    public void EveryStateToastFitsTheNarrowestGameView()
    {
        const int MaxChars = 304 / 8;
        var labels = PauseMenu.Slots.Select(PauseMenu.SlotLabel).Append("Resume point").ToList();
        var toasts = labels.SelectMany(label => Enum.GetValues<StateLoadResult>().Select(r => StateWords.ForLoad(r, label)))
            .Concat([StateWords.CouldNotLoad, StateWords.OlderVersionNotLoaded, StateWords.DifferentVersionNotLoaded, StateWords.LoadUndone,
                StateWords.SaveUndone, StateWords.NothingToUndo, StateWords.LoadRedone, StateWords.SaveRedone, StateWords.SaveNotUndone]);

        Assert.Equal(12, labels.Count);
        foreach (var toast in toasts)
        {
            Assert.True(toast.Length <= MaxChars, $"{toast.Length} characters: {toast}");
        }
    }

    [Fact]
    public void AFailedLoadNeverSaysNoSavedState()
    {
        foreach (var result in Enum.GetValues<StateLoadResult>().Where(r => r != StateLoadResult.Empty))
        {
            Assert.DoesNotContain("No saved state", StateWords.ForLoad(result, "Quick save"), StringComparison.Ordinal);
        }

        Assert.Equal("Load undone", StateWords.LoadUndone);
        Assert.Equal("Save undone", StateWords.SaveUndone);
        Assert.Equal("Nothing to undo", StateWords.NothingToUndo);
    }

    /// <summary>V200-27 (B6): the words of plans/V200-26.md section 5, and toasts that fit the narrowest game view.</summary>
    [Fact]
    public void DsOldCoreWords()
    {
        Assert.Equal("This game was paused with the old DS emulator, so it can't pick up from that point. It started from your last in-game save instead. The old pause point is kept in the game's states folder.", StateWords.DsOldCoreResume);
        Assert.Equal("This state was made by the old DS emulator and can't be loaded. Your in-game save is safe. A copy is kept.", StateWords.DsOldCoreSlot);
        Assert.All(new[] { StateWords.DsOldCoreResumeToast, StateWords.DsOldCoreSlotToast, DsSaveRam.RetryToast }, toast => Assert.InRange(toast.Length, 1, 304 / 8));
    }
}
