namespace Tallgrass.Core;

public enum BattleKind { Wild, Trainer }

public enum BattleOutcome { Won, Caught, Fled, Lost }

/// <summary>One finished battle (task V136-4). Foe is set for wild battles whose foe was read; LevelUps holds "Name Lv N" for party members that grew.</summary>
public sealed record BattleRecap(BattleKind Kind, LiveFoe? Foe, BattleOutcome Outcome, int Standing, int PartySize, IReadOnlyList<string> LevelUps)
{
    public string Summary()
    {
        var who = Kind == BattleKind.Trainer
            ? "a trainer"
            : Foe is null ? "a wild Pokémon" : $"wild {(Foe.Shiny ? "shiny " : "")}{Foe.SpeciesName} Lv {Foe.Level}";
        var head = Outcome switch
        {
            BattleOutcome.Won => "Beat " + who,
            BattleOutcome.Caught => "Caught " + who,
            BattleOutcome.Fled => "Got away from " + who,
            _ => "Lost to " + who,
        };
        var text = $"{head} · {Standing} of {PartySize} standing";
        return LevelUps.Count == 0 ? text : text + " · " + string.Join(", ", LevelUps);
    }
}

/// <summary>
/// Task V136-4: watches the polled battle state of a Gen 1-3 game and returns a <see cref="BattleRecap"/> on the poll where a battle ends.
/// Pure: it only compares snapshots the live readers already produce. A recap is made only when the outcome is proven by the party
/// (see plans/V136-4.md); a missing read, a battle first seen from its middle or an unprovable result gives no recap, never a wrong one.
/// </summary>
public sealed class BattleRecapDetector
{
    private IReadOnlyList<LivePartyMon>? _baseline;
    private bool _inBattle;
    private bool _wild;
    private LiveFoe? _foe;
    private IReadOnlyList<LivePartyMon>? _start;

    /// <summary>The game jumped in time (state load, rewind, reset): forget the battle and the party baseline so the jump is never read as a battle ending.</summary>
    public void Reset()
    {
        _inBattle = false;
        _wild = false;
        _foe = null;
        _start = null;
        _baseline = null;
    }

    public BattleRecap? Observe(LiveEncounterSnapshot? encounter, LiveSnapshot? snapshot)
    {
        if (encounter is null || snapshot is null)
        {
            return null;
        }

        if (encounter.InBattle)
        {
            if (!_inBattle)
            {
                _inBattle = true;
                _wild = false;
                _foe = null;
                _start = _baseline;
            }

            _wild |= encounter.Wild;
            _foe ??= encounter.Foe;
            return null;
        }

        BattleRecap? recap = null;
        if (_inBattle && _start is not null)
        {
            recap = Evaluate(snapshot, _start, _wild ? BattleKind.Wild : BattleKind.Trainer, _foe);
        }

        _inBattle = false;
        _start = null;
        _baseline = snapshot.Party;
        return recap;
    }

    private static BattleRecap? Evaluate(LiveSnapshot after, IReadOnlyList<LivePartyMon> before, BattleKind kind, LiveFoe? foe)
    {
        var generation = LiveMap.All.FirstOrDefault(m => m.Id == after.GameId)?.Generation ?? 0;
        if (generation is < 1 or > 3)
        {
            return null;
        }

        var party = after.Party.Where(m => !m.Egg).ToList();
        var standing = party.Count(m => m.Hp > 0);
        if (party.Count == 0 || !before.Any(m => !m.Egg && m.Hp > 0))
        {
            return null;
        }

        BattleRecap Make(BattleOutcome outcome, IReadOnlyList<string>? levelUps = null) =>
            new(kind, kind == BattleKind.Wild ? foe : null, outcome, standing, party.Count, levelUps ?? []);

        if (standing == 0)
        {
            return Make(BattleOutcome.Lost);
        }

        if (kind == BattleKind.Wild && foe is not null && after.Party.Count == before.Count + 1 && after.Party[^1].Species == foe.Species)
        {
            return Make(BattleOutcome.Caught);
        }

        if (after.Party.Count != before.Count || !SameSpecies(after.Party, before))
        {
            return null;
        }

        var expAfter = after.Party.Sum(m => (long)m.Exp);
        var expBefore = before.Sum(m => (long)m.Exp);
        if (expAfter > expBefore)
        {
            return Make(BattleOutcome.Won, LevelUps(before, after.Party));
        }

        if (kind == BattleKind.Wild && generation != 2 && expAfter == expBefore && after.Party.Count < 6
            && party.Any(m => m.Hp > 0 && m.Level < 100))
        {
            return Make(BattleOutcome.Fled);
        }

        return null;
    }

    private static bool SameSpecies(IReadOnlyList<LivePartyMon> a, IReadOnlyList<LivePartyMon> b) =>
        a.Select(m => m.Species).Order().SequenceEqual(b.Select(m => m.Species).Order());

    private static List<string> LevelUps(IReadOnlyList<LivePartyMon> before, IReadOnlyList<LivePartyMon> after)
    {
        var ups = new List<string>();
        foreach (var mon in after)
        {
            if (mon.Egg || after.Count(m => m.Species == mon.Species) != 1)
            {
                continue;
            }

            var old = before.First(m => m.Species == mon.Species);
            if (mon.Level > old.Level)
            {
                ups.Add($"{mon.SpeciesName} Lv {mon.Level}");
            }
        }

        return ups;
    }
}
