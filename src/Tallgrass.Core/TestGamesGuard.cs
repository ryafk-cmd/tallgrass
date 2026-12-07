namespace Tallgrass.Core;

/// <summary>
/// V13-2b: the Player writes .states/.sav/.rtc files next to the game it plays, so Ryan's own dumps under test-games/ must
/// never be played in place. --play refuses such a path unless --allow-test-games is passed; checks and tools play a scratch copy.
/// </summary>
public static class TestGamesGuard
{
    public const string AllowFlag = "--allow-test-games";

    private static readonly char[] Separators = { '\\', '/' };

    /// <summary>True when any folder in the game's full path is named test-games (either slash, any case).</summary>
    public static bool IsUnderTestGames(string? romPath)
    {
        if (string.IsNullOrWhiteSpace(romPath))
        {
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(romPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        var folders = full.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < folders.Length - 1; i++)
        {
            if (string.Equals(folders[i], "test-games", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The one-line refusal for --play, or null when the game may be played.</summary>
    public static string? Refusal(string? romPath, bool allowTestGames) =>
        !allowTestGames && IsUnderTestGames(romPath)
            ? $"Refusing to play '{romPath}' in place: it is under test-games/ and playing writes .states/.sav files next to it. Play a scratch copy, or pass {AllowFlag}."
            : null;
}
