namespace Tallgrass.Core;

/// <summary>Where the managed library lives by default (per-user app data folder).</summary>
public static class LibraryPaths
{
    private static readonly string? EnvLibrary = Environment.GetEnvironmentVariable("TALLGRASS_LIBRARY") is { Length: > 0 } env ? env : null;

    /// <summary>V200-19 LF C3: a scratch folder that stands in for both %AppData%\Tallgrass (the pointer file) and the user profile,
    /// so a real-window check can show the missing-library window without reading or writing the person's real data.</summary>
    public const string TestAppHomeVariable = "TALLGRASS_TEST_APP_HOME";

    private static readonly string? TestHome = TestAppHome(
        Environment.GetEnvironmentVariable(TempScratch.InstanceVariable), Environment.GetEnvironmentVariable(TestAppHomeVariable));

    private static readonly string UserProfile = TestHome ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The test app home when <paramref name="testHome"/> is a full path AND <paramref name="instance"/>
    /// (TALLGRASS_INSTANCE) is set, else null: a bare launch (Ryan's own) never honours it.</summary>
    public static string? TestAppHome(string? instance, string? testHome) =>
        !string.IsNullOrWhiteSpace(instance) && !string.IsNullOrWhiteSpace(testHome) && Path.IsPathFullyQualified(testHome) ? testHome : null;

    /// <summary>Task V200-15: the app's own data folder (%AppData%\Tallgrass, or data\ of a portable install), where the moved
    /// library's pointer file lives; <see cref="TestAppHomeVariable"/> under TALLGRASS_INSTANCE.</summary>
    public static string AppHome { get; } = TestHome ?? Path.GetDirectoryName(AppDataRoot.ForThisRun(LibraryLocation.LibraryFolderName)) ?? ".";

    /// <summary>Task V200-15: why this run's library cannot be moved from Settings (portable, or set by TALLGRASS_LIBRARY), or null.</summary>
    public static string? NotMovableReason { get; } = EnvLibrary is not null ? "This run's library is set by TALLGRASS_LIBRARY, so it stays where it is."
        : AppDataRoot.IsPortable ? "This copy of Tallgrass is portable: its library stays in its data folder beside the app." : null;

    /// <summary>TALLGRASS_LIBRARY when set (verification runs and tests use it so they never touch the real library); else data\Library
    /// beside a portable install (see <see cref="AppDataRoot"/>); else the moved library (V200-15 pointer file), the existing
    /// %AppData%\Tallgrass\Library, or for a new install %USERPROFILE%\Tallgrass\Library (<see cref="LibraryLocation"/>).</summary>
    public static string HomeRoot { get; } = EnvLibrary
        ?? (AppDataRoot.IsPortable ? AppDataRoot.ForThisRun(LibraryLocation.LibraryFolderName) : LibraryLocation.Resolve(AppHome, UserProfile, Directory.Exists));

    /// <summary>V200-19 F2: the moved library when it cannot be opened at start-up (drive unplugged, folder holds no library, pointer
    /// unreadable), else null. Never set when TALLGRASS_LIBRARY or a portable install picks the library. G1: each folder check gives up
    /// after <see cref="LibraryLocation.StartCheckLimit"/>, so a network path whose server is down cannot hold up the start.</summary>
    public static MissingLibraryInfo? MissingLibrary { get; } = EnvLibrary is not null || AppDataRoot.IsPortable
        ? null
        : LibraryLocation.MissingMoved(AppHome, LibraryLocation.Bounded(Directory.Exists, LibraryLocation.StartCheckLimit),
            LibraryLocation.Bounded(LibraryLocation.IsLibrary, LibraryLocation.StartCheckLimit));

    /// <summary>Task V114-7: the profiles of this install (the default profile is <see cref="HomeRoot"/>, exactly today's library), or
    /// null when TALLGRASS_LIBRARY is set, so verification runs and tests never read or follow a real profile. V200-15: their root
    /// does not follow a moved library; V200-19 G1: it stays wherever profiles were first written (<see cref="LibraryLocation.ProfilesRoot"/> says why).</summary>
    public static ProfileStore? Profiles { get; } = EnvLibrary is not null
        ? null
        : new ProfileStore(AppDataRoot.IsPortable ? Path.GetDirectoryName(HomeRoot) ?? HomeRoot
            : LibraryLocation.ProfilesRoot(AppHome, UserProfile, Directory.Exists, File.Exists), HomeRoot);

    /// <summary>The library this run uses: the active profile's, fixed for the whole run (a profile switch takes effect after a restart,
    /// so the app, the Player and the Vault all agree). With one profile this is <see cref="HomeRoot"/>, as before profiles existed.</summary>
    public static string DefaultRoot { get; } = Profiles?.ActiveLibraryRoot ?? HomeRoot;

    /// <summary>The library a game file belongs to: the nearest folder at or above the game's own folder that holds
    /// library.json (the importer shelves games in per-system subfolders such as Nintendo3DS\), else the game's own
    /// folder (a game played from outside any library). Library-wide files (controllers.json, player-settings.json)
    /// live there. Task V13-6.</summary>
    public static string RootFor(string romPath)
    {
        var own = Path.GetDirectoryName(Path.GetFullPath(romPath)) ?? ".";
        for (var dir = own; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (File.Exists(Path.Combine(dir, "library.json")))
            {
                return dir;
            }
        }

        return own;
    }
}
