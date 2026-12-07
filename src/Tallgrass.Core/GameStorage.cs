namespace Tallgrass.Core;

/// <summary>Task V200-15: how much disk one game takes in the library: its game file, and what sits beside it under the same name
/// (the save, the save-state and history folders), both in its own folder and at the library's top level.</summary>
public sealed record GameStorageUse(long GameBytes, long SavesBytes)
{
    public long Total => GameBytes + SavesBytes;

    /// <summary>"3.8 GB on this PC: the game 3.7 GB, its saves and save states 52 MB."</summary>
    public string Describe() =>
        $"{WholeLibraryBackup.Size(Total)} on this PC: the game {WholeLibraryBackup.Size(GameBytes)}, its saves and save states {WholeLibraryBackup.Size(SavesBytes)}.";
}

public static class GameStorage
{
    /// <summary>Measures <paramref name="entry"/> in <paramref name="libraryRoot"/>. A missing game file counts 0. Reads sizes only.</summary>
    public static GameStorageUse Measure(string libraryRoot, LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var game = Path.Combine(libraryRoot, entry.LibraryFileName);
        var gameBytes = File.Exists(game) ? new FileInfo(game).Length : 0;
        var stem = Path.GetFileNameWithoutExtension(entry.LibraryFileName) + ".";
        long saves = 0;
        var folders = new[] { Path.GetDirectoryName(game) ?? libraryRoot, libraryRoot }.Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders.Where(Directory.Exists))
        {
            foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos(stem + "*"))
            {
                if (item.FullName.Equals(Path.GetFullPath(game), StringComparison.OrdinalIgnoreCase)
                    || !item.Name.StartsWith(stem, StringComparison.OrdinalIgnoreCase)
                    || (item is FileInfo && LibraryImportBatch.PickerExtensions.Contains(item.Extension.ToLowerInvariant()))) // another game's file
                {
                    continue;
                }

                saves += item is DirectoryInfo d ? LibraryMove.SizeOf(d.FullName) : ((FileInfo)item).Length;
            }
        }

        return new GameStorageUse(gameBytes, saves);
    }
}
