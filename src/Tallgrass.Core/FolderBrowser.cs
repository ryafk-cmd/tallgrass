namespace Tallgrass.Core;

/// <summary>One row of the pad folder browser: a place to go into, or (<see cref="UseThis"/>) the action that picks the folder shown.</summary>
public sealed record FolderRow(string Name, string Path, bool UseThis = false);

/// <summary>Task V200-17 step 3: the model of Big Picture's pad-friendly folder browser for Add games, with no UI in it so a test drives
/// it. It starts on the places list (Desktop, Documents, Downloads and the drives); inside a folder the first row is "Use this folder"
/// and the rest are its sub-folders by name, hidden and system ones left out. Up/Down move (clamped), Enter goes into the picked folder,
/// Up goes to the parent (a place's root goes back to the places list) with the folder it came from picked. A folder that cannot be read
/// is not entered: <see cref="Problem"/> says so. Immutable: every move returns a new browser.</summary>
public sealed record FolderBrowser
{
    public const string UseThisFolder = "Use this folder";

    private readonly IReadOnlyList<FolderRow> _places;

    private FolderBrowser(IReadOnlyList<FolderRow> places)
    {
        _places = places;
        Rows = places;
    }

    /// <summary>The browser on its places list. <paramref name="places"/> null = the player's Desktop, Documents and Downloads that
    /// exist, then every ready drive.</summary>
    public static FolderBrowser Open(IReadOnlyList<FolderRow>? places = null) => new(places ?? DefaultPlaces());

    /// <summary>The folder shown, or null on the places list.</summary>
    public string? Folder { get; private init; }

    public IReadOnlyList<FolderRow> Rows { get; private init; }

    public int Index { get; private init; }

    /// <summary>Why the last Enter did nothing ("" when it worked).</summary>
    public string Problem { get; private init; } = "";

    public FolderRow? Selected => Rows.Count == 0 ? null : Rows[Math.Clamp(Index, 0, Rows.Count - 1)];

    /// <summary>The folder to add when the picked row is "Use this folder", else null.</summary>
    public string? Choice => Selected is { UseThis: true } ? Folder : null;

    public FolderBrowser Move(int by) => this with { Index = Rows.Count == 0 ? 0 : Math.Clamp(Index + by, 0, Rows.Count - 1), Problem = "" };

    /// <summary>Goes into the picked folder; on "Use this folder" nothing changes (the caller reads <see cref="Choice"/>).</summary>
    public FolderBrowser Enter()
    {
        if (Selected is not { UseThis: false } row)
        {
            return this;
        }

        return List(row.Path) is { } rows
            ? this with { Folder = row.Path, Rows = rows, Index = 0, Problem = "" }
            : this with { Problem = $"Tallgrass can't open {row.Name}. Pick another folder." };
    }

    /// <summary>To the parent folder with the one it came from picked; from a place's root (or a folder that is gone) to the places list.</summary>
    public FolderBrowser Up()
    {
        if (Folder is not { } folder)
        {
            return this;
        }

        var parent = IsPlace(folder) ? null : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder));
        if (parent is not null && List(parent) is { } rows)
        {
            return this with { Folder = parent, Rows = rows, Index = Math.Max(0, IndexOf(rows, folder)), Problem = "" };
        }

        return this with { Folder = null, Rows = _places, Index = Math.Max(0, IndexOf(_places, folder)), Problem = "" };
    }

    private bool IsPlace(string folder) => _places.Any(p => Same(p.Path, folder));

    private static int IndexOf(IReadOnlyList<FolderRow> rows, string path) => rows.ToList().FindIndex(r => !r.UseThis && Same(r.Path, path));

    private static bool Same(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>"Use this folder" (not on a drive's root), then the sub-folders by name (hidden and system ones left out); null when the folder cannot be read.</summary>
    private static List<FolderRow>? List(string folder)
    {
        try
        {
            var subs = new DirectoryInfo(folder).EnumerateDirectories()
                .Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .Select(d => new FolderRow(d.Name, d.FullName));
            // V200-19 F3: a whole drive is never offered for "Use this folder" (the import would search all of it).
            return LibraryImportBatch.IsDriveRoot(folder) ? [.. subs] : [new FolderRow(UseThisFolder, folder, UseThis: true), .. subs];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static List<FolderRow> DefaultPlaces()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var places = new List<FolderRow>();
        foreach (var (name, path) in new[]
        {
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Downloads", home.Length == 0 ? "" : Path.Combine(home, "Downloads")),
        })
        {
            if (path.Length > 0 && Directory.Exists(path))
            {
                places.Add(new FolderRow(name, path));
            }
        }

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.IsReady)
                {
                    var label = drive.VolumeLabel;
                    places.Add(new FolderRow(label.Length > 0 ? $"{label} ({drive.Name.TrimEnd('\\')})" : drive.Name, drive.RootDirectory.FullName));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a drive that went away while listing: left out
            }
        }

        return places;
    }
}
