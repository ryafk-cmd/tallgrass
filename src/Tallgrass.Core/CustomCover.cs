namespace Tallgrass.Core;

/// <summary>Task V115-8 (d): a cover the player picked for one game (a Tallgrass screenshot or any image file on their PC), kept as
/// &lt;library&gt;\Covers\&lt;sha256&gt;.custom.png next to the captured title picture and never uploaded. It wins over the capture
/// everywhere a cover is drawn (<see cref="Chosen"/>); "Reset cover" deletes it and the capture shows again.</summary>
public static class CustomCover
{
    public static string PathFor(string libraryRoot, LibraryEntry entry)
    {
        ArgumentException.ThrowIfNullOrEmpty(libraryRoot);
        ArgumentNullException.ThrowIfNull(entry);
        return Path.Combine(libraryRoot, "Covers", entry.Sha256 + ".custom.png");
    }

    public static bool Exists(string libraryRoot, LibraryEntry entry) => File.Exists(PathFor(libraryRoot, entry));

    /// <summary>The picture file a cover card shows: the player's own when there is one, else the captured title picture
    /// (which may not exist yet).</summary>
    public static string Chosen(string libraryRoot, LibraryEntry entry) =>
        Exists(libraryRoot, entry) ? PathFor(libraryRoot, entry) : LivingCover.Showing(libraryRoot, entry) ?? TitlePictureCache.PathFor(libraryRoot, entry);

    /// <summary>Stores PNG bytes as the game's cover (written to a temp file and moved, so a failed write keeps the old cover).
    /// Returns false when the bytes are not a PNG Tallgrass can read.</summary>
    public static bool SavePng(string libraryRoot, LibraryEntry entry, byte[] png) => Save(PathFor(libraryRoot, entry), png);

    /// <summary>V200-10: the same for the game's hero art (<see cref="CustomArt.HeroPathFor"/>).</summary>
    public static bool SaveHeroPng(string libraryRoot, LibraryEntry entry, byte[] png) => Save(CustomArt.HeroPathFor(libraryRoot, entry), png);

    /// <summary>V200-10: written with <see cref="AtomicFile"/> (flushed temp file, then renamed), as V200-3 made every store write.</summary>
    private static bool Save(string path, byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        try
        {
            if (PngReader.Decode(png) is null)
            {
                return false;
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or NotSupportedException)
        {
            return false;
        }

        AtomicFile.WriteAllBytes(path, png);
        return true;
    }

    /// <summary>Deletes the player's cover; true when there was one.</summary>
    public static bool Reset(string libraryRoot, LibraryEntry entry)
    {
        // V200-10: the player's hero art goes with it.
        var any = false;
        foreach (var path in new[] { PathFor(libraryRoot, entry), CustomArt.HeroPathFor(libraryRoot, entry) })
        {
            if (File.Exists(path))
            {
                File.Delete(path);
                any = true;
            }
        }

        return any;
    }
}
