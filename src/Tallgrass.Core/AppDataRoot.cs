namespace Tallgrass.Core;

/// <summary>Task V114-5: where Tallgrass keeps its own data (library, logs, randomizer files, 3DS scratch). Normally the per-user
/// app data folder; with a <c>tallgrass.portable</c> marker file beside the install (the folder that holds Velopack's Update.exe,
/// or the folder holding the exe when there is no Update.exe) everything lives in <c>data\</c> next to it instead, so a USB stick
/// carries the whole thing. The marker sits beside Update.exe, not beside the exe, because an update replaces <c>current\</c>
/// and would delete it (knowledge/library-care.md (c)). The user-profile folder is only asked for when portable mode is off,
/// so a portable run never even creates %AppData%\Tallgrass.</summary>
public static class AppDataRoot
{
    public const string MarkerName = "tallgrass.portable";

    public const string UpdateExeName = "Update.exe";

    public const string PortableDataFolder = "data";

    /// <summary>The folder the marker belongs to, or null when there is no marker. A pure function of the files it is told exist.</summary>
    public static string? PortableHome(string baseDir, Func<string, bool> fileExists)
    {
        var dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDir));
        var parent = Path.GetDirectoryName(dir);
        var home = parent is not null && fileExists(Path.Combine(parent, UpdateExeName)) ? parent : dir;
        return fileExists(Path.Combine(home, MarkerName)) ? home : null;
    }

    /// <summary>The folder for <paramref name="kind"/> ("Library", "logs", "Randomizer", "play"): the env override when set, else
    /// <c>data\kind</c> in portable mode, else <c>&lt;userFolder&gt;\Tallgrass\kind</c>. <paramref name="userFolder"/> is called only
    /// in the last case.</summary>
    public static string Resolve(string kind, string? envOverride, string baseDir, Func<string, bool> fileExists, Func<string> userFolder)
    {
        if (!string.IsNullOrEmpty(envOverride))
        {
            return envOverride;
        }

        return PortableHome(baseDir, fileExists) is { } home
            ? Path.Combine(home, PortableDataFolder, kind)
            : Path.Combine(userFolder(), "Tallgrass", kind);
    }

    /// <summary>True when this running build is portable (marker found beside the install).</summary>
    public static bool IsPortable => PortableDataPath is not null;

    /// <summary>The <c>data</c> folder of this running build when it is portable, else null (shown on the Library care page).</summary>
    public static string? PortableDataPath { get; } =
        PortableHome(AppContext.BaseDirectory, File.Exists) is { } home ? Path.Combine(home, PortableDataFolder) : null;

    /// <summary>The real thing: env override, portable marker beside this build, else %AppData% (or %LocalAppData% when
    /// <paramref name="local"/>, for scratch that nothing should sync).</summary>
    public static string ForThisRun(string kind, string? envOverride = null, bool local = false) =>
        Resolve(kind, envOverride, AppContext.BaseDirectory, File.Exists,
            () => Environment.GetFolderPath(local ? Environment.SpecialFolder.LocalApplicationData : Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolderOption.Create));
}
