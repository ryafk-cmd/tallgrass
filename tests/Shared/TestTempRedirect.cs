using System.Runtime.CompilerServices;

namespace Tallgrass.TestSupport;

// OPS-17: tests create thousands of Directory.CreateTempSubdirectory folders and almost none delete them (48,313 in
// %TEMP% on 16 Oct 2026). Each test process points TMP/TEMP at artifacts/test-tmp/<run> and wipes that folder when it
// exits; folders left by a killed run (owner process gone, or older than 3 hours) are swept at the next start. Linked into both test projects.
internal static class TestTempRedirect
{
    static string? _dir;

    [ModuleInitializer]
    internal static void Init()
    {
        try
        {
            var root = FindRepoRoot();
            if (root is null || _dir is not null) return;
            var parent = Path.Combine(root, "artifacts", "test-tmp");
            Directory.CreateDirectory(parent);
            Sweep(parent);
            _dir = Path.Combine(parent, $"{Environment.ProcessId}-{Guid.NewGuid():N}"[..24]);
            Directory.CreateDirectory(_dir);
            Environment.SetEnvironmentVariable("TMP", _dir);
            Environment.SetEnvironmentVariable("TEMP", _dir);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => TryDelete(_dir);
        }
        catch
        {
            // Never fail a test run over temp hygiene.
        }
    }

    static string? FindRepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Tallgrass.sln")))
            {
                var resolved = d.ResolveLinkTarget(returnFinalTarget: true);
                return resolved?.FullName ?? d.FullName;
            }
        }
        return null;
    }

    static void Sweep(string parent)
    {
        foreach (var old in Directory.EnumerateDirectories(parent))
            if (OwnerGone(old) || DateTime.UtcNow - Directory.GetLastWriteTimeUtc(old) > TimeSpan.FromHours(3)) TryDelete(old);
    }

    // The folder name starts with its test process id; vstest can kill the host before ProcessExit runs.
    static bool OwnerGone(string dir)
    {
        var name = Path.GetFileName(dir);
        var dash = name.IndexOf('-');
        if (dash < 1 || !int.TryParse(name.AsSpan(0, dash), out var pid)) return false;
        try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.HasExited; }
        catch (ArgumentException) { return true; }
    }

    static void TryDelete(string path)
    {
        try { Directory.Delete(path, true); }
        catch
        {
            // A file still open in a child process: the next start's sweep removes it.
        }
    }
}
