using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One TM or HM a species can learn: "TM24" and the move it teaches.</summary>
public sealed record MachineMove(string Label, int MoveId, string Move);

/// <summary>Task V143-2a: the TMs, HMs and move-tutor moves one species can learn in a generation, from the game PKHeX.Core's tables
/// stand for (<see cref="Game"/>). Tutors are sorted by name; machines keep their TM then HM order.
/// V156-2: <see cref="MachineFacts"/> and <see cref="TutorFacts"/> line up with <see cref="Machines"/> and <see cref="Tutors"/> (null where a move has none).</summary>
public sealed record TeachableSet(int Species, int Generation, string Game, IReadOnlyList<MachineMove> Machines, IReadOnlyList<string> Tutors,
    IReadOnlyList<MoveFacts?>? MachineFacts = null, IReadOnlyList<MoveFacts?>? TutorFacts = null);

/// <summary>Task V143-2c: the player's Pokemon that can learn one move by TM, HM or tutor. <see cref="Machines"/> names the machine in each
/// generation the pool covers ("TM13 in Red/Blue"); empty when only tutors teach it there.</summary>
public sealed record MoveLearners(int MoveId, string Move, IReadOnlyList<TeamPoolMon> Learners, IReadOnlyList<string> Machines, int Skipped);

/// <summary>Task V143-2a: TM, HM and tutor compatibility for generations 1 to 7, read through PKHeX.Core's own legality learn sources
/// (<c>LearnSource*.GetAllMoves</c> with the machine and tutor source types), so it answers what PKHeX would accept as legal. Uses the same
/// game per generation as <see cref="PokemonReference"/> (Red/Blue, Crystal, Emerald, HeartGold/SoulSilver, Black 2/White 2, Omega Ruby/Alpha
/// Sapphire, Ultra Sun/Ultra Moon). Base forms only. Offline.</summary>
public static class TeachableMoves
{
    /// <summary>What a species can learn by TM/HM and tutor, or null when the generation does not have it.</summary>
    public static TeachableSet? For(int generation, int species)
    {
        var all = Learnable(generation, species, MoveSourceType.AllMachines);
        if (all is null)
        {
            return null;
        }

        var names = GameInfo.GetStrings("en").movelist;
        var list = MachineList(generation);
        var tmCount = TmCount(generation);
        var machines = new List<MachineMove>();
        var seen = new HashSet<int>();
        for (var i = 0; i < list.Length; i++)
        {
            var move = list[i];
            if (all[move] && seen.Add(move))
            {
                machines.Add(new MachineMove(Label(i, tmCount), move, names[move]));
            }
        }

        var tutorFlags = Learnable(generation, species, MoveSourceType.AllTutors)!;
        var tutorMoves = new List<(string Name, int Move)>();
        for (var move = 1; move < tutorFlags.Length; move++)
        {
            if (tutorFlags[move])
            {
                tutorMoves.Add((names[move], move));
            }
        }

        tutorMoves.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return new TeachableSet(species, generation, GameName(generation), machines, [.. tutorMoves.Select(t => t.Name)],
            [.. machines.Select(m => MoveFacts.For(generation, m.MoveId))], [.. tutorMoves.Select(t => MoveFacts.For(generation, t.Move))]);
    }

    /// <summary>Whether the species can learn the move by TM/HM or tutor in this generation. False for an unknown species or generation.</summary>
    public static bool CanLearn(int generation, int species, int moveId)
    {
        var flags = Learnable(generation, species, MoveSourceType.AllMachines | MoveSourceType.AllTutors);
        return flags is not null && moveId > 0 && moveId < flags.Length && flags[moveId];
    }

    /// <summary>The machine label for a move in this generation ("TM24", "HM03"), or null when no TM or HM teaches it.</summary>
    public static string? MachineLabel(int generation, int moveId)
    {
        if (PokemonReference.MaxSpecies(generation) == 0)
        {
            return null;
        }

        var index = Array.IndexOf(MachineList(generation), (ushort)moveId);
        return index < 0 ? null : Label(index, TmCount(generation));
    }

    /// <summary>The move with exactly this English name (case and outer spaces ignored), or 0 when none is called that.</summary>
    public static int FindMove(string? name)
    {
        var wanted = (name ?? "").Trim();
        if (wanted.Length == 0)
        {
            return 0;
        }

        var names = GameInfo.GetStrings("en").movelist;
        for (var move = 1; move < names.Length; move++)
        {
            if (string.Equals(names[move], wanted, StringComparison.OrdinalIgnoreCase))
            {
                return move;
            }
        }

        return 0;
    }

    /// <summary>Up to <paramref name="max"/> move names that start with the text, in name order (for "did you mean").</summary>
    public static IReadOnlyList<string> MovesStartingWith(string? prefix, int max)
    {
        var start = (prefix ?? "").Trim();
        if (start.Length == 0 || max <= 0)
        {
            return [];
        }

        return [.. GameInfo.GetStrings("en").movelist.Skip(1)
            .Where(n => n.Length > 0 && n.StartsWith(start, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).Take(max)];
    }

    /// <summary>The generation whose tables answer for a held Pokemon: the format it is stored in (a Red save's Pokemon is Gen 1,
    /// a .pk3 in the Vault is Gen 3), or 0 for a format outside Gen 1-7 (Let's Go and Gen 8+ files).</summary>
    public static int GenerationOf(DexHolding holding) => EntityFileExtension.GetContextFromExtension(holding.Extension, EntityContext.None) switch
    {
        EntityContext.Gen1 => 1,
        EntityContext.Gen2 => 2,
        EntityContext.Gen3 => 3,
        EntityContext.Gen4 => 4,
        EntityContext.Gen5 => 5,
        EntityContext.Gen6 => 6,
        EntityContext.Gen7 => 7,
        _ => 0,
    };

    /// <summary>Task V143-2c: which of the player's Pokemon can learn the move by TM, HM or tutor, each in its own generation (pool order
    /// kept). <see cref="MoveLearners.Skipped"/> counts Pokemon in a format the tables do not cover. Null when no move has that name.</summary>
    public static MoveLearners? WhoCanLearn(IEnumerable<TeamPoolMon> pool, string? moveName)
    {
        var move = FindMove(moveName);
        if (move == 0)
        {
            return null;
        }

        var answers = new Dictionary<(int, int), bool>();
        var learners = new List<TeamPoolMon>();
        var gens = new SortedSet<int>();
        var skipped = 0;
        foreach (var mon in pool)
        {
            var gen = GenerationOf(mon.Holding);
            if (gen == 0)
            {
                skipped++;
                continue;
            }

            gens.Add(gen);
            if (!answers.TryGetValue((gen, mon.Species), out var can))
            {
                can = CanLearn(gen, mon.Species, move);
                answers[(gen, mon.Species)] = can;
            }

            if (can)
            {
                learners.Add(mon);
            }
        }

        var labels = gens.Select(g => MachineLabel(g, move) is { } label ? $"{label} in {GameName(g)}" : null).OfType<string>().ToList();
        return new MoveLearners(move, GameInfo.GetStrings("en").movelist[move], learners, labels, skipped);
    }

    /// <summary>The game whose tables stand for the generation.</summary>
    public static string GameName(int generation) => generation switch
    {
        1 => "Red/Blue",
        2 => "Crystal",
        3 => "Emerald",
        4 => "HeartGold/SoulSilver",
        5 => "Black 2/White 2",
        6 => "Omega Ruby/Alpha Sapphire",
        7 => "Ultra Sun/Ultra Moon",
        _ => "",
    };

    internal static bool[]? Learnable(int generation, int species, MoveSourceType types)
    {
        if (species < 1 || species > PokemonReference.MaxSpecies(generation))
        {
            return null;
        }

        var flags = new bool[GameInfo.GetStrings("en").movelist.Length];
        var evo = new EvoCriteria { Species = (ushort)species, Form = 0, LevelMin = 1, LevelMax = 100 };
        switch (generation)
        {
            case 1: LearnSource1RB.Instance.GetAllMoves(flags, new PK1 { Species = (ushort)species }, evo, types); break;
            case 2: LearnSource2C.Instance.GetAllMoves(flags, new PK2 { Species = (ushort)species }, evo, types); break;
            case 3: LearnSource3E.Instance.GetAllMoves(flags, new PK3 { Species = (ushort)species }, evo, types); break;
            case 4: LearnSource4HGSS.Instance.GetAllMoves(flags, new PK4 { Species = (ushort)species }, evo, types); break;
            case 5: LearnSource5B2W2.Instance.GetAllMoves(flags, new PK5 { Species = (ushort)species }, evo, types); break;
            case 6: LearnSource6AO.Instance.GetAllMoves(flags, new PK6 { Species = (ushort)species }, evo, types); break;
            default: LearnSource7USUM.Instance.GetAllMoves(flags, new PK7 { Species = (ushort)species }, evo, types); break;
        }

        return flags;
    }

    /// <summary>The generation's machines in order: TMs first, then HMs (generation 7 has no HMs).</summary>
    private static ushort[] MachineList(int generation) => generation switch
    {
        1 => [.. Widen(PersonalInfo1.MachineMoves)],
        2 => [.. Widen(PersonalInfo2.MachineMoves)],
        3 => [.. PersonalInfo3.MachineMovesTechnical, .. PersonalInfo3.MachineMovesHidden],
        4 => [.. PersonalInfo4.MachineMovesTechnical, .. PersonalInfo4.MachineMovesHiddenHGSS],
        5 => [.. PersonalInfo5BW.MachineMoves],
        6 => [.. LearnSource6AO.MachineMoves],
        _ => [.. PersonalInfo7.MachineMoves],
    };

    private static int TmCount(int generation) => generation switch
    {
        1 or 2 or 3 => 50,
        4 => 92,
        5 => 95,
        _ => 100,
    };

    private static string Label(int index, int tmCount) => index < tmCount ? $"TM{index + 1:00}" : $"HM{index - tmCount + 1:00}";

    private static ushort[] Widen(ReadOnlySpan<byte> moves)
    {
        var wide = new ushort[moves.Length];
        for (var i = 0; i < moves.Length; i++)
        {
            wide[i] = moves[i];
        }

        return wide;
    }
}
