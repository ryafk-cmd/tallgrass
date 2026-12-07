namespace Tallgrass.Core;

/// <summary>Task V17-1b: the one-question first-run answer ("How do you like to play?"). It only sets defaults for the helper and comfort
/// switches; every switch stays changeable on its own later.</summary>
public enum PlayStyle
{
    /// <summary>The games as they were: every helper and comfort switch off.</summary>
    Classic,

    /// <summary>Comfort features on (for example faster text), no helper overlays.</summary>
    Comfortable,

    /// <summary>Comfort features and helper tools (party panel, Nuzlocke and shiny hunt rows in the pause menu) on.</summary>
    Helper,
}

/// <summary>Task V17-3: which look the app uses. System follows the Windows light/dark setting.</summary>
public enum ThemeChoice
{
    System,
    Light,
    Dark,
    /// <summary>Task V125-3: black ground, white text, yellow accent and white control edges (Palette/Colours.axaml HighContrast).</summary>
    HighContrast,
}

/// <summary>Task V17-5a: how big the app's text is. Normal is today's size; the others scale every font in the window.</summary>
public enum TextSizeChoice
{
    Normal,
    Large,
    Larger,
}

public static class TextScale
{
    public static double For(TextSizeChoice choice) => choice switch
    {
        TextSizeChoice.Large => 1.15,
        TextSizeChoice.Larger => 1.3,
        _ => 1.0,
    };
}

/// <summary>What the library window remembers about the person (task V17-1b), in app-prefs.json in the library root.
/// <see cref="Style"/> is null until the first-run question is answered.</summary>
public sealed record AppPrefs
{
    public PlayStyle? Style { get; init; }

    /// <summary>Helper tools (party panel, Nuzlocke, shiny hunt) show in the pause menu. Off for Classic and Comfortable.</summary>
    public bool HelperTools { get; init; }

    /// <summary>Comfort features are on. The comfort features themselves arrive from v1.9; each of them will follow this switch.</summary>
    public bool ComfortFeatures { get; init; }

    /// <summary>The version whose "New in this update" card was last shown (or skipped because the person is brand new).</summary>
    public string LastSeenVersion { get; init; } = "";

    /// <summary>Light, dark or follow Windows (task V17-3). Not part of a play style: choosing or resetting a style keeps it.
    /// Hub dark is the default (V17-4a); a file that already stores a choice keeps it.</summary>
    public ThemeChoice Theme { get; init; } = ThemeChoice.Dark;

    /// <summary>Text size (task V17-5a). Like Theme, not part of a play style: choosing or resetting a style keeps it.</summary>
    public TextSizeChoice TextSize { get; init; }

    /// <summary>Screen filters and upscaling per system (task V19-5). Like Theme, not part of a play style: the default is the classic look.</summary>
    public DisplayPrefs Display { get; init; } = new();

    /// <summary>Where PKHeX.exe is (task V17-4e3), for the Collection's "Open in PKHeX" button. Empty = not set. Not part of a play style.</summary>
    public string PkhexPath { get; init; } = "";

    /// <summary>Task V17-4g3: the big-screen TV home (cards, console pills, controller driven) replaces the Play page. Off by default; not part of a play style.</summary>
    public bool TvMode { get; init; }

    /// <summary>Task V115-QA6: Reduce Motion. Every theme motion token is zero and pages change without a fade. Off by default; a display
    /// setting like TvMode, so a play style or Reset to classic keeps it.</summary>
    public bool ReduceMotion { get; init; }

    /// <summary>Task V125-1: draw the window ground with the Windows 11 Mica backdrop instead of the solid Tallgrass ground. A display setting
    /// like ReduceMotion (a play style or Reset to classic keeps it), off by default; Reduce motion and Windows high contrast force the solid ground.</summary>
    public bool MicaBackdrop { get; init; }

    /// <summary>Task V125-2: colour-blind-safe marks: every Pokemon type also shows its own shape and a two-letter code, and HP bands also read as a word.
    /// A display setting like ReduceMotion (a play style or Reset to classic keeps it), off by default.</summary>
    public bool ColourSafeMarks { get; init; }

    /// <summary>Task V125-5: the first-run tour and the "New in this update" card appear on Home by themselves. On by default (it is
    /// onboarding, not a helper); turning it off hides both, and About still reopens them. Kept by a play style and Reset to classic.</summary>
    public bool IntroCards { get; init; } = true;

    /// <summary>Task V125-5: the first-run tour has not been finished or skipped yet. Set when the first-run question is answered for the
    /// first time, so someone who already had a play style before 1.25 never gets the tour; cleared by <c>FinishTour</c>.</summary>
    public bool TourPending { get; init; }

    /// <summary>Task V200-16: the 3-screen first run (welcome, games, controller) has not been finished or skipped. Set only by the
    /// start-up upgrade for a new install (no prefs file and no games); an existing install never gets it. Cleared by <c>FinishFirstRun</c>.</summary>
    public bool FirstRunPending { get; init; }

    /// <summary>Task V200-17: Big Picture (the TV screen) was offered once, the first time a controller was found in the desktop window.
    /// Never offered again after that; the Settings switch stays.</summary>
    public bool BigPictureOffered { get; init; }

    /// <summary>Task V115-S3: soft menu sounds on controller and keyboard moves. A comfort switch, off by default and off after Reset to classic.</summary>
    public bool UiSounds { get; init; }

    /// <summary>Task V200-17 (look rule 12): the player has set the Menu sounds switch at least once. Until then Big Picture plays its focus
    /// and select sounds; after that the switch decides there too (<see cref="BigPictureSoundsOn"/>).</summary>
    public bool UiSoundsChosen { get; init; }

    /// <summary>Whether Big Picture plays menu sounds: on until the player turns the Menu sounds switch off.</summary>
    public bool BigPictureSoundsOn() => UiSounds || !UiSoundsChosen;

    /// <summary>Task V115-S3: a light controller pulse on controller menu moves. A comfort switch, off by default and off after Reset to classic.</summary>
    public bool UiRumble { get; init; }

    /// <summary>Task V133-2: a text box opens a controller-driven on-screen keyboard when A is pressed on it. Null = follow TV mode (on in TV
    /// mode, off otherwise, so off for Classic); an explicit choice is kept when a style is chosen and cleared by Reset to classic.
    /// Read it through <see cref="OnScreenKeyboardOn"/>.</summary>
    public bool? OnScreenKeyboard { get; init; }

    /// <summary>Whether the on-screen keyboard is on now: the player's choice, else TV mode.</summary>
    public bool OnScreenKeyboardOn() => OnScreenKeyboard ?? TvMode;

    /// <summary>Task V115-S4: minutes of idle before the screensaver shows the player's captures; 0 is Off. A comfort choice, off by default and off after Reset to classic.</summary>
    public int ScreensaverMinutes { get; init; }

    /// <summary>Task V135-1: days between automatic whole-library backups (<see cref="ScheduledBackup"/>); 0 is Off. Task V200-24 (A5): on by
    /// default (every 3 days) and kept by Reset to classic and Choose.</summary>
    public int AutoBackupDays { get; init; } = ScheduledBackup.DefaultDays;

    /// <summary>Task V200-24 (A5): true once the player picked the backup interval in Settings, so a chosen Off is never turned on by
    /// <see cref="AppPrefsStore.UpgradeAutoBackupDefault"/>.</summary>
    public bool AutoBackupChosen { get; init; }

    /// <summary>Review follow-up 4 (V200-24): the library path whose automatic-backup refusal (say, a library in a cloud-sync folder) was
    /// already shown at start, so it is not shown again at every start; Settings > Library keeps saying it. "" = none shown yet.</summary>
    public string AutoBackupRefusalShownFor { get; init; } = "";

    /// <summary>Task V135-1: how many automatic backups to keep (<see cref="ScheduledBackup.KeepChoices"/>). Kept by Reset to classic.</summary>
    public int AutoBackupKeep { get; init; } = ScheduledBackup.DefaultKeep;

    /// <summary>Task V135-1: the local folder automatic backups go to; "" = the default beside the library. Kept by Reset to classic.</summary>
    public string AutoBackupFolder { get; init; } = "";

    /// <summary>Task V135-4: minutes of play before the Player warns and closes the game (<see cref="PlayTimeLimit"/>); 0 is Off. A comfort choice,
    /// off by default and off after Reset to classic.</summary>
    public int PlayLimitMinutes { get; init; }

    /// <summary>Task V135-4: the limit counts the whole day (all games) instead of each play session. Kept with the length.</summary>
    public bool PlayLimitDaily { get; init; }

    /// <summary>Task V119-7: game covers follow the newest screenshot the player took of each game (<see cref="LivingCover"/>). A comfort switch, off by default and off after Reset to classic.</summary>
    public bool LivingCovers { get; init; }

    /// <summary>Task V119-9: folder name of the chosen theme pack under the library's themes folder (<see cref="ThemePacks"/>); "" = the built-in look.
    /// A comfort choice: off by default and off after Reset to classic.</summary>
    public string ThemePackFolder { get; init; } = "";

    /// <summary>Task V113-5: the Link Room starts its window in couch mode (each player on their own controller). Off by default; like
    /// TvMode it is an explicit choice, so a play style or Reset to classic keeps it.</summary>
    public bool CouchMode { get; init; }

    /// <summary>Task V113-7: the Soul Link page is switched on (pair two Nuzlocke runs and see linked deaths). Off by default; an explicit
    /// choice like CouchMode, so a play style or Reset to classic keeps it.</summary>
    public bool SoulLink { get; init; }

    /// <summary>Task V136-3: the Memory watch switch (Settings > Advanced). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="MemoryWatchOn"/> is what the game page and the Player read.</summary>
    public bool MemoryWatch { get; init; }

    /// <summary>Task V136-7: the Next goal card switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="NextGoalOn"/> is what the game page reads.</summary>
    public bool NextGoal { get; init; }

    /// <summary>Task V137-2: the Berry timers card switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="BerryTimersOn"/> is what the game page reads.</summary>
    public bool BerryTimers { get; init; }

    /// <summary>The Berry timers card is offered on the game page: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool BerryTimersOn => Extras.IsOn(this, "berry-timers"); // V200-6: always on (plan V200-5 rule 6); the BerryTimers key is kept in the file, unread

    /// <summary>The Next goal card is offered on the game page: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool NextGoalOn => Extras.IsOn(this, "next-goal"); // V200-6: always on (plan V200-5 rule 6); the NextGoal key is kept in the file, unread

    /// <summary>The Memory watch card and WATCH tab are offered: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool MemoryWatchOn => MemoryWatch; // V200-6: a switch Extra (the migration folded the old Classic rule into the key)

    /// <summary>Task V136-5: the Battle recap switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="BattleRecapOn"/> is what the Journal and the Player read.</summary>
    public bool BattleRecap { get; init; }

    /// <summary>One Journal line per finished battle is written and shown: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool BattleRecapOn => Extras.IsOn(this, "battle-recap"); // V200-6: always on (plan V200-5 rule 6); the BattleRecap key is kept in the file, unread

    /// <summary>Task V138-3: days away before a game page offers the Welcome-back recap (<see cref="WelcomeBack.DefaultDays"/> = 3; read it
    /// through <see cref="WelcomeBack.NormaliseDays"/>, so a hand-edited value stays in 1 to 30).</summary>
    public int WelcomeBackDays { get; init; } = WelcomeBack.DefaultDays;

    /// <summary>Task V138-4: the Welcome-back recap switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="WelcomeBackOn"/> is what the game page reads.</summary>
    public bool WelcomeBackRecap { get; init; }

    /// <summary>The recap card is offered on a game page: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool WelcomeBackOn => Extras.IsOn(this, "welcome-back"); // V200-6: always on (plan V200-5 rule 6); the WelcomeBackRecap key is kept in the file, unread

    /// <summary>Task V139-2: the Weekday events card switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="WeekdayEventsOn"/> is what the game page reads.</summary>
    public bool WeekdayEvents { get; init; }

    /// <summary>The Weekday events card is offered on the game page: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool WeekdayEventsOn => Extras.IsOn(this, "weekday-events"); // V200-6: always on (plan V200-5 rule 6); the WeekdayEvents key is kept in the file, unread

    /// <summary>Task V142-4: the Home page Today card switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="TodayCardOn"/> is what the Home page reads.</summary>
    public bool TodayCard { get; init; }

    /// <summary>The Today card is offered on Home: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool TodayCardOn => Extras.IsOn(this, "today-card"); // V200-6: always on (plan V200-5 rule 6); the TodayCard key is kept in the file, unread

    /// <summary>Task V139-4: the Legendary checklist card switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="LegendaryChecklistOn"/> is what the game page reads.</summary>
    public bool LegendaryChecklist { get; init; }

    /// <summary>The Legendary checklist card is offered on the game page: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool LegendaryChecklistOn => Extras.IsOn(this, "legendary-checklist"); // V200-6: always on (plan V200-5 rule 6); the LegendaryChecklist key is kept in the file, unread

    /// <summary>Task V140-5: the "Missing TMs and key items" card switch (Settings > Play). Not carried over by a play style or Reset to
    /// classic, so Classic always starts with it off; <see cref="MissingItemsCardOn"/> is what the game page reads.</summary>
    public bool MissingItemsCard { get; init; }

    /// <summary>The "Missing TMs and key items" card is offered on the game page: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool MissingItemsCardOn => Extras.IsOn(this, "missing-items"); // V200-6: always on (plan V200-5 rule 6); the MissingItemsCard key is kept in the file, unread

    /// <summary>Task V140-3: the "Know your opponent" block switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="BossPreviewOn"/> is what the game page reads.</summary>
    public bool BossPreview { get; init; }

    /// <summary>The "Know your opponent" block is offered on the game page: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool BossPreviewOn => Extras.IsOn(this, "boss-preview"); // V200-6: always on (plan V200-5 rule 6); the BossPreview key is kept in the file, unread

    /// <summary>Task V138-2: the Session summary switch (Settings > Play). Not carried over by a play style or Reset to classic, so
    /// Classic always starts with it off; <see cref="SessionSummaryOn"/> is what the library window reads when a game closes.</summary>
    public bool SessionSummary { get; init; }

    /// <summary>The summary card is shown when a game closes: the switch is on and the play style is not Classic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SessionSummaryOn => SessionSummary; // V200-6: a switch Extra (the migration folded the old Classic rule into the key)

    /// <summary>Task V116-1: the two games (library file names) and the mode the Link Room last started, so it reopens with them. Null =
    /// nothing remembered. Not a switch: Reset to classic clears it, choosing a style keeps it.</summary>
    public LinkPairMemory? LastLinkPair { get; init; }

    /// <summary>Task V116-1: the two Nuzlocke runs (game ids) the Soul Link page last paired. Cleared by Reset to classic like <see cref="LastLinkPair"/>.</summary>
    public SoulLinkRunsMemory? LastSoulLinkRuns { get; init; }

    /// <summary>Task V200-6: the switch-diet marker. 0 = written by 1.x (Style, ComfortFeatures and HelperTools still decide), 1 = migrated.</summary>
    public int SwitchDiet { get; init; }

    /// <summary>Task V200-6: the row Extras that are on (<see cref="Extras"/>); the 4 switch Extras keep their own keys.</summary>
    public IReadOnlyList<string> ExtrasOn { get; init; } = [];

    /// <summary>The preferences a style stands for; the single place that says what Classic, Comfortable and Helper mean.</summary>
    public static AppPrefs For(PlayStyle style, string lastSeenVersion = "") => new()
    {
        Style = style,
        HelperTools = style == PlayStyle.Helper,
        ComfortFeatures = style is PlayStyle.Comfortable or PlayStyle.Helper,
        LastSeenVersion = lastSeenVersion,
    };

    /// <summary>The names of the fields <see cref="KeptByReset"/> carries over (tests read it).</summary>
    public static readonly IReadOnlyList<string> KeptByResetFields =
    [
        nameof(Theme), nameof(TextSize), nameof(Display), nameof(PkhexPath), nameof(TvMode), nameof(ReduceMotion), nameof(MicaBackdrop),
        nameof(ColourSafeMarks), nameof(IntroCards), nameof(AutoBackupKeep), nameof(AutoBackupFolder), nameof(TourPending),
        nameof(AutoBackupDays), nameof(AutoBackupChosen),
    ];

    /// <summary>V200-13: what both "start again" paths (first-run <c>Choose</c> and Reset to classic) keep from <paramref name="from"/>: the
    /// look, display, PKHeX path, TV mode, intro cards, backup place and the tour flag. Everything else comes from <paramref name="to"/>.</summary>
    public static AppPrefs KeptByReset(AppPrefs from, AppPrefs to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        return to with
        {
            Theme = from.Theme, TextSize = from.TextSize, Display = from.Display, PkhexPath = from.PkhexPath, TvMode = from.TvMode,
            ReduceMotion = from.ReduceMotion, MicaBackdrop = from.MicaBackdrop, ColourSafeMarks = from.ColourSafeMarks, IntroCards = from.IntroCards,
            AutoBackupKeep = from.AutoBackupKeep, AutoBackupFolder = from.AutoBackupFolder, TourPending = from.TourPending,
            AutoBackupDays = from.AutoBackupDays, AutoBackupChosen = from.AutoBackupChosen,
        };
    }
}

/// <summary>The Link Room's last pair: library file names of Game 1 and Game 2, and whether it was a Battle (else Trade).</summary>
public sealed record LinkPairMemory(string GameA, string GameB, bool Battle);

/// <summary>The Soul Link page's last pair of Nuzlocke runs (game ids).</summary>
public sealed record SoulLinkRunsMemory(string RunA, string RunB);

/// <summary>Persists <see cref="AppPrefs"/> in app-prefs.json (the same schema-versioned one-file pattern as player-settings.json;
/// a damaged file is quarantined and read as "not asked yet").</summary>
public sealed class AppPrefsStore(string libraryRoot)
{
    public const string FileName = "app-prefs.json";

    public string Path { get; } = System.IO.Path.Combine(libraryRoot, FileName);

    public const string BackupFileName = "app-prefs.v1-backup.json";

    /// <summary>Task V200-6: a file not yet migrated (<see cref="AppPrefs.SwitchDiet"/> 0, a 1.x file or one a test wrote with
    /// <see cref="Choose"/>) is read through <see cref="SwitchDietMigration.Plan"/> in memory, so every reader sees the Extras the old
    /// style stood for. The marker stays 0, so <see cref="UpgradeSwitchDiet"/> still runs the full migration once.</summary>
    public AppPrefs Read()
    {
        return Effective(ReadRaw());
    }

    private static AppPrefs Effective(AppPrefs raw) =>
        raw.SwitchDiet >= 1 ? raw : SwitchDietMigration.Plan(raw, clearClassicLook: false) with { SwitchDiet = 0 };

    /// <summary>The file as it is, with no in-memory migration.</summary>
    public AppPrefs ReadRaw() =>
        File.Exists(Path) ? ManifestRecovery.ReadOrQuarantine(Path, new AppPrefs()) ?? new AppPrefs() : new AppPrefs();

    /// <summary>Task V200-6: the one-time switch-diet migration (plans/V200-5.md rules 1-8), at App start. A no-op once
    /// <see cref="AppPrefs.SwitchDiet"/> is 1. <paramref name="version"/> is what a brand-new player marks as seen (rule 1).</summary>
    public AppPrefs UpgradeSwitchDiet(PlayerSettingsStore player, GameSettingsStore games, IReadOnlyList<LibraryEntry> entries, string version)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(games);
        ArgumentNullException.ThrowIfNull(entries);
        return StateLock.Run(Path, () =>
        {
            var exists = File.Exists(Path);
            var raw = ReadRaw();
            if (exists && raw.SwitchDiet >= 1)
            {
                return raw;
            }

            var backup = System.IO.Path.Combine(libraryRoot, BackupFileName);
            if (exists && !File.Exists(backup))
            {
                File.Copy(Path, backup); // rule 2: once, never overwritten
            }

            if (!exists || raw.Style is null)
            {
                // Rule 1: never answered. What Choose(Comfortable) does today, with no Extra on.
                // V200-16: a new install (no file, no games) gets the 3-screen first run instead of the Home tour.
                var newInstall = !exists && entries.Count == 0;
                var fresh = ChooseCore(PlayStyle.Comfortable, version) with { SwitchDiet = 1, ExtrasOn = [], SessionSummary = false, MemoryWatch = false, CouchMode = false, SoulLink = false };
                if (newInstall)
                {
                    fresh = fresh with { FirstRunPending = true, TourPending = false };
                }

                Save(fresh);
                return fresh;
            }

            var planned = SwitchDietMigration.Plan(raw, player.Read(), ReadFacts(entries));
            if (!raw.ComfortFeatures)
            {
                // Rule 5: the per-game switches the Player was not applying are cleared (each changed file backed up first).
                foreach (var entry in entries)
                {
                    var romPath = System.IO.Path.Combine(libraryRoot, entry.LibraryFileName);
                    var settingsPath = games.PathFor(romPath);
                    if (!File.Exists(settingsPath))
                    {
                        continue;
                    }

                    var settings = games.Read(romPath);
                    if (SwitchDietMigration.ClearUnappliedGameSwitches(settings))
                    {
                        var gameBackup = System.IO.Path.ChangeExtension(settingsPath, ".v1-backup");
                        if (!File.Exists(gameBackup))
                        {
                            File.Copy(settingsPath, gameBackup);
                        }

                        games.Save(romPath, settings);
                    }
                }
            }

            Save(planned);
            return planned;
        });
    }

    /// <summary>Rule 3's running things: an active Nuzlocke run, shiny hunt or challenge in any game, or any game with a cheat switched on.</summary>
    private SwitchDietFacts ReadFacts(IReadOnlyList<LibraryEntry> entries)
    {
        static IEnumerable<string> Ids(string folder) =>
            Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.json").Select(f => System.IO.Path.GetFileNameWithoutExtension(f)) : [];
        var nuzlocke = new NuzlockeStore(libraryRoot);
        var shiny = new ShinyHuntStore(libraryRoot);
        var challenges = new ChallengeStore(libraryRoot);
        var cheats = new GameCheatsStore(libraryRoot);
        return new SwitchDietFacts(
            Ids(nuzlocke.FolderPath).Any(id => nuzlocke.Read(id) is { Active: true }),
            Ids(shiny.FolderPath).Any(id => shiny.Read(id) is { Active: true }),
            Ids(challenges.FolderPath).Any(id => challenges.Read(id) is { Active: true }),
            entries.Any(e => cheats.Enabled(System.IO.Path.Combine(libraryRoot, e.LibraryFileName)).Count > 0));
    }

    /// <summary>Task V200-6: an Extras change starts from what the player sees (the migrated view), so an unmigrated file keeps the Extras its old style stood for.</summary>
    private AppPrefs UpdateSeen(Func<AppPrefs, AppPrefs> change) => StateLock.Run(Path, () =>
    {
        var prefs = change(Read());
        Save(prefs);
        return prefs;
    });

    /// <summary>Task V200-6: one switch in Settings > Play > Extras. A 2.0 choice, so the file counts as migrated.</summary>
    public AppPrefs SetExtra(string id, bool on) => UpdateSeen(p => Extras.Set(p, id, on) with { SwitchDiet = 1 });

    /// <summary>Task V200-6: "Turn all on" sets all 28 Extras.</summary>
    public AppPrefs TurnAllExtrasOn() => UpdateSeen(p => Extras.TurnAllOn(p) with { SwitchDiet = 1 });

    /// <summary>Task V200-6: "Hide all extras" (replaces Reset to classic): all 28 off and the pause-menu helpers cleared as Reset to classic
    /// did; per-game switches, link memory and everything always on are untouched.</summary>
    public AppPrefs HideAllExtras()
    {
        var prefs = UpdateSeen(p => Extras.HideAll(p) with { SwitchDiet = 1 });
        new PlayerSettingsStore(libraryRoot).ClearHelpers();
        return prefs;
    }

    public void Save(AppPrefs prefs)
    {
        Directory.CreateDirectory(libraryRoot);
        VersionedJson.Write(Path, prefs);
    }

    /// <summary>Task V200-3: reads, changes and writes app-prefs.json as one step under <see cref="StateLock"/>, so two writers (two windows,
    /// or the App and the Player) never drop each other's change. Every setter goes through it.</summary>
    public AppPrefs Update(Func<AppPrefs, AppPrefs> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return StateLock.Run(Path, () =>
        {
            var prefs = change(ReadRaw()); // V200-6: the stored keys, never the in-memory migrated view
            Save(prefs);
            return Effective(prefs);
        });
    }

    /// <summary>Answers the first-run question: sets the switches the style stands for and marks <paramref name="version"/> as seen
    /// (a new person does not need the "New in this update" card for the version they just installed).</summary>
    public AppPrefs Choose(PlayStyle style, string version) => StateLock.Run(Path, () => ChooseCore(style, version));

    private AppPrefs ChooseCore(PlayStyle style, string version)
    {
        var current = ReadRaw();
        var prefs = AppPrefs.KeptByReset(current, AppPrefs.For(style, version)) with { CouchMode = current.CouchMode, SoulLink = current.SoulLink, LastLinkPair = current.LastLinkPair, LastSoulLinkRuns = current.LastSoulLinkRuns, TourPending = current.Style is null || current.TourPending };
        if (style != PlayStyle.Classic)
        {
            // V115 review S2: switching to Comfortable or Helper must not silently drop the player's own sounds, rumble and screensaver.
            prefs = prefs with { UiSounds = current.UiSounds, UiSoundsChosen = current.UiSoundsChosen, UiRumble = current.UiRumble, OnScreenKeyboard = current.OnScreenKeyboard, ScreensaverMinutes = current.ScreensaverMinutes, AutoBackupDays = current.AutoBackupDays, PlayLimitMinutes = current.PlayLimitMinutes, PlayLimitDaily = current.PlayLimitDaily, LivingCovers = current.LivingCovers, ThemePackFolder = current.ThemePackFolder };
        }

        Save(prefs);
        if (style == PlayStyle.Classic)
        {
            new PlayerSettingsStore(libraryRoot).ClearHelpers();
        }

        return prefs;
    }

    /// <summary>"Reset to classic" in Settings: every helper and comfort switch off, Couch mode and Soul Link included (the pause-menu helpers in player-settings.json too; TV mode is a display setting and stays);
    /// the version already seen is kept.</summary>
    public AppPrefs ResetToClassic() => StateLock.Run(Path, ResetToClassicCore);

    private AppPrefs ResetToClassicCore()
    {
        var current = ReadRaw();
        var prefs = AppPrefs.KeptByReset(current, AppPrefs.For(PlayStyle.Classic, current.LastSeenVersion));
        Save(prefs);
        new PlayerSettingsStore(libraryRoot).ClearHelpers();
        return prefs;
    }

    public AppPrefs SetPkhexPath(string path)
    {
        return Update(p => p with { PkhexPath = path.Trim().Trim('"') });
    }

    public AppPrefs SetTvMode(bool on)
    {
        return Update(p => p with { TvMode = on });
    }

    public AppPrefs SetThemePack(string folder)
    {
        return Update(p => p with { ThemePackFolder = folder.Trim() });
    }

    public AppPrefs SetScreensaverMinutes(int minutes)
    {
        return Update(p => p with { ScreensaverMinutes = Screensaver.Normalise(minutes) });
    }

    public AppPrefs SetAutoBackupDays(int days)
    {
        return Update(p => p with { AutoBackupDays = ScheduledBackup.NormaliseDays(days), AutoBackupChosen = true });
    }

    /// <summary>Task V200-24 (A5): once, at App start: a prefs file that holds Off (0) for a player who never picked the interval (every
    /// file before 2.0 holds an explicit 0) is turned on to the default. A chosen Off stays off; no file means the default already.</summary>
    public AppPrefs UpgradeAutoBackupDefault() => StateLock.Run(Path, () =>
    {
        var raw = ReadRaw();
        if (!File.Exists(Path) || raw.AutoBackupChosen || raw.AutoBackupDays != 0)
        {
            return raw;
        }

        var prefs = raw with { AutoBackupDays = ScheduledBackup.DefaultDays };
        Save(prefs);
        return prefs;
    });

    public AppPrefs SetAutoBackupKeep(int keep)
    {
        return Update(p => p with { AutoBackupKeep = ScheduledBackup.NormaliseKeep(keep) });
    }

    /// <summary>"" = the default folder beside the library.</summary>
    public AppPrefs SetAutoBackupRefusalShownFor(string libraryRoot)
    {
        return Update(p => p with { AutoBackupRefusalShownFor = libraryRoot });
    }

    public AppPrefs SetAutoBackupFolder(string folder)
    {
        return Update(p => p with { AutoBackupFolder = folder.Trim() });
    }

    public AppPrefs SetPlayLimitMinutes(int minutes)
    {
        return Update(p => p with { PlayLimitMinutes = PlayTimeLimit.Normalise(minutes) });
    }

    public AppPrefs SetWelcomeBackDays(int days)
    {
        return Update(p => p with { WelcomeBackDays = WelcomeBack.NormaliseDays(days) });
    }

    /// <summary>Task V116-1: remembers the pair the Link Room just started (blank or equal names are not a pair and are ignored).</summary>
    public AppPrefs SetLastLinkPair(string gameA, string gameB, bool battle) => StateLock.Run(Path, () => SetLastLinkPairCore(gameA, gameB, battle));

    private AppPrefs SetLastLinkPairCore(string gameA, string gameB, bool battle)
    {
        var current = ReadRaw();
        if (string.IsNullOrWhiteSpace(gameA) || string.IsNullOrWhiteSpace(gameB))
        {
            return current;
        }

        var prefs = current with { LastLinkPair = new LinkPairMemory(gameA, gameB, battle) };
        Save(prefs);
        return prefs;
    }

    /// <summary>Task V116-1: remembers the two runs the Soul Link page last paired.</summary>
    public AppPrefs SetLastSoulLinkRuns(string runA, string runB) => StateLock.Run(Path, () => SetLastSoulLinkRunsCore(runA, runB));

    private AppPrefs SetLastSoulLinkRunsCore(string runA, string runB)
    {
        var current = ReadRaw();
        if (string.IsNullOrWhiteSpace(runA) || string.IsNullOrWhiteSpace(runB))
        {
            return current;
        }

        var prefs = current with { LastSoulLinkRuns = new SoulLinkRunsMemory(runA, runB) };
        Save(prefs);
        return prefs;
    }

    /// <summary>The tour was finished or skipped: it never comes back by itself, and a brand-new person does not also get this version's
    /// news card.</summary>
    public AppPrefs FinishTour(string version)
    {
        return Update(p => p with { TourPending = false, LastSeenVersion = version });
    }

    /// <summary>Task V200-16: the first run was finished or skipped (from any screen): it never comes back, and the tour does not start by itself.</summary>
    public AppPrefs FinishFirstRun() => Update(p => p with { FirstRunPending = false, TourPending = false });

    /// <summary>Task V200-17: Big Picture has been offered (a controller was found); it is not offered again.</summary>
    public AppPrefs MarkBigPictureOffered() => Update(p => p with { BigPictureOffered = true });

    public AppPrefs MarkSeen(string version)
    {
        return Update(p => p with { LastSeenVersion = version });
    }
}

/// <summary>Task V17-1b: when the player's pause menu lists the helper rows (Party panel, Nuzlocke, End run, Shiny hunt, Reset hunt, Quick
/// reset). Classic players see none of them; a run or hunt already in progress, or a party panel the person already turned on, keeps its
/// rows so nothing that is running is left without a way to stop it.</summary>
public static class HelperTools
{
    public static bool ShowRows(AppPrefs prefs, bool panelOn, bool nuzlockeActive, bool huntActive, bool streamOn = false, bool printerOn = false, bool battleOn = false, bool routeOn = false, bool splitsOn = false, bool challengeOn = false, bool trainingOn = false) =>
        ShowRow(prefs, "party-panel", panelOn) || ShowRow(prefs, "nuzlocke", nuzlockeActive) || ShowRow(prefs, "shiny-hunt", huntActive) || ShowRow(prefs, "stream-overlay", streamOn)
        || ShowRow(prefs, "game-boy-printer", printerOn) || ShowRow(prefs, "battle-helper", battleOn) || ShowRow(prefs, "route-helper", routeOn) || ShowRow(prefs, "splits", splitsOn)
        || ShowRow(prefs, "challenges", challengeOn) || ShowRow(prefs, "training-helper", trainingOn);

    /// <summary>Task V200-6: one pause-menu helper row is offered when its Extra is on or the thing is running (so it can always be switched off).</summary>
    public static bool ShowRow(AppPrefs prefs, string extraId, bool running) => running || Extras.IsOn(prefs, extraId);
}
