namespace Tallgrass.Core;

/// <summary>Task V115-S4: the idle screensaver. After the idle time set in Settings the window shows the player's own captures (the
/// Screenshots folder) as a slow showcase; any input ends it. Off by default and off after Reset to classic.</summary>
public static class Screensaver
{
    /// <summary>The idle times Settings offers, in minutes; 0 is Off.</summary>
    public static readonly IReadOnlyList<int> MinuteChoices = [0, 5, 10, 20];

    /// <summary>How long each picture stays up, in seconds.</summary>
    public const int SlideSeconds = 12;

    /// <summary>The nearest offered choice for any stored value (a hand-edited prefs file cannot make a 1-minute screensaver).</summary>
    public static int Normalise(int minutes) => MinuteChoices.Contains(minutes) ? minutes : 0;

    /// <summary>The label Settings shows for a choice.</summary>
    public static string Label(int minutes) => minutes <= 0 ? "Off" : $"{minutes} minutes";

    /// <summary>The capture PNGs in the library's Screenshots folder, oldest first; empty when the folder is missing or unreadable.</summary>
    public static IReadOnlyList<string> Pictures(string libraryRoot)
    {
        try
        {
            var folder = ScreenshotsFolder.Path(libraryRoot);
            if (!Directory.Exists(folder))
            {
                return [];
            }

            return [.. Directory.EnumerateFiles(folder).Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The game name for a capture's caption: the file name without the trailing "yyyy-MM-dd HH-mm-ss" stamp ScreenshotsFolder.FileName adds.</summary>
    public static string Caption(string picturePath)
    {
        var name = Path.GetFileNameWithoutExtension(picturePath);
        return name.Length > 20 && name[^20] == ' ' && char.IsDigit(name[^1]) && name[^3] == '-' ? name[..^20].Trim() : name;
    }

    /// <summary>True once <paramref name="idle"/> has reached the chosen time. Never for Off.</summary>
    public static bool IsDue(int minutes, TimeSpan idle) => Normalise(minutes) > 0 && idle >= TimeSpan.FromMinutes(minutes);

    /// <summary>The picture after <paramref name="index"/>, wrapping round; -1 when there is nothing to show.</summary>
    public static int Next(int index, int count) => count <= 0 ? -1 : (index + 1) % count;
}
