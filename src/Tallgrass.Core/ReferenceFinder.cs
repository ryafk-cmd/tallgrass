using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>What the reference card's "Find by" row can filter on.</summary>
public enum FinderKind { Type, Ability, EggGroup, Move, Evolution, Growth, Gender, EggCycles, HeldItem, EvYield, Weakness }

/// <summary>Task V155-1: how a finder list is ordered. Number is the dex order; the rest order by that base stat, highest first.
/// V157-3: CatchRate (3 to 255, highest is easiest to catch) and BaseExp (the experience a defeated one gives) come after the stats.</summary>
public enum FinderSort { Number, Total, Hp, Attack, Defense, SpAtk, SpDef, Speed, CatchRate, BaseExp }

/// <summary>One species the finder lists. <see cref="Note"/> is "hidden" when the species has the ability only as its hidden ability, else empty.
/// <see cref="Stat"/> is the base stat the list is sorted by (null when sorted by number).</summary>
public sealed record FinderHit(int Species, string Name, string Note, int? Stat = null);

/// <summary>Task V154-3 (plans/V154-3.md): lists every species of a generation with a given type, ability or egg group, from the generation's
/// own personal table in PKHeX. Offline. Abilities exist from Generation 3 and egg groups from Generation 2; a kind a generation lacks has no options.</summary>
public static class ReferenceFinder
{
    /// <summary>Task V156-1: who-learns-what is a spoiler, so the Move kind is offered only while the card says Spoilers shown; the other kinds always.
    /// Task V156-5: who-evolves-how is a spoiler too (the card hides its evolution lines), so Evolution follows Move.</summary>
    public static IReadOnlyList<FinderKind> Kinds(int generation, bool spoilers) =>
        [.. Kinds(generation).Where(k => spoilers || k is not (FinderKind.Move or FinderKind.Evolution))];

    /// <summary>The kinds this generation can filter on (type always; ability from Generation 3; egg group from Generation 2).</summary>
    public static IReadOnlyList<FinderKind> Kinds(int generation)
    {
        var kinds = new List<FinderKind> { FinderKind.Type };
        if (generation >= 3)
        {
            kinds.Add(FinderKind.Ability);
        }

        if (generation >= 2)
        {
            kinds.Add(FinderKind.EggGroup);
        }

        // V158-1: growth rate in every generation; gender and egg cycles from Generation 2 (Generation 1 has no breeding).
        kinds.Add(FinderKind.Growth);
        if (generation >= 2)
        {
            kinds.Add(FinderKind.Gender);
            kinds.Add(FinderKind.EggCycles);
            kinds.Add(FinderKind.HeldItem); // V159-1: wild held items exist from Generation 2
        }

        if (generation >= EvPlanner.FirstGeneration)
        {
            kinds.Add(FinderKind.EvYield); // V159-2: EVs exist from Generation 3 (Generations 1 and 2 give their base stats as stat experience)
        }

        kinds.Add(FinderKind.Weakness); // V159-3: the type chart exists in every generation
        kinds.Add(FinderKind.Move);
        kinds.Add(FinderKind.Evolution);
        return generation is >= PokemonReference.FirstGeneration and <= PokemonReference.LastGeneration ? kinds : [];
    }

    /// <summary>The choices for a kind in this generation as (id, name), sorted by name: only values at least one species has in this game
    /// (Gen 1 has no Dark, Steel or Fairy; Gen 3 no Fairy abilities that came later).</summary>
    public static IReadOnlyList<(int Id, string Name)> Options(int generation, FinderKind kind)
    {
        if (!Kinds(generation).Contains(kind))
        {
            return [];
        }

        if (kind == FinderKind.Evolution)
        {
            return [.. EvolutionIndex(generation).Keys.Order().Select(k => ((int)k, EvolutionLabel(k)))];
        }

        if (kind == FinderKind.HeldItem)
        {
            return WildHeldItems.ItemOptions(generation);
        }

        if (kind == FinderKind.Weakness)
        {
            return [.. MatchupIndex(generation).Keys.OrderBy(id => id / 100).ThenBy(MatchupLabel, StringComparer.Ordinal).Select(id => (id, MatchupLabel(id)))];
        }

        if (kind == FinderKind.Move)
        {
            var moveNames = GameInfo.GetStrings("en").movelist;
            return [.. MoveIndex(generation).Keys.Where(m => m > 0 && m < moveNames.Length).Select(m => (m, moveNames[m])).OrderBy(o => o.Item2, StringComparer.Ordinal)];
        }

        var ids = new SortedSet<int>();
        for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
        {
            foreach (var id in IdsOf(generation, species, kind).Select(x => x.Id))
            {
                ids.Add(id);
            }
        }

        var named = ids.Select(id => (id, NameOf(kind, id))).Where(o => o.Item2.Length > 0);
        // V159-2: EV yields read in stat order (HP, Attack ... Speed), then by amount, not alphabetically.
        return kind == FinderKind.EvYield ? [.. named] : [.. named.OrderBy(o => o.Item2, StringComparer.Ordinal)];
    }

    /// <summary>Every species of the generation with this value, lowest number first. Empty for an id the generation has no species for.</summary>
    public static IReadOnlyList<FinderHit> Find(int generation, FinderKind kind, int id)
    {
        var names = GameInfo.GetStrings("en").specieslist;
        var hits = new List<FinderHit>();
        if (!Kinds(generation).Contains(kind))
        {
            return hits;
        }

        if (kind == FinderKind.Evolution)
        {
            return EvolutionIndex(generation).TryGetValue((EvolveKind)id, out var evolvers) ? evolvers : hits;
        }

        if (kind == FinderKind.HeldItem)
        {
            return WildHeldItems.Holders(generation, id);
        }

        if (kind == FinderKind.Weakness)
        {
            return MatchupIndex(generation).TryGetValue(id, out var matches) ? matches : hits;
        }

        if (kind == FinderKind.Move)
        {
            return MoveIndex(generation).TryGetValue(id, out var learners)
                ? [.. learners.Select(l => new FinderHit(l.Species, names[l.Species], l.Note))]
                : hits;
        }

        for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
        {
            var mine = IdsOf(generation, species, kind).Where(x => x.Id == id).ToList();
            if (mine.Count > 0)
            {
                hits.Add(new FinderHit(species, names[species], kind == FinderKind.EvYield ? EvYieldNote(generation, species) : mine.All(x => x.Hidden) ? "hidden" : ""));
            }
        }

        return hits;
    }

    /// <summary>V160-1: keeps the hits (found by Type) whose species also has <paramref name="secondType"/>, in the order they came in. The same type twice keeps every hit,
    /// the same list as the single type; a type this generation does not have keeps none.</summary>
    public static IReadOnlyList<FinderHit> AlsoType(int generation, IReadOnlyList<FinderHit> hits, int firstType, int secondType) =>
        secondType == firstType
            ? hits
            : [.. hits.Where(h => PokemonReference.Types(generation, h.Species) is { } t && (t.Type1 == secondType || t.Type2 == secondType))];

    /// <summary>V160-1: the line above a two-type list: "12 Pokémon are both Fire and Flying", "No Pokémon in this game are both Fire and Grass.".</summary>
    public static string BothTypesSummary(string firstName, string secondName, int count) =>
        count == 0 ? $"No Pokémon in this game are both {firstName} and {secondName}." : $"{count} Pokémon are both {firstName} and {secondName}";

    /// <summary>The "Find by" box's text for a kind.</summary>
    public static string KindLabel(FinderKind kind) => kind switch { FinderKind.Type => "Type", FinderKind.Ability => "Ability", FinderKind.Move => "Move", FinderKind.Evolution => "Evolution", FinderKind.Growth => "Growth rate", FinderKind.Gender => "Gender", FinderKind.EggCycles => "Egg cycles", FinderKind.HeldItem => "Held item", FinderKind.EvYield => "EVs given", FinderKind.Weakness => "Type matchup", _ => "Egg group" };

    /// <summary>A finder row's text: the name, "(hidden)" or a multiplier note in brackets, and the sorted stat after a dot ("Dragonite · 134").</summary>
    public static string HitLabel(FinderHit hit) =>
        (hit.Note.Length == 0 ? hit.Name : $"{hit.Name} ({hit.Note})") + (hit.Stat is { } stat ? $" · {stat}" : "");

    /// <summary>V161-1: the whole finder list as text, one row per line in the order shown (every hit, not only the rows the card shows),
    /// with the same text as each row's button. Null for an empty list, so the Copy list button stays off.</summary>
    public static string? CopyText(IReadOnlyList<FinderHit> hits) =>
        hits.Count == 0 ? null : string.Join("\n", hits.Select(HitLabel));

    /// <summary>V162-3: the finder list as a spreadsheet file text (CollectionCsv.Build, so the same quoting): Number, Pokémon, Note, and a last column named
    /// <paramref name="valueLabel"/> ("Speed") when the hits carry a sorted number. Null for an empty list, so the Save as CSV button stays off.</summary>
    public static string? CsvText(IReadOnlyList<FinderHit> hits, string? valueLabel)
    {
        if (hits.Count == 0)
        {
            return null;
        }

        var withValue = hits.Any(h => h.Stat is not null);
        string[] header = withValue ? ["Number", "Pokémon", "Note", string.IsNullOrWhiteSpace(valueLabel) ? "Value" : valueLabel] : ["Number", "Pokémon", "Note"];
        return CollectionCsv.Build(header, hits.Select(h => (IReadOnlyList<string>)(withValue
            ? [h.Species.ToString(System.Globalization.CultureInfo.InvariantCulture), h.Name, h.Note, h.Stat?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""]
            : [h.Species.ToString(System.Globalization.CultureInfo.InvariantCulture), h.Name, h.Note])));
    }

    /// <summary>V162-3: the file name the Save as CSV dialog suggests, "Pokémon Type Fire.csv" (characters a file name cannot hold become spaces).</summary>
    public static string CsvFileName(string kindLabel, string valueName)
    {
        var bad = Path.GetInvalidFileNameChars();
        var stem = new string([.. $"Pokémon {kindLabel} {valueName}".Select(c => bad.Contains(c) ? ' ' : c)]);
        return string.Join(' ', stem.Split(' ', StringSplitOptions.RemoveEmptyEntries)) + ".csv";
    }

    /// <summary>V162-3: writes the CSV text to the file the player chose, as UTF-8 with a byte-order mark (the usual marker for accents; not tried in Excel). Only that file is touched, no temp file.</summary>
    public static CsvExportResult SaveCsv(string path, string text)
    {
        try
        {
            var utf8 = new System.Text.UTF8Encoding(true);
            // Not AtomicFile: it parks a ".csv.tmp" beside the player's file and leaves it behind when the move fails (the CSV open in Excel).
            File.WriteAllBytes(path, [.. utf8.GetPreamble(), .. utf8.GetBytes(text)]);
            return new(true, $"Saved the list to {path}.", path, Math.Max(0, text.Split("\r\n").Length - 2));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"The file could not be written ({ex.Message}). Pick another folder, or free some space, then try again.");
        }
    }

    /// <summary>The orders this generation offers as (sort, label): number, total, then each stat. Generation 1 has one Special stat and no Sp. Def.</summary>
    public static IReadOnlyList<(FinderSort Sort, string Label)> SortOptions(int generation)
    {
        if (generation is < PokemonReference.FirstGeneration or > PokemonReference.LastGeneration)
        {
            return [];
        }

        var list = new List<(FinderSort, string)>
        {
            (FinderSort.Number, "Number"), (FinderSort.Total, "Base stat total"), (FinderSort.Hp, "HP"), (FinderSort.Attack, "Attack"), (FinderSort.Defense, "Defense"),
        };
        if (generation == 1)
        {
            list.Add((FinderSort.SpAtk, "Special"));
        }
        else
        {
            list.Add((FinderSort.SpAtk, "Sp. Atk"));
            list.Add((FinderSort.SpDef, "Sp. Def"));
        }

        list.Add((FinderSort.Speed, "Speed"));
        list.Add((FinderSort.CatchRate, "Catch rate"));
        list.Add((FinderSort.BaseExp, "Base exp"));
        return list;
    }

    /// <summary>The hits ordered by a base stat, highest first, ties by dex number; each hit carries the stat value. Number returns them in dex order
    /// without a value. A sort this generation does not offer (Sp. Def in Generation 1) is treated as Number. The total counts Special once in Generation 1.</summary>
    public static IReadOnlyList<FinderHit> Sort(int generation, IReadOnlyList<FinderHit> hits, FinderSort sort)
    {
        if (sort == FinderSort.Number || !SortOptions(generation).Any(o => o.Sort == sort))
        {
            return [.. hits.OrderBy(h => h.Species).Select(h => h with { Stat = null })];
        }

        return [.. hits.Select(h => h with { Stat = StatOf(generation, h.Species, sort) }).OrderByDescending(h => h.Stat).ThenBy(h => h.Species)];
    }

    /// <summary>Keeps the hits whose base stat (or total) is at least <paramref name="minimum"/>, in the order they came in (so a chosen sort holds); ties at the
    /// minimum stay in. A hit with no stat shown yet gets this stat's value. Number, or a stat this generation does not offer (Sp. Def in Generation 1), keeps every hit.</summary>
    public static IReadOnlyList<FinderHit> AtLeast(int generation, IReadOnlyList<FinderHit> hits, FinderSort stat, int minimum)
    {
        if (stat == FinderSort.Number || !SortOptions(generation).Any(o => o.Sort == stat))
        {
            return hits;
        }

        return [.. hits.Select(h => (Hit: h, Value: StatOf(generation, h.Species, stat))).Where(x => x.Value >= minimum).Select(x => x.Hit with { Stat = x.Hit.Stat ?? x.Value })];
    }

    /// <summary>V157-2: the other end of <see cref="AtLeast"/>: keeps the hits whose base stat (or total) is at most <paramref name="maximum"/>, in the order they came in;
    /// ties at the maximum stay in, and a species with no stats known is left out (it would read as 0). Number, or a stat this generation does not offer, keeps every hit.
    /// Run after <see cref="AtLeast"/> (or before) to keep a range.</summary>
    public static IReadOnlyList<FinderHit> AtMost(int generation, IReadOnlyList<FinderHit> hits, FinderSort stat, int maximum)
    {
        if (stat == FinderSort.Number || !SortOptions(generation).Any(o => o.Sort == stat))
        {
            return hits;
        }

        return [.. hits.Where(h => HasValue(generation, h.Species, stat)).Select(h => (Hit: h, Value: StatOf(generation, h.Species, stat))).Where(x => x.Value <= maximum).Select(x => x.Hit with { Stat = x.Hit.Stat ?? x.Value })];
    }

    private static bool HasValue(int generation, int species, FinderSort sort) => sort switch
    {
        FinderSort.CatchRate => PokemonReference.CatchRate(generation, species) is not null,
        FinderSort.BaseExp => PokemonReference.ExpAndFriendship(generation, species) is not null,
        _ => PokemonReference.BaseStats(generation, species) is not null,
    };

    private static int StatOf(int generation, int species, FinderSort sort)
    {
        if (sort == FinderSort.CatchRate)
        {
            return PokemonReference.CatchRate(generation, species) ?? 0;
        }

        if (sort == FinderSort.BaseExp)
        {
            return PokemonReference.ExpAndFriendship(generation, species)?.BaseExp ?? 0;
        }

        if (PokemonReference.BaseStats(generation, species) is not { } s)
        {
            return 0;
        }

        return sort switch
        {
            FinderSort.Total => s.Hp + s.Atk + s.Def + s.SpA + (generation == 1 ? 0 : s.SpD) + s.Spe,
            FinderSort.Hp => s.Hp,
            FinderSort.Attack => s.Atk,
            FinderSort.Defense => s.Def,
            FinderSort.SpAtk => s.SpA,
            FinderSort.SpDef => s.SpD,
            _ => s.Spe,
        };
    }

    /// <summary>The line above the list: "12 Pokémon with Levitate", "1 Pokémon with Dragon eggs".</summary>
    public static string Summary(FinderKind kind, string valueName, int count) => kind == FinderKind.Weakness
        ? (count == 0 ? $"No Pokémon in this game {MatchupPhrase(valueName)}." : $"{count} Pokémon {MatchupPhrase(valueName)} (abilities are not counted)")
        : kind == FinderKind.EvYield
        ? (count == 0 ? $"No Pokémon in this game give {valueName}." : $"{count} Pokémon give {valueName}")
        : kind == FinderKind.HeldItem
        ? (count == 0 ? $"No Pokémon in this game hold {valueName} in the wild." : $"{count} Pokémon may hold {valueName} in the wild")
        : kind == FinderKind.Gender
        ? (count == 0 ? $"No Pokémon in this game {GenderPhrase(valueName)}." : $"{count} Pokémon {GenderPhrase(valueName)}")
        : kind == FinderKind.Move
        ? (count == 0 ? $"No Pokémon in this game learn {valueName}." : $"{count} Pokémon learn {valueName}")
        : kind == FinderKind.Evolution
            ? (count == 0 ? $"No Pokémon in this game {Phrase(kind, valueName)}." : $"{count} Pokémon {Phrase(kind, valueName)}")
        : count == 0
            ? $"No Pokémon in this game with {Phrase(kind, valueName)}."
            : $"{count} Pokémon with {Phrase(kind, valueName)}";

    /// <summary>V159-2: the whole yield ("1 Sp. Atk, 1 Speed") when a species gives more than one stat, else empty.</summary>
    private static string EvYieldNote(int generation, int species) =>
        EvPlanner.Yield(generation, species) is { } evs && TrainingFacts.YieldText(evs) is var text && text.Contains(',') ? text : "";

    // V159-3: Find by type matchup. Id = mode * 100 + the attacking type; mode 1 = weak to, 2 = resists, 3 = immune to. Read from the card's own chart
    // (TypeMatchups.Card), so abilities that change a matchup (Levitate, Thick Fat, Wonder Guard) are not counted; the hit note is the multiplier ("4x", "1/4").
    private const int MatchupWeak = 1;
    private const int MatchupResists = 2;
    private const int MatchupImmune = 3;

    private static string MatchupLabel(int id) => (id / 100) switch
    {
        MatchupWeak => $"Weak to {TypeChart.Name(id % 100)}",
        MatchupResists => $"Resists {TypeChart.Name(id % 100)}",
        _ => $"Immune to {TypeChart.Name(id % 100)}",
    };

    private static string MatchupPhrase(string valueName) =>
        valueName.StartsWith("Weak to ", StringComparison.Ordinal) ? "are weak to " + valueName["Weak to ".Length..]
        : valueName.StartsWith("Resists ", StringComparison.Ordinal) ? "resist " + valueName["Resists ".Length..]
        : "are immune to " + valueName["Immune to ".Length..];

    private static readonly Dictionary<int, IReadOnlyDictionary<int, IReadOnlyList<FinderHit>>> MatchupIndexes = [];

    private static IReadOnlyDictionary<int, IReadOnlyList<FinderHit>> MatchupIndex(int generation)
    {
        lock (MatchupIndexes)
        {
            if (!MatchupIndexes.TryGetValue(generation, out var index))
            {
                index = BuildMatchupIndex(generation);
                MatchupIndexes[generation] = index;
            }

            return index;
        }
    }

    private static Dictionary<int, IReadOnlyList<FinderHit>> BuildMatchupIndex(int generation)
    {
        var names = GameInfo.GetStrings("en").specieslist;
        var lists = new SortedDictionary<int, List<FinderHit>>();
        void Add(int mode, TypeMatchup m, int species)
        {
            var id = mode * 100 + m.Type;
            if (!lists.TryGetValue(id, out var list))
            {
                lists[id] = list = [];
            }

            list.Add(new FinderHit(species, names[species], mode == MatchupImmune ? "" : TypeChart.MultiplierLabel(m.Multiplier)));
        }

        for (var species = 1; species <= PokemonReference.MaxSpecies(generation); species++)
        {
            if (TypeMatchups.Card(generation, species) is not { } card)
            {
                continue;
            }

            card.Weak.ToList().ForEach(m => Add(MatchupWeak, m, species));
            card.Resists.ToList().ForEach(m => Add(MatchupResists, m, species));
            card.Immune.ToList().ForEach(m => Add(MatchupImmune, m, species));
        }

        return lists.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<FinderHit>)kv.Value);
    }

    private static string GenderPhrase(string valueName) => valueName switch
    {
        "Always male" => "are always male",
        "Mostly male" => "are mostly male",
        "Even split" => "have an even gender split",
        "Mostly female" => "are mostly female",
        "Always female" => "are always female",
        _ => "have no gender",
    };

    private static string Phrase(FinderKind kind, string valueName) => kind switch
    {
        FinderKind.Evolution => valueName switch
        {
            "Level" => "evolve by level",
            "Stone or item" => "evolve with a stone or item",
            "Trade" => "evolve by trade",
            "Friendship" => "evolve with friendship",
            _ => "evolve another way",
        },
        FinderKind.Growth => $"the {valueName} growth rate",
        FinderKind.EggCycles => $"{valueName} egg cycles",
        FinderKind.Type => $"the {valueName} type",
        FinderKind.Ability => valueName,
        _ => $"the {valueName} egg group",
    };

    /// <summary>Task V156-5: the label of an evolution way (the finder's value box).</summary>
    public static string EvolutionLabel(EvolveKind kind) => kind switch
    {
        EvolveKind.Level => "Level",
        EvolveKind.Item => "Stone or item",
        EvolveKind.Trade => "Trade",
        EvolveKind.Friendship => "Friendship",
        _ => "Other",
    };

    // Task V156-5 (plans/V156-5.md): evolution way -> every species that evolves that way in this generation (its note says into what and how),
    // built once per generation from PKHeX's forward evolution table, using EvolveFinder.KindOf for the way.
    private static readonly Dictionary<int, IReadOnlyDictionary<EvolveKind, IReadOnlyList<FinderHit>>> EvolutionIndexes = [];

    private static IReadOnlyDictionary<EvolveKind, IReadOnlyList<FinderHit>> EvolutionIndex(int generation)
    {
        lock (EvolutionIndexes)
        {
            if (!EvolutionIndexes.TryGetValue(generation, out var index))
            {
                index = BuildEvolutionIndex(generation);
                EvolutionIndexes[generation] = index;
            }

            return index;
        }
    }

    private static Dictionary<EvolveKind, IReadOnlyList<FinderHit>> BuildEvolutionIndex(int generation)
    {
        var names = GameInfo.GetStrings("en");
        var tree = EvolutionTree.GetEvolutionTree(PokemonReference.Context(generation));
        var max = PokemonReference.MaxSpecies(generation);
        var byKind = new Dictionary<EvolveKind, List<FinderHit>>();
        for (var species = 1; species <= max; species++)
        {
            var ways = new Dictionary<EvolveKind, List<string>>();
            foreach (var method in tree.Forward.GetForward((ushort)species, 0).Span)
            {
                if (method.Species is 0 || method.Species > max)
                {
                    continue;
                }

                var kind = EvolveFinder.KindOf(method, generation);
                var text = $"{names.specieslist[method.Species]} {PokemonReference.HowItEvolves(method, names, generation)}";
                if (!ways.TryGetValue(kind, out var list))
                {
                    ways[kind] = list = [];
                }

                if (!list.Contains(text))
                {
                    list.Add(text);
                }
            }

            foreach (var (kind, list) in ways)
            {
                if (!byKind.TryGetValue(kind, out var hits))
                {
                    byKind[kind] = hits = [];
                }

                // Two ways or fewer are said in full; Eevee's seven stone and friendship branches would not fit a button.
                hits.Add(new FinderHit(species, names.specieslist[species], list.Count <= 2 ? string.Join(", ", list) : $"{list.Count} ways"));
            }
        }

        return byKind.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<FinderHit>)kv.Value);
    }

    // Task V155-2 (plans/V155-2.md): move id -> every species that learns it with its tags, built once per generation on first use.
    private static readonly Dictionary<int, IReadOnlyDictionary<int, IReadOnlyList<FinderHit>>> MoveIndexes = [];

    private static IReadOnlyDictionary<int, IReadOnlyList<FinderHit>> MoveIndex(int generation)
    {
        lock (MoveIndexes)
        {
            if (!MoveIndexes.TryGetValue(generation, out var index))
            {
                index = BuildMoveIndex(generation);
                MoveIndexes[generation] = index;
            }

            return index;
        }
    }

    private static Dictionary<int, IReadOnlyList<FinderHit>> BuildMoveIndex(int generation)
    {
        var names = GameInfo.GetStrings("en").specieslist;
        var source = PokemonReference.Source(generation);
        var max = PokemonReference.MaxSpecies(generation);
        var byMove = new Dictionary<int, List<FinderHit>>();
        for (var species = 1; species <= max; species++)
        {
            var tags = new Dictionary<int, List<string>>();
            void Tag(int move, string tag)
            {
                if (move <= 0)
                {
                    return;
                }

                if (!tags.TryGetValue(move, out var list))
                {
                    tags[move] = list = [];
                }

                if (!list.Contains(tag))
                {
                    list.Add(tag);
                }
            }

            foreach (var move in source.GetLearnset((ushort)species, 0).GetAllMoves())
            {
                Tag(move, "level-up");
            }

            if (generation == 1)
            {
                // Gen 1 learnsets leave out the moves a Pokemon starts with (knowledge/save-formats.md "PKHeX learnsets").
                var info = PersonalTable.RB[species];
                foreach (var move in new[] { info.Move1, info.Move2, info.Move3, info.Move4 })
                {
                    Tag(move, "level-up");
                }
            }

            AddFlagged(TeachableMoves.Learnable(generation, species, MoveSourceType.AllMachines), move => Tag(move, TeachableMoves.MachineLabel(generation, move) ?? "TM"));
            AddFlagged(TeachableMoves.Learnable(generation, species, MoveSourceType.AllTutors), move => Tag(move, "tutor"));
            if (source is IEggSource eggs)
            {
                var family = BreedingTracker.FamilyOf(species);
                if (family > max)
                {
                    family = species; // a baby added in a later generation has no egg here yet (same rule as MoveReminder)
                }

                foreach (var move in eggs.GetEggMoves((ushort)family, 0))
                {
                    Tag(move, "egg");
                }
            }

            foreach (var (move, list) in tags)
            {
                if (!byMove.TryGetValue(move, out var hits))
                {
                    byMove[move] = hits = [];
                }

                hits.Add(new FinderHit(species, names[species], string.Join(", ", list.OrderBy(TagRank).ThenBy(t => t, StringComparer.Ordinal))));
            }
        }

        return byMove.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<FinderHit>)kv.Value);
    }

    private static void AddFlagged(bool[]? flags, Action<int> add)
    {
        for (var move = 1; flags is not null && move < flags.Length; move++)
        {
            if (flags[move])
            {
                add(move);
            }
        }
    }

    /// <summary>Tag order on a hit: level-up, machine (TM/HM), tutor, egg.</summary>
    private static int TagRank(string tag) => tag switch { "level-up" => 0, "tutor" => 2, "egg" => 3, _ => 1 };

    // V158-1: gender ratio bands (id = index) and egg-cycle bands (id = index); the gender byte is the female share out of 256, 255 = none.
    private static readonly string[] GenderNames = ["Always male", "Mostly male", "Even split", "Mostly female", "Always female", "Genderless"];
    private static readonly string[] CycleNames = ["", "5 or fewer", "6 to 10", "11 to 20", "21 to 30", "31 or more"];

    private static int GenderBand(int genderByte) => genderByte switch { 0 => 0, 254 => 4, 255 => 5, < 127 => 1, <= 128 => 2, _ => 3 };

    private static int CycleBand(int cycles) => cycles switch { <= 0 => 0, <= 5 => 1, <= 10 => 2, <= 20 => 3, <= 30 => 4, _ => 5 };

    private static string NameOf(FinderKind kind, int id)
    {
        switch (kind)
        {
            case FinderKind.Type:
                return PokemonReference.TypeName(id);
            case FinderKind.EggGroup:
                return BreedingFacts.GroupName(id);
            case FinderKind.Growth:
                return TrainingFacts.GrowthName(id);
            case FinderKind.Gender:
                return id >= 0 && id < GenderNames.Length ? GenderNames[id] : "";
            case FinderKind.EggCycles:
                return id >= 0 && id < CycleNames.Length ? CycleNames[id] : "";
            case FinderKind.EvYield:
                return id >= 10 && id / 10 <= EvPlanner.Stats.Count && id % 10 is >= 1 and <= 3 ? $"{id % 10} {EvPlanner.Name(EvPlanner.Stats[id / 10 - 1])}" : "";
            default:
                var names = GameInfo.GetStrings("en").abilitylist;
                return id > 0 && id < names.Length ? names[id] : "";
        }
    }

    private static IEnumerable<(int Id, bool Hidden)> IdsOf(int generation, int species, FinderKind kind)
    {
        switch (kind)
        {
            case FinderKind.Type:
                if (PokemonReference.Types(generation, species) is { } t)
                {
                    yield return (t.Type1, false);
                    if (t.Type2 != t.Type1)
                    {
                        yield return (t.Type2, false);
                    }
                }

                break;
            case FinderKind.Growth:
                if (PokemonReference.GrowthGroup(generation, species) is var growth and < 6)
                {
                    yield return (growth, false);
                }

                break;
            case FinderKind.EvYield:
                // id = (stat number 1 to 6) * 10 + the EVs given (1 to 3), the same table the card's "EVs given" line reads.
                if (EvPlanner.Yield(generation, species) is { } evs)
                {
                    int[] amounts = [evs.Hp, evs.Attack, evs.Defense, evs.SpAttack, evs.SpDefense, evs.Speed];
                    for (var i = 0; i < amounts.Length; i++)
                    {
                        if (amounts[i] > 0)
                        {
                            yield return ((i + 1) * 10 + amounts[i], false);
                        }
                    }
                }

                break;
            case FinderKind.Gender:
                if (PokemonReference.BreedingIds(generation, species) is { } g)
                {
                    yield return (GenderBand(g.GenderByte), false);
                }

                break;
            case FinderKind.EggCycles:
                // A species that cannot hatch (Undiscovered group, other than babies) has no egg cycles to list.
                if (BreedingFacts.Card(generation, species) is { Cycles: { } cycles } && CycleBand(cycles) > 0)
                {
                    yield return (CycleBand(cycles), false);
                }

                break;
            case FinderKind.Ability:
                if (PokemonReference.AbilityIds(generation, species) is { } a)
                {
                    foreach (var id in new[] { a.First, a.Second }.Where(i => i > 0).Distinct())
                    {
                        yield return (id, false);
                    }

                    if (a.Hidden > 0)
                    {
                        yield return (a.Hidden, a.Hidden != a.First && a.Hidden != a.Second);
                    }
                }

                break;
            default:
                if (PokemonReference.BreedingIds(generation, species) is { } b)
                {
                    foreach (var id in new[] { b.Group1, b.Group2 }.Where(i => i > 0).Distinct())
                    {
                        yield return (id, false);
                    }
                }

                break;
        }
    }
}
