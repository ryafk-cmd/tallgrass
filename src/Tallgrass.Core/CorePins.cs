using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>One libretro core's pin from core-pins.json: the source commit and build the dll in cores\ came from.</summary>
public sealed record CorePin(string Name, string File, string Repo, string Commit, string Version, string Sha256, string Built, string How);

/// <summary>Task V200-22: reads core-pins.json (tools\core-pins.json in the repo, copied to cores\ by build-release.ps1) so the
/// diagnostics text can say which source commit each of the six cores was built from. Tolerant: a missing or broken file, or
/// a broken entry, just means no pin for that core. No hash check (the diagnostics text must stay cheap).</summary>
public static class CorePins
{
    public const string FileName = "core-pins.json";

    /// <summary>The six cores Tallgrass ships, in the order the diagnostics text lists them. The DS row is the core
    /// <see cref="SystemCores.DsCoreFileName"/> picks (V200-27): "melonDS" (legacy) or "melonDS DS".</summary>
    public static IReadOnlyList<(string Label, string File)> Shipped =>
    [
        ("mGBA", "mgba_libretro.dll"),
        SystemCores.IsLegacyDsCore(SystemCores.DsCoreFileName()) ? ("melonDS", SystemCores.MelonDsFileName) : ("melonDS DS", SystemCores.MelonDsDsFileName),
        ("Azahar", "azahar_libretro.dll"),
        ("gpSP", "gpsp_libretro.dll"),
        ("SameBoy", "sameboy_libretro.dll"),
        ("Gambatte", "gambatte_libretro.dll"),
    ];

    /// <summary>cores\core-pins.json when present (installed app); otherwise, in a dev checkout where cores\ sits at the repo
    /// root, the repo's tools\core-pins.json. Null when neither exists.</summary>
    public static string? FindFile(string coresFolder)
    {
        var installed = Path.Combine(coresFolder, FileName);
        if (File.Exists(installed))
        {
            return installed;
        }

        var parent = Path.GetDirectoryName(Path.GetFullPath(coresFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var dev = parent is null ? null : Path.Combine(parent, "tools", FileName);
        return dev is not null && File.Exists(dev) ? dev : null;
    }

    /// <summary>The pins for the dlls in this folder; empty when there is no readable pins file.</summary>
    public static IReadOnlyList<CorePin> Load(string coresFolder)
    {
        var path = FindFile(coresFolder);
        if (path is null)
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("cores", out var cores) || cores.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var pins = new List<CorePin>();
            foreach (var entry in cores.EnumerateArray())
            {
                var file = Text(entry, "file");
                var commit = Text(entry, "commit");
                if (file.Length > 0 && commit.Length > 0)
                {
                    pins.Add(new(Text(entry, "name"), file, Text(entry, "repo"), commit, Text(entry, "version"), Text(entry, "sha256"), Text(entry, "built"), Text(entry, "how")));
                }
            }

            return pins;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>"mGBA 0.11-212-7a12d6d, commit 7a12d6d4b9ac, built 2026-09-24". <paramref name="reported"/> is what the dll
    /// itself says (CoreInfo.Describe); without it the pin's own name and version stand in.</summary>
    public static string Line(CorePin pin, string? reported)
    {
        var what = string.IsNullOrWhiteSpace(reported) ? $"{pin.Name} {pin.Version}".Trim() : reported;
        return $"{what}, commit {pin.Commit[..Math.Min(12, pin.Commit.Length)]}, built {(pin.Built.Length > 0 ? pin.Built : "unknown")}";
    }

    /// <summary>One diagnostics fact per shipped core ("Core (gpSP)" and its line), each dll found by walking up from
    /// <paramref name="startFolder"/> to a cores folder that holds it (installed: next to the app; dev: the repo's cores).</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Facts(string startFolder)
    {
        var pinsByFolder = new Dictionary<string, IReadOnlyList<CorePin>>(StringComparer.OrdinalIgnoreCase);
        var facts = new List<KeyValuePair<string, string>>();
        foreach (var (label, file) in Shipped)
        {
            facts.Add(new($"Core ({label})", Describe(startFolder, file, pinsByFolder)));
        }

        return facts;
    }

    private static string Describe(string startFolder, string fileName, Dictionary<string, IReadOnlyList<CorePin>> pinsByFolder)
    {
        string? path = null;
        for (var dir = new DirectoryInfo(startFolder); dir is not null && path is null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "cores", fileName);
            path = File.Exists(candidate) ? candidate : null;
        }

        if (path is null)
        {
            return $"not found (expected cores\\{fileName} next to the app)";
        }

        var folder = Path.GetDirectoryName(path)!;
        if (!pinsByFolder.TryGetValue(folder, out var pins))
        {
            pins = Load(folder);
            pinsByFolder[folder] = pins;
        }

        // The core reports its own name and version; the DLL's file properties carry none.
        var reported = CoreInfo.Describe(path);
        var pin = pins.FirstOrDefault(p => string.Equals(p.File, fileName, StringComparison.OrdinalIgnoreCase));
        return pin is not null ? Line(pin, reported) : $"{reported ?? "version unknown"} ({fileName}, {new FileInfo(path).Length} bytes)";
    }

    private static string Text(JsonElement entry, string name) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
