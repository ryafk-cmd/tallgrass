namespace Tallgrass.Core;

/// <summary>
/// Task V14-2: the live party panel's on/off setting, stepped from the pause menu and remembered in
/// player-settings.json. Off until the player turns it on.
/// </summary>
public sealed class LivePanelSetting(bool on = false)
{
    public bool On { get; private set; } = on;

    public void Toggle() => On = !On;

    public string Label => On ? "On" : "Off";
}

/// <summary>One party row as the panel draws it (Shiny: drawn in gold with a star, task V14-4a): a title line, an HP bar fraction and text, and up to four move names.</summary>
public sealed record LivePanelMon(string Title, double HpFraction, string HpText, IReadOnlyList<string> Moves, bool Shiny = false);

/// <summary>Which helper draws in the second panel column (review M3, V111-8).</summary>
public enum SecondColumn { None, Battle, Route, Nuzlocke, Training }

/// <summary>
/// Task V14-2: turns what the live reader saw into what the panel shows, and refuses to show anything it cannot
/// believe. <see cref="LiveMap.For"/> matches a game by its code only, so a Rev 1 or Rev 2 build of Ruby, Sapphire,
/// FireRed or LeafGreen (other addresses) would be read with Rev 0 addresses; the reader itself only returns null on an
/// impossible party count. The panel therefore checks every value it is about to draw and shows nothing on any failure.
/// </summary>
public static class LivePanelModel
{
    /// <summary>Review M3 (V111-8): which helper owns the second panel column when several are on. A battle foe with advice wins; then
    /// the Route helper, then an active Nuzlocke, then the Training helper (so switching training on never hides another helper's list).</summary>
    public static SecondColumn PickSecondColumn(bool battleOn, bool battleAdvice, bool routeOn, bool trainingOn, bool nuzlockeActive)
    {
        if (battleOn && (battleAdvice || (!routeOn && !trainingOn)))
        {
            return SecondColumn.Battle;
        }

        if (routeOn)
        {
            return SecondColumn.Route;
        }

        if (nuzlockeActive)
        {
            return SecondColumn.Nuzlocke;
        }

        return trainingOn ? SecondColumn.Training : battleOn ? SecondColumn.Battle : SecondColumn.None;
    }

    /// <summary>Highest species id and move id each generation's games can hold.</summary>
    private static (int Species, int Move) Limits(int generation) => generation switch
    {
        1 => (151, 165),
        2 => (251, 251),
        3 => (386, 354),
        4 => (493, 467),
        _ => (0, 0),
    };

    /// <summary>True when every value in the snapshot is possible for that generation (species 1-max, level 1-100,
    /// 1 &lt;= max HP, HP &lt;= max HP, moves in range, at most 16 badges, money 0-999999). An empty party is sane.</summary>
    public static bool IsSane(LiveSnapshot snapshot, int generation) => RejectReason(snapshot, generation) is null;

    /// <summary>Why <see cref="IsSane"/> is false (the first check that fails, e.g. "party mon 1: level 0"), or null when the snapshot is sane.</summary>
    public static string? RejectReason(LiveSnapshot snapshot, int generation)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var (maxSpecies, maxMove) = Limits(generation);
        if (maxSpecies == 0)
        {
            return "generation has no limits";
        }

        if (snapshot.Party.Count > 6)
        {
            return $"party count {snapshot.Party.Count}";
        }

        if (snapshot.BadgeCount is < 0 or > 16)
        {
            return $"badge count {snapshot.BadgeCount}";
        }

        if (snapshot.Money is < 0 or > 999_999)
        {
            return $"money {snapshot.Money}";
        }

        for (var i = 0; i < snapshot.Party.Count; i++)
        {
            var mon = snapshot.Party[i];
            var at = $"party mon {i + 1}: ";
            if (mon.Species < 1 || mon.Species > maxSpecies)
            {
                return $"{at}species {mon.Species}";
            }

            if (mon.Level < 1 || mon.Level > 100)
            {
                return $"{at}level {mon.Level}";
            }

            if (mon.MaxHp < 1 || mon.MaxHp > 999 || mon.Hp < 0 || mon.Hp > mon.MaxHp)
            {
                return $"{at}HP {mon.Hp}/{mon.MaxHp}";
            }

            if (mon.Moves.Length > 4 || mon.Moves.Any(m => m < 1 || m > maxMove))
            {
                return $"{at}moves {string.Join(",", mon.Moves)}";
            }
        }

        return null;
    }

    /// <summary>The rows to draw, or null when the snapshot is missing or fails <see cref="IsSane"/> (the panel then
    /// shows "waiting for game data" instead of a wrong party).</summary>
    public static IReadOnlyList<LivePanelMon>? Rows(LiveSnapshot? snapshot, int generation)
    {
        if (snapshot is null || !IsSane(snapshot, generation))
        {
            return null;
        }

        return [.. snapshot.Party.Select(m => m.Egg
            ? new LivePanelMon("Egg", 1, "Egg", [], false) // V132-7: never print the hidden species
            : new LivePanelMon(
            $"{Shorten(m.SpeciesName, 11)} Lv{m.Level}",
            (double)m.Hp / m.MaxHp,
            m.Hp == 0 ? "FAINTED" : $"HP {m.Hp}/{m.MaxHp}",
            m.MoveNames,
            m.Shiny))];
    }

    /// <summary>The badge/money line under the party.</summary>
    public static string Footer(LiveSnapshot snapshot) => $"Badges {snapshot.BadgeCount}   ${snapshot.Money}";

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max];
}
