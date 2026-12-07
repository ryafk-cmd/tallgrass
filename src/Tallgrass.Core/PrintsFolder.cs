namespace Tallgrass.Core;

/// <summary>Task V18-2: the library's Prints folder, where the Game Boy Printer saves its pictures (one PNG per printed picture).</summary>
public static class PrintsFolder
{
    public const string Name = "Prints";

    public static string Path(string libraryRoot) => System.IO.Path.Combine(libraryRoot, Name);

    /// <summary>Every PNG in the Prints folder, newest first. A missing folder is an empty list, never an error.</summary>
    public static IReadOnlyList<string> List(string libraryRoot)
    {
        var folder = Path(libraryRoot);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(folder, "*.png").OrderByDescending(File.GetLastWriteTimeUtc).ThenByDescending(p => p, StringComparer.Ordinal)];
    }

    /// <summary>Deletes one picture; only a PNG directly inside the Prints folder is ever touched. Returns false when there was nothing to delete.</summary>
    public static bool Delete(string libraryRoot, string picturePath)
    {
        var folder = System.IO.Path.GetFullPath(Path(libraryRoot));
        var full = System.IO.Path.GetFullPath(picturePath);
        if (!string.Equals(System.IO.Path.GetDirectoryName(full), folder, StringComparison.OrdinalIgnoreCase)
            || !full.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(full))
        {
            return false;
        }

        File.Delete(full);
        return true;
    }
}
