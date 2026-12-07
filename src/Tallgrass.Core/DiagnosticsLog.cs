using System.Globalization;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Task V1-8: where diagnostics live. %AppData%\Tallgrass\logs, unless TALLGRASS_LOGS names another folder
/// (verification runs and tests use it so they never write into the real logs).</summary>
public static class LogPaths
{
    public static string DefaultFolder { get; } = AppDataRoot.ForThisRun("logs", Environment.GetEnvironmentVariable("TALLGRASS_LOGS"));
}

/// <summary>Task V1-8: one rotating text log per process kind ("app", "player"). Lines are
/// <c>2026-09-28T12:00:00.0000000Z [INFO] app: message</c>; when the file passes <c>maxBytes</c> it becomes
/// <c>name.1.log</c> (older ones shift up, only <c>keep</c> old files are kept). Logging must never take the app down,
/// so every failure inside is swallowed.</summary>
public sealed class DiagnosticsLog(string folder, string name, long maxBytes = 512 * 1024, int keep = 3)
{
    private readonly object _gate = new();

    public string Folder => folder;

    public string CurrentPath => Path.Combine(folder, name + ".log");

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : message + "\n" + ex);

    private void Write(string level, string message)
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(folder);
                RotateIfNeeded();
                var line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:O} [{level}] {name}: {message}\n");
                using var fs = new FileStream(CurrentPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                fs.Write(Encoding.UTF8.GetBytes(line));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A locked or read-only log folder must not crash the game or the library window.
        }
    }

    private void RotateIfNeeded()
    {
        var current = new FileInfo(CurrentPath);
        if (!current.Exists || current.Length < maxBytes)
        {
            return;
        }

        var oldest = Path.Combine(folder, $"{name}.{keep}.log");
        if (File.Exists(oldest))
        {
            File.Delete(oldest);
        }

        for (var i = keep - 1; i >= 1; i--)
        {
            var from = Path.Combine(folder, $"{name}.{i}.log");
            if (File.Exists(from))
            {
                File.Move(from, Path.Combine(folder, $"{name}.{i + 1}.log"), overwrite: true);
            }
        }

        File.Move(CurrentPath, Path.Combine(folder, $"{name}.1.log"), overwrite: true);
    }

    /// <summary>The last <paramref name="count"/> lines across every log in the folder (app and player, rotated files
    /// included), oldest first. Lines without a timestamp (stack traces) stay with the entry above them.</summary>
    public static IReadOnlyList<string> Tail(string folder, int count)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var entries = new List<(string Stamp, int File, int Index, string Line)>();
        var fileNo = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*.log").Order(StringComparer.Ordinal))
        {
            fileNo++;
            string[] lines;
            try
            {
                using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs, Encoding.UTF8);
                lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            }
            catch (IOException)
            {
                continue;
            }

            var stamp = "";
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length > 28 && lines[i][4] == '-' && lines[i][10] == 'T')
                {
                    stamp = lines[i][..28];
                }

                entries.Add((stamp, fileNo, i, lines[i].TrimEnd('\r')));
            }
        }

        return entries
            .OrderBy(e => e.Stamp, StringComparer.Ordinal).ThenBy(e => e.File).ThenBy(e => e.Index)
            .TakeLast(count)
            .Select(e => e.Line)
            .ToList();
    }
}
