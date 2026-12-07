using System.Collections.Concurrent;

namespace Tallgrass.Core;

/// <summary>Task V119-7: "Living Cartridge Shelf". While the switch in Settings > Display is on, a game's cover is the newest picture the player took of it
/// (the Screenshots folder, <see cref="ScreenshotGallery"/>), so the shelf changes as they play. Only their own captures are used, nothing is fetched,
/// and a cover they picked by hand (<see cref="CustomCover"/>) always wins. Off by default and off after Reset to classic. The switch is remembered per
/// library root in memory (the window sets it from <see cref="AppPrefs.LivingCovers"/>) so every cover reader can ask without reading the prefs file.</summary>
public static class LivingCover
{
    private static readonly ConcurrentDictionary<string, bool> Switches = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (long Stamp, Dictionary<string, string> Newest)> Folders = new(StringComparer.OrdinalIgnoreCase);

    public static void SetOn(string libraryRoot, bool on) => Switches[libraryRoot] = on;

    public static bool IsOn(string libraryRoot) => Switches.TryGetValue(libraryRoot, out var on) && on;

    /// <summary>The newest screenshot of this game, or null when there is none. The folder is listed again only when it has changed.</summary>
    public static string? Newest(string libraryRoot, LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var folder = ScreenshotsFolder.Path(libraryRoot);
        try
        {
            if (!Directory.Exists(folder))
            {
                return null;
            }

            var stamp = Directory.GetLastWriteTimeUtc(folder).Ticks;
            if (!Folders.TryGetValue(libraryRoot, out var hit) || hit.Stamp != stamp)
            {
                hit = (stamp, ScreenshotGallery.Load(libraryRoot).ToDictionary(g => g.Game, g => g.Pictures[0].Path, StringComparer.OrdinalIgnoreCase));
                Folders[libraryRoot] = hit;
            }

            var game = Screensaver.Caption(ScreenshotsFolder.FileName(entry.Title, DateTime.UnixEpoch));
            return hit.Newest.TryGetValue(game, out var path) && File.Exists(path) ? path : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The living cover to show now: the switch is on, the player has not picked a cover by hand, and there is a screenshot. Else null.</summary>
    public static string? Showing(string libraryRoot, LibraryEntry entry) =>
        IsOn(libraryRoot) && !CustomCover.Exists(libraryRoot, entry) ? Newest(libraryRoot, entry) : null;
}
