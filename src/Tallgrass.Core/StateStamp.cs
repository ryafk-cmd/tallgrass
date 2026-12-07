using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>Task V200-24 (A1): which core a save state was made with, kept beside the state as <c>&lt;slot&gt;.stamp</c> (JSON), so a
/// later load can tell a state from an older core and keep a copy before trying it. <see cref="CoreId"/> is the pinned source
/// commit (12 hex) from core-pins.json, else the version the dll reports, else "unknown". The app version is recorded for the
/// reader only: it never makes a state old.</summary>
public sealed record StateStamp(int Format, string CoreFile, string CoreId, string AppVersion)
{
    public const int CurrentFormat = 1;
    public const string Extension = ".stamp";

    /// <summary>The stamp for states the running core makes: the pin's commit when core-pins.json lists <paramref name="coreFile"/>,
    /// else <paramref name="reportedVersion"/>, else "unknown".</summary>
    public static StateStamp ForCore(string coresFolder, string coreFile, string? reportedVersion, string appVersion)
    {
        var file = Path.GetFileName(coreFile);
        var pin = CorePins.Load(coresFolder).FirstOrDefault(p => string.Equals(p.File, file, StringComparison.OrdinalIgnoreCase));
        var id = pin is not null ? pin.Commit[..Math.Min(12, pin.Commit.Length)]
            : !string.IsNullOrWhiteSpace(reportedVersion) ? reportedVersion.Trim()
            : "unknown";
        return new StateStamp(CurrentFormat, file, id, appVersion);
    }

    /// <summary>True when a state with <paramref name="saved"/> must be treated as from an older version: no stamp (every state
    /// before V200-24), or another core file or core id than <paramref name="current"/>. The app version alone never counts.</summary>
    public static bool IsOlder(StateStamp? saved, StateStamp current) =>
        saved is null
        || !string.Equals(saved.CoreFile, current.CoreFile, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(saved.CoreId, current.CoreId, StringComparison.Ordinal);

    /// <summary>Review follow-up 3: true only when <paramref name="saved"/> can be shown to come from an older Tallgrass: no stamp, or an
    /// app version that reads as a lower number than <paramref name="current"/>'s. A newer, equal or unreadable version is "different".</summary>
    public static bool IsShownOlder(StateStamp? saved, StateStamp current) =>
        saved is null || (ParseVersion(saved.AppVersion) is { } s && ParseVersion(current.AppVersion) is { } c && s < c);

    public const string OlderBadge = "Older version";
    public const string DifferentBadge = "Different version";

    /// <summary>Task V200-24 (24b, S4): the stamp the Player would write for <paramref name="system"/>'s core, as far as the app can
    /// tell without loading it: the pin's commit for <see cref="SystemCores.CoreFileName"/> in the first cores\ folder found at
    /// <paramref name="startFolder"/> or above it (no reported version). Null when the core is not found or not pinned.</summary>
    public static StateStamp? ForSystem(string startFolder, GameSystem system, string appVersion)
    {
        if (SystemCores.CoreFileName(system) is not { } file)
        {
            return null;
        }

        for (var dir = new DirectoryInfo(startFolder); dir is not null; dir = dir.Parent)
        {
            var cores = Path.Combine(dir.FullName, "cores");
            if (File.Exists(Path.Combine(cores, file)))
            {
                return CorePins.Load(cores).FirstOrDefault(p => string.Equals(p.File, file, StringComparison.OrdinalIgnoreCase)) is { } pin
                    ? new StateStamp(CurrentFormat, file, pin.Commit[..Math.Min(12, pin.Commit.Length)], appVersion)
                    : null;
            }
        }

        return null;
    }

    /// <summary>Task V200-24 (24b, S4): the Game page badge for a state: <see cref="OlderBadge"/>, <see cref="DifferentBadge"/> when it
    /// cannot be shown to be older, or null. Without a <paramref name="current"/> stamp (an unpinned core) only a missing stamp counts.</summary>
    public static string? BadgeFor(StateStamp? saved, StateStamp? current) =>
        saved is null ? OlderBadge
        : current is null || !IsOlder(saved, current) ? null
        : IsShownOlder(saved, current) ? OlderBadge
        : DifferentBadge;

    private static Version? ParseVersion(string? text)
    {
        var core = (text ?? "").Split('-', '+')[0].Trim();
        return Version.TryParse(core, out var v) ? v : null;
    }

    public static string PathFor(string folder, int slot) => Path.Combine(folder, SaveStateManager.SlotName(slot) + Extension);

    /// <summary>The stamp beside a slot's state, or null when it is missing, unreadable or broken.</summary>
    public static StateStamp? Read(string folder, int slot) => ReadFile(PathFor(folder, slot));

    internal static StateStamp? ReadFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var stamp = JsonSerializer.Deserialize<StateStamp>(File.ReadAllText(path));
            return stamp is { Format: > 0, CoreFile.Length: > 0, CoreId.Length: > 0 } && stamp.AppVersion is not null ? stamp : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    internal void WriteFile(string path) => AtomicFile.WriteAllText(path, JsonSerializer.Serialize(this));
}
