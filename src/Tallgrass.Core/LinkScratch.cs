namespace Tallgrass.Core;

/// <summary>Task V16-7 (review L10): where the link player keeps its unpacked game copy and gpSP's DLL copies. gpSP gets the game's
/// path as an ANSI string, so a folder with a non-ASCII character in it (a Windows user name like "Zoë" puts one in %TEMP%) would fail
/// to load: the scratch folder is the first candidate whose whole path is plain ASCII.</summary>
public static class LinkScratch
{
    public const string FolderName = "tallgrass-link";

    /// <summary>True when every character of the path is plain ASCII.</summary>
    public static bool IsAscii(string path) => path.All(c => c < 128);

    /// <summary>This run's scratch folder: <see cref="Folder(IEnumerable{string}?, string?)"/> over the default candidates and
    /// this process's TALLGRASS_INSTANCE.</summary>
    public static string Folder() => Folder(null, TempScratch.Instance());

    /// <summary>The scratch folder under the first all-ASCII candidate (the temp folder, then the shared program-data folder, then the
    /// drive root); when none is ASCII, under the first candidate (the best that can be done). V200 S0: with an
    /// <paramref name="instance"/> (a folder-safe ASCII key, <see cref="TempScratch.InstanceKey"/>) the folder is
    /// <c>tallgrass-link-&lt;instance&gt;</c>, so a track's link run never deletes Ryan's link files; no pid, because both Players of
    /// one link session share it. Without one it is <c>tallgrass-link</c>, as before.</summary>
    public static string Folder(IEnumerable<string>? candidates, string? instance)
    {
        var list = (candidates ?? DefaultCandidates()).Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (list.Count == 0)
        {
            throw new ArgumentException("no scratch folder candidates", nameof(candidates));
        }

        return Path.Combine(list.FirstOrDefault(IsAscii) ?? list[0], instance is null ? FolderName : FolderName + "-" + instance);
    }

    private static IEnumerable<string> DefaultCandidates()
    {
        var temp = Path.GetTempPath();
        yield return temp;
        yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        yield return Path.GetPathRoot(temp) ?? "";
    }
}
