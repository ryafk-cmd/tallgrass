using System.Diagnostics;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V1-8: the App's log, crash handler and the facts behind "Copy diagnostics".</summary>
internal static class AppDiagnostics
{
    public static DiagnosticsLog Log { get; } = new(LogPaths.DefaultFolder, "app");

    /// <summary>Hooks the crash handler and writes the start-up line. Called first thing in Main.</summary>
    public static void Start(string[] args)
    {
        CrashReporter.Install(LogPaths.DefaultFolder, "app", VelopackUpdateSource.CurrentVersion, Log);
        Log.Info($"start version={VelopackUpdateSource.CurrentVersion} args={string.Join(' ', args)}");
    }

    /// <summary>What the diagnostics text says about this install, beyond the OS and .NET lines the report adds itself.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Facts(string libraryRoot, MigrationResult? migration, UpdateCoordinator? updater)
    {
        var facts = new List<KeyValuePair<string, string>>
        {
            new("App version", VelopackUpdateSource.CurrentVersion),
        };
        // V200-22: all six cores, each with the source commit it was built from (CorePins; installed: cores\ next to the app,
        // dev checkout: walks up to the repo's cores folder and reads tools\core-pins.json).
        facts.AddRange(CorePins.Facts(AppContext.BaseDirectory));
        facts.AddRange(
        [
            new("Library", libraryRoot),
            new("Library migration", migration is null ? "not run" : $"{migration.Outcome}{(migration.Error is null ? "" : " - " + migration.Error)}"),
        ]);
        if (updater is not null)
        {
            facts.Add(new("Update", $"{updater.State}{(updater.Update is null ? "" : " " + updater.Update.Version)}{(updater.Error is null ? "" : " - " + updater.Error)}"));
        }

        return facts;
    }
}
