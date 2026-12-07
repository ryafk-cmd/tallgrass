using System.Globalization;
using System.Text;
using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>
/// Task V143-4a: the breeding project a player is working towards (Comfort, breeding-tracker): an optional species, an optional nature
/// and a lowest wanted value for any of the six IVs. Kept in &lt;library&gt;\breeding\goal.json as
/// <c>{"version":1,"species":4,"nature":"Adamant","ivs":[31,31,null,null,null,31]}</c> (IV order HP, Atk, Def, SpA, SpD, Spe; null = any).
/// A missing file is no goal. An unreadable file is also no goal, and the next save first moves it aside to goal.json.unreadable.
/// </summary>
public sealed class BreedingGoal
{
    public const string FolderName = "breeding";
    public const string FileName = "goal.json";
    public const int MaxIv = 31;
    public const int Ditto = 132;

    /// <summary>Stat names in IV order.</summary>
    public static readonly string[] StatNames = ["HP", "Atk", "Def", "SpA", "SpD", "Spe"];

    private readonly int?[] _ivs = new int?[6];

    /// <summary>National Dex number 1-649, or 0 for any species.</summary>
    public int Species { get; private set; }

    /// <summary>Nature index 0-24 (PKHeX order), or -1 for any nature.</summary>
    public int Nature { get; private set; } = -1;

    /// <summary>Lowest wanted IV per stat (HP, Atk, Def, SpA, SpD, Spe); null when any value will do.</summary>
    public IReadOnlyList<int?> Ivs => _ivs;

    /// <summary>True when the file was there but could not be read; the goal then starts empty.</summary>
    public bool Unreadable { get; private set; }

    /// <summary>True when nothing is asked for yet (no nature and no IV); a species alone is not a breeding goal.</summary>
    public bool IsEmpty => Nature < 0 && _ivs.All(v => v is null);

    /// <summary>False when the number is outside 0-649 (0 clears it).</summary>
    public bool SetSpecies(int species)
    {
        if (species is < 0 or > SpeciesFinder.LastSpecies)
        {
            return false;
        }

        Species = species;
        return true;
    }

    /// <summary>False when the index is outside -1-24 (-1 clears it).</summary>
    public bool SetNature(int nature)
    {
        if (nature is < -1 or > 24)
        {
            return false;
        }

        Nature = nature;
        return true;
    }

    /// <summary>False when the stat is not 0-5 or the value is outside 0-31 (null clears it).</summary>
    public bool SetIv(int stat, int? value)
    {
        if (stat is < 0 or > 5 || value is < 0 or > MaxIv)
        {
            return false;
        }

        _ivs[stat] = value;
        return true;
    }

    public static string NatureName(int nature) => nature is >= 0 and <= 24 ? GameInfo.GetStrings("en").natures[nature] : "";

    /// <summary>The nature index for an English name ("adamant" works too), or -1.</summary>
    public static int NatureIndex(string? name) =>
        Array.FindIndex(GameInfo.GetStrings("en").natures, n => n.Equals(name?.Trim(), StringComparison.OrdinalIgnoreCase)) is var i && i is >= 0 and <= 24 ? i : -1;

    /// <summary>"Bulbasaur, Adamant, 31 HP / 31 Atk / 31 Spe", "Any species, any nature, no IVs set".</summary>
    public string Text
    {
        get
        {
            var ivs = StatNames.Select((s, i) => _ivs[i] is { } v ? $"{v} {s}" : null).OfType<string>().ToList();
            return $"{(Species > 0 ? SpeciesFinder.NameOf(Species) : "Any species")}, {(Nature >= 0 ? NatureName(Nature) : "any nature")}, "
                + (ivs.Count > 0 ? string.Join(" / ", ivs) : "no IVs set");
        }
    }

    public static string PathFor(string libraryRoot) => Path.Combine(libraryRoot, FolderName, FileName);

    public static BreedingGoal Load(string libraryRoot, Action<string>? log = null)
    {
        var path = PathFor(libraryRoot);
        if (!File.Exists(path))
        {
            return new();
        }

        try
        {
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            log?.Invoke($"breeding goal: {path} not readable: {ex.Message}");
            return new() { Unreadable = true };
        }
    }

    /// <summary>The goal in the file text; values out of range are dropped. Throws <see cref="JsonException"/> or <see cref="FormatException"/>
    /// when it is not a goal file.</summary>
    public static BreedingGoal Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("not a breeding goal");
        }

        var goal = new BreedingGoal();
        if (root.TryGetProperty("species", out var species) && species.ValueKind == JsonValueKind.Number && species.TryGetInt32(out var s))
        {
            goal.SetSpecies(s);
        }

        if (root.TryGetProperty("nature", out var nature) && nature.ValueKind == JsonValueKind.String)
        {
            goal.SetNature(NatureIndex(nature.GetString()));
        }

        if (root.TryGetProperty("ivs", out var ivs) && ivs.ValueKind == JsonValueKind.Array)
        {
            var i = 0;
            foreach (var e in ivs.EnumerateArray().Take(6))
            {
                goal.SetIv(i++, e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var v) ? v : null);
            }
        }

        return goal;
    }

    public string ToJson()
    {
        var ivs = string.Join(',', _ivs.Select(v => v is { } n ? n.ToString(CultureInfo.InvariantCulture) : "null"));
        var nature = Nature >= 0 ? JsonSerializer.Serialize(NatureName(Nature)) : "null";
        return $"{{\"version\":1,\"species\":{Species.ToString(CultureInfo.InvariantCulture)},\"nature\":{nature},\"ivs\":[{ivs}]}}";
    }

    public void Save(string libraryRoot)
    {
        var path = PathFor(libraryRoot);
        if (Unreadable && File.Exists(path))
        {
            File.Move(path, path + ".unreadable", overwrite: true);
            Unreadable = false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicFile.WriteAllText(path, ToJson());
    }
}

/// <summary>One Pokemon measured against the goal. <see cref="Missing"/> lists what it lacks in goal order ("Adamant nature (is Bold)",
/// "Atk 24, wants 31"); empty when it meets the whole goal. <see cref="PointsShort"/> is the IV points it is short in total.</summary>
public sealed record BreedingCandidate(TeamPoolMon Mon, string Nature, IReadOnlyList<int> Ivs, IReadOnlyList<string> Missing, int PointsShort)
{
    public bool Meets => Missing.Count == 0;

    /// <summary>"Adamant, 31/24/31/12/20/31".</summary>
    public string Stats => $"{(Nature.Length > 0 ? Nature : "no nature")}, {string.Join('/', Ivs.Select(v => v.ToString(CultureInfo.InvariantCulture)))}";
}

/// <summary>The goal's ranking: closest first. <see cref="NobodyHas"/> names each part of the goal that no ranked Pokemon has, so the player
/// knows what still has to be caught or bred in. <see cref="Skipped"/> counts Pokemon of the species from Gen 1-2 (no natures, 0-15 DVs)
/// and Pokemon whose file could not be read.</summary>
public sealed record BreedingRanking(BreedingGoal Goal, IReadOnlyList<BreedingCandidate> Candidates, IReadOnlyList<string> NobodyHas, int Skipped);

public static class BreedingTracker
{
    private static readonly Lazy<Dictionary<int, int>> Bases = new(BuildBases);

    /// <summary>The first stage of the species' evolution family (Charizard 6 gives Charmander 4; babies count as the first stage).</summary>
    public static int FamilyOf(int species) => Bases.Value.TryGetValue(species, out var b) ? b : species;

    /// <summary>Whether a Pokemon of this species counts for a goal: any species when the goal has none, else the same evolution family or
    /// Ditto (it breeds with every species that can breed, so it carries IVs and a nature to any goal).</summary>
    public static bool Counts(BreedingGoal goal, int species) =>
        goal.Species == 0 || species == BreedingGoal.Ditto || FamilyOf(species) == FamilyOf(goal.Species);

    /// <summary>Ranks the pool against the goal: fewest missing parts first, then fewest IV points short, then pool order. Only Gen 3+
    /// Pokemon are ranked. <paramref name="read"/> gives the Pokemon's PKHeX view (<see cref="TeamPool.Pokemon"/> in the app).</summary>
    public static BreedingRanking Rank(BreedingGoal goal, IEnumerable<TeamPoolMon> pool, Func<TeamPoolMon, PKM?> read)
    {
        var ranked = new List<(BreedingCandidate C, int Order)>();
        var skipped = 0;
        foreach (var mon in pool.Where(m => Counts(goal, m.Species)))
        {
            var pk = read(mon);
            if (pk is null || pk.Format < 3)
            {
                skipped++;
                continue;
            }

            ranked.Add((Measure(goal, mon, pk), ranked.Count));
        }

        var candidates = ranked.OrderBy(r => r.C.Missing.Count).ThenBy(r => r.C.PointsShort).ThenBy(r => r.Order).Select(r => r.C).ToList();
        return new BreedingRanking(goal, candidates, NobodyHas(goal, candidates), skipped);
    }

    /// <summary>What the Pokemon lacks against the goal.</summary>
    public static BreedingCandidate Measure(BreedingGoal goal, TeamPoolMon mon, PKM pk)
    {
        int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
        var nature = (int)pk.Nature;
        var missing = new List<string>();
        if (goal.Nature >= 0 && nature != goal.Nature)
        {
            missing.Add($"{BreedingGoal.NatureName(goal.Nature)} nature (is {BreedingGoal.NatureName(nature)})");
        }

        var shortBy = 0;
        for (var i = 0; i < 6; i++)
        {
            if (goal.Ivs[i] is { } want && ivs[i] < want)
            {
                missing.Add($"{BreedingGoal.StatNames[i]} {ivs[i]}, wants {want}");
                shortBy += want - ivs[i];
            }
        }

        return new BreedingCandidate(mon, BreedingGoal.NatureName(nature), ivs, missing, shortBy);
    }

    /// <summary>Each goal part (the nature, then each IV) that none of the candidates has.</summary>
    private static List<string> NobodyHas(BreedingGoal goal, IReadOnlyList<BreedingCandidate> candidates)
    {
        var parts = new List<string>();
        var natures = candidates.Select(c => BreedingGoal.NatureIndex(c.Nature)).ToHashSet();
        if (goal.Nature >= 0 && !natures.Contains(goal.Nature))
        {
            parts.Add($"{BreedingGoal.NatureName(goal.Nature)} nature");
        }

        for (var i = 0; i < 6; i++)
        {
            if (goal.Ivs[i] is { } want && !candidates.Any(c => c.Ivs[i] >= want))
            {
                parts.Add($"{BreedingGoal.StatNames[i]} {want}+");
            }
        }

        return parts;
    }

    /// <summary>Every species mapped to the first stage of its family, from PKHeX's Gen 5 evolution table (all 649 species).</summary>
    private static Dictionary<int, int> BuildBases()
    {
        var last = SpeciesFinder.LastSpecies;
        var tree = EvolutionTree.GetEvolutionTree(EntityContext.Gen5);
        var parent = new Dictionary<int, int>();
        for (var from = 1; from <= last; from++)
        {
            foreach (var m in tree.Forward.GetForward((ushort)from, 0).Span)
            {
                if (m.Species is not 0 && m.Species <= last && m.Species != from)
                {
                    parent.TryAdd(m.Species, from);
                }
            }
        }

        var bases = new Dictionary<int, int>();
        for (var s = 1; s <= last; s++)
        {
            var b = s;
            for (var guard = 0; guard < 4 && parent.TryGetValue(b, out var up); guard++)
            {
                b = up;
            }

            bases[s] = b;
        }

        return bases;
    }
}
