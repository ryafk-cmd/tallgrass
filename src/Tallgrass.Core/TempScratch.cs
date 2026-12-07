namespace Tallgrass.Core;

/// <summary>V200 S0 (plans/V200-tracks.md section 4 step 7): every %TEMP% scratch folder of Core and the Player is named here, keyed by
/// <c>TALLGRASS_INSTANCE</c>, so a track run in a worktree beside Ryan's checkout never shares, nor deletes, another run's folder.
/// <see cref="ForRun(string, int?)"/> is one process's own folder (the only one that process deletes);
/// <see cref="Shared(string)"/> is kept across runs of one instance (the play scratch, where melonDS leaves a DS save for the next
/// session) and is never deleted by a run.</summary>
public static class TempScratch
{
    public const string InstanceVariable = "TALLGRASS_INSTANCE";

    /// <summary>The instance part of a folder name when none is set.</summary>
    public const string MainInstance = "main";

    /// <summary><c>TALLGRASS_INSTANCE</c> of this process as a folder-safe ASCII key (see <see cref="InstanceKey(string?)"/>), or null when unset.</summary>
    public static string? Instance() => InstanceKey(Environment.GetEnvironmentVariable(InstanceVariable));

    /// <summary>The raw setting made safe for a folder name: trimmed, every character but ASCII letters, digits, '-' and '_' replaced by
    /// '_' (LinkScratch needs a plain-ASCII path, gpSP takes it as an ANSI string). Null or blank gives null.</summary>
    public static string? InstanceKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return new string(raw.Trim().Select(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_' ? c : '_').ToArray());
    }

    /// <summary><c>tallgrass-&lt;kind&gt;-&lt;instance or main&gt;-&lt;pid&gt;</c>.</summary>
    public static string RunName(string kind, string? instance, int processId) => $"tallgrass-{kind}-{instance ?? MainInstance}-{processId}";

    /// <summary><c>tallgrass-&lt;kind&gt;</c> when no instance is set (as before S0), else <c>tallgrass-&lt;kind&gt;-&lt;instance&gt;</c>.</summary>
    public static string SharedName(string kind, string? instance) => instance is null ? $"tallgrass-{kind}" : $"tallgrass-{kind}-{instance}";

    /// <summary>This run's own scratch folder under %TEMP% (not created). <paramref name="processId"/> names another process's folder
    /// (the App cleaning up after a Player it started and killed); default this process.</summary>
    public static string ForRun(string kind, int? processId = null) =>
        Path.Combine(Path.GetTempPath(), RunName(kind, Instance(), processId ?? Environment.ProcessId));

    /// <summary>The scratch folder this instance keeps across runs under %TEMP% (not created; never deleted by a run).</summary>
    public static string Shared(string kind) => Path.Combine(Path.GetTempPath(), SharedName(kind, Instance()));
}
