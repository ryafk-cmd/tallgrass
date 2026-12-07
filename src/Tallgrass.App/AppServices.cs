using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-13 step 1.1: the composition root. The app builds one in <see cref="App"/> (real updater and migration result) and
/// hands it to the window; the test overloads of <see cref="MainWindow"/> build one with <see cref="ForLibrary"/>. The window and
/// every view it builds read the library root, the prefs store, the log and the updater from here, not from statics.</summary>
internal sealed class AppServices
{
    private AppServices(string libraryRoot, string logFolder, MigrationResult? migration, UpdateCoordinator? updater)
    {
        LibraryRoot = libraryRoot;
        LogFolder = logFolder;
        Migration = migration;
        Updater = updater;
        Prefs = new PrefsService(new AppPrefsStore(libraryRoot));
    }

    /// <summary>The library folder (library.json, app-prefs.json, the games).</summary>
    public string LibraryRoot { get; }

    /// <summary>Where the app log, crash files and the last-session file live.</summary>
    public string LogFolder { get; }

    /// <summary>The one app-prefs.json reader and writer for this library (cached reads, one Update path).</summary>
    public PrefsService Prefs { get; }

    /// <summary>The app log (the same instance the crash net writes to).</summary>
    public DiagnosticsLog Log { get; } = AppDiagnostics.Log;

    /// <summary>The start-up library upgrade result; null when nothing ran (tests, frame check).</summary>
    public MigrationResult? Migration { get; }

    /// <summary>The updater; null in tests and in the frame check.</summary>
    public UpdateCoordinator? Updater { get; }

    /// <summary>Services for one library folder. A null log folder means the app's own (<see cref="LogPaths.DefaultFolder"/>).</summary>
    public static AppServices ForLibrary(string libraryRoot, MigrationResult? migration = null, string? logFolder = null, UpdateCoordinator? updater = null) =>
        new(libraryRoot, logFolder ?? LogPaths.DefaultFolder, migration, updater);
}
