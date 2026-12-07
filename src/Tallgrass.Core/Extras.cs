namespace Tallgrass.Core;

/// <summary>Task V200-6 (plan V200-5): what the switch diet decided for a catalogue entry. Every entry is exactly one of these.</summary>
public enum FeatureVerdict
{
    /// <summary>Offered with no gate; a setting keeps its own value and default.</summary>
    AlwaysOn,

    /// <summary>Not listed on its own; shown whenever its target is shown (<see cref="Feature.MergedInto"/>).</summary>
    Merged,

    /// <summary>One switch in Settings > Play > Extras; off for a new player.</summary>
    Extra,

    /// <summary>Not shown and not in the Extras list; the code and its tests stay.</summary>
    Retired,
}

/// <summary>Task V200-6: an Extra is either a global on/off key that already existed (switch) or an id in <see cref="AppPrefs.ExtrasOn"/> (row).</summary>
public enum ExtraKind
{
    Switch,
    Row,
}

/// <summary>Task V200-6: one Extra in Settings > Play > Extras.</summary>
public sealed record ExtraInfo(string Id, ExtraKind Kind, string Group, string Label, string Hint);

/// <summary>Task V200-6: the verdict of every catalogue entry (plans/V200-5.md "Every entry"). Entries not named here are always on.</summary>
public static class FeatureVerdicts
{
    /// <summary>The Extras list itself, the merge target of the old Helper tools switch and Reset to classic (it is not a catalogue entry).</summary>
    public const string ExtrasListId = "extras";

    /// <summary>Merged entry -> the entry (or the Extras list) it now follows.</summary>
    public static readonly IReadOnlyDictionary<string, string> Merged = new Dictionary<string, string>
    {
        // into journal
        ["local-badges"] = "journal",
        // into event-gallery
        ["event-received"] = "event-gallery",
        // into living-dex
        ["dex-planner"] = "living-dex",
        ["species-finder"] = "living-dex",
        ["want-list"] = "living-dex",
        ["dex-sheet"] = "living-dex",
        ["dex-forms"] = "living-dex",
        // into team-builder
        ["team-report-card"] = "team-builder",
        ["team-who-can-learn"] = "team-builder",
        ["team-showdown-import"] = "team-builder",
        ["team-picture"] = "team-builder",
        ["team-move-coverage"] = "team-builder",
        ["team-speed-order"] = "team-builder",
        ["damage-try-move"] = "team-builder",
        ["damage-abilities-items"] = "team-builder",
        ["damage-varying-power"] = "team-builder",
        ["damage-battle-conditions"] = "team-builder",
        // into vault
        ["vault-editor"] = "vault",
        ["vault-csv"] = "vault",
        ["vault-filters"] = "vault",
        ["vault-duplicates"] = "vault",
        ["pokemon-compare"] = "vault",
        ["box-tidy"] = "vault",
        ["stat-card"] = "vault",
        ["hyper-training"] = "vault",
        ["vault-stars"] = "vault",
        ["move-reminder"] = "vault",
        ["ability-card"] = "vault",
        ["origin-card"] = "vault",
        // into breeding-tracker
        ["daycare-card"] = "breeding-tracker",
        ["breeding-pairs"] = "breeding-tracker",
        // into link-room
        ["link-last-pair"] = "link-room",
        // into game-boy-printer
        ["prints"] = "game-boy-printer",
        // into extras
        ["helper-tools"] = "extras",
        ["reset-classic"] = "extras",
        // into game-input-options
        ["turbo-input"] = "game-input-options",
        // into pokemon-reference
        ["reference-teachable"] = "pokemon-reference",
        ["reference-catch-odds"] = "pokemon-reference",
        ["reference-matchups"] = "pokemon-reference",
        ["reference-level-stats"] = "pokemon-reference",
        ["reference-training"] = "pokemon-reference",
        ["reference-abilities"] = "pokemon-reference",
        ["reference-breeding"] = "pokemon-reference",
        ["reference-wild-items"] = "pokemon-reference",
        ["reference-natures"] = "pokemon-reference",
        ["reference-finder"] = "pokemon-reference",
        ["reference-finder-sort"] = "pokemon-reference",
        ["reference-finder-threshold"] = "pokemon-reference",
        ["reference-finder-moves"] = "pokemon-reference",
        ["reference-finder-evyield"] = "pokemon-reference",
        ["reference-finder-matchups"] = "pokemon-reference",
        ["reference-finder-bothtypes"] = "pokemon-reference",
        ["reference-finder-copy"] = "pokemon-reference",
        ["reference-finder-csv"] = "pokemon-reference",
        ["reference-finder-recent"] = "pokemon-reference",
        ["reference-finder-evolution"] = "pokemon-reference",
        ["reference-finder-items"] = "pokemon-reference",
        ["reference-move-facts"] = "pokemon-reference",
        ["reference-move-accuracy"] = "pokemon-reference",
        // into save-state
        ["state-timeline"] = "save-state",
        // into soul-link
        ["soul-link-panel"] = "soul-link",
        // into battle-helper
        ["switch-advice"] = "battle-helper",
    };

    public static readonly IReadOnlySet<string> Retired = new HashSet<string> { "stat-characteristic", "link-table", "play-style" };

    public static FeatureVerdict Of(string id) =>
        Merged.ContainsKey(id) ? FeatureVerdict.Merged
        : Retired.Contains(id) ? FeatureVerdict.Retired
        : Extras.Find(id) is not null ? FeatureVerdict.Extra
        : FeatureVerdict.AlwaysOn;

    public static string? MergeTarget(string id) => Merged.TryGetValue(id, out var target) ? target : null;
}

/// <summary>Task V200-6: the 28 Extras (Settings > Play > Extras) and whether each is on. Everything else is always on, merged or retired.</summary>
public static class Extras
{
    public const string GroupCollection = "Pokémon, linking and runs";
    public const string GroupSettings = "Settings and cards";
    public const string GroupGamePage = "Game page";
    public const string GroupPauseMenu = "Pause menu";

    public static readonly IReadOnlyList<ExtraInfo> All =
    [
        new("year-in-review", ExtraKind.Row, GroupCollection, "Year in review", "A shareable picture of your play, under Pokémon."),
        new("ribbon-checklist", ExtraKind.Row, GroupCollection, "Ribbon checklist", "Ribbons a Vault Pokémon holds and can still earn."),
        new("randomize", ExtraKind.Row, GroupCollection, "Randomizer", "Make a shuffled copy of a game from its page."),
        new("couch-mode", ExtraKind.Switch, GroupCollection, "Couch mode", "The Link Room starts with each player on their own pad."),
        new("ds-trade", ExtraKind.Row, GroupCollection, "DS trade", "Trade between two Gen 4 or 5 games in the Link Room."),
        new("link-wifi", ExtraKind.Row, GroupCollection, "Link over home Wi-Fi", "Link two PCs on one network (Game Boy Advance)."),
        new("soul-link", ExtraKind.Switch, GroupCollection, "Soul Link", "Pair two Nuzlocke runs and see linked deaths."),
        new("run-recipes", ExtraKind.Row, GroupCollection, "Run recipes", "Share the rules of a challenge run as a file."),
        new("couch-tournament", ExtraKind.Row, GroupCollection, "Couch tournament", "A bracket and wins table for 3 to 8 people."),
        new("pokewalker", ExtraKind.Row, GroupCollection, "Pokéwalker", "Send a Pokémon for a walk from HeartGold or SoulSilver."),
        new("ui-sounds", ExtraKind.Row, GroupSettings, "Menu sounds", "A soft click as you move around the app."),
        new("screensaver", ExtraKind.Row, GroupSettings, "Screensaver", "Your own screenshots when you are idle."),
        new("theme-packs", ExtraKind.Row, GroupSettings, "Theme packs", "Re-skin the app with a folder of colours and a font."),
        new("session-summary", ExtraKind.Switch, GroupSettings, "Session summary", "A small card when a game closes."),
        new("macro-input", ExtraKind.Row, GroupGamePage, "Macro", "Repeat a button sequence in a game."),
        new("input-recording", ExtraKind.Row, GroupGamePage, "Record and replay", "Record your button presses and play them back."),
        new("memory-watch", ExtraKind.Switch, GroupGamePage, "Memory watch", "Watch up to 8 numbers in a game's memory."),
        new("game-cheats", ExtraKind.Row, GroupGamePage, "Cheat codes", "Add and switch codes on a game's page."),
        new("party-panel", ExtraKind.Row, GroupPauseMenu, "Party panel", "Your party beside the game picture."),
        new("stream-overlay", ExtraKind.Row, GroupPauseMenu, "Stream overlay", "A browser source for OBS on this PC."),
        new("game-boy-printer", ExtraKind.Row, GroupPauseMenu, "Game Boy Printer", "Print from the games that support it."),
        new("nuzlocke", ExtraKind.Row, GroupPauseMenu, "Nuzlocke", "Track a Nuzlocke run's routes and graveyard."),
        new("shiny-hunt", ExtraKind.Row, GroupPauseMenu, "Shiny hunt", "Count encounters or resets for a shiny."),
        new("battle-helper", ExtraKind.Row, GroupPauseMenu, "Battle helper", "Type matchups and switch advice in battle."),
        new("route-helper", ExtraKind.Row, GroupPauseMenu, "Route helper", "What is still to catch on this route."),
        new("training-helper", ExtraKind.Row, GroupPauseMenu, "Training helper", "IVs and EVs of one party member."),
        new("splits", ExtraKind.Row, GroupPauseMenu, "Speedrun splits", "Split times for the games with a split list."),
        new("challenges", ExtraKind.Row, GroupPauseMenu, "Challenges", "Monotype, small team or no evolutions."),
    ];

    public static IReadOnlyList<string> Groups { get; } = [GroupCollection, GroupSettings, GroupGamePage, GroupPauseMenu];

    public static ExtraInfo? Find(string id) => All.FirstOrDefault(e => e.Id == id);

    /// <summary>Whether a catalogue entry is offered now: an Extra by its switch, a merged entry by its target, a retired one never,
    /// everything else always.</summary>
    public static bool IsOn(AppPrefs prefs, string id)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        if (Find(id) is { } extra)
        {
            return extra.Kind == ExtraKind.Switch ? SwitchValue(prefs, id) : prefs.ExtrasOn.Contains(id);
        }

        return FeatureVerdicts.Of(id) switch
        {
            FeatureVerdict.Retired => false,
            FeatureVerdict.Merged => FeatureVerdicts.MergeTarget(id) is { } target && (target == FeatureVerdicts.ExtrasListId || IsOn(prefs, target)),
            _ => true,
        };
    }

    /// <summary>Turns one Extra on or off (a switch Extra writes its own key).</summary>
    public static AppPrefs Set(AppPrefs prefs, string id, bool on)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        var extra = Find(id) ?? throw new ArgumentException($"{id} is not an Extra", nameof(id));
        if (extra.Kind == ExtraKind.Switch)
        {
            return id switch
            {
                "session-summary" => prefs with { SessionSummary = on },
                "memory-watch" => prefs with { MemoryWatch = on },
                "couch-mode" => prefs with { CouchMode = on },
                _ => prefs with { SoulLink = on },
            };
        }

        var rows = prefs.ExtrasOn.Where(r => r != id).ToList();
        if (on)
        {
            rows.Add(id);
        }

        return prefs with { ExtrasOn = Ordered(rows) };
    }

    /// <summary>"Turn all on": every row Extra in <see cref="AppPrefs.ExtrasOn"/> and the 4 switch keys true.</summary>
    public static AppPrefs TurnAllOn(AppPrefs prefs) => All.Aggregate(prefs, (p, e) => Set(p, e.Id, true));

    /// <summary>"Hide all extras": <see cref="AppPrefs.ExtrasOn"/> empty and the 4 switch keys false (the store also clears the pause-menu helpers).</summary>
    public static AppPrefs HideAll(AppPrefs prefs) => All.Aggregate(prefs, (p, e) => Set(p, e.Id, false));

    /// <summary>Row ids in list order, no repeats, unknown ids dropped.</summary>
    public static IReadOnlyList<string> Ordered(IEnumerable<string> ids)
    {
        var set = ids.ToHashSet();
        return [.. All.Where(e => e.Kind == ExtraKind.Row && set.Contains(e.Id)).Select(e => e.Id)];
    }

    private static bool SwitchValue(AppPrefs prefs, string id) => id switch
    {
        "session-summary" => prefs.SessionSummary,
        "memory-watch" => prefs.MemoryWatch,
        "couch-mode" => prefs.CouchMode,
        _ => prefs.SoulLink,
    };
}

/// <summary>Task V200-6: facts read from the library for migration rule 3 (a run, hunt, challenge or cheat the player has going).</summary>
public sealed record SwitchDietFacts(bool NuzlockeActive = false, bool HuntActive = false, bool ChallengeActive = false, bool CheatsEnabled = false);

/// <summary>Task V200-6: the pure part of the switch-diet migration (plans/V200-5.md rules 3, 4 and the global part of 5). An Extra is on
/// after the upgrade exactly when it was visible (or running) before.</summary>
public static class SwitchDietMigration
{
    /// <summary>The migrated prefs (<see cref="AppPrefs.SwitchDiet"/> 1). Style, ComfortFeatures and HelperTools are kept as they were (rollback).</summary>
    public static AppPrefs Plan(AppPrefs prefs, PlayerSettings? player = null, SwitchDietFacts? facts = null, bool clearClassicLook = true)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        player ??= new PlayerSettings();
        facts ??= new SwitchDietFacts();
        var comfort = prefs.ComfortFeatures;
        var helper = prefs.HelperTools;
        bool Own(string id) => id switch
        {
            "ui-sounds" => prefs.UiSounds,
            "screensaver" => prefs.ScreensaverMinutes > 0,
            "theme-packs" => prefs.ThemePackFolder.Length > 0,
            "party-panel" => player.LivePanel,
            "stream-overlay" => player.StreamOverlay,
            "game-boy-printer" => player.GameBoyPrinter,
            "battle-helper" => player.BattleHelper || player.SwitchAdvice,
            "route-helper" => player.RouteHelper,
            "training-helper" => player.TrainingHelper > 0,
            "splits" => player.Splits,
            "nuzlocke" => facts.NuzlockeActive,
            "shiny-hunt" => facts.HuntActive,
            "challenges" => facts.ChallengeActive,
            "game-cheats" => facts.CheatsEnabled,
            _ => false,
        };
        bool OldGate(string id) => FeatureCatalogue.Find(id)?.Kind switch
        {
            FeatureKind.Comfort => comfort,
            FeatureKind.Helper => helper,
            _ => true,
        };

        var rows = Extras.All.Where(e => e.Kind == ExtraKind.Row && (OldGate(e.Id) || Own(e.Id))).Select(e => e.Id);
        var planned = prefs with
        {
            SwitchDiet = 1,
            ExtrasOn = Extras.Ordered(rows),
            SessionSummary = prefs.SessionSummary && prefs.Style != PlayStyle.Classic,
            MemoryWatch = prefs.MemoryWatch && prefs.Style != PlayStyle.Classic,
            CouchMode = prefs.CouchMode && comfort,
            SoulLink = (prefs.SoulLink && comfort) || player.SoulLinkPanel,
        };
        if (!comfort && clearClassicLook)
        {
            // Plan fix (V200-6): palette and border were applied by the Player only for Comfort players; they are always on now, so a
            // Classic player's own choices are cleared and the games look as before (backed up in app-prefs.v1-backup.json).
            planned = planned with { Display = planned.Display with { PaletteGameBoy = null, PaletteGameBoyColor = null, BorderGameBoy = null, BorderGameBoyColor = null, BorderGameBoyAdvance = null, BorderNintendoDS = null, BorderNintendo3DS = null } };
        }

        return planned;
    }

    /// <summary>Rule 5 for one game: with the old gate off, the per-game switches the Player was not applying are cleared, so a Classic
    /// player's games play exactly as before. True when something changed.</summary>
    public static bool ClearUnappliedGameSwitches(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var changed = settings.ComfortInstantText || settings.ComfortRunAnywhere || settings.ComfortSkipIntro || settings.ComfortFastBars || settings.ComfortNoBattleAnimations
            || settings.PaletteOverride is not null || settings.BorderOverride is not null || settings.TurboButtons != TurboChoice.Off || settings.HoldToRun;
        settings.ComfortInstantText = false;
        settings.ComfortRunAnywhere = false;
        settings.ComfortSkipIntro = false;
        settings.ComfortFastBars = false;
        settings.ComfortNoBattleAnimations = false;
        settings.PaletteOverride = null;
        settings.BorderOverride = null;
        settings.TurboButtons = TurboChoice.Off;
        settings.HoldToRun = false;
        return changed;
    }
}
