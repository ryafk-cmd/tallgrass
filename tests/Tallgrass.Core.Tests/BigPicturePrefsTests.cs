using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-17: Big Picture is offered once, the first time a controller is found; the mark is saved and survives a restart.</summary>
public class BigPicturePrefsTests
{
    [Fact]
    public void BigPictureIsNotOfferedYetByDefaultAndTheMarkIsSavedOnce()
    {
        var root = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-v200-17-core-").FullName, "library");
        var store = new AppPrefsStore(root);
        Assert.False(new AppPrefs().BigPictureOffered);
        Assert.False(store.Read().BigPictureOffered);

        var marked = store.MarkBigPictureOffered();
        Assert.True(marked.BigPictureOffered);
        Assert.False(marked.TvMode); // offering never switches TV mode on by itself
        Assert.True(new AppPrefsStore(root).Read().BigPictureOffered);
    }

    /// <summary>V200-17 step 2 (look rule 12): Big Picture's sounds are on until the player turns Menu sounds off; the desktop switch is unchanged.</summary>
    [Fact]
    public void BigPictureSoundsAreOnUntilThePlayerTurnsMenuSoundsOff()
    {
        Assert.False(new AppPrefs().UiSounds);
        Assert.True(new AppPrefs().BigPictureSoundsOn());
        Assert.True(new AppPrefs { UiSounds = true, UiSoundsChosen = true }.BigPictureSoundsOn());
        Assert.False(new AppPrefs { UiSounds = false, UiSoundsChosen = true }.BigPictureSoundsOn());
    }
}
