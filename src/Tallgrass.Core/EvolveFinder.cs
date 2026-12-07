using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V144-3: what an evolution needs. Only <see cref="Level"/> can be ready from the Pokemon alone; the rest say what is
/// missing (a stone or other item, a trade, high friendship, or a place, move, held item or other condition).</summary>
public enum EvolveKind
{
    Level,
    Item,
    Trade,
    Friendship,
    Other,
}

/// <summary>One way a Pokemon can evolve: into what, how ("at level 16", "with Dawn Stone", "by trade holding King's Rock"), and whether
/// it is ready now (level evolutions whose level the Pokemon has reached).</summary>
public sealed record EvolveStep(int Species, EvolveKind Kind, string How, bool Ready)
{
    public string Name => SpeciesName.GetSpeciesName((ushort)Species, (int)LanguageID.English);

    /// <summary>"Charmeleon at level 16", "Gallade with Dawn Stone".</summary>
    public string Text => $"{Name} {How}";
}

/// <summary>A Pokemon held in a save or the Vault and the evolutions open to it, ready ones first.</summary>
public sealed record EvolveCandidate(TeamPoolMon Mon, int Level, IReadOnlyList<EvolveStep> Steps)
{
    public bool Ready => Steps.Any(s => s.Ready);
}

/// <summary>The matcher's result. <see cref="Ready"/>: at least one level evolution reached. <see cref="Waiting"/>: no evolution ready,
/// but one needs an item, a trade, friendship or another condition. Pokemon still below their evolution level, or that do not evolve,
/// are in neither list; <see cref="Skipped"/> counts files that could not be read (left out, never guessed).</summary>
public sealed record EvolveReport(IReadOnlyList<EvolveCandidate> Ready, IReadOnlyList<EvolveCandidate> Waiting, int Compared, int Skipped);

public static class EvolveFinder
{
    /// <summary>Matches each Pokemon in the pool against PKHeX's evolution table for its own game's generation and form (an Alolan Meowth
    /// needs friendship where a Kanto one evolves at 28). <paramref name="read"/> gives the Pokemon's PKHeX view (<see cref="TeamPool.Pokemon"/>
    /// in the app). Read only: nothing is evolved.</summary>
    public static EvolveReport Find(IEnumerable<TeamPoolMon> pool, Func<TeamPoolMon, PKM?> read)
    {
        var names = GameInfo.GetStrings("en");
        var ready = new List<EvolveCandidate>();
        var waiting = new List<EvolveCandidate>();
        var compared = 0;
        var skipped = 0;
        foreach (var mon in pool.Where(m => m.Species > 0))
        {
            var pk = read(mon);
            if (pk is null || pk.Species == 0 || pk.Format is < PokemonReference.FirstGeneration or > PokemonReference.LastGeneration)
            {
                skipped++;
                continue;
            }

            compared++;
            var steps = Steps(pk, names);
            if (steps.Count == 0)
            {
                continue;
            }

            var candidate = new EvolveCandidate(mon, pk.CurrentLevel, steps);
            (candidate.Ready ? ready : waiting).Add(candidate);
        }

        return new EvolveReport(Order(ready), Order(waiting), compared, skipped);
    }

    private static List<EvolveCandidate> Order(List<EvolveCandidate> list) =>
        [.. list.OrderBy(c => c.Mon.Species).ThenByDescending(c => c.Level).ThenBy(c => c.Mon.Key, StringComparer.OrdinalIgnoreCase)];

    private static List<EvolveStep> Steps(PKM pk, GameStrings names)
    {
        var tree = EvolutionTree.GetEvolutionTree(pk.Context);
        var level = pk.CurrentLevel;
        var steps = new List<EvolveStep>();
        foreach (var method in tree.Forward.GetForward(pk.Species, pk.Form).Span)
        {
            if (method.Species == 0 || !Possible(method, pk, level))
            {
                continue;
            }

            var kind = KindOf(method, pk.Format);
            var how = PokemonReference.HowItEvolves(method, names, pk.Format);
            if (kind == EvolveKind.Friendship)
            {
                how += FriendshipTime(method, pk.Format);
            }
            else if (kind == EvolveKind.Level)
            {
                if (level < method.Level)
                {
                    continue; // not yet: below the evolution level
                }

                how += Condition(method.Method);
            }
            else if (kind == EvolveKind.Other && method.Level > 0)
            {
                how += " when its conditions are met";
            }

            steps.Add(new EvolveStep(method.Species, kind, how, kind == EvolveKind.Level));
        }

        return [.. steps.OrderByDescending(s => s.Ready)];
    }

    /// <summary>False when this Pokemon can never take the branch: wrong gender or form (PKHeX's own check), or Wurmple's personality
    /// value pointing at the other cocoon.</summary>
    internal static bool Possible(EvolutionMethod method, PKM pk, byte level)
    {
        var check = method.Check(pk, Math.Max(level, method.Level), 0, false, EvolutionRuleTweak.Default);
        if (check is EvolutionCheckResult.BadGender or EvolutionCheckResult.BadForm or EvolutionCheckResult.WrongEC)
        {
            return false;
        }

        var silcoon = (pk.EncryptionConstant >> 16) % 10 < 5;
        return method.Method switch
        {
            EvolutionType.LevelUpECl5 => silcoon,
            EvolutionType.LevelUpECgeq5 => !silcoon,
            _ => true,
        };
    }

    /// <summary>V145-2: PKHeX's Gen 2 table stores the friendship evolutions (Pichu, Cleffa, Igglybuff, Togepi, Golbat, Chansey, Eevee
    /// to Espeon and Umbreon) as a level-up at level 0; every real Gen 2 level evolution has a level.</summary>
    internal static bool IsGen2Friendship(EvolutionMethod method, int generation) =>
        generation == 2 && method.Method == EvolutionType.LevelUp && method.Level == 0;

    internal static EvolveKind KindOf(EvolutionMethod method, int generation) =>
        IsGen2Friendship(method, generation) ? EvolveKind.Friendship : KindOf(method.Method);

    /// <summary>" in the day" or " at night" for friendship evolutions tied to the time (Gen 2 says it by species: Espeon, Umbreon).</summary>
    internal static string FriendshipTime(EvolutionMethod method, int generation) => method.Method switch
    {
        EvolutionType.LevelUpFriendshipMorning => " in the day",
        EvolutionType.LevelUpFriendshipNight => " at night",
        _ when generation == 2 && method.Species == 196 => " in the day",
        _ when generation == 2 && method.Species == 197 => " at night",
        _ => "",
    };

    /// <summary>Level evolutions the Pokemon can take on its next level-up; the time of day and Tyrogue's stats are said, not checked.</summary>
    private static EvolveKind KindOf(EvolutionType type) => type switch
    {
        EvolutionType.LevelUp or EvolutionType.LevelUpECl5 or EvolutionType.LevelUpECgeq5 or EvolutionType.LevelUpMale
            or EvolutionType.LevelUpFemale or EvolutionType.LevelUpFormFemale1 or EvolutionType.LevelUpNinjask or EvolutionType.LevelUpATK
            or EvolutionType.LevelUpAeqD or EvolutionType.LevelUpDEF or EvolutionType.LevelUpMorning or EvolutionType.LevelUpNight
            or EvolutionType.LevelUpDusk => EvolveKind.Level,
        EvolutionType.UseItem or EvolutionType.UseItemMale or EvolutionType.UseItemFemale => EvolveKind.Item,
        EvolutionType.Trade or EvolutionType.TradeHeldItem or EvolutionType.TradeShelmetKarrablast => EvolveKind.Trade,
        EvolutionType.LevelUpFriendship or EvolutionType.LevelUpFriendshipMorning or EvolutionType.LevelUpFriendshipNight => EvolveKind.Friendship,
        _ => EvolveKind.Other,
    };

    private static string Condition(EvolutionType type) => type switch
    {
        EvolutionType.LevelUpMorning => " in the day",
        EvolutionType.LevelUpNight => " at night",
        EvolutionType.LevelUpDusk => " at dusk",
        EvolutionType.LevelUpATK => " if Attack is higher than Defense",
        EvolutionType.LevelUpAeqD => " if Attack equals Defense",
        EvolutionType.LevelUpDEF => " if Defense is higher than Attack",
        _ => "",
    };
}
