using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tallgrass.Core;

/// <summary>The base game a hack patch was made for, as RH-1's hacks.json records it (No-Intro style name, CRC32, SHA-1).</summary>
public sealed record HackBase(string Name, string Crc32, string Sha1)
{
    public uint Crc => uint.Parse(Crc32, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    /// <summary>"Pokemon - Crystal Version (USA, Europe) (Rev 1)" becomes "Pokémon Crystal (Rev 1)".</summary>
    public string FriendlyName => HackCatalogue.FriendlyGameName(Name);
}

/// <summary>Task V12-2: one known hack patch, identified by its exact SHA-1, and the base game it needs.</summary>
public sealed record HackRecord(
    string Id,
    string Name,
    string? Version,
    string? Author,
    string? System,
    string PatchFormat,
    string PatchSha1,
    HackBase BaseGame,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyList<string>? SavesFrom = null,
    string? FinishedAt = null,
    string? TargetSha1 = null,
    string? Provenance = null)
{
    /// <summary>The version if the readme gave a usable one ("unknown (as supplied)" and blanks give null).</summary>
    public string? UsableVersion => HackCatalogue.Usable(Version);

    /// <summary>"Pokémon Ambrosia 2.9.0": the name with its accent, then the version when it is known.</summary>
    public string DisplayTitle => UsableVersion is { } v ? LibraryTitles.ForHack(Name) + " " + v : LibraryTitles.ForHack(Name);

    /// <summary>The author as a person or group: "Skeli (named in readme)" is "Skeli"; "not stated ..." is null.</summary>
    public string? DisplayAuthor => HackCatalogue.CleanAuthor(Author);

    /// <summary>What the catalogue says the hack is like ("QoL", "complete", "Gen 8 Pokemon"); never null.</summary>
    public IReadOnlyList<string> TagList => Tags ?? [];

    /// <summary>Task V12-5: earlier versions whose saves the author says work on this one (hacks.json "savesFrom"); empty when
    /// the readme says nothing, which means "not known", not "no".</summary>
    public IReadOnlyList<string> SavesFromList => SavesFrom ?? [];
}

/// <summary>Task V12-2: what the app knows about the hack patches it has seen (hacks.json from RH-1, slimmed to which patch
/// needs which base game). A patch is recognised by its SHA-1, so a renamed file is still known. IPS carries no base of its
/// own; this is where its base comes from. The built-in list is embedded; a <c>hacks.json</c> next to the library manifest
/// (the same shape) adds to it and wins on a clash.</summary>
public sealed partial class HackCatalogue
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private static readonly Lazy<HackCatalogue> Builtin = new(LoadEmbedded);

    private readonly Dictionary<string, HackRecord> _byPatchSha1;

    private HackCatalogue(IEnumerable<HackRecord> records)
    {
        _byPatchSha1 = new Dictionary<string, HackRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in records)
        {
            _byPatchSha1[r.PatchSha1] = r;
        }
    }

    public IReadOnlyCollection<HackRecord> Records => _byPatchSha1.Values;

    public static HackCatalogue Empty { get; } = new([]);

    /// <summary>The embedded list, plus <c>hacks.json</c> in <paramref name="libraryRoot"/> when it is there and readable.</summary>
    public static HackCatalogue ForLibrary(string libraryRoot)
    {
        var extra = Path.Combine(libraryRoot, "hacks.json");
        if (!File.Exists(extra))
        {
            return Builtin.Value;
        }

        try
        {
            var user = Parse(File.ReadAllText(extra, Encoding.UTF8));
            return new HackCatalogue(Builtin.Value.Records.Where(r => !user.Records.Any(u => SamePatch(u, r))).Concat(user.Records));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or FormatException)
        {
            return Builtin.Value; // a broken hand-made file must not stop patching
        }
    }

    /// <summary>Task V114-8: this catalogue plus extra records (the Hack Studio's); an extra wins over a record of the same patch.</summary>
    public HackCatalogue With(IEnumerable<HackRecord> extra)
    {
        var more = extra.ToList();
        return more.Count == 0 ? this : new HackCatalogue(Records.Where(r => !more.Any(m => SamePatch(m, r))).Concat(more));
    }

    /// <summary>Reads a JSON array of hack records. Records without a patch SHA-1 or a usable base CRC32 are skipped.</summary>
    public static HackCatalogue Parse(string json)
    {
        var raw = JsonSerializer.Deserialize<List<RawRecord>>(json, Options) ?? [];
        var records = new List<HackRecord>();
        foreach (var r in raw)
        {
            if (r.Id is null || r.Name is null || r.PatchFormat is null || r.PatchSha1 is not { Length: 40 }
                || r.BaseGame is not { Name: not null, Crc32: not null }
                || !uint.TryParse(r.BaseGame.Crc32, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            records.Add(new HackRecord(r.Id, r.Name, r.Version, r.Author, r.System, r.PatchFormat, r.PatchSha1,
                new HackBase(r.BaseGame.Name, r.BaseGame.Crc32, r.BaseGame.Sha1 ?? ""), r.Tags ?? [], r.SavesFrom ?? [], r.FinishedAt, r.TargetSha1));
        }

        return new HackCatalogue(records);
    }

    public HackRecord? FindById(string? id) =>
        id is null ? null : _byPatchSha1.Values.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));

    internal static string? Usable(string? text)
    {
        var t = text?.Trim();
        return string.IsNullOrEmpty(t) || t.StartsWith("unknown", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("not stated", StringComparison.OrdinalIgnoreCase) ? null : t;
    }

    internal static string? CleanAuthor(string? author)
    {
        var t = Usable(author);
        if (t is null)
        {
            return null;
        }

        var open = t.LastIndexOf(" (", StringComparison.Ordinal);
        if (open > 0 && t.EndsWith(')'))
        {
            t = t[..open].Trim();
        }

        return t.Length > 0 ? t : null;
    }

    public HackRecord? FindByPatch(ReadOnlySpan<byte> patch) =>
        _byPatchSha1.GetValueOrDefault(RomHashes.Sha1Hex(patch));

    /// <summary>Friendly name of a base game some known patch needs, by CRC32 (null if no known patch needs it).</summary>
    public string? NameForBaseCrc(uint crc) =>
        _byPatchSha1.Values.FirstOrDefault(r => r.BaseGame.Crc == crc)?.BaseGame.FriendlyName;

    /// <summary>"Pokemon - Crystal Version (USA, Europe) (Rev 1)" to "Pokémon Crystal (Rev 1)"; library titles like
    /// "Pokémon Crystal Version (Rev 1)" get the same treatment, so the two compare.</summary>
    public static string FriendlyGameName(string name)
    {
        var rev = RevRegex().Match(name);
        var core = PrefixRegex().Replace(ParenRegex().Replace(name, ""), "");
        var dash = core.IndexOf(" - ", StringComparison.Ordinal);
        if (dash >= 0)
        {
            core = core[..dash]; // "Yellow Version - Special Pikachu Edition" loses its tail
        }

        core = core.Replace("Pokémon", "", StringComparison.OrdinalIgnoreCase).Replace("Pokemon", "", StringComparison.OrdinalIgnoreCase);
        core = core.Replace("Version", "", StringComparison.OrdinalIgnoreCase).Trim();
        core = WhitespaceRegex().Replace(core, " ");
        return "Pokémon " + core + (rev.Success ? " (" + rev.Groups[1].Value + ")" : "");
    }

    /// <summary>The game without its revision, lower case and unaccented: the key for "is this the same game, other version".</summary>
    public static string GameFamily(string name)
    {
        var friendly = RevRegex().Replace(FriendlyGameName(name), "").Trim();
        return friendly.Replace('é', 'e').Replace('É', 'E').ToLowerInvariant();
    }

    public static bool HasRevision(string name) => RevRegex().IsMatch(name);

    private static bool SamePatch(HackRecord a, HackRecord b) =>
        string.Equals(a.PatchSha1, b.PatchSha1, StringComparison.OrdinalIgnoreCase);

    private static HackCatalogue LoadEmbedded()
    {
        var asm = typeof(HackCatalogue).Assembly;
        var resource = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("hacks-catalogue.json", StringComparison.Ordinal));
        if (resource is null)
        {
            return Empty;
        }

        using var stream = asm.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Parse(reader.ReadToEnd());
    }

    [GeneratedRegex(@"\((Rev \d+)\)")]
    private static partial Regex RevRegex();

    [GeneratedRegex(@"\s*\([^)]*\)")]
    private static partial Regex ParenRegex();

    [GeneratedRegex(@"^\s*Pok[eé]mon\s+-\s+", RegexOptions.IgnoreCase)]
    private static partial Regex PrefixRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    private sealed class RawRecord
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Version { get; set; }
        public string? Author { get; set; }
        public string? System { get; set; }
        public string? PatchFormat { get; set; }
        public string? PatchSha1 { get; set; }
        public RawBase? BaseGame { get; set; }
        public List<string>? Tags { get; set; }
        public List<string>? SavesFrom { get; set; }
        public string? FinishedAt { get; set; }
        public string? TargetSha1 { get; set; }
    }

    private sealed class RawBase
    {
        public string? Name { get; set; }
        public string? Crc32 { get; set; }
        public string? Sha1 { get; set; }
    }
}
