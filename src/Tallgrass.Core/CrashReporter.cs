using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Task V1-8: turns an unhandled exception into a crash file (<c>crash-yyyyMMdd-HHmmss-&lt;process&gt;.txt</c> in the
/// log folder) so a crash always leaves something for Ryan to paste to the Manager. Keeps the newest 10.</summary>
public static class CrashReporter
{
    private const int KeepCrashFiles = 10;

    /// <summary>Writes the crash file and returns its path (null if even that failed: a crash handler must not throw).</summary>
    public static string? Write(string folder, string process, Exception ex, string version)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var now = DateTime.UtcNow;
            var path = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"crash-{now:yyyyMMdd-HHmmss}-{process}.txt"));
            var text = new StringBuilder()
                .AppendLine(CultureInfo.InvariantCulture, $"Tallgrass {process} crashed at {now:O} (UTC)")
                .AppendLine(CultureInfo.InvariantCulture, $"Version: {version}")
                .AppendLine(CultureInfo.InvariantCulture, $"OS: {RuntimeInformation.OSDescription}")
                .AppendLine(CultureInfo.InvariantCulture, $".NET: {RuntimeInformation.FrameworkDescription}")
                .AppendLine()
                .AppendLine(ex.ToString())
                .ToString();
            File.WriteAllText(path, text);
            Prune(folder);
            return path;
        }
        catch (Exception inner) when (inner is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static readonly object CaughtGate = new();
    private static readonly HashSet<string> caughtWhere = [];
    private static (string Folder, string Process, string Version, DiagnosticsLog Log)? installed;

    /// <summary>Task OPS-9: for code a native thread calls into (an SDL audio callback, a libretro callback). An exception
    /// that escapes such a frame ends the process through the runtime's fail-fast path: no UnhandledException event, no crash
    /// file, only the Windows "Application Error" box. Callers catch everything and report it here instead: the first
    /// exception per <paramref name="where"/> writes a crash file and a log line (later ones only a log line), and the
    /// process keeps going. Returns the crash file path, or null when none was written.</summary>
    public static string? Caught(string where, Exception ex)
    {
        (string Folder, string Process, string Version, DiagnosticsLog Log)? target;
        bool first;
        lock (CaughtGate)
        {
            target = installed;
            first = caughtWhere.Add(where);
        }

        if (target is null)
        {
            return null;
        }

        var (folder, process, version, log) = target.Value;
        var path = first ? Write(folder, process, new InvalidOperationException("exception in native callback: " + where, ex), version) : null;
        if (first)
        {
            log.Error($"exception in native callback {where}, crash file {path ?? "could not be written"}", ex);
        }

        return path;
    }

    /// <summary>The newest crash file in the folder, or null.</summary>
    public static string? Latest(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "crash-*.txt").Order(StringComparer.Ordinal).LastOrDefault()
            : null;

    private static void Prune(string folder)
    {
        foreach (var old in Directory.EnumerateFiles(folder, "crash-*.txt").Order(StringComparer.Ordinal).SkipLast(KeepCrashFiles))
        {
            File.Delete(old);
        }
    }

    /// <summary>Hooks the process-wide handlers: an unhandled exception writes a crash file and a log line; an
    /// unobserved task exception is logged and marked observed (it would otherwise be silent).</summary>
    public static void Install(string folder, string process, string version, DiagnosticsLog log)
    {
        lock (CaughtGate)
        {
            installed = (folder, process, version, log);
            caughtWhere.Clear();
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString());
            var path = Write(folder, process, ex, version);
            log.Error("unhandled exception, crash file " + (path ?? "could not be written"), ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Error("unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }
}
