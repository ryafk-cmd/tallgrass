using System.Globalization;
using System.Text;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One base stat of the reference card ("HP", 45).</summary>
public sealed record ReferenceStat(string Label, int Value);

/// <summary>One level-up move of the reference card.</summary>
public sealed record ReferenceMove(int Level, string Name, MoveFacts? Facts = null);

/// <summary>Task V120-3: what the Game page's "Pokemon reference" card shows for one species. <see cref="Evolutions"/> and <see cref="Moves"/> are
/// null unless the caller asked to reveal spoilers; encounter places are never part of a card.</summary>
public sealed record ReferenceCard(
    int Species,
    string Name,
    int Generation,
    IReadOnlyList<string> Types,
    IReadOnlyList<ReferenceStat> Stats,
    IReadOnlyList<string>? Evolutions,
    IReadOnlyList<ReferenceMove>? Moves)
{
    public int StatTotal => Stats.Sum(s => s.Value);
}

/// <summary>Task V120-3: types, base stats, evolutions and level-up moves from PKHeX.Core's tables for the generation a game belongs to
/// (1 to 7). Only species that exist in that generation are found, so the card never names a Pokemon the game does not have. Offline.</summary>
public static class PokemonReference
{
    public const int FirstGeneration = 1;
    public const int LastGeneration = 7;

    /// <summary>The first level-up moves a revealed card lists.</summary>
    public const int MoveCount = 8;

    private static readonly string[] TypeNames = [.. BattleHelper.TypeNames, "Fairy"];

    /// <summary>Whether the card can show this game: it needs a known generation from 1 to 7.</summary>
    public static bool Supports(LibraryEntry entry) => entry.Generation is >= FirstGeneration and <= LastGeneration;

    /// <summary>The line under the card's title. A hack gets the standard tables of its generation (PKHeX has no data for the hack's own
    /// changes), so it says so instead of claiming they are the game's.</summary>
    public static string Caption(bool isHack) => isHack
        ? "Standard Pokémon data for this hack's generation. The hack may change types, stats or moves. Spoilers hidden."
        : "Types, base stats and moves for this game's generation. Spoilers hidden.";

    /// <summary>Loads the name tables now (the first call reads them from PKHeX) so the first keystroke in the search box is not slow.</summary>
    public static void Warm() => _ = GameInfo.GetStrings("en").specieslist;

    /// <summary>The highest species number the generation has (151, 251, 386, 493, 649, 721, 807).</summary>
    public static int MaxSpecies(int generation) => generation switch { 1 => 151, 2 => 251, 3 => 386, 4 => 493, 5 => 649, 6 => 721, 7 => 807, _ => 0 };

    /// <summary>Up to <paramref name="max"/> species whose name starts with <paramref name="prefix"/> (case and accents ignored), lowest number first.
    /// An empty prefix lists nothing.</summary>
    public static IReadOnlyList<(int Species, string Name)> Search(int generation, string prefix, int max)
    {
        var wanted = Fold(prefix);
        if (wanted.Length == 0 || MaxSpecies(generation) == 0 || max <= 0)
        {
            return [];
        }

        var names = GameInfo.GetStrings("en").specieslist;
        var found = new List<(int, string)>();
        for (var species = 1; species <= MaxSpecies(generation) && found.Count < max; species++)
        {
            if (Fold(names[species]).StartsWith(wanted, StringComparison.Ordinal))
            {
                found.Add((species, names[species]));
            }
        }

        return found;
    }

    /// <summary>The card for the species called <paramref name="name"/> in this generation (exact name first, else the first name it starts),
    /// or null when the generation has no such Pokemon.</summary>
    public static ReferenceCard? Lookup(int generation, string name, bool revealSpoilers)
    {
        var folded = Fold(name);
        if (folded.Length == 0 || MaxSpecies(generation) == 0)
        {
            return null;
        }

        var names = GameInfo.GetStrings("en").specieslist;
        var max = MaxSpecies(generation);
        for (var species = 1; species <= max; species++)
        {
            if (Fold(names[species]) == folded)
            {
                return Card(generation, species, revealSpoilers);
            }
        }

        return Search(generation, name, 1) is [var first] ? Card(generation, first.Species, revealSpoilers) : null;
    }

    /// <summary>The card for a species number, or null when the generation does not have it.</summary>
    public static ReferenceCard? Card(int generation, int species, bool revealSpoilers)
    {
        if (species < 1 || species > MaxSpecies(generation))
        {
            return null;
        }

        var info = Table(generation).GetFormEntry((ushort)species, 0);
        var names = GameInfo.GetStrings("en").specieslist;
        var type1 = BattleHelper.ModernType(generation, info.Type1);
        var type2 = BattleHelper.ModernType(generation, info.Type2);
        IReadOnlyList<string> types = type1 == type2 ? [TypeNames[type1]] : [TypeNames[type1], TypeNames[type2]];
        return new ReferenceCard(species, names[species], generation, types, Stats(generation, info), revealSpoilers ? Evolutions(generation, species) : null,
            revealSpoilers ? Moves(generation, species) : null);
    }

    /// <summary>The name of a modern-numbered type ("Fire"), or empty for an id outside the list.</summary>
    internal static string TypeName(int modernType) => modernType >= 0 && modernType < TypeNames.Length ? TypeNames[modernType] : "";

    /// <summary>The species' two types in the modern numbering (equal when it has one type), or null when the generation does not have the species.</summary>
    internal static (int Type1, int Type2)? Types(int generation, int species)
    {
        if (species < 1 || species > MaxSpecies(generation))
        {
            return null;
        }

        var info = Table(generation).GetFormEntry((ushort)species, 0);
        return (BattleHelper.ModernType(generation, info.Type1), BattleHelper.ModernType(generation, info.Type2));
    }

    /// <summary>The species' catch rate (3 to 255) from the generation's table, or null when the generation does not have the species.</summary>
    public static int? CatchRate(int generation, int species) =>
        species < 1 || species > MaxSpecies(generation) ? null : Table(generation).GetFormEntry((ushort)species, 0).CatchRate;

    /// <summary>The species' experience growth group (0 Medium Fast, 1 Erratic, 2 Fluctuating, 3 Medium Slow, 4 Fast, 5 Slow) from the generation's
    /// table, or 255 when the generation does not have the species.</summary>
    internal static byte GrowthGroup(int generation, int species) =>
        species < 1 || species > MaxSpecies(generation) ? (byte)255 : Table(generation).GetFormEntry((ushort)species, 0).EXPGrowth;

    /// <summary>The species' base experience (experience yield when defeated) and base friendship from the generation's own table, or null when
    /// the generation does not have the species.</summary>
    internal static (int BaseExp, int BaseFriendship)? ExpAndFriendship(int generation, int species)
    {
        if (species < 1 || species > MaxSpecies(generation))
        {
            return null;
        }

        var info = Table(generation).GetFormEntry((ushort)species, 0);
        return (info.BaseEXP, info.BaseFriendship);
    }

    /// <summary>The species' ability ids (0 = none) from the generation's own table: Ability 1, Ability 2 and the hidden ability (Generation 5 and
    /// later), or null when the generation has no abilities or does not have the species.</summary>
    internal static (int First, int Second, int Hidden)? AbilityIds(int generation, int species)
    {
        if (generation < 3 || species < 1 || species > MaxSpecies(generation))
        {
            return null;
        }

        var info = Table(generation).GetFormEntry((ushort)species, 0);
        var first = info is IPersonalAbility12 two ? two.Ability1 : 0;
        var second = info is IPersonalAbility12 two2 ? two2.Ability2 : 0;
        var hidden = generation >= 5 && info is IPersonalAbility12H h ? h.AbilityH : 0;
        return (first, second, hidden);
    }

    /// <summary>The species' gender byte, egg groups and hatch cycles from the generation's own table, or null for Generation 1 (no breeding)
    /// or when the generation does not have the species.</summary>
    internal static (int GenderByte, int Group1, int Group2, int Cycles)? BreedingIds(int generation, int species)
    {
        if (generation < 2 || species < 1 || species > MaxSpecies(generation))
        {
            return null;
        }

        var info = Table(generation).GetFormEntry((ushort)species, 0);
        return (info.Gender, info.EggGroup1, info.EggGroup2, info.HatchCycles);
    }

    /// <summary>The ids (0 = none) of the two items a wild one may hold, first and second slot, from the generation's own table, or null for Generation 1
    /// or when the generation does not have the species.</summary>
    internal static (int First, int Second)? WildItemIds(int generation, int species)
    {
        if (generation < 2 || species < 1 || species > MaxSpecies(generation))
        {
            return null;
        }

        return Table(generation).GetFormEntry((ushort)species, 0) switch
        {
            PersonalInfo2 p => (p.Item1, p.Item2),
            PersonalInfo3 p => (p.Item1, p.Item2),
            PersonalInfo4 p => (p.Item1, p.Item2),
            PersonalInfo5B2W2 p => (p.Item1, p.Item2),
            PersonalInfo6AO p => (p.Item1, p.Item2),
            PersonalInfo7 p => (p.Item1, p.Item2),
            _ => null,
        };
    }

    /// <summary>The species' base stats (HP, Attack, Defense, Sp. Atk, Sp. Def, Speed) from the generation's own table, or null when the generation does not
    /// have the species. Generation 1 has one Special stat: it is returned as both Sp. Atk and Sp. Def.</summary>
    internal static (int Hp, int Atk, int Def, int SpA, int SpD, int Spe)? BaseStats(int generation, int species)
    {
        if (species < 1 || species > MaxSpecies(generation))
        {
            return null;
        }

        var info = Table(generation).GetFormEntry((ushort)species, 0);
        return generation == 1
            ? (info.HP, info.ATK, info.DEF, ((PersonalInfo1)info).SPC, ((PersonalInfo1)info).SPC, info.SPE)
            : (info.HP, info.ATK, info.DEF, info.SPA, info.SPD, info.SPE);
    }

    private static IReadOnlyList<ReferenceStat> Stats(int generation, PersonalInfo info)
    {
        if (generation == 1)
        {
            return [new("HP", info.HP), new("Attack", info.ATK), new("Defense", info.DEF), new("Speed", info.SPE), new("Special", ((PersonalInfo1)info).SPC)];
        }

        return [new("HP", info.HP), new("Attack", info.ATK), new("Defense", info.DEF), new("Sp. Atk", info.SPA), new("Sp. Def", info.SPD), new("Speed", info.SPE)];
    }

    private static List<string> Evolutions(int generation, int species)
    {
        var names = GameInfo.GetStrings("en");
        var tree = EvolutionTree.GetEvolutionTree(Context(generation));
        var max = MaxSpecies(generation);
        var lines = new List<string>();
        var seen = new HashSet<int> { species };

        void Walk(int from, int depth)
        {
            if (depth > 3)
            {
                return;
            }

            foreach (var method in tree.Forward.GetForward((ushort)from, 0).Span)
            {
                if (method.Species is 0 || method.Species > max || !seen.Add(method.Species))
                {
                    continue;
                }

                lines.Add($"{names.specieslist[method.Species]} {HowItEvolves(method, names, generation)}");
                Walk(method.Species, depth + 1);
            }
        }

        Walk(species, 0);
        return lines;
    }

    /// <summary>Gen 1 to 3 evolution trees number items the way those games do; the name list uses the modern numbering.</summary>
    private static string ItemName(int generation, int argument, GameStrings names)
    {
        var id = generation switch
        {
            1 => ItemConverter.GetItemFuture2(Gen1StoneAsGen2(argument)),
            2 => ItemConverter.GetItemFuture2((byte)argument),
            3 => ItemConverter.GetItemFuture3((ushort)argument),
            _ => (ushort)argument,
        };
        return id > 0 && id < names.itemlist.Length ? names.itemlist[id] : "";
    }

    /// <summary>PKHeX has no Gen 1 to modern item table (GetItemFuture1 reads a held-item byte, which is already Gen 2 numbered), and
    /// the only Gen 1 evolution items are the five stones: Gen 1 numbers to Gen 2 ones, probed 15 Oct (Thunder Stone 33 to 23).</summary>
    private static byte Gen1StoneAsGen2(int argument) => argument switch
    {
        10 => 8, // Moon Stone
        32 => 22, // Fire Stone
        33 => 23, // Thunder Stone
        34 => 24, // Water Stone
        47 => 34, // Leaf Stone
        _ => 0,
    };

    internal static string HowItEvolves(EvolutionMethod method, GameStrings names, int generation)
    {
        var how = method.Method.ToString();
        if (EvolveFinder.IsGen2Friendship(method, generation))
        {
            return "with high friendship";
        }

        if (method.Level > 0)
        {
            return $"at level {method.Level}";
        }

        var item = ItemName(generation, method.Argument, names);
        if (how.Contains("Trade", StringComparison.Ordinal))
        {
            return how.Contains("Item", StringComparison.Ordinal) && item.Length > 0 ? $"by trade holding {item}" : "by trade";
        }

        if (how.Contains("UseItem", StringComparison.Ordinal))
        {
            return item.Length > 0 ? $"with {item}" : "with an item";
        }

        if (how.Contains("Friendship", StringComparison.Ordinal))
        {
            return "with high friendship";
        }

        return how == "LevelUp" ? "when it levels up" : "when its conditions are met";
    }

    private static List<ReferenceMove> Moves(int generation, int species)
    {
        var moves = GameInfo.GetStrings("en").movelist;
        var learnset = Source(generation).GetLearnset((ushort)species, 0);
        var all = learnset.GetAllMoves();
        var levels = learnset.GetAllLevels();
        var list = new List<ReferenceMove>();
        for (var i = 0; i < all.Length && i < levels.Length && list.Count < MoveCount; i++)
        {
            list.Add(new ReferenceMove(levels[i], moves[all[i]], MoveFacts.For(generation, all[i])));
        }

        return list;
    }

    private static IPersonalTable Table(int generation) => generation switch
    {
        1 => PersonalTable.RB,
        2 => PersonalTable.C,
        3 => PersonalTable.E,
        4 => PersonalTable.HGSS,
        5 => PersonalTable.B2W2,
        6 => PersonalTable.AO,
        _ => PersonalTable.USUM,
    };

    internal static ILearnSource Source(int generation) => generation switch
    {
        1 => LearnSource1RB.Instance,
        2 => LearnSource2C.Instance,
        3 => LearnSource3E.Instance,
        4 => LearnSource4HGSS.Instance,
        5 => LearnSource5B2W2.Instance,
        6 => LearnSource6AO.Instance,
        _ => LearnSource7USUM.Instance,
    };

    internal static EntityContext Context(int generation) => generation switch
    {
        1 => EntityContext.Gen1,
        2 => EntityContext.Gen2,
        3 => EntityContext.Gen3,
        4 => EntityContext.Gen4,
        5 => EntityContext.Gen5,
        6 => EntityContext.Gen6,
        _ => EntityContext.Gen7,
    };

    /// <summary>Lower-case, accents removed, letters and digits only ("Flabébé" and "flabebe" match; "Mr. Mime" and "mr mime" match).</summary>
    internal static string Fold(string text)
    {
        var builder = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }
}
