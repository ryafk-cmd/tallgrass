namespace Tallgrass.Core;

public sealed record ScheduledBackupResult(bool Ran, bool Ok, string Message, int Pruned);

/// <summary>Task V135-1: the whole-library backup that runs by itself. When Settings > Library says "every day / 3 days / week", Tallgrass makes a
/// <see cref="WholeLibraryBackup"/> (saves, states, history, settings, covers; no game files) into a local folder when the app starts or closes
/// and the last one is old enough, then keeps only the newest few. Off by default and off after Reset to classic. Cloud-sync folders are
/// refused by <see cref="WholeLibraryBackup.Refusal"/>; nothing here ever uploads. Pruning removes only complete "Tallgrass auto backup ..." folders
/// directly inside the backup folder (V136-1: never a manual "Tallgrass backup ..." one, and never another file or folder).</summary>
public static class ScheduledBackup
{
    /// <summary>Days between backups Settings offers; 0 is Off.</summary>
    public static readonly IReadOnlyList<int> DayChoices = [0, 1, 3, 7];

    /// <summary>How many backups Settings offers to keep.</summary>
    public static readonly IReadOnlyList<int> KeepChoices = [2, 3, 5, 10];

    public const int DefaultKeep = 3;

    /// <summary>Task V200-24 (A5): automatic backups are on by default, every 3 days.</summary>
    public const int DefaultDays = 3;

    public const string DefaultFolderName = "Automatic backups";

    /// <summary>The nearest offered interval for any stored value (a hand-edited prefs file cannot make an hourly backup).</summary>
    public static int NormaliseDays(int days) => DayChoices.Contains(days) ? days : 0;

    public static int NormaliseKeep(int keep) => KeepChoices.Contains(keep) ? keep : DefaultKeep;

    public static string DayLabel(int days) => days switch { <= 0 => "Off", 1 => "Every day", 7 => "Every week", _ => $"Every {days} days" };

    public static string KeepLabel(int keep) => $"Keep the last {keep}";

    /// <summary>Beside the library (inside the Tallgrass data folder), never inside it, so the library backup rules accept it.</summary>
    public static string DefaultFolder(string libraryRoot)
    {
        var full = Path.GetFullPath(libraryRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return Path.Combine(Path.GetDirectoryName(full) ?? full, DefaultFolderName);
    }

    /// <summary>The folder in use: the player's choice, else <see cref="DefaultFolder"/>.</summary>
    public static string FolderFor(AppPrefs prefs, string libraryRoot) =>
        string.IsNullOrWhiteSpace(prefs.AutoBackupFolder) ? DefaultFolder(libraryRoot) : prefs.AutoBackupFolder;

    /// <summary>Due when switched on and the last backup is at least <paramref name="days"/> calendar days back (local dates, so "every day" is once a day).</summary>
    public static bool IsDue(DateTimeOffset? last, int days, DateTimeOffset now) =>
        days > 0 && (last is null || now.ToLocalTime().Date - last.Value.ToLocalTime().Date >= TimeSpan.FromDays(days));

    /// <summary>When the newest finished backup in <paramref name="folder"/> was made, or null.</summary>
    public static DateTimeOffset? LastBackup(string folder) =>
        WholeLibraryBackup.List(folder).FirstOrDefault(i => i.Complete)?.Created;

    /// <summary>The line the Library care page and Settings show.</summary>
    public static string LastLine(string folder, DateTimeOffset now)
    {
        if (LastBackup(folder) is not { } last)
        {
            return "No automatic backup yet.";
        }

        var days = (now.ToLocalTime().Date - last.ToLocalTime().Date).Days;
        var when = days <= 0 ? "today" : days == 1 ? "yesterday" : $"{days} days ago";
        return $"Last automatic backup: {last.ToLocalTime():d MMM yyyy, HH:mm} ({when}).";
    }

    /// <summary>Deletes finished backups older than the newest <paramref name="keep"/>. Returns how many folders went. Unfinished backup folders,
    /// plain files and any folder that is not a "Tallgrass auto backup ..." folder directly inside <paramref name="folder"/> are never touched.</summary>
    public static int Prune(string folder, int keep)
    {
        keep = Math.Max(1, keep);
        var removed = 0;
        foreach (var info in WholeLibraryBackup.List(folder).Where(i => i.Complete).Skip(keep))
        {
            try
            {
                var dir = new DirectoryInfo(info.Folder);
                if (!string.Equals(Path.TrimEndingDirectorySeparator(dir.Parent?.FullName ?? ""), Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), StringComparison.OrdinalIgnoreCase)
                    || !dir.Name.StartsWith(WholeLibraryBackup.AutoFolderPrefix, StringComparison.Ordinal)
                    || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                dir.Delete(recursive: true);
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A backup that cannot be removed now is tried again next time.
            }
        }

        return removed;
    }

    /// <summary>Makes a backup when one is due, then prunes. Never throws for a refusal or an IO problem: the result says what happened.
    /// <paramref name="isGameRunning"/> true skips quietly (the save must not change while it is copied).</summary>
    public static ScheduledBackupResult RunIfDue(string libraryRoot, AppPrefs prefs, DateTimeOffset now, Func<bool>? isGameRunning = null, CancellationToken cancel = default)
    {
        var days = NormaliseDays(prefs.AutoBackupDays);
        if (days == 0)
        {
            return new(false, true, "Automatic backup is off.", 0);
        }

        var folder = FolderFor(prefs, libraryRoot);
        if (WholeLibraryBackup.Refusal(libraryRoot, folder) is { } why)
        {
            return new(false, false, why, 0);
        }

        if (!IsDue(LastBackup(folder), days, now))
        {
            return new(false, true, "No backup due yet.", 0);
        }

        if (isGameRunning?.Invoke() == true)
        {
            return new(false, true, "A game is running, so the automatic backup waits for next time.", 0);
        }

        var made = WholeLibraryBackup.Create(libraryRoot, folder, includeRoms: false, isGameRunning: isGameRunning, cancel: cancel, folderPrefix: WholeLibraryBackup.AutoFolderPrefix);
        if (!made.Ok)
        {
            return new(true, false, made.Message, 0);
        }

        var pruned = Prune(folder, NormaliseKeep(prefs.AutoBackupKeep));
        return new(true, true, made.Message, pruned);
    }
}
