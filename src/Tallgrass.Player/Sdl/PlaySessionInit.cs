using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>V200-29c seam 1: PlaySession's pure start-up choices (no window, audio device or core needed).</summary>
internal static class PlaySessionInit
{
    /// <summary>No --scale: 3x, or 2x for DS and 3DS (both screens stacked at 3x is 1152 / 1440 pixels tall, more than most
    /// displays). A given --scale always wins.</summary>
    internal static int StartScale(int requested, bool twoScreens) => requested > 0 ? requested : twoScreens ? 2 : 3;

    /// <summary>Task V13-3: the display's usable area is read, and the start scale stepped down to fit it, only without --scale.</summary>
    internal static bool FitsToDisplay(int requested) => requested <= 0;

    /// <summary>V200-20: the pacing bench never pauses in the background; the saved setting is read only without the bench.</summary>
    internal static bool PauseInBackground(bool bench, Func<bool> saved) => !bench && saved();

    /// <summary>V200-24 (24b): creates a stamped SaveStateManager for the loaded core and app build.</summary>
    internal static SaveStateManager CreateStateManager(string stateFolder, string corePath, string coreVersion, string appVersion)
    {
        var coreDir = Path.GetDirectoryName(Path.GetFullPath(corePath)) ?? "";
        return new SaveStateManager(stateFolder, StateStamp.ForCore(coreDir, corePath, coreVersion, appVersion));
    }

    /// <summary>Fullscreen hides the mouse cursor except on dual-screen stylus games (DS/3DS).</summary>
    internal static bool ShouldHideCursor(bool fullscreen, bool hasStylus) => fullscreen && !hasStylus;
}
