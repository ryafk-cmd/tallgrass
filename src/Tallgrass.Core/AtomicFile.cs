namespace Tallgrass.Core;

/// <summary>Task V1-11: writes a file so a power cut can never leave it empty or half written. The bytes go to a temp
/// file that is flushed to the disk (not just the OS cache) before it replaces the real file.</summary>
public static class AtomicFile
{
    /// <summary>Test seam (V200-3): runs after the temp file is whole and before it replaces the real file, which is the instant a
    /// killed process would stop at. Per async flow, so parallel tests never see each other's hook.</summary>
    internal static readonly AsyncLocal<Action<string>?> BeforeReplace = new();

    public static void WriteAllBytes(string path, byte[] bytes)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            BeforeReplace.Value?.Invoke(path);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // best-effort cleanup of the failed temp file
            }

            throw;
        }
    }

    /// <summary>For writers that build the temp file themselves (a copy, a zip): flushes it to the disk, then renames it over <paramref name="path"/>.</summary>
    public static void Commit(string temp, string path)
    {
        using (var stream = new FileStream(temp, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            stream.Flush(flushToDisk: true);
        }

        BeforeReplace.Value?.Invoke(path);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>V200-27: like <see cref="Commit"/>, but never replaces an existing file: returns false (temp left in place) when
    /// <paramref name="path"/> already exists, so two writers racing for one backup name never overwrite each other.</summary>
    public static bool CommitIfAbsent(string temp, string path)
    {
        using (var stream = new FileStream(temp, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            stream.Flush(flushToDisk: true);
        }

        BeforeReplace.Value?.Invoke(path);
        try
        {
            File.Move(temp, path, overwrite: false);
            return true;
        }
        catch (IOException) when (File.Exists(path))
        {
            return false;
        }
    }

    public static void WriteAllText(string path, string text) => WriteAllBytes(path, new System.Text.UTF8Encoding(false).GetBytes(text));
}
