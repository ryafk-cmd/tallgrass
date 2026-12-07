namespace Tallgrass.Core;

/// <summary>
/// Task V14-3b: the pause menu's Nuzlocke row (Off / Classic / Hardcore / Custom) and its two-step "End run" row.
/// Off pauses tracking and keeps the run on disk; ending a run erases it, so the row asks twice.
/// </summary>
public sealed class NuzlockeSetting(string mode = "Off")
{
    public static readonly string[] Modes = ["Off", "Classic", "Hardcore", "Custom"];

    public string Mode { get; private set; } = Modes.Contains(mode) ? mode : "Off";

    public bool Active => Mode != "Off";

    /// <summary>The player pressed End run once and has not yet confirmed or moved away.</summary>
    public bool ConfirmingEnd { get; private set; }

    public string Label => Mode;

    public string EndLabel => ConfirmingEnd ? "End run: press again to erase" : "End run";

    public void Cycle(int direction) =>
        Mode = Modes[(Array.IndexOf(Modes, Mode) + direction + Modes.Length) % Modes.Length];

    public void Set(string mode) => Mode = Modes.Contains(mode) ? mode : "Off";

    /// <summary>True on the second press: the run is to be erased now.</summary>
    public bool ConfirmEnd()
    {
        if (!ConfirmingEnd)
        {
            ConfirmingEnd = true;
            return false;
        }

        ConfirmingEnd = false;
        return true;
    }

    public void CancelEnd() => ConfirmingEnd = false;

    /// <summary>V200-33: the four rule switches shown under the row while the mode is Custom, in <see cref="NuzlockeRules"/> order.
    /// "(honour)" marks the one rule the app cannot check by itself.</summary>
    public static readonly IReadOnlyList<string> RuleNames = ["Dupes clause", "First encounter only", "Level caps", "No items in battle (honour)"];

    /// <summary>V200-33: what the Custom switches say now (Preset is always "Custom").</summary>
    public NuzlockeRules CustomRules { get; private set; } = NuzlockeRules.FromPreset("Custom");

    /// <summary>Shows a run's rules on the switches (a recipe's or a saved run's); any other preset is shown as its values.</summary>
    public void SetCustomRules(NuzlockeRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        CustomRules = rules.Preset == "Custom"
            ? rules
            : NuzlockeRules.Custom(
                rules.DupesClause,
                rules.FirstEncounterOnly,
                rules.LevelCaps,
                rules.NoBattleItems,
                rules.ShinyClause,
                rules.GiftStaticClause,
                rules.EvolutionFamilyDupes);
    }

    /// <summary>Flips one switch (index into <see cref="RuleNames"/>). The rules are now the player's own, so a recipe name no longer fits.</summary>
    public void ToggleRule(int index)
    {
        var r = CustomRules;
        CustomRules = NuzlockeRules.Custom(
            index == 0 ? !r.DupesClause : r.DupesClause,
            index == 1 ? !r.FirstEncounterOnly : r.FirstEncounterOnly,
            index == 2 ? !r.LevelCaps : r.LevelCaps,
            index == 3 ? !r.NoBattleItems : r.NoBattleItems,
            r.ShinyClause,
            r.GiftStaticClause,
            r.EvolutionFamilyDupes);
    }

    /// <summary>"Level caps: On" for the pause menu row.</summary>
    public string RuleLabel(int index)
    {
        var r = CustomRules;
        var on = index switch { 0 => r.DupesClause, 1 => r.FirstEncounterOnly, 2 => r.LevelCaps, _ => r.NoBattleItems };
        return $"{RuleNames[index]}: {(on ? "On" : "Off")}";
    }
}

public enum NuzlockeLineKind
{
    Header,
    Normal,
    Dead,
    Warn,
    Dim,
}

/// <summary>One line of the Nuzlocke column: its text (at most 29 characters, the panel's width) and how to colour it.</summary>
public sealed record NuzlockePanelLine(string Text, NuzlockeLineKind Kind);

/// <summary>Task V14-3b: what the Nuzlocke column of the live panel says about a run.</summary>
public static class NuzlockePanelModel
{
    public const int Width = 29;

    /// <summary>"Route 101" when <paramref name="liveMapId"/> (the game's live map id) has a name table that knows the map (V14-7b);
    /// else "Map 5" for a Gen 1 map ("0:5"), "Map 3.5" for a group and number; "start" for the opening party. The stored key never changes.</summary>
    public static string RouteName(string mapKey, string? liveMapId = null)
        => MapNames.For(liveMapId, mapKey) ?? MapNames.IdText(mapKey);

    /// <summary>The column, top to bottom, in at most <paramref name="maxLines"/> lines: title (and run state), level cap,
    /// rule labels, graveyard count with names, then the most recent routes that still fit.</summary>
    public static IReadOnlyList<NuzlockePanelLine> Lines(NuzlockeState state, int maxLines, NuzlockeBossStatus? boss = null, string? liveMapId = null, CatchAnswer? catchAnswer = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        List<NuzlockePanelLine> head =
        [
            new($"NUZLOCKE {state.Rules.Preset.ToUpperInvariant()}", NuzlockeLineKind.Header),
        ];
        if (catchAnswer is not null)
        {
            // V200-34: during a wild battle, right under the title, so it is the first thing read.
            head.Add(new(Clip(catchAnswer.Question), NuzlockeLineKind.Header));
            head.Add(new(Clip(catchAnswer.Text), catchAnswer.Verdict switch
            {
                CatchVerdict.Allowed => NuzlockeLineKind.Normal,
                CatchVerdict.NotAllowed => NuzlockeLineKind.Dead,
                _ => NuzlockeLineKind.Warn,
            }));
            if (catchAnswer.Hint is { } hint)
            {
                head.Add(new(hint, NuzlockeLineKind.Dim));
            }
        }

        if (state.Failed)
        {
            head.Add(new("RUN FAILED (whiteout)", NuzlockeLineKind.Warn));
        }

        head.Add(new(
            state.LevelCap is { } cap ? Clip(boss is null ? $"Level cap: {cap}" : $"Level cap: {cap} ({boss.Next.Name})") : "Level cap: none yet",
            NuzlockeLineKind.Normal));
        if (boss is { BaseGame: true })
        {
            head.Add(new("Base game cap; may differ", NuzlockeLineKind.Dim));
        }

        if (boss?.Warning is { } warning)
        {
            head.Add(new(Clip($"BOSS: {warning}"), NuzlockeLineKind.Warn));
        }
        if (state.Rules.NoBattleItems)
        {
            head.Add(new("No items in battle (honour)", NuzlockeLineKind.Dim));
        }

        var dead = state.Mons.Where(m => !m.Alive).ToList();
        head.Add(new($"Graveyard: {dead.Count}", dead.Count > 0 ? NuzlockeLineKind.Dead : NuzlockeLineKind.Dim));
        const int namesShown = 6;
        foreach (var mon in dead.Take(namesShown))
        {
            head.Add(new(Clip(mon.DiedAtLevel > 0 ? $" Lv{mon.DiedAtLevel} {mon.SpeciesName}" : $" {mon.SpeciesName}"), NuzlockeLineKind.Dead)); // V200-32: a hand-added catch may have no level
        }

        if (dead.Count > namesShown)
        {
            head.Add(new($" +{dead.Count - namesShown} more", NuzlockeLineKind.Dim));
        }

        head.Add(new("Routes", NuzlockeLineKind.Header));
        var routes = state.Routes
            .Select(r => new NuzlockePanelLine(
                Clip(r.Failed ? $" {RouteName(r.MapKey, liveMapId)}: failed" : $" {RouteName(r.MapKey, liveMapId)}: {(r.SpeciesName.Length > 0 ? r.SpeciesName : "used")}"),
                r.Failed ? NuzlockeLineKind.Warn : NuzlockeLineKind.Normal))
            .ToList();
        if (routes.Count == 0)
        {
            routes.Add(new(" none yet", NuzlockeLineKind.Dim));
        }

        var room = Math.Max(1, maxLines - head.Count);
        if (routes.Count > room)
        {
            routes = [.. routes.Skip(routes.Count - room)];
        }

        return [.. head.Concat(routes).Take(Math.Max(1, maxLines))];
    }

    private static string Clip(string text) => text.Length <= Width ? text : text[..Width];
}
