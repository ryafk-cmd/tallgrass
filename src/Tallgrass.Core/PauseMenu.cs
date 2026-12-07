namespace Tallgrass.Core;

/// <summary>What a key or controller button means to the pause menu.</summary>
public enum MenuInput
{
    Up,
    Down,
    Left,
    Right,
    Accept,
    Back,
}

/// <summary>What the player must do after a menu input (None = nothing beyond redrawing the menu).</summary>
public enum MenuAction
{
    None,
    Resume,
    SaveState,
    LoadState,
    BackToLibrary,

    /// <summary>Task V17-4d3: save the game picture as a PNG in the library's Screenshots folder.</summary>
    Screenshot,

    /// <summary>Task D1-3: the DS layout or swap changed; the player re-lays out its window.</summary>
    ScreensChanged,

    /// <summary>Task V13-6: the 3DS 3D mode changed; the player tells the core and saves the choice.</summary>
    StereoChanged,

    /// <summary>Task V14-2: the live party panel was switched on or off; the player saves the choice and resizes the window.</summary>
    LivePanelChanged,

    /// <summary>Task V14-3b: the Nuzlocke row moved to another mode (Off pauses, another mode starts or resumes a run).</summary>
    NuzlockeChanged,

    /// <summary>Task V14-3b: End run was confirmed; the player erases the run.</summary>
    NuzlockeEnded,

    /// <summary>Task V14-4a: the Shiny hunt row moved to another mode (Off pauses, Any or Lock starts or resumes the hunt).</summary>
    ShinyHuntChanged,

    /// <summary>Task V14-4a: Reset hunt was confirmed; the player zeroes the count.</summary>
    ShinyHuntReset,

    /// <summary>Task V14-4b: Quick reset was switched on or off; the player saves the choice.</summary>
    QuickResetChanged,

    /// <summary>Task V18-1: the stream overlay was switched on or off; the player starts or stops its local server and saves the choice.</summary>
    StreamOverlayChanged,

    /// <summary>Task V18-2: the Game Boy Printer was switched on or off; the player saves the choice (it applies the next time the game starts).</summary>
    GbPrinterChanged,

    /// <summary>Task V19-4: the battle helper was switched on or off; the player saves the choice and resizes the panel.</summary>
    BattleHelperChanged,

    /// <summary>Task V178-2: switch advice was switched on or off; the player saves the choice.</summary>
    SwitchAdviceChanged,

    /// <summary>Task V110-2: the route helper was switched on or off; the player saves the choice and resizes the panel.</summary>
    RouteHelperChanged,

    /// <summary>Task V111-6: the training helper moved to another party slot or was switched off; the player saves the choice and resizes the panel.</summary>
    TrainingHelperChanged,

    /// <summary>Task V110-3: the speedrun splits were switched on or off; the player saves the choice.</summary>
    SplitsChanged,

    /// <summary>Task V17-4d4: rewind was switched on or off; the player saves the choice and starts or clears its snapshots.</summary>
    RewindChanged,

    /// <summary>Task V131-1: pause when the window is behind was switched on or off; the player saves the choice.</summary>
    FocusPauseChanged,

    /// <summary>Task V131-2: the break reminder length changed; the player saves the choice.</summary>
    BreakReminderChanged,

    /// <summary>Task V130-4: a volume or the background mute changed; the player saves the choice and sets the audio gain.</summary>
    SoundChanged,

    /// <summary>Task V110-5: the challenge mode moved to another mode (Off pauses it; another mode starts or resumes one).</summary>
    ChallengeChanged,

    /// <summary>Task V116-2: the Soul Link panel was switched on or off; the player saves the choice.</summary>
    SoulLinkPanelChanged,

    /// <summary>Task V1201-5: the Cheats row switched all codes on or off; the player re-sets the core cheat list.</summary>
    CheatsChanged,

    /// <summary>Task V17-4d5: show the keys and buttons legend (the player draws it until the next input).</summary>
    Controls,

    /// <summary>Task V132-1: show the type chart card (the player draws it until the next input).</summary>
    TypeChart,

    /// <summary>Task V132-3: show the egg steps card (the player draws it until the next input).</summary>
    Eggs,

    /// <summary>Task V200-24 (24b): undo (or redo) the last state load.</summary>
    UndoLoad,

    /// <summary>Task V200-24 (24b): undo (or redo) the last state save.</summary>
    UndoSave,

    /// <summary>Task V200-33: one of the four Custom rule switches changed; the player applies <see cref="NuzlockeSetting.CustomRules"/> to the run.</summary>
    NuzlockeRulesChanged,

    /// <summary>Task V200-32: A on a fix row (add catch, mark fainted, mark route, undo); the player calls <see cref="NuzlockeFixSetting.ApplyPending"/> and saves.</summary>
    NuzlockeFix,
}

public enum MenuRow
{
    Resume,
    SaveState,
    LoadState,
    FastForward,
    BackToLibrary,

    // Task V17-4d3: every game, right after the fast-forward row.
    Screenshot,

    // Task D1-3, DS games only (shown before Back to library).
    Screens,
    SwapScreens,

    // Task V13-6, 3DS games only (after Swap screens).
    Stereo3D,

    // Task V14-2: games with a live map (after the DS / 3DS rows, before Back to library).
    LivePanel,

    // Task V14-3b: Gen 1-3 games with a live map (after Party panel, before Back to library).
    Nuzlocke,
    EndRun,

    // Task V14-4a: Gen 1-3 games with a live encounter map (after End run, before Back to library).
    ShinyHunt,
    ResetHunt,

    // Task V14-4b: right after Reset hunt.
    QuickReset,

    // Task V18-1: games with a live map, right after the party panel row.
    StreamOverlay,

    // Task V18-2: Game Boy and Game Boy Color games, right after the stream overlay row (or the party panel row).
    GbPrinter,

    // Task V19-4: Gen 1-3 games with a live map, right after the party panel row.
    BattleHelper,

    // Task V178-2: Gen 1 games, right after the battle helper row.
    SwitchAdvice,

    // Task V110-2: Gen 1-3 games with a live map, right after the battle helper row.
    RouteHelper,

    // Task V111-6: Gen 1-3 games with a live map, right after the route helper row.
    TrainingHelper,

    // Task V110-3: right after the training helper row.
    Splits,

    // Task V110-5: games with a live map, right after the End run row (added by AddChallenge).
    Challenge,

    // Task V116-2: Nuzlocke games with Soul Link on, right after the End run row (added by AddSoulLinkPanel).
    SoulLinkPanel,

    // Task V1201-5: Game Boy / Color / Advance games with at least one saved code (added by AddCheats, before Controls).
    Cheats,

    // Task V17-4d4: Game Boy, Game Boy Color and Game Boy Advance games for Comfort players, right after the Screenshot row (added by AddRewind).
    Rewind,

    // Task V131-1: Comfort players (or while on), right after the Screenshot row (added by AddFocusPause).
    FocusPause,

    // Task V131-2: Comfort players (or while a length is set), right after Screenshot (added by AddBreakReminder).
    BreakReminder,

    // Task V130-4: Comfort players (or any non-default value), right after the Screenshot row (added by AddSound).
    Volume,

    GameVolume,

    MuteInBackground,

    // Task V17-4d5: every game, right before Back to library (added by AddControls).
    Controls,

    // Task V132-1: Comfort players only, right before Controls (added by AddTypeChart).
    TypeChart,

    // Task V132-3: Comfort players, Gen 2-3 games with a live map; right before Type chart or Controls (added by AddEggs).
    Eggs,

    // Task V200-24 (24b): every game, right after Load state, only while an undo is pending (set by SetUndo).
    UndoLoad,
    UndoSave,

    // Task V200-33: the four rule switches, right after the Nuzlocke row while its mode is Custom.
    NuzlockeDupes,
    NuzlockeFirstEncounter,
    NuzlockeLevelCaps,
    NuzlockeNoItems,

    // Task V200-32: the four fix rows, after the rule rows and before End run while a run is on (added by AddNuzlockeFixes).
    NuzlockeAddCatch,
    NuzlockeMarkDead,
    NuzlockeMarkRoute,
    NuzlockeUndo,
}

/// <summary>
/// The player's pause menu (task V1-13): Resume, Save state, Load state, Fast-forward speed, Back to library;
/// for a DS game (task D1-3) also Screens (layout) and Swap screens; for a 3DS game also 3D (task V13-6).
/// Pure model: it holds the selection and the chosen values (state slot, fast-forward speed, DS layout) and turns
/// <see cref="MenuInput"/>s into <see cref="MenuAction"/>s. Drawing and acting on the action are the player's job.
/// Keyboard and controller share it: both are translated to MenuInput by <see cref="PlayerShortcuts"/>.
/// </summary>
public sealed class PauseMenu
{
    /// <summary>The state slots the menu cycles through: the quick slot (what F5/F9 use), then numbered slots 1 to 10 (V200-24).</summary>
    public static readonly int[] Slots = [SaveStateManager.QuickSlot, .. Enumerable.Range(0, SaveStateManager.SlotCount)];

    /// <summary>Task V200-24 (24b): the pause strip shows this many cards in one row: Quick and a page of 5 numbered slots.</summary>
    public const int StripCells = 6;

    private const int StripPageSize = StripCells - 1;

    private readonly PlaySpeed speed;
    private readonly DsViewState? screens;
    private readonly StereoSetting? stereo;
    private readonly LivePanelSetting? livePanel;
    private readonly NuzlockeSetting? nuzlocke;
    private readonly ShinyHuntSetting? shiny;
    private readonly StreamOverlaySetting? stream;
    private readonly GbPrinterSetting? printer;
    private readonly BattleHelperSetting? battle;
    private BattleHelperSetting? switchAdvice;
    private readonly RouteHelperSetting? route;
    private readonly TrainingHelperSetting? training;
    private readonly SplitsSetting? splits;
    private RewindSetting? rewind;
    private FocusPauseSetting? focusPause;
    private BreakReminderSetting? breakReminder;
    private SoundSetting? sound;
    private ChallengeSetting? challenge;
    private SoulLinkPanelSetting? soulLink;
    private CheatsSetting? cheats;
    private NuzlockeFixSetting? fixes;
    private MenuRow[] rows;
    private int slotIndex;
    private int stripPage;
    private string? undoLoadRow;
    private string? undoSaveRow;
    private int selectedIndex;

    /// <param name="stereo">Task V13-6: a 3DS game's 3D setting (adds the 3D row); null for every other system.</param>
    /// <param name="nuzlocke">Task V14-3b: the Nuzlocke mode (adds the Nuzlocke and End run rows after the party panel row); null when the game has no live map.</param>
    /// <param name="shiny">Task V14-4a: the shiny hunt mode (adds the Shiny hunt and Reset hunt rows after the Nuzlocke rows); null when the game has no encounter map.</param>
    /// <param name="livePanel">Task V14-2: the live party panel setting (adds its row before Back to library); null when the game has no live map.</param>
    public PauseMenu(PlaySpeed speed, DsViewState? screens = null, StereoSetting? stereo = null, LivePanelSetting? livePanel = null, NuzlockeSetting? nuzlocke = null, ShinyHuntSetting? shiny = null, StreamOverlaySetting? stream = null, GbPrinterSetting? printer = null, BattleHelperSetting? battle = null, RouteHelperSetting? route = null, SplitsSetting? splits = null, TrainingHelperSetting? training = null)
    {
        this.training = training;
        this.battle = battle;
        this.route = route;
        this.splits = splits;
        this.stream = stream;
        this.printer = printer;
        this.speed = speed;
        this.screens = screens;
        this.stereo = stereo;
        this.livePanel = livePanel;
        this.nuzlocke = nuzlocke;
        this.shiny = shiny;
        List<MenuRow> list = [MenuRow.Resume, MenuRow.SaveState, MenuRow.LoadState, MenuRow.FastForward, MenuRow.Screenshot];
        if (screens is not null)
        {
            list.AddRange([MenuRow.Screens, MenuRow.SwapScreens]);
            if (stereo is not null)
            {
                list.Add(MenuRow.Stereo3D);
            }
        }

        if (livePanel is not null)
        {
            list.Add(MenuRow.LivePanel);
        }

        if (battle is not null)
        {
            list.Add(MenuRow.BattleHelper);
        }

        if (route is not null)
        {
            list.Add(MenuRow.RouteHelper);
        }

        if (training is not null)
        {
            list.Add(MenuRow.TrainingHelper);
        }

        if (splits is not null)
        {
            list.Add(MenuRow.Splits);
        }

        if (stream is not null)
        {
            list.Add(MenuRow.StreamOverlay);
        }

        if (printer is not null)
        {
            list.Add(MenuRow.GbPrinter);
        }

        if (nuzlocke is not null)
        {
            list.AddRange([MenuRow.Nuzlocke, MenuRow.EndRun]);
        }

        if (shiny is not null)
        {
            list.AddRange([MenuRow.ShinyHunt, MenuRow.ResetHunt, MenuRow.QuickReset]);
        }

        list.Add(MenuRow.BackToLibrary);
        rows = [.. list];
        ShowNuzlockeRules();
    }

    private static readonly MenuRow[] NuzlockeRuleRows = [MenuRow.NuzlockeDupes, MenuRow.NuzlockeFirstEncounter, MenuRow.NuzlockeLevelCaps, MenuRow.NuzlockeNoItems];

    private static readonly MenuRow[] NuzlockeFixRows = [MenuRow.NuzlockeAddCatch, MenuRow.NuzlockeMarkDead, MenuRow.NuzlockeMarkRoute, MenuRow.NuzlockeUndo];

    /// <summary>Task V200-32: adds the four fix rows (shown while the Nuzlocke mode is not Off); the player calls this for games with a run tracker.</summary>
    public void AddNuzlockeFixes(NuzlockeFixSetting setting)
    {
        fixes = setting;
        ShowNuzlockeRules();
    }

    /// <summary>Task V200-33: the four rule switches sit right after the Nuzlocke row while its mode is Custom, and go when it is not.
    /// The selection stays on the row it was on (on the Nuzlocke row if that row went).</summary>
    private void ShowNuzlockeRules()
    {
        var was = rows[selectedIndex];
        var list = rows.Where(r => !NuzlockeRuleRows.Contains(r) && !NuzlockeFixRows.Contains(r)).ToList();
        if (nuzlocke is { Mode: "Custom" })
        {
            list.InsertRange(list.IndexOf(MenuRow.Nuzlocke) + 1, NuzlockeRuleRows);
        }

        if (fixes is not null && nuzlocke is { Active: true })
        {
            list.InsertRange(list.IndexOf(MenuRow.EndRun), NuzlockeFixRows);
        }

        rows = [.. list];
        var keep = Array.IndexOf(rows, was);
        selectedIndex = keep >= 0 ? keep : Math.Max(0, Array.IndexOf(rows, MenuRow.Nuzlocke));
    }

    /// <summary>Task V200-24 (24b): shows the Undo load and Undo save rows right after Load state while each is pending (null = none;
    /// the text is the row's label, "Redo ..." after an undo). The selection stays on the row it was on; if that row goes, on Load state.</summary>
    public void SetUndo(string? loadRow, string? saveRow)
    {
        undoLoadRow = loadRow;
        undoSaveRow = saveRow;
        var was = Selected;
        var without = rows.Where(r => r is not (MenuRow.UndoLoad or MenuRow.UndoSave)).ToList();
        var at = without.IndexOf(MenuRow.LoadState) + 1;
        List<MenuRow> undo = [];
        if (loadRow is not null)
        {
            undo.Add(MenuRow.UndoLoad);
        }

        if (saveRow is not null)
        {
            undo.Add(MenuRow.UndoSave);
        }

        without.InsertRange(at, undo);
        rows = [.. without];
        var keep = Array.IndexOf(rows, was);
        selectedIndex = keep >= 0 ? keep : Array.IndexOf(rows, MenuRow.LoadState);
    }

    /// <summary>Task V178-2: adds the "Switch advice" row right after the Battle helper row (none when the menu has no battle helper row).</summary>
    public void AddSwitchAdvice(BattleHelperSetting setting)
    {
        switchAdvice = setting;
        var at = Array.IndexOf(rows, MenuRow.BattleHelper) + 1;
        if (at == 0 || rows.Contains(MenuRow.SwitchAdvice))
        {
            return;
        }

        rows = [.. rows[..at], MenuRow.SwitchAdvice, .. rows[at..]];
    }

    /// <summary>Task V17-4d4: adds the Rewind row right after Screenshot (the player calls this for the systems and play styles that have it).</summary>
    public void AddRewind(RewindSetting setting)
    {
        rewind = setting;
        if (rows.Contains(MenuRow.Rewind))
        {
            return;
        }

        var at = Array.IndexOf(rows, MenuRow.Screenshot) + 1;
        rows = [.. rows[..at], MenuRow.Rewind, .. rows[at..]];
    }

    /// <summary>Task V131-1: adds the "Pause in background" row right after Screenshot.</summary>
    public void AddFocusPause(FocusPauseSetting setting)
    {
        focusPause = setting;
        if (rows.Contains(MenuRow.FocusPause))
        {
            return;
        }

        var at = Array.IndexOf(rows, MenuRow.Screenshot) + 1;
        rows = [.. rows[..at], MenuRow.FocusPause, .. rows[at..]];
    }

    /// <summary>Task V131-2: adds the "Break reminder" row right after Screenshot.</summary>
    public void AddBreakReminder(BreakReminderSetting setting)
    {
        breakReminder = setting;
        if (rows.Contains(MenuRow.BreakReminder))
        {
            return;
        }

        var at = Array.IndexOf(rows, MenuRow.Screenshot) + 1;
        rows = [.. rows[..at], MenuRow.BreakReminder, .. rows[at..]];
    }

    /// <summary>Task V130-4: adds the three sound rows right after Screenshot.</summary>
    public void AddSound(SoundSetting setting)
    {
        sound = setting;
        if (rows.Contains(MenuRow.Volume))
        {
            return;
        }

        var at = Array.IndexOf(rows, MenuRow.Screenshot) + 1;
        rows = [.. rows[..at], MenuRow.Volume, MenuRow.GameVolume, MenuRow.MuteInBackground, .. rows[at..]];
    }

    /// <summary>Task V110-5: adds the Challenge row right after End run (or before Back to library when there is no Nuzlocke row); the player calls this for games with a live map.</summary>
    public void AddChallenge(ChallengeSetting setting)
    {
        challenge = setting;
        if (rows.Contains(MenuRow.Challenge))
        {
            return;
        }

        var end = Array.IndexOf(rows, MenuRow.EndRun);
        var at = end >= 0 ? end + 1 : Array.IndexOf(rows, MenuRow.BackToLibrary);
        rows = [.. rows[..at], MenuRow.Challenge, .. rows[at..]];
    }

    /// <summary>Task V116-2: adds the Soul Link panel row right after End run; the player calls this for Nuzlocke games when Soul Link is on.</summary>
    public void AddSoulLinkPanel(SoulLinkPanelSetting setting)
    {
        soulLink = setting;
        if (rows.Contains(MenuRow.SoulLinkPanel))
        {
            return;
        }

        var end = Array.IndexOf(rows, MenuRow.EndRun);
        var at = end >= 0 ? end + 1 : Array.IndexOf(rows, MenuRow.BackToLibrary);
        rows = [.. rows[..at], MenuRow.SoulLinkPanel, .. rows[at..]];
    }

    /// <summary>Task V1201-5: adds the Cheats row right before Back to library (call it before AddControls so Controls stays last).</summary>
    public void AddCheats(CheatsSetting setting)
    {
        cheats = setting;
        if (rows.Contains(MenuRow.Cheats))
        {
            return;
        }

        var at = Array.IndexOf(rows, MenuRow.BackToLibrary);
        rows = [.. rows[..at], MenuRow.Cheats, .. rows[at..]];
    }

    /// <summary>Task V132-3: adds the Eggs row right before Back to library (call it before AddTypeChart so the order stays Eggs, Type chart, Controls).</summary>
    public void AddEggs()
    {
        if (rows.Contains(MenuRow.Eggs))
        {
            return;
        }

        var at = Array.IndexOf(rows, MenuRow.BackToLibrary);
        rows = [.. rows[..at], MenuRow.Eggs, .. rows[at..]];
    }

    /// <summary>Task V132-1: adds the Type chart row right before Back to library (call it before AddControls so Controls stays last).</summary>
    public void AddTypeChart()
    {
        if (rows.Contains(MenuRow.TypeChart))
        {
            return;
        }

        var at = Array.IndexOf(rows, MenuRow.BackToLibrary);
        rows = [.. rows[..at], MenuRow.TypeChart, .. rows[at..]];
    }

    /// <summary>Task V17-4d5: adds the Controls row right before Back to library (the player calls this for every game).</summary>
    public void AddControls()
    {
        if (rows.Contains(MenuRow.Controls))
        {
            return;
        }

        var at = Array.IndexOf(rows, MenuRow.BackToLibrary);
        rows = [.. rows[..at], MenuRow.Controls, .. rows[at..]];
    }

    public MenuRow Selected => rows[selectedIndex];

    /// <summary>The selected row's position in <see cref="Labels"/>.</summary>
    public int SelectedIndex => selectedIndex;

    /// <summary>The state slot Save state / Load state act on.</summary>
    public int Slot => Slots[slotIndex];

    public static string SlotLabel(int slot) => slot == SaveStateManager.QuickSlot ? "Quick" : $"Slot {slot + 1}";

    /// <summary>Task V200-24 (24b): the slot's name for the strip's info line: "Slot 7 of 10", or "Quick".</summary>
    public static string SlotOfCount(int slot) => slot == SaveStateManager.QuickSlot ? SlotLabel(slot) : $"{SlotLabel(slot)} of {SaveStateManager.SlotCount}";

    /// <summary>Task V200-24 (24b): the <see cref="StripCells"/> slots the pause strip shows: Quick, then the page of 5 that holds the
    /// selected slot (1-5 or 6-10). With Quick selected the page last shown stays; at open it is the selected slot's page (1-5 for Quick).</summary>
    public IReadOnlyList<int> StripSlots =>
        [SaveStateManager.QuickSlot, .. Enumerable.Range(stripPage * StripPageSize, StripPageSize).Where(s => s < SaveStateManager.SlotCount)];

    private void FollowSlotPage()
    {
        if (Slot >= 0)
        {
            stripPage = Slot / StripPageSize;
        }
    }

    /// <summary>Task V115-13f: the pause card's title. A No-Intro Pokémon file name reads as "Pokémon Emerald"; any other file name
    /// is shown without its extension; the cartridge header ("POKEMON EMER", empty for 3DS) is only the last resort.</summary>
    public static string GameName(RomInfo? rom)
    {
        var file = Path.GetFileNameWithoutExtension(rom?.SourceName ?? "").Trim();
        if (file.StartsWith("Pokemon", StringComparison.OrdinalIgnoreCase) || file.StartsWith("Pokémon", StringComparison.OrdinalIgnoreCase))
        {
            return HackCatalogue.FriendlyGameName(file);
        }

        return file.Length > 0 ? file : string.IsNullOrWhiteSpace(rom?.Title) ? "Paused" : rom.Title.Trim();
    }

    /// <summary>Puts the selection back on Resume; called each time the menu opens.</summary>
    public void Reset()
    {
        selectedIndex = 0;
        stripPage = Slot >= 0 ? Slot / StripPageSize : 0;
        nuzlocke?.CancelEnd();
        shiny?.CancelReset();
    }

    /// <summary>The text of each row, in order, for the player to draw.</summary>
    public IReadOnlyList<string> Labels() => [.. rows.Select(Label)];

    private string Label(MenuRow row) => row switch
    {
        MenuRow.Resume => "Resume",
        MenuRow.SaveState => $"Save state: {SlotLabel(Slot)}",
        MenuRow.LoadState => $"Load state: {SlotLabel(Slot)}",
        MenuRow.FastForward => $"Fast-forward: {PlaySpeed.Label(speed.Setting)}",
        MenuRow.Screenshot => "Screenshot",
        MenuRow.Rewind => $"Rewind: {rewind!.Label}",
        MenuRow.FocusPause => $"Pause in background: {focusPause!.Label}",
        MenuRow.BreakReminder => $"Break reminder: {breakReminder!.Label}",
        MenuRow.Volume => $"Volume: {sound!.MasterLabel}",
        MenuRow.GameVolume => $"This game's volume: {sound!.GameLabel}",
        MenuRow.MuteInBackground => $"Mute in background: {sound!.BackgroundLabel}",
        MenuRow.Challenge => $"Challenge: {challenge!.Label}",
        MenuRow.SoulLinkPanel => $"Soul Link panel: {soulLink!.Label}",
        MenuRow.Cheats => $"Cheats: {cheats!.Label}",
        MenuRow.Controls => "Controls",
        MenuRow.TypeChart => "Type chart",
        MenuRow.Eggs => "Egg steps",
        MenuRow.Screens => $"Screens: {screens!.Label}",
        MenuRow.SwapScreens => $"Swap screens: {screens!.SwapLabel}",
        MenuRow.Stereo3D => $"3D: {stereo!.Label}",
        MenuRow.LivePanel => $"Party panel: {livePanel!.Label}",
        MenuRow.BattleHelper => $"Battle helper: {battle!.Label}",
        MenuRow.SwitchAdvice => $"Switch advice: {switchAdvice!.Label}",
        MenuRow.RouteHelper => $"Route helper: {route!.Label}",
        MenuRow.TrainingHelper => $"Training helper: {training!.Label}",
        MenuRow.Splits => $"Splits: {splits!.Label}",
        MenuRow.StreamOverlay => $"Stream overlay: {stream!.Label}",
        MenuRow.GbPrinter => $"Game Boy Printer: {printer!.Label}",
        MenuRow.Nuzlocke => $"Nuzlocke: {nuzlocke!.Label}",
        MenuRow.EndRun => nuzlocke!.EndLabel,
        MenuRow.NuzlockeDupes or MenuRow.NuzlockeFirstEncounter or MenuRow.NuzlockeLevelCaps or MenuRow.NuzlockeNoItems =>
            nuzlocke!.RuleLabel(Array.IndexOf(NuzlockeRuleRows, row)),
        MenuRow.NuzlockeAddCatch => fixes!.CatchLabel,
        MenuRow.NuzlockeMarkDead => fixes!.DeadLabel,
        MenuRow.NuzlockeMarkRoute => fixes!.RouteLabel,
        MenuRow.NuzlockeUndo => fixes!.UndoLabel,
        MenuRow.ShinyHunt => $"Shiny hunt: {shiny!.Label}",
        MenuRow.ResetHunt => shiny!.ResetLabel,
        MenuRow.QuickReset => $"Quick reset: {shiny!.QuickResetLabel}",
        MenuRow.UndoLoad => undoLoadRow ?? StateWords.UndoLoadRow(false),
        MenuRow.UndoSave => undoSaveRow ?? "Undo save",
        _ => "Back to library",
    };

    public MenuAction Handle(MenuInput input)
    {
        switch (input)
        {
            case MenuInput.Up:
                nuzlocke?.CancelEnd();
                shiny?.CancelReset();
                selectedIndex = (selectedIndex + rows.Length - 1) % rows.Length;
                return MenuAction.None;
            case MenuInput.Down:
                nuzlocke?.CancelEnd();
                shiny?.CancelReset();
                selectedIndex = (selectedIndex + 1) % rows.Length;
                return MenuAction.None;
            case MenuInput.Left:
                return Change(-1);
            case MenuInput.Right:
                return Change(1);
            case MenuInput.Back:
                return MenuAction.Resume;
            default:
                return Selected switch
                {
                    MenuRow.Resume => MenuAction.Resume,
                    MenuRow.SaveState => MenuAction.SaveState,
                    MenuRow.LoadState => MenuAction.LoadState,
                    MenuRow.BackToLibrary => MenuAction.BackToLibrary,
                    MenuRow.Screenshot => MenuAction.Screenshot,
                    MenuRow.Controls => MenuAction.Controls,
                    MenuRow.TypeChart => MenuAction.TypeChart,
                    MenuRow.Eggs => MenuAction.Eggs,
                    MenuRow.UndoLoad => MenuAction.UndoLoad,
                    MenuRow.UndoSave => MenuAction.UndoSave,
                    MenuRow.EndRun => nuzlocke!.ConfirmEnd() ? MenuAction.NuzlockeEnded : MenuAction.None,
                    MenuRow.ResetHunt => shiny!.ConfirmReset() ? MenuAction.ShinyHuntReset : MenuAction.None,
                    MenuRow.NuzlockeAddCatch or MenuRow.NuzlockeMarkDead or MenuRow.NuzlockeMarkRoute or MenuRow.NuzlockeUndo =>
                        fixes!.Request(Selected) ? MenuAction.NuzlockeFix : MenuAction.None,
                    _ => Change(1),
                };
        }
    }

    /// <summary>Left/Right on a row that has a value (state slot, speed, DS layout) steps it; other rows ignore it.</summary>
    private MenuAction Change(int direction)
    {
        switch (Selected)
        {
            case MenuRow.SaveState or MenuRow.LoadState:
                slotIndex = (slotIndex + direction + Slots.Length) % Slots.Length;
                FollowSlotPage();
                break;
            case MenuRow.FastForward:
                speed.Cycle(direction);
                break;
            case MenuRow.Screens:
                screens!.Cycle(direction);
                return MenuAction.ScreensChanged;
            case MenuRow.SwapScreens:
                screens!.Swap();
                return MenuAction.ScreensChanged;
            case MenuRow.Stereo3D:
                stereo!.Cycle(direction);
                return MenuAction.StereoChanged;
            case MenuRow.LivePanel:
                livePanel!.Toggle();
                return MenuAction.LivePanelChanged;
            case MenuRow.BattleHelper:
                battle!.Toggle();
                return MenuAction.BattleHelperChanged;
            case MenuRow.SwitchAdvice:
                switchAdvice!.Toggle();
                return MenuAction.SwitchAdviceChanged;
            case MenuRow.RouteHelper:
                route!.Toggle();
                return MenuAction.RouteHelperChanged;
            case MenuRow.TrainingHelper:
                training!.Step();
                return MenuAction.TrainingHelperChanged;
            case MenuRow.Splits:
                splits!.Toggle();
                return MenuAction.SplitsChanged;
            case MenuRow.Challenge:
                challenge!.Cycle(direction);
                return MenuAction.ChallengeChanged;
            case MenuRow.SoulLinkPanel:
                soulLink!.Toggle();
                return MenuAction.SoulLinkPanelChanged;
            case MenuRow.Cheats:
                cheats!.Toggle();
                return MenuAction.CheatsChanged;
            case MenuRow.Volume:
                sound!.CycleMaster(direction);
                return MenuAction.SoundChanged;
            case MenuRow.GameVolume:
                sound!.CycleGame(direction);
                return MenuAction.SoundChanged;
            case MenuRow.MuteInBackground:
                sound!.ToggleBackground();
                return MenuAction.SoundChanged;
            case MenuRow.Rewind:
                rewind!.Toggle();
                return MenuAction.RewindChanged;
            case MenuRow.FocusPause:
                focusPause!.Toggle();
                return MenuAction.FocusPauseChanged;
            case MenuRow.BreakReminder:
                breakReminder!.Step();
                return MenuAction.BreakReminderChanged;
            case MenuRow.StreamOverlay:
                stream!.Toggle();
                return MenuAction.StreamOverlayChanged;
            case MenuRow.GbPrinter:
                printer!.Toggle();
                return MenuAction.GbPrinterChanged;
            case MenuRow.Nuzlocke:
                nuzlocke!.Cycle(direction);
                ShowNuzlockeRules();
                return MenuAction.NuzlockeChanged;
            case MenuRow.NuzlockeDupes or MenuRow.NuzlockeFirstEncounter or MenuRow.NuzlockeLevelCaps or MenuRow.NuzlockeNoItems:
                nuzlocke!.ToggleRule(Array.IndexOf(NuzlockeRuleRows, Selected));
                return MenuAction.NuzlockeRulesChanged;
            case MenuRow.NuzlockeAddCatch:
                fixes!.StepCatch(direction);
                break;
            case MenuRow.NuzlockeMarkDead:
                fixes!.StepDead(direction);
                break;
            case MenuRow.NuzlockeMarkRoute:
                fixes!.ToggleRoute();
                break;
            case MenuRow.ShinyHunt:
                shiny!.Cycle(direction);
                return MenuAction.ShinyHuntChanged;
            case MenuRow.QuickReset:
                shiny!.QuickReset = !shiny.QuickReset;
                return MenuAction.QuickResetChanged;
        }

        return MenuAction.None;
    }
}
