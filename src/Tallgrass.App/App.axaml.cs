using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using System.Text.Json.Nodes;
using Tallgrass.Core;

namespace Tallgrass.App;

public class App : Application
{
    /// <summary>Task V1-15's schema v2 -&gt; v3 step: re-titles existing library entries the same way a fresh
    /// import now does. Shared with the `--migrate-now` verb so both paths behave identically.</summary>
    internal static readonly IReadOnlyDictionary<int, Func<JsonNode?, JsonNode?>> LibraryMigrations =
        new Dictionary<int, Func<JsonNode?, JsonNode?>> {
            [2] = LibraryImporter.MigrateEntryTitles,
            [3] = LibraryImporter.RetitleFromRomContent(LibraryPaths.DefaultRoot),
        };

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
        {
            CrashNet.Install(); // V200-2: a throw in a click handler shows a notice and keeps the window, not a closed app
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime frameDesktop && FrameCheck.Active)
        {
            // Task V115-QA6: the --frame-check verb owns the window; no migration, updater or gamepad.
            var frameWindow = new MainWindow();
            BackgroundLaunch.Apply(frameWindow);
            frameDesktop.MainWindow = frameWindow;
            FrameCheck.Start(frameWindow, frameDesktop);
        }
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime missingDesktop && LibraryPaths.MissingLibrary is { } missing)
        {
            // V200-19 F2: a moved library whose drive is unplugged is not a new install: no migration, no prefs, no empty library;
            // say where it is and wait for Retry or Choose folder (both restart Tallgrass on it).
            AppDiagnostics.Log.Warn($"library not opened at start-up ({missing.Kind}): {missing.Folder}");
            var notice = new MissingLibraryWindow(missing, LibraryPaths.AppHome);
            notice.Closed += (_, _) =>
            {
                if (notice.StartAgain)
                {
                    MainWindow.StartAgainAfterExit();
                }
            };
            BackgroundLaunch.Apply(notice);
            missingDesktop.MainWindow = notice;
        }
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var migration = MigrateLibrary();
            AppDiagnostics.Log.Info($"library migration: {migration.Outcome}{(migration.Error is null ? "" : " - " + migration.Error)}");
            // V200-13: the one composition root of the real app; the window and its views read everything from it.
            var services = AppServices.ForLibrary(LibraryPaths.DefaultRoot, migration, updater: StartUpdater(desktop));
            var window = new MainWindow(services, null);
            window.StartGamepad(new SdlGamepadSource());
            window.StartUiSounds(new SdlUiSounds());
            BackgroundLaunch.Apply(window);
            CrashNet.ArmTestThrow(window, Environment.GetEnvironmentVariable(CrashNet.TestThrowEnvVar), TimeSpan.FromSeconds(4));
            desktop.MainWindow = window;
            StartupTrace.Attach(window, desktop); // V200-4: only when TALLGRASS_STARTUP_TRACE is set
        }
        base.OnFrameworkInitializationCompleted();
    }

    // After an update the new version may want newer manifest layouts: back up, upgrade, or restore and carry on.
    private static MigrationResult MigrateLibrary()
    {
        try
        {
            return LibraryMigrator.Migrate(LibraryPaths.DefaultRoot, "migrate-" + VelopackUpdateSource.CurrentVersion, LibraryMigrations);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new MigrationResult(MigrationOutcome.RolledBack, null, ex.Message);
        }
    }

    // Check on launch and download in the background; the swap only happens on exit and never while a game runs.
    private static UpdateCoordinator StartUpdater(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var updater = new UpdateCoordinator(new VelopackUpdateSource(VelopackUpdateSource.DefaultFeed()), VelopackUpdateSource.IsPlayerRunning, VelopackUpdateSource.BackupLibrary);
        desktop.Exit += (_, _) => updater.ApplyOnExit();
        updater.Changed += () => AppDiagnostics.Log.Info($"update: {updater.State} {updater.Update?.Version} {updater.Error}".TrimEnd());
        _ = Task.Run(() => updater.CheckAndDownloadAsync());
        return updater;
    }
}
