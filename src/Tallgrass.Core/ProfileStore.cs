using System.Text;

namespace Tallgrass.Core;

/// <summary>One extra person's entry in profiles.json (the default profile is never listed there: it is today's library).</summary>
public sealed record Profile(string Id, string Name, DateTimeOffset Created);

/// <summary>profiles.json: which profile is active ("default" or an id), the default profile's display name, the extra profiles.</summary>
public sealed record ProfilesFile(string Active, string DefaultName, List<Profile> Profiles);

/// <summary>A profile as the UI shows it: where its library lives and whether it is the default / the active one.</summary>
public sealed record ProfileInfo(string Id, string Name, string LibraryRoot, bool IsDefault, bool IsActive);

public sealed record ProfileResult(bool Ok, string Message, ProfileInfo? Profile = null);

/// <summary>Task V114-6: one library per person on one PC (knowledge/library-care.md (b)). The default profile is exactly today's
/// library root, so a PC with no profiles.json behaves as before and nothing is migrated. Extra profiles live in
/// <c>&lt;profilesRoot&gt;\Profiles\&lt;id&gt;\Library</c>; every library root already carries its own prefs, vault, saves and journal,
/// so a profile is only a root. Switching writes <c>Active</c> and the app restarts (LibraryPaths.DefaultRoot is static). Nothing here
/// copies, moves or touches the default library, and Delete backs the library up and reads the backup back before removing a file.</summary>
public sealed class ProfileStore(string profilesRoot, string defaultLibraryRoot)
{
    public const string DefaultId = "default";
    public const string FileName = "profiles.json";
    public const string ProfilesFolder = "Profiles";
    public const string DeletedPrefix = "profile-deleted-";
    public const int MaxNameLength = 40;

    private static readonly string[] ReservedNames = ["con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9"];

    private bool _newer;

    public string FilePath { get; } = Path.Combine(profilesRoot, FileName);

    /// <summary>A plain-English note when profiles.json was damaged (moved aside) or from a newer Tallgrass; else empty. Kept for the life of
    /// this store: the damaged file is gone after the first read, and the Home page asks later (V1141-2 S4).</summary>
    public string Notice { get; private set; } = "";

    public string DefaultLibraryRoot { get; } = defaultLibraryRoot;

    public string ActiveId => Load().ActiveOrDefault();

    public string ActiveLibraryRoot => RootOf(ActiveId);

    /// <summary>The default profile first, then the extras in the order they were created.</summary>
    public IReadOnlyList<ProfileInfo> List()
    {
        var file = Load();
        var active = file.ActiveOrDefault();
        var list = new List<ProfileInfo> { new(DefaultId, file.DefaultName, DefaultLibraryRoot, true, active == DefaultId) };
        list.AddRange(file.Profiles.Select(p => new ProfileInfo(p.Id, p.Name, RootOf(p.Id), false, p.Id == active)));
        return list;
    }

    public string RootOf(string id) =>
        id == DefaultId ? DefaultLibraryRoot : Path.Combine(profilesRoot, ProfilesFolder, id, "Library");

    /// <summary>True when a person has made a second profile, which is the only time the Home picker should show.</summary>
    public bool HasExtras => Load().Profiles.Count > 0;

    public ProfileResult Create(string name)
    {
        if (Blocked() is { } blocked)
        {
            return blocked;
        }

        var file = Load();
        if (NameProblem(file, name, null) is { } why)
        {
            return new(false, why);
        }

        var id = NewId(file, name);
        var profile = new Profile(id, name.Trim(), DateTimeOffset.UtcNow);
        try
        {
            Directory.CreateDirectory(RootOf(id));
            file.Profiles.Add(profile);
            Save(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"The profile could not be created ({ex.Message}). Nothing else was changed.");
        }

        return new(true, $"Created \"{profile.Name}\". Switch to it to start with an empty library.", Info(file, id));
    }

    public ProfileResult Rename(string id, string name)
    {
        if (Blocked() is { } blocked)
        {
            return blocked;
        }

        var file = Load();
        if (id != DefaultId && file.Profiles.All(p => p.Id != id))
        {
            return new(false, "That profile does not exist any more.");
        }

        if (NameProblem(file, name, id) is { } why)
        {
            return new(false, why);
        }

        var clean = name.Trim();
        var next = id == DefaultId
            ? file with { DefaultName = clean }
            : file with { Profiles = [.. file.Profiles.Select(p => p.Id == id ? p with { Name = clean } : p)] };
        try
        {
            Save(next);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"The profile could not be renamed ({ex.Message}).");
        }

        return new(true, $"Renamed to \"{clean}\".", Info(next, id));
    }

    /// <summary>Makes <paramref name="id"/> the active profile. The caller restarts the app so every path follows it.</summary>
    public ProfileResult SetActive(string id)
    {
        if (Blocked() is { } blocked)
        {
            return blocked;
        }

        var file = Load();
        if (id != DefaultId && file.Profiles.All(p => p.Id != id))
        {
            return new(false, "That profile does not exist any more.");
        }

        try
        {
            Directory.CreateDirectory(RootOf(id));
            Save(file with { Active = id });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"The profile could not be switched ({ex.Message}). Nothing was changed.");
        }

        var info = Info(file with { Active = id }, id);
        return new(true, $"\"{info.Name}\" is now the active profile. Restart Tallgrass to use it.", info);
    }

    /// <summary>The folder a deleted profile's library is backed up to first (inside the profiles root, never inside the library).</summary>
    public string DeleteBackupTarget(string id) => Path.Combine(profilesRoot, ProfilesFolder, DeletedPrefix + id);

    /// <summary>Deletes an extra profile: backs its whole library up (game files included), reads the backup back, and only then removes
    /// the profile and its folder. Refuses the default and the active profile, and removes nothing if the backup fails or a game is open.</summary>
    public ProfileResult Delete(string id, Func<bool>? isGameRunning = null, string? runningRoot = null)
    {
        if (Blocked() is { } blocked)
        {
            return blocked;
        }

        var file = Load();
        if (id == DefaultId)
        {
            return new(false, "The default profile is today's library and cannot be deleted.");
        }

        var profile = file.Profiles.FirstOrDefault(p => p.Id == id);
        if (profile is null)
        {
            return new(false, "That profile does not exist any more.");
        }

        if (file.ActiveOrDefault() == id)
        {
            return new(false, "Switch to another profile first: the active profile cannot be deleted.");
        }

        var root = RootOf(id);
        // The running app keeps using the library it started on until it restarts, even after a switch is saved (review v1.14 M2).
        if (runningRoot is not null && string.Equals(Path.GetFullPath(root).TrimEnd('\\', '/'), Path.GetFullPath(runningRoot).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            return new(false, "Tallgrass is using this profile right now. Restart it on another profile first, then delete this one.");
        }

        var backupNote = "It had no files, so nothing needed a backup.";
        if (Directory.Exists(root) && WholeLibraryBackup.Plan(root, includeRoms: true).Count > 0)
        {
            var backup = WholeLibraryBackup.Create(root, DeleteBackupTarget(id), includeRoms: true, isGameRunning: isGameRunning);
            if (!backup.Ok || backup.Folder is null)
            {
                return new(false, $"Not deleted: the safety backup failed. {backup.Message}");
            }

            var check = WholeLibraryBackup.Verify(backup.Folder);
            if (!check.Ok)
            {
                return new(false, $"Not deleted: the safety backup did not verify. {check.Message}");
            }

            backupNote = $"A verified backup is in \"{backup.Folder}\".";
        }
        else if (isGameRunning?.Invoke() == true)
        {
            return new(false, "Close the game first.");
        }

        try
        {
            Save(file with { Profiles = [.. file.Profiles.Where(p => p.Id != id)] });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"Not deleted ({ex.Message}). The library was left as it was.");
        }

        try
        {
            var folder = Path.GetDirectoryName(root)!;
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(true, $"Deleted \"{profile.Name}\" from the list, but some files could not be removed ({ex.Message}). {backupNote}");
        }

        return new(true, $"Deleted \"{profile.Name}\". {backupNote}");
    }

    private ProfilesFile Load()
    {
        var fallback = new ProfilesFile(DefaultId, "Default", []);
        _newer = false;
        if (!File.Exists(FilePath))
        {
            return fallback;
        }

        try
        {
            var file = ManifestRecovery.ReadOrQuarantine(FilePath, fallback, note => Notice = $"The profiles list was damaged, so it was set aside and only the default profile is shown. {note}");
            if (file.Profiles is null)
            {
                return fallback;
            }

            return file with { DefaultName = string.IsNullOrWhiteSpace(file.DefaultName) ? "Default" : file.DefaultName, Profiles = [.. file.Profiles.Where(Valid)] };
        }
        catch (NewerSchemaException)
        {
            _newer = true;
            Notice = "The profiles list was saved by a newer Tallgrass, so only the default profile is shown. Update Tallgrass to use profiles.";
            return fallback;
        }
    }

    private static bool Valid(Profile p) =>
        p is not null && !string.IsNullOrWhiteSpace(p.Name) && p.Id is { Length: > 0 and <= 60 } id && id != DefaultId
        && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private void Save(ProfilesFile file) => VersionedJson.Write(FilePath, file);

    private ProfileResult? Blocked() =>
        Load() is not null && _newer ? new(false, Notice) : null;

    private ProfileInfo Info(ProfilesFile file, string id)
    {
        var name = id == DefaultId ? file.DefaultName : file.Profiles.First(p => p.Id == id).Name;
        return new(id, name, RootOf(id), id == DefaultId, file.ActiveOrDefault() == id);
    }

    private static string? NameProblem(ProfilesFile file, string name, string? ownId)
    {
        var clean = name?.Trim() ?? "";
        if (clean.Length == 0)
        {
            return "Type a name for the profile first.";
        }

        if (clean.Length > MaxNameLength)
        {
            return $"Use a shorter name (up to {MaxNameLength} characters).";
        }

        if (clean.Any(char.IsControl))
        {
            return "That name has characters that cannot be used.";
        }

        var taken = file.Profiles.Where(p => p.Id != ownId).Select(p => p.Name).ToList();
        if (ownId != DefaultId)
        {
            taken.Add(file.DefaultName);
        }

        return taken.Any(n => string.Equals(n, clean, StringComparison.OrdinalIgnoreCase))
            ? $"There is already a profile called \"{clean}\"."
            : null;
    }

    private string NewId(ProfilesFile file, string name)
    {
        var slug = new StringBuilder();
        foreach (var c in name.Trim().ToLowerInvariant())
        {
            if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var baseId = slug.ToString().Trim('-');
        if (baseId.Length > 24)
        {
            baseId = baseId[..24].Trim('-');
        }

        if (baseId.Length == 0 || baseId == DefaultId || ReservedNames.Contains(baseId) || baseId.StartsWith("profile-deleted", StringComparison.Ordinal))
        {
            baseId = "profile-" + baseId;
            baseId = baseId.TrimEnd('-');
        }

        var id = baseId;
        for (var n = 2; IdTaken(file, id); n++)
        {
            id = $"{baseId}-{n}";
        }

        return id;
    }

    private bool IdTaken(ProfilesFile file, string id) =>
        file.Profiles.Any(p => p.Id == id) || Directory.Exists(Path.Combine(profilesRoot, ProfilesFolder, id));
}

internal static class ProfilesFileExtensions
{
    /// <summary>The active id, or "default" when the file names a profile that is not listed.</summary>
    public static string ActiveOrDefault(this ProfilesFile file) =>
        file.Active != ProfileStore.DefaultId && file.Profiles.Any(p => p.Id == file.Active) ? file.Active : ProfileStore.DefaultId;
}
