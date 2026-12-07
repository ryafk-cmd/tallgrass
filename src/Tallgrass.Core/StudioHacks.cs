using System.Text;
using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>Task V114-8: one finished Hack Studio hack whose patch file is present and unchanged.</summary>
public sealed record StudioHack(HackRecord Record, string PatchPath);

/// <summary>What <see cref="StudioHacks.Load"/> found: the usable hacks and, for a person to read, why any record was dropped.</summary>
public sealed record StudioHackSet(IReadOnlyList<StudioHack> Hacks, IReadOnlyList<string> Dropped)
{
    public static StudioHackSet None { get; } = new([], []);

    public IReadOnlyList<HackRecord> Records => Hacks.Select(h => h.Record).ToList();
}

/// <summary>Task V114-8 (knowledge/library-care.md (e)): hacks the Hack Studio finished show up in the app on their own. The
/// Studio leaves a folder (<c>test-games/rom-hacks/studio</c>) with <c>studio-hacks.json</c>, an array in the hacks.json record
/// shape plus <c>finishedAt</c> and <c>targetSha1</c>, and one patch per record named <c>&lt;id&gt;-&lt;version&gt;.&lt;patchFormat&gt;</c>.
/// A record counts only if its patch is there and its SHA-1 is the one the record names; the ROM itself is never copied into
/// a library by this class. Offline, nothing downloaded; a normal install has no such folder and sees nothing.</summary>
public static class StudioHacks
{
    public const string ManifestName = "studio-hacks.json";
    public const string ProvenanceName = "Hack Studio";

    /// <summary>The Studio folder beside a development checkout (a <c>test-games/rom-hacks/studio</c> folder in the install
    /// folder or one of its parents), or null: an installed copy for a normal user has none.</summary>
    public static string? DefaultFolder()
    {
        try
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "test-games", "rom-hacks", "studio");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // no folder is the safe answer
        }

        return null;
    }

    /// <summary>The usable Studio hacks in <paramref name="folder"/> (null, a missing folder or a missing/broken manifest give none).</summary>
    public static StudioHackSet Load(string? folder)
    {
        var manifest = folder is null ? null : Path.Combine(folder, ManifestName);
        if (manifest is null || !File.Exists(manifest))
        {
            return StudioHackSet.None;
        }

        HackCatalogue parsed;
        try
        {
            parsed = HackCatalogue.Parse(File.ReadAllText(manifest, Encoding.UTF8));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or FormatException)
        {
            return new StudioHackSet([], [$"{ManifestName} could not be read ({ex.Message})."]);
        }

        var hacks = new List<StudioHack>();
        var dropped = new List<string>();
        foreach (var r in parsed.Records.OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase))
        {
            var label = r.DisplayTitle;
            if (r.TargetSha1 is not { Length: 40 })
            {
                dropped.Add($"{label}: the record names no checksum for the finished game.");
                continue;
            }

            var fileName = (r.UsableVersion is { } v ? $"{r.Id}-{v}" : r.Id) + "." + r.PatchFormat.TrimStart('.');
            if (Path.GetFileName(fileName) != fileName || fileName.Contains(".."))
            {
                dropped.Add($"{label}: the patch file name is not allowed.");
                continue;
            }

            var patchPath = Path.Combine(folder!, fileName);
            byte[] bytes;
            try
            {
                if (!File.Exists(patchPath))
                {
                    dropped.Add($"{label}: the patch file {fileName} is missing.");
                    continue;
                }

                bytes = File.ReadAllBytes(patchPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                dropped.Add($"{label}: the patch file {fileName} could not be read ({ex.Message}).");
                continue;
            }

            if (!string.Equals(RomHashes.Sha1Hex(bytes), r.PatchSha1, StringComparison.OrdinalIgnoreCase))
            {
                dropped.Add($"{label}: the patch file {fileName} is not the one the record describes (checksum differs).");
                continue;
            }

            hacks.Add(new StudioHack(r with { Author = r.Author ?? "Ryan (Hack Studio)", Provenance = ProvenanceName }, patchPath));
        }

        return new StudioHackSet(hacks, dropped);
    }

    /// <summary>Patches one Studio hack onto its base game from the library. The base is checked by checksum like any patch,
    /// and the finished game must match the record's <c>targetSha1</c> or nothing is added.</summary>
    public static HackPatchResult Add(
        string libraryRoot,
        StudioHack hack,
        HackCatalogue? catalogue = null,
        Func<string, IReadOnlyList<LibraryEntry>, LibraryEntry?>? chooseBase = null) =>
        HackPatching.Apply(libraryRoot, hack.PatchPath, chooseBase,
            (catalogue ?? HackCatalogue.ForLibrary(libraryRoot)).With([hack.Record]), hack.Record.TargetSha1);
}
