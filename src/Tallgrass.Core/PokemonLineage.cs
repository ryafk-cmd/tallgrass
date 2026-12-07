using System.Globalization;
using System.Text.Json.Serialization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>The kind of stop along a Pokemon's cross-game and cross-generation journey.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LineageHopKind
{
    Origin,
    VaultDeposit,
    VaultWithdraw,
    PalPark,
    PokeTransfer,
    Champion,
}

/// <summary>One recorded stop in a Pokemon's journey across games and generations.</summary>
public sealed record LineageHop(
    string GameTitle,
    int Generation,
    LineageHopKind Kind,
    string TimestampUtc,
    string? Detail = null);

/// <summary>Persisted lineage history for one Pokemon identity (<see cref="PokemonLineage.MatchKey"/>), so a Pokemon keeps its
/// multi-generation history even after leaving the Vault and evolving in a later game.</summary>
public sealed class LineageRecord
{
    public string MatchKey { get; set; } = "";
    public List<LineageHop> Journey { get; set; } = [];
}

/// <summary>On-disk ledger of Pokemon journeys under <c>vault/lineage.json</c>.</summary>
public sealed class LineageIndex
{
    public List<LineageRecord> Records { get; set; } = [];
}

/// <summary>One Vault Pokemon that has traveled across two or more games or generations.</summary>
public sealed record CrossGenTraveler(
    string EntryId,
    int Species,
    string SpeciesName,
    string Nickname,
    int Level,
    bool IsShiny,
    int GenerationCount,
    int GameCount,
    string JourneyText,
    string BadgeText,
    IReadOnlyList<LineageHop> Journey);

/// <summary>Summary of cross-game and cross-generation travelers currently in the Vault, ready for Journal and Vault UI.</summary>
public sealed record JourneySummary(
    IReadOnlyList<CrossGenTraveler> Travelers,
    int MultiGenerationCount,
    int MaxGenerations);

/// <summary>Reads and writes <c>vault/lineage.json</c> beside the Vault index (covered by <see cref="LibraryBackup.TallgrassDataFolders"/>).</summary>
public sealed class LineageStore(string libraryRoot)
{
    private const string FileName = "lineage.json";

    public string FolderPath { get; } = Path.Combine(libraryRoot, VaultStore.FolderName);

    public string FilePath => Path.Combine(FolderPath, FileName);

    public LineageIndex Read(Action<string>? onQuarantined = null) =>
        File.Exists(FilePath)
            ? ManifestRecovery.ReadOrQuarantine<LineageIndex?>(FilePath, null, onQuarantined) ?? new LineageIndex()
            : new LineageIndex();

    public void Save(LineageIndex index)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(FilePath, index);
    }

    public IReadOnlyList<LineageHop> GetJourney(string matchKey, Action<string>? onQuarantined = null)
    {
        if (string.IsNullOrEmpty(matchKey))
        {
            return [];
        }

        var index = Read(onQuarantined);
        var record = index.Records.FirstOrDefault(r => string.Equals(r.MatchKey, matchKey, StringComparison.Ordinal));
        return record is null ? [] : [.. record.Journey];
    }

    public void UpsertJourney(string matchKey, IReadOnlyList<LineageHop> journey, Action<string>? onQuarantined = null)
    {
        if (string.IsNullOrEmpty(matchKey) || journey.Count == 0)
        {
            return;
        }

        var index = Read(onQuarantined);
        var existing = index.Records.FirstOrDefault(r => string.Equals(r.MatchKey, matchKey, StringComparison.Ordinal));
        if (existing is null)
        {
            index.Records.Add(new LineageRecord { MatchKey = matchKey, Journey = [.. journey] });
        }
        else
        {
            existing.Journey = [.. journey];
        }

        Save(index);
    }
}

/// <summary>Cross-generation lineage tracking, evolution-preserving identity matching, journey formatting, and Journal traveler summaries.</summary>
public static class PokemonLineage
{
    private const int MaxSupportedSpecies = 809; // Gen 1-7 + Meltan/Melmetal

    private static readonly Lazy<Dictionary<ushort, ushort>> PreEvolutions = new(BuildPreEvolutions);

    /// <summary>Stable identity key for a Pokemon that survives evolution, leveling, move/item/ribbon edits, and Gen 3->4->5+ transfers.
    /// Uses <c>(PID, TID16, SID16, OriginGame, EvolutionFamilyRoot)</c> for Gen 3+ and <c>(OT, TID16, DVs, EvolutionFamilyRoot)</c> for Gen 1-2.</summary>
    public static string MatchKey(PKM pk)
    {
        var root = EvolutionFamilyRoot(pk.Species);
        if (pk.Format <= 2)
        {
            var ot = pk.OriginalTrainerName.Trim();
            return string.Create(CultureInfo.InvariantCulture,
                $"g12:{ot}:{pk.TID16:X4}:{pk.IV_ATK:X1}{pk.IV_DEF:X1}{pk.IV_SPE:X1}{pk.IV_SPA:X1}:{root}");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"g3:{pk.PID:X8}:{pk.TID16:X4}:{pk.SID16:X4}:{(int)pk.Version}:{root}");
    }

    /// <summary>Walks PKHeX's Gen 7 evolution tree backward to the base species of <paramref name="species"/>'s evolution family
    /// (e.g. Swampert #260 and Marshtomp #259 both map to Mudkip #258).</summary>
    public static ushort EvolutionFamilyRoot(ushort species)
    {
        if (species == 0 || species > MaxSupportedSpecies)
        {
            return species;
        }

        var map = PreEvolutions.Value;
        var current = species;
        for (var guard = 0; guard < 4 && map.TryGetValue(current, out var parent); guard++)
        {
            current = parent;
        }

        return current;
    }

    /// <summary>Champion / Legend milestone titles currently held by <paramref name="pk"/> from its ribbons, with the generation they belong to.</summary>
    public static IReadOnlyList<(string Title, int Generation)> ChampionTitles(PKM pk)
    {
        if (pk.Format < 3 || pk.Species == 0)
        {
            return [];
        }

        var held = RibbonInfo.GetRibbonInfo(pk)
            .Where(r => (r.Type == RibbonValueType.Byte ? r.RibbonCount : r.HasRibbon ? 1 : 0) > 0)
            .Select(r => r.Name)
            .ToHashSet(StringComparer.Ordinal);

        var titles = new List<(string Title, int Generation)>();
        if (held.Contains("RibbonChampionG3"))
        {
            var title = pk.Version is GameVersion.FR or GameVersion.LG ? "Kanto Champion" : "Hoenn Champion";
            titles.Add((title, 3));
        }

        if (held.Contains("RibbonChampionSinnoh"))
        {
            titles.Add(("Sinnoh Champion", 4));
        }

        if (held.Contains("RibbonLegend"))
        {
            titles.Add(("Johto Legend", 4));
        }

        if (held.Contains("RibbonChampionKalos"))
        {
            titles.Add(("Kalos Champion", 6));
        }

        if (held.Contains("RibbonChampionG6Hoenn"))
        {
            titles.Add(("Hoenn Champion", 6));
        }

        if (held.Contains("RibbonChampionAlola"))
        {
            titles.Add(("Alola Champion", 7));
        }

        return titles;
    }

    /// <summary>Builds or extends a journey when a Pokemon is deposited into the Vault (or staged during a direct transfer when
    /// <paramref name="recordVaultStop"/> is false). Seeds <see cref="LineageHopKind.Origin"/> from PKM metadata when no prior journey exists.</summary>
    public static IReadOnlyList<LineageHop> RecordDeposit(
        IReadOnlyList<LineageHop>? existing,
        PKM pk,
        string sourceGameTitle,
        int sourceGeneration,
        DateTimeOffset now,
        bool recordVaultStop = true)
    {
        var hops = existing is { Count: > 0 } ? new List<LineageHop>(existing) : [];
        var utc = JournalSession.Format(now.ToUniversalTime());

        if (hops.Count == 0)
        {
            var originGame = ShortGameName(pk.Version) ?? NormalizeGameTitle(sourceGameTitle, sourceGeneration);
            var originGen = OriginGeneration(pk.Version, sourceGeneration);
            hops.Add(new LineageHop(originGame, originGen, LineageHopKind.Origin, "", OriginDetail(pk)));
        }

        AppendMissingChampions(hops, pk, sourceGameTitle, sourceGeneration, utc);

        if (recordVaultStop)
        {
            var fromTitle = NormalizeGameTitle(sourceGameTitle, sourceGeneration);
            hops.Add(new LineageHop(fromTitle, sourceGeneration, LineageHopKind.VaultDeposit, utc, $"Lv{pk.CurrentLevel}"));
        }

        return hops;
    }

    /// <summary>Extends a journey when a Pokemon leaves the Vault for a destination save (same-gen withdraw, Pal Park, or Poke Transfer).</summary>
    public static IReadOnlyList<LineageHop> RecordWithdraw(
        IReadOnlyList<LineageHop>? existing,
        PKM convertedPk,
        int fromGeneration,
        string destinationGameTitle,
        int destinationGeneration,
        DateTimeOffset now)
    {
        var hops = existing is { Count: > 0 } ? new List<LineageHop>(existing) : [];
        var utc = JournalSession.Format(now.ToUniversalTime());

        if (hops.Count == 0)
        {
            var originGame = ShortGameName(convertedPk.Version) ?? $"Gen {fromGeneration}";
            var originGen = OriginGeneration(convertedPk.Version, fromGeneration);
            hops.Add(new LineageHop(originGame, originGen, LineageHopKind.Origin, "", OriginDetail(convertedPk)));
        }

        var destTitle = NormalizeGameTitle(destinationGameTitle, destinationGeneration);
        var detail = $"Lv{convertedPk.CurrentLevel}";

        if (fromGeneration == 3 && destinationGeneration == 5)
        {
            hops.Add(new LineageHop("Gen 4", 4, LineageHopKind.PalPark, utc, detail));
            hops.Add(new LineageHop(destTitle, 5, LineageHopKind.PokeTransfer, utc, detail));
        }
        else
        {
            var kind = (fromGeneration, destinationGeneration) switch
            {
                (3, 4) => LineageHopKind.PalPark,
                (4, 5) => LineageHopKind.PokeTransfer,
                _ => LineageHopKind.VaultWithdraw,
            };
            hops.Add(new LineageHop(destTitle, destinationGeneration, kind, utc, detail));
        }

        AppendMissingChampions(hops, convertedPk, destTitle, destinationGeneration, utc);
        return hops;
    }

    /// <summary>Formats a concise player-readable journey strip for Vault detail and Journal, e.g.
    /// <c>"Emerald (Hoenn Champion) → Vault → Platinum → Black 2"</c>. Falls back gracefully for legacy Vault entries without a Journey.</summary>
    public static string FormatJourney(VaultEntry entry, IEnumerable<LibraryEntry>? games = null)
    {
        if (entry.Journey is { Count: > 0 } hops)
        {
            return FormatJourney(hops);
        }

        var from = string.IsNullOrWhiteSpace(entry.FromGame) || string.Equals(entry.FromGame, "(recovered)", StringComparison.OrdinalIgnoreCase)
            ? $"Gen {entry.Generation}"
            : NormalizeGameTitle(VaultService.FromGameTitle(entry.FromGame, games ?? []), entry.Generation);
        return $"{from} → Vault";
    }

    /// <summary>Formats an ordered list of <see cref="LineageHop"/>s into a concise strip such as
    /// <c>"Emerald (Hoenn Champion) → Vault → Platinum (Sinnoh Champion) → Black 2"</c>.</summary>
    public static string FormatJourney(IReadOnlyList<LineageHop> hops)
    {
        if (hops.Count == 0)
        {
            return "";
        }

        // Collect champion titles per game/generation so they annotate the matching stop inline.
        var championsByStop = new List<(string Game, int Gen, string Title)>();
        foreach (var hop in hops)
        {
            if (hop.Kind == LineageHopKind.Champion && !string.IsNullOrWhiteSpace(hop.Detail))
            {
                championsByStop.Add((hop.GameTitle, hop.Generation, hop.Detail));
            }
        }

        var usedChampions = new HashSet<int>();
        var segments = new List<(string Label, bool IsVault)>();

        void AddSegment(string label, bool isVault)
        {
            if (segments.Count > 0 && string.Equals(segments[^1].Label, label, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            segments.Add((label, isVault));
        }

        string Annotate(string game, int gen)
        {
            var matched = new List<string>();
            for (var i = 0; i < championsByStop.Count; i++)
            {
                if (usedChampions.Contains(i))
                {
                    continue;
                }

                var c = championsByStop[i];
                if (c.Gen == gen || string.Equals(c.Game, game, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(c.Title);
                    usedChampions.Add(i);
                }
            }

            return matched.Count == 0 ? game : $"{game} ({string.Join(", ", matched)})";
        }

        foreach (var hop in hops)
        {
            switch (hop.Kind)
            {
                case LineageHopKind.Origin:
                    AddSegment(Annotate(hop.GameTitle, hop.Generation), false);
                    break;
                case LineageHopKind.VaultDeposit:
                    if (segments.Count == 0)
                    {
                        AddSegment(Annotate(hop.GameTitle, hop.Generation), false);
                    }

                    AddSegment("Vault", true);
                    break;
                case LineageHopKind.VaultWithdraw:
                case LineageHopKind.PalPark:
                case LineageHopKind.PokeTransfer:
                    AddSegment(Annotate(hop.GameTitle, hop.Generation), false);
                    break;
                case LineageHopKind.Champion:
                    // Handled inline on its matching game stop; if no stop matched yet, attach below.
                    break;
            }
        }

        // Attach any champion title that did not match an earlier stop (e.g. earned in a game before a Vault deposit).
        for (var i = 0; i < championsByStop.Count; i++)
        {
            if (!usedChampions.Contains(i))
            {
                var c = championsByStop[i];
                AddSegment($"{c.Game} ({c.Title})", false);
            }
        }

        return string.Join(" → ", segments.Select(s => s.Label));
    }

    /// <summary>Number of distinct generations visited by <paramref name="entry"/>.</summary>
    public static int GenerationCount(VaultEntry entry)
    {
        if (entry.Journey is { Count: > 0 } hops)
        {
            return GenerationCount(hops);
        }

        return entry.Generation > 0 ? 1 : 0;
    }

    /// <summary>Number of distinct generations visited across <paramref name="hops"/>.</summary>
    public static int GenerationCount(IReadOnlyList<LineageHop> hops) =>
        hops.Where(h => h.Generation > 0).Select(h => h.Generation).Distinct().Count();

    /// <summary>Number of distinct games visited by <paramref name="entry"/>.</summary>
    public static int GameCount(VaultEntry entry)
    {
        if (entry.Journey is { Count: > 0 } hops)
        {
            return GameCount(hops);
        }

        return !string.IsNullOrWhiteSpace(entry.FromGame) && !string.Equals(entry.FromGame, "(recovered)", StringComparison.OrdinalIgnoreCase)
            ? 1
            : 0;
    }

    /// <summary>Number of distinct named games visited across <paramref name="hops"/>.</summary>
    public static int GameCount(IReadOnlyList<LineageHop> hops) =>
        hops.Where(h => !string.IsNullOrWhiteSpace(h.GameTitle) && !h.GameTitle.StartsWith("Gen ", StringComparison.OrdinalIgnoreCase))
            .Select(h => h.GameTitle)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

    /// <summary>Compact badge text for Vault detail and Journal, e.g. <c>"3 generations"</c> or <c>"2 games"</c>; empty for single-game Pokemon.</summary>
    public static string FormatBadge(VaultEntry entry)
    {
        var gens = GenerationCount(entry);
        if (gens >= 2)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{gens} generations");
        }

        var games = GameCount(entry);
        if (games >= 2)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{games} games");
        }

        return "";
    }

    /// <summary>Lists Vault Pokemon that have traveled across two or more games or generations, ordered by generation span then game count.</summary>
    public static IReadOnlyList<CrossGenTraveler> CrossGenTravelers(IEnumerable<VaultEntry> entries, IEnumerable<LibraryEntry>? games = null)
    {
        var library = games as IReadOnlyList<LibraryEntry> ?? [.. games ?? []];
        var list = new List<CrossGenTraveler>();
        foreach (var entry in entries)
        {
            var genCount = GenerationCount(entry);
            var gameCount = GameCount(entry);
            if (genCount < 2 && gameCount < 2)
            {
                continue;
            }

            list.Add(new CrossGenTraveler(
                entry.Id,
                entry.Species,
                entry.SpeciesName,
                entry.Nickname,
                entry.Level,
                entry.IsShiny,
                genCount,
                gameCount,
                FormatJourney(entry, library),
                FormatBadge(entry),
                entry.Journey ?? []));
        }

        return
        [
            .. list
                .OrderByDescending(t => t.GenerationCount)
                .ThenByDescending(t => t.GameCount)
                .ThenBy(t => t.SpeciesName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t.EntryId, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>Summarizes cross-game and cross-generation travelers across the supplied Vault entries.</summary>
    public static JourneySummary SummarizeVault(IEnumerable<VaultEntry> entries, IEnumerable<LibraryEntry>? games = null)
    {
        var travelers = CrossGenTravelers(entries, games);
        var multiGen = travelers.Count(t => t.GenerationCount >= 2);
        var maxGen = travelers.Count == 0 ? 0 : travelers.Max(t => t.GenerationCount);
        return new JourneySummary(travelers, multiGen, maxGen);
    }

    /// <summary>Loads the library's Vault entries (read-only) and summarizes cross-game / cross-generation travelers for the Journal.</summary>
    public static JourneySummary SummarizeLibrary(string libraryRoot, Action<string>? log = null)
    {
        var entries = VaultService.List(libraryRoot, log, repair: false);
        var games = new LibraryImporter(libraryRoot).ReadManifest();
        return SummarizeVault(entries, games);
    }

    /// <summary>Reads the persisted lineage history for a Pokemon (even while it currently lives in a save rather than the Vault).</summary>
    public static IReadOnlyList<LineageHop> HistoryFor(string libraryRoot, PKM pk, Action<string>? log = null) =>
        new LineageStore(libraryRoot).GetJourney(MatchKey(pk), m => log?.Invoke($"lineage: {m}"));

    /// <summary>Reads the persisted lineage history for a <see cref="MatchKey"/>.</summary>
    public static IReadOnlyList<LineageHop> HistoryForKey(string libraryRoot, string matchKey, Action<string>? log = null) =>
        new LineageStore(libraryRoot).GetJourney(matchKey, m => log?.Invoke($"lineage: {m}"));

    /// <summary>Best short player-facing game name for a save + ROM path (prefers PKHeX <see cref="SaveFile.Version"/> when known).</summary>
    internal static string GameTitleFor(SaveFile sav, string romPath, IEnumerable<LibraryEntry>? games = null) =>
        ShortGameName(sav.Version)
        ?? NormalizeGameTitle(VaultService.FromGameTitle(Path.GetFileNameWithoutExtension(romPath), games ?? []), sav.Generation);

    /// <summary>Short player-facing name for a PKHeX <see cref="GameVersion"/>, or null when unknown/generic.</summary>
    public static string? ShortGameName(GameVersion version) => version switch
    {
        GameVersion.RD => "Red",
        GameVersion.GN => "Green",
        GameVersion.BU => "Blue",
        GameVersion.YW => "Yellow",
        GameVersion.GD => "Gold",
        GameVersion.SI => "Silver",
        GameVersion.C => "Crystal",
        GameVersion.R => "Ruby",
        GameVersion.S => "Sapphire",
        GameVersion.E => "Emerald",
        GameVersion.FR => "FireRed",
        GameVersion.LG => "LeafGreen",
        GameVersion.CXD => "Colosseum / XD",
        GameVersion.D => "Diamond",
        GameVersion.P => "Pearl",
        GameVersion.Pt => "Platinum",
        GameVersion.HG => "HeartGold",
        GameVersion.SS => "SoulSilver",
        GameVersion.W => "White",
        GameVersion.B => "Black",
        GameVersion.W2 => "White 2",
        GameVersion.B2 => "Black 2",
        GameVersion.X => "X",
        GameVersion.Y => "Y",
        GameVersion.AS => "Alpha Sapphire",
        GameVersion.OR => "Omega Ruby",
        GameVersion.SN => "Sun",
        GameVersion.MN => "Moon",
        GameVersion.US => "Ultra Sun",
        GameVersion.UM => "Ultra Moon",
        _ => null,
    };

    private static int OriginGeneration(GameVersion version, int fallback) => version switch
    {
        GameVersion.RD or GameVersion.GN or GameVersion.BU or GameVersion.YW => 1,
        GameVersion.GD or GameVersion.SI or GameVersion.C => 2,
        GameVersion.R or GameVersion.S or GameVersion.E or GameVersion.FR or GameVersion.LG or GameVersion.CXD => 3,
        GameVersion.D or GameVersion.P or GameVersion.Pt or GameVersion.HG or GameVersion.SS => 4,
        GameVersion.W or GameVersion.B or GameVersion.W2 or GameVersion.B2 => 5,
        GameVersion.X or GameVersion.Y or GameVersion.AS or GameVersion.OR => 6,
        GameVersion.SN or GameVersion.MN or GameVersion.US or GameVersion.UM => 7,
        _ => fallback,
    };

    private static string NormalizeGameTitle(string title, int generation)
    {
        var clean = title.Trim();
        if (clean.Length == 0)
        {
            return $"Gen {generation}";
        }

        if (clean.StartsWith("Pokémon ", StringComparison.OrdinalIgnoreCase) || clean.StartsWith("Pokemon ", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean["Pokémon ".Length..].Trim();
        }

        if (clean.EndsWith(" Version", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean[..^" Version".Length].Trim();
        }

        if (clean.Length > 1 && clean.All(c => !char.IsLetter(c) || char.IsUpper(c)))
        {
            clean = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(clean.ToLowerInvariant());
        }

        return clean.Length == 0 ? $"Gen {generation}" : clean;
    }

    private static string OriginDetail(PKM pk)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(pk.OriginalTrainerName))
        {
            parts.Add($"OT {pk.OriginalTrainerName.Trim()}");
        }

        if (pk.MetLevel > 0)
        {
            parts.Add($"Met Lv{pk.MetLevel}");
        }
        else if (pk.CurrentLevel > 0)
        {
            parts.Add($"Lv{pk.CurrentLevel}");
        }

        if (pk.Format >= 3)
        {
            var ribbons = RibbonInfo.GetRibbonInfo(pk)
                .Count(r => (r.Type == RibbonValueType.Byte ? r.RibbonCount : r.HasRibbon ? 1 : 0) > 0);
            if (ribbons > 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{ribbons} {(ribbons == 1 ? "ribbon" : "ribbons")}"));
            }
        }

        return string.Join(" · ", parts);
    }

    private static void AppendMissingChampions(List<LineageHop> hops, PKM pk, string currentGameTitle, int currentGen, string utc)
    {
        var existingTitles = hops
            .Where(h => h.Kind == LineageHopKind.Champion && !string.IsNullOrWhiteSpace(h.Detail))
            .Select(h => (h.Generation, h.Detail!))
            .ToHashSet();

        foreach (var (title, gen) in ChampionTitles(pk))
        {
            if (existingTitles.Contains((gen, title)))
            {
                continue;
            }

            // Prefer the game stop matching that ribbon's generation (e.g. Emerald for Gen 3, Platinum for Gen 4).
            var matchingStop = hops.LastOrDefault(h =>
                h.Generation == gen && h.Kind is LineageHopKind.Origin or LineageHopKind.VaultWithdraw or LineageHopKind.PalPark or LineageHopKind.PokeTransfer);
            var game = matchingStop?.GameTitle
                ?? (gen == currentGen ? NormalizeGameTitle(currentGameTitle, currentGen) : ShortGameName(pk.Version) ?? $"Gen {gen}");
            hops.Add(new LineageHop(game, gen, LineageHopKind.Champion, utc, title));
            existingTitles.Add((gen, title));
        }
    }

    private static Dictionary<ushort, ushort> BuildPreEvolutions()
    {
        var tree = EvolutionTree.GetEvolutionTree(EntityContext.Gen7);
        var map = new Dictionary<ushort, ushort>();
        for (ushort from = 1; from <= MaxSupportedSpecies; from++)
        {
            foreach (var evo in tree.Forward.GetForward(from, 0).Span)
            {
                if (evo.Species is not 0 and <= MaxSupportedSpecies && evo.Species != from)
                {
                    map.TryAdd(evo.Species, from);
                }
            }
        }

        return map;
    }
}
