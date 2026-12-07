using System.Globalization;

namespace Tallgrass.Core;

/// <summary>Task V119-6: one picture in the Screenshots folder. <see cref="When"/> is the time stamped in the file name, else the file's write time.</summary>
public sealed record GalleryPicture(string Path, string Game, DateTime When);

/// <summary>One game's pictures, newest first.</summary>
public sealed record GalleryGroup(string Game, IReadOnlyList<GalleryPicture> Pictures);

/// <summary>Task V119-6: the screenshot gallery's data. The pause menu's Screenshot row names each PNG "title yyyy-MM-dd HH-mm-ss"
/// (<see cref="ScreenshotsFolder.FileName"/>); the gallery groups them by that title, newest picture and newest group first, and
/// deletes only to the Recycle Bin (the caller supplies the bin; nothing here ever deletes for good).</summary>
public static class ScreenshotGallery
{
    private const string StampFormat = "yyyy-MM-dd HH-mm-ss";

    /// <summary>Every PNG directly in the Screenshots folder, grouped by game. A missing or unreadable folder is an empty list, never an error.</summary>
    public static IReadOnlyList<GalleryGroup> Load(string libraryRoot)
    {
        try
        {
            var folder = ScreenshotsFolder.Path(libraryRoot);
            if (!Directory.Exists(folder))
            {
                return [];
            }

            var pictures = Directory.EnumerateFiles(folder, "*.png")
                .Select(path => new GalleryPicture(path, Screensaver.Caption(path), StampOf(path)));
            return Group(pictures);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Groups pictures by game name (case-insensitive); pictures newest first, the group with the newest picture first.</summary>
    public static IReadOnlyList<GalleryGroup> Group(IEnumerable<GalleryPicture> pictures) =>
    [
        .. pictures
            .GroupBy(p => p.Game, StringComparer.OrdinalIgnoreCase)
            .Select(g => new GalleryGroup(g.First().Game, [.. g.OrderByDescending(p => p.When).ThenByDescending(p => p.Path, StringComparer.Ordinal)]))
            .OrderByDescending(g => g.Pictures[0].When)
            .ThenBy(g => g.Game, StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>The library entries a game name in the gallery stands for: the file name keeps only letters, digits, space and dash of the title,
    /// so a title matches when it reduces to the same name. Two copies of one game both match.</summary>
    public static IReadOnlyList<LibraryEntry> EntriesFor(string game, IEnumerable<LibraryEntry> entries) =>
        [.. entries.Where(e => string.Equals(Screensaver.Caption(ScreenshotsFolder.FileName(e.Title, DateTime.UnixEpoch)), game, StringComparison.OrdinalIgnoreCase))];

    /// <summary>Sends one picture to the Recycle Bin through <paramref name="toRecycleBin"/>. Only a PNG directly inside the Screenshots folder
    /// is ever passed on. False when the path is not such a picture, it is already gone, or the bin refused (the file then stays).</summary>
    public static bool Delete(string libraryRoot, string picturePath, Func<string, bool> toRecycleBin)
    {
        var folder = System.IO.Path.GetFullPath(ScreenshotsFolder.Path(libraryRoot));
        var full = System.IO.Path.GetFullPath(picturePath);
        if (!string.Equals(System.IO.Path.GetDirectoryName(full), folder, StringComparison.OrdinalIgnoreCase)
            || !full.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(full))
        {
            return false;
        }

        try
        {
            return toRecycleBin(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The line under the page title: "42 pictures · 5 games".</summary>
    public static string Summary(IReadOnlyList<GalleryGroup> groups)
    {
        var pictures = groups.Sum(g => g.Pictures.Count);
        return $"{Count(pictures, "picture")} · {Count(groups.Count, "game")}";
    }

    /// <summary>"1 picture", "18 pictures".</summary>
    public static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";

    private static DateTime StampOf(string path)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        if (name.Length >= StampFormat.Length
            && DateTime.TryParseExact(name[^StampFormat.Length..], StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var when))
        {
            return when;
        }

        return File.GetLastWriteTime(path);
    }
}
