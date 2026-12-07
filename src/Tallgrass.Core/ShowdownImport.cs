using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V146-3: one Showdown set read from pasted text. <see cref="Index"/> is its 1-based place in the paste.</summary>
public sealed record ImportedSet(int Index, ShowdownSet Set)
{
    public string Name => SpeciesName.GetSpeciesName(Set.Species, (int)LanguageID.English);
}

/// <summary>A block of the paste that is not a usable set, with the plain reason shown to the player.</summary>
public sealed record RejectedSet(int Index, string FirstLine, string Reason);

public sealed record ShowdownImportResult(IReadOnlyList<ImportedSet> Sets, IReadOnlyList<RejectedSet> Rejected);

/// <summary>Task V146-3: Pokemon Showdown text pasted into the Team builder, read with PKHeX.Core's own parser (the reverse of
/// <see cref="ShowdownTeam.FromSave"/>). A typed set has no met data, PID or trainer, so <see cref="Check"/> looks only at what a set
/// says (species, moves, item, EVs and whether any encounter of the generation can know the moves), not a full LegalityAnalysis.</summary>
public static class ShowdownImport
{
    public const int MaxSets = TeamStore.MaxMembers;

    private static readonly BattleTemplateLocalization English = BattleTemplateLocalization.GetLocalization(LanguageID.English);

    /// <summary>Every block of <paramref name="text"/> (blocks are split by blank lines) as a set or a rejection.</summary>
    public static ShowdownImportResult Read(string? text)
    {
        var sets = new List<ImportedSet>();
        var rejected = new List<RejectedSet>();
        var index = 0;
        foreach (var block in Blocks(text ?? ""))
        {
            index++;
            var first = block.Split('\n')[0].Trim();
            var set = new ShowdownSet(block, English);
            var reason = set.Species == 0
                ? "the first line names no Pokémon Tallgrass knows."
                : set.InvalidLines.Count > 0
                    ? "could not read: " + set.InvalidLines[0].Humanize(BattleTemplateParseErrorLocalization.Get(LanguageID.English))
                    : sets.Count == MaxSets ? $"a team holds {MaxSets} Pokémon, so this one was left out." : null;
            if (reason is null)
            {
                sets.Add(new ImportedSet(index, set));
            }
            else
            {
                rejected.Add(new RejectedSet(index, first, reason));
            }
        }

        return new ShowdownImportResult(sets, rejected);
    }

    private static IEnumerable<string> Blocks(string text)
    {
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            if (raw.Trim().Length == 0)
            {
                if (lines.Count > 0)
                {
                    yield return string.Join('\n', lines);
                    lines.Clear();
                }
            }
            else
            {
                lines.Add(raw.TrimEnd());
            }
        }

        if (lines.Count > 0)
        {
            yield return string.Join('\n', lines);
        }
    }

    /// <summary>The main-series games of each generation Tallgrass plays (Gen 1 to 7).</summary>
    public static IReadOnlyList<GameVersion> Versions(int generation) => generation switch
    {
        1 => [GameVersion.RD, GameVersion.GN, GameVersion.BU, GameVersion.YW],
        2 => [GameVersion.GD, GameVersion.SI, GameVersion.C],
        3 => [GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG],
        4 => [GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS],
        5 => [GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2],
        6 => [GameVersion.X, GameVersion.Y, GameVersion.OR, GameVersion.AS],
        7 => [GameVersion.SN, GameVersion.MN, GameVersion.US, GameVersion.UM],
        _ => throw new ArgumentOutOfRangeException(nameof(generation), generation, "Gen 1 to 7 only"),
    };

    /// <summary>The Vault-style legality pair for <paramref name="set"/> in Gen <paramref name="generation"/> games: (true, "legal
    /// set for Gen n") or (false, the first problem in plain English).</summary>
    public static (bool Legal, string Note) Check(ShowdownSet set, int generation)
    {
        PKM pk = generation switch
        {
            1 => new PK1(),
            2 => new PK2(),
            3 => new PK3(),
            4 => new PK4(),
            5 => new PK5(),
            6 => new PK6(),
            7 => new PK7(),
            _ => throw new ArgumentOutOfRangeException(nameof(generation), generation, "Gen 1 to 7 only"),
        };
        var name = SpeciesName.GetSpeciesName(set.Species, (int)LanguageID.English);
        if (set.Species > pk.MaxSpeciesID)
        {
            return (false, $"{name} is not in Gen {generation} games.");
        }

        var moves = set.Moves.Where(m => m != 0).ToArray();
        if (moves.FirstOrDefault(m => m > pk.MaxMoveID) is var late and > 0)
        {
            return (false, $"{MoveName(late)} is not in Gen {generation} games.");
        }

        if (set.HeldItem > 0 && (generation == 1 || set.HeldItem > pk.MaxItemID))
        {
            return (false, generation == 1 ? "Pokémon hold no items in Gen 1." : $"{ItemName(set.HeldItem)} is not in Gen {generation} games.");
        }

        if (generation >= 3 && set.EVs.Sum() > 510)
        {
            return (false, $"EVs add up to {set.EVs.Sum()}, over the 510 a Pokémon can have.");
        }

        try
        {
            pk.ApplySetDetails(set);
            if (set.HeldItem > 0 && (pk.HeldItem <= 0 || !ItemRestrictions.IsHeldItemAllowed(pk.HeldItem, pk.Context)))
            {
                return (false, $"{ItemName(set.HeldItem)} is not a held item in Gen {generation} games.");
            }

            var any = EncounterMovesetGenerator.GenerateEncounters(pk, moves, [.. Versions(generation)]).Any();
            return any
                ? (true, $"legal set for Gen {generation}")
                : (false, moves.Length == 0
                    ? $"no Gen {generation} game gives {name}."
                    : $"no Gen {generation} {name} can know {string.Join(", ", moves.Select(MoveName))} together.");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            return (false, "legality could not be checked: " + ex.Message);
        }
    }

    /// <summary>For each set, an owned Pokemon of the same species (saves + Vault), each used once: the shiny state the set asks for
    /// first, then the nearest level. Null where Ryan owns none.</summary>
    public static IReadOnlyList<TeamPoolMon?> Match(IReadOnlyList<ImportedSet> sets, IReadOnlyList<TeamPoolMon> pool)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<TeamPoolMon?>();
        foreach (var s in sets)
        {
            var pick = pool.Where(p => p.Species == s.Set.Species && !used.Contains(p.Key))
                .OrderBy(p => p.Holding.Shiny == s.Set.Shiny ? 0 : 1)
                .ThenBy(p => Math.Abs(p.Holding.Level - s.Set.Level))
                .FirstOrDefault();
            if (pick is not null)
            {
                used.Add(pick.Key);
            }

            result.Add(pick);
        }

        return result;
    }

    /// <summary>The set as three display lines taken from its own Showdown text: the first line ("Leafy (Treecko) @ Lucky Egg"), the
    /// other lines joined ("Level: 15 · EVs: 252 Atk / 252 Spe · Jolly Nature") and the moves ("Pound, Leer").</summary>
    public static (string Title, string Details, string Moves) Lines(ShowdownSet set)
    {
        var lines = set.Text.Replace("\r", "", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var moves = lines.Skip(1).Where(l => l.StartsWith("- ", StringComparison.Ordinal)).Select(l => l[2..]);
        var details = lines.Skip(1).Where(l => !l.StartsWith("- ", StringComparison.Ordinal));
        return (lines.FirstOrDefault() ?? "", string.Join(" · ", details), string.Join(", ", moves));
    }

    private static string MoveName(ushort move) => GameInfo.Strings.Move[move];

    private static string ItemName(int item) => GameInfo.Strings.Item[item];
}
