using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Task V1-8: the text behind Settings -> "Copy diagnostics". Plain text Ryan pastes to the Manager: versions,
/// OS, update and migration results, the newest crash file and the last 200 log lines.</summary>
public static class DiagnosticsReport
{
    public const int LogLines = 200;

    /// <param name="facts">Label/value pairs the caller knows (app version, core, library path, update state ...).</param>
    public static string Build(string logFolder, IReadOnlyList<KeyValuePair<string, string>> facts, DateTimeOffset now)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Tallgrass diagnostics");
        sb.AppendLine("Generated: " + now.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        foreach (var (label, value) in facts)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{label}: {value}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine(CultureInfo.InvariantCulture, $".NET: {RuntimeInformation.FrameworkDescription}");

        var crash = CrashReporter.Latest(logFolder);
        sb.AppendLine();
        if (crash is null)
        {
            sb.AppendLine("Latest crash: none");
        }
        else
        {
            sb.AppendLine("Latest crash: " + Path.GetFileName(crash));
            try
            {
                foreach (var line in File.ReadLines(crash).Take(40))
                {
                    sb.AppendLine("  " + line);
                }
            }
            catch (IOException)
            {
                sb.AppendLine("  (could not read the crash file)");
            }
        }

        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Last {LogLines} log lines:");
        foreach (var line in DiagnosticsLog.Tail(logFolder, LogLines))
        {
            sb.AppendLine(line);
        }

        return sb.ToString();
    }

    /// <summary>One plain sentence for the library window about how the start-up library upgrade went, or null when
    /// there is nothing worth saying (up to date). NewerThanSupported is the rolled-back-app case: the manifests were
    /// written by a newer Tallgrass, so this one leaves the library alone.</summary>
    public static string? DescribeMigration(MigrationResult? result) => result?.Outcome switch
    {
        MigrationOutcome.Migrated => "Your library was upgraded for this version. A backup was kept.",
        MigrationOutcome.RolledBack => "Your library could not be upgraded, so it was left exactly as it was (" + result.Error + "). Use Copy diagnostics and send it to support.",
        MigrationOutcome.Unreadable => "Your game list file is damaged, so it was set aside and Tallgrass started with an empty library. Nothing was deleted. " + result.Error,
        MigrationOutcome.NewerThanSupported => "Your library was saved by a newer version of Tallgrass, so this older version will not change it. Install the latest version to keep playing.",
        _ => null,
    };
}
