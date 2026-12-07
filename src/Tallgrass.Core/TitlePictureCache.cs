namespace Tallgrass.Core;

/// <summary>Task V17-6b: the cached title-screen picture of each game for the library's cover cards (V17-6c). The Player verb
/// `--title-shot` boots the game with no input, runs <see cref="FramesFor"/> frames and writes one PNG to <see cref="PathFor"/>.
/// The picture is made once and kept; <c>refresh</c> asks for a new one (a hack with a longer intro, a wrong frame).</summary>
public static class TitlePictureCache
{
    /// <summary>Where the picture of a game lives: &lt;library&gt;\Covers\&lt;sha256&gt;.png (the hash, so a patched hack gets its own).</summary>
    public static string PathFor(string libraryRoot, LibraryEntry entry)
    {
        ArgumentException.ThrowIfNullOrEmpty(libraryRoot);
        ArgumentNullException.ThrowIfNull(entry);
        return Path.Combine(libraryRoot, "Covers", entry.Sha256 + ".png");
    }

    public static bool Exists(string libraryRoot, LibraryEntry entry) => File.Exists(PathFor(libraryRoot, entry));

    /// <summary>Task V17-8 (L1): the marker a failed picture run leaves, &lt;library&gt;\Covers\&lt;sha256&gt;.failed, so the app does not
    /// retry a game that cannot make a picture (a 2-minute timeout each) at every start. A refresh ignores it.</summary>
    public static string FailedMarkerPath(string libraryRoot, LibraryEntry entry) =>
        Path.ChangeExtension(PathFor(libraryRoot, entry), ".failed");

    public static bool HasFailed(string libraryRoot, LibraryEntry entry) => File.Exists(FailedMarkerPath(libraryRoot, entry));

    /// <summary>Writes the failure marker (best effort: a read-only library only means one more try next start).</summary>
    public static void MarkFailed(string libraryRoot, LibraryEntry entry)
    {
        try
        {
            var marker = FailedMarkerPath(libraryRoot, entry);
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, DateTimeOffset.Now.ToString("O"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Removes the failure marker after a picture was made.</summary>
    public static void ClearFailed(string libraryRoot, LibraryEntry entry)
    {
        try
        {
            File.Delete(FailedMarkerPath(libraryRoot, entry));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>True when the Player should be asked for a picture: none cached yet and no earlier failure, or <paramref name="refresh"/>.</summary>
    public static bool NeedsPicture(string libraryRoot, LibraryEntry entry, bool refresh) =>
        FramesFor(entry.System, entry.GameCode) is not null
        && (refresh || (!Exists(libraryRoot, entry) && !HasFailed(libraryRoot, entry)));

    /// <summary>How many unpaced frames after power-on show the title screen (the intro lengths differ, so this was found by
    /// looking at pictures, 3 Oct 2026): Red 1500+, Gold/Crystal 3600, FireRed/LeafGreen 3600, Emerald 5400, Platinum 7200.
    /// Ruby/Sapphire and the other GBA games take Emerald's number and DS games Platinum's (UNVERIFIED: no run looked at them);
    /// null for 3DS (not tried: the cards fall back to the resume picture or the Art tile).</summary>
    public static int? FramesFor(GameSystem system, string gameCode) => system switch
    {
        GameSystem.GameBoy => 1800,
        GameSystem.GameBoyColor => 3600,
        GameSystem.GameBoyAdvance => gameCode.StartsWith("BPR", StringComparison.Ordinal) || gameCode.StartsWith("BPG", StringComparison.Ordinal) ? 3600 : 5400,
        GameSystem.NintendoDS => 7200,
        _ => null,
    };

    /// <summary>The DS draws two screens in one frame (256 x 384); the cover keeps the top one, which holds the logo.</summary>
    public static bool TopScreenOnly(GameSystem system) => system == GameSystem.NintendoDS;
}
