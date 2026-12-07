using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player.Sdl;

/// <summary>Options for `Tallgrass.Player --play` (task 1.1 / V1-2).</summary>
/// <param name="Seconds">Stop after this much wall-clock time (verification runs); null = until the window closes
/// (or, with a script and no Seconds, when the script ends).</param>
/// <param name="ScriptPath">Verification only: scripted input (ScriptedInput) delivered through SDL.</param>
internal sealed record PlayOptions(string CorePath, string RomPath, string OutDir, int Scale, double? Seconds, string? ScriptPath, bool ScriptViaGamepad, string? Stereo = null, int? LoadSlot = null, IReadOnlyList<string>? CoreOptions = null, double? BreakTestSeconds = null, string? RecordInputPath = null, string? ReplayInputPath = null, double? PlayLimitTestSeconds = null, PacingBench? Bench = null, bool Qos = false, bool LookFail = false, string? DsLink = null, string? DsLinkPipe = null, bool Fullscreen = false);

/// <summary>
/// The playable player window (task 1.1): SDL3 window + renderer, the core driven by FramePacer at the core's
/// own fps (dropped frames go to DroppedFrameLog), audio through SdlAudioOutput's AudioRingBuffer, keyboard and
/// gamepad through PlayerInput into LibretroCore.SetButton, and every frame blitted at the largest whole-number
/// scale that fits the (resizable) window via IntegerScaling. Writes play-report.txt with the pacing, audio and
/// input numbers when the session ends.
/// </summary>
internal sealed unsafe partial class PlaySession
{
    private PlayOptions options;                 // task V18-2: the core path is swapped for gambatte when the printer is on
    private readonly List<string> report = [];
    private readonly List<string> scaleChanges = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private nint window;
    private nint renderer;
    private nint texture;
    private (uint W, uint H, int Format) textureShape;
    private ScalePlan lastFit;                   // V200-25b: where the picture went (Unit = the whole scale the snap line reports)
    private (int W, int H) lastOutput;
    private bool quit;
    private int presents;
    private double lastPresentMs = -1;
    private double worstPresentGapMs;
    private int presentGapsOver25Ms;
    private readonly PresentGapStats pacing = new(); // task V200-20: normal-speed present gaps and dropped frames
    private bool presentIsNormal;                    // the coming present is at normal speed, unpaused
    private bool lastPresentNormal;
    private double pacingFromMs;                     // gaps and frames before this clock time are not counted (bench warm-up)
    private long presentsMeasured;                   // presents at or after pacingFromMs
    private WindowShare? benchWindow;                // --pacing-bench only

    private readonly PlaySpeed speed = new();
    private PauseMenu menu;
    private SaveStateManager? menuStates;       // V200-24 (24b): the states the menu's undo rows read when it opens
    private string? oldDsCoreStates;            // V200-27 (B6): states folder of a melonDS DS session, passed explicitly to StateActions
    private SpeedSegments? speedSegments;       // B6a: rolling-window real speed readout for HUD
    private byte[]? undoFrameBytes;             // V200-24: cached raw frame paired with the undo-load snapshot
    private (uint Width, uint Height, nuint Pitch, int Format) undoFrameMeta;
    private byte[]? overrideFrameBytes;         // shown behind the pause menu immediately after UndoLoad until core.Run()
    private (uint Width, uint Height, nuint Pitch, int Format) overrideFrameMeta;
    private bool lastMenuInputWasPad;           // Gallery 2.0: show gamepad footer chips when pad-driven
    private DsViewState? ds;                   // task D1-3: set for a DS game (two screens, touch screen)
    private DualScreenPlacement dsPlacement;    // where the two screens were last drawn, in renderer pixels
    private StereoSetting? stereo;              // task V13-6: set for a 3DS game (3D mode, pause menu row)
    private PlayerSettingsStore? playerSettings;
    private DualScreenGeometry? pendingGeometry; // a 3D change waiting for the core's first frame in the new mode
    private bool stylusDown;
    private int stylusPresses;
    private string lastTouch = "none";
    private int layoutChanges;
    private bool paused;
    private bool fullscreen;
    private int fullscreenToggles;
    private int menuOpens;
    private long pausedTicks;
    private long emulatedFrames;
    private int threeDsPacks;
    private string? toast;
    private double toastUntilMs;
    private double saveErrorToastMs = double.NegativeInfinity; // V200-27 (challenge note 8): the retry toast at most once per 30 s
    private string? startNotice;

    private RomInfo? romInfo;
    private string slotFolder = "";                // task V17-4d2: the save-state folder the pause panel shows pictures from
    private readonly Dictionary<int, SlotPicture> slotPictures = [];
    private UiPainter? ui;
    private double slotPicturesAtMs = double.NegativeInfinity;

    private sealed record SlotPicture(nint Texture, int W, int H, long Stamp, string Label, string When);

    // Task V14-2: the live party panel (Gen 1-3 games with a live map; read-only through the core's memory).
    private GameSystem gameSystem;
    private LiveMap? liveMap;
    private LivePanelSetting? livePanel;
    private bool panelOpenedByHelper; // V19-6 L8: the battle helper opened the party panel, so turning it off closes the panel again

    // Task V19-4: the battle helper (pause-menu row; wild and, since V163-2, trainer battles of Gen 1-3 games with an encounter map).
    private BattleHelperSetting? battleSetting;
    private BattleAdvice? battleAdvice;

    // Task V178-2: switch advice (V180-2: Gens 1-3, off in a Gen 3 double battle; shown while the battle helper is on).
    private BattleHelperSetting? switchSetting;
    private SwitchAdvice? switchAdvice;

    // Task V110-2: the route helper (pause-menu row; the wild list of the current map in the panel's second column).
    private RouteHelperSetting? routeSetting;
    private string? routeLibraryRoot;
    private Task<(IReadOnlyDictionary<int, DexState>? Dex, List<string> Log)>? routeDexTask;
    private IReadOnlyDictionary<int, DexState>? routeDex;
    private IReadOnlyList<RouteLine> routeLines = [];
    private string routeLinesKey = "";

    // Task V111-6: the training helper (pause-menu row; IVs, EVs and nature of the lead or a chosen slot in the panel's second column).
    private TrainingHelperSetting? trainingSetting;
    private string trainingKey = "";

    // Task V110-3: automatic speedrun splits (pause-menu row; an overlay on the game picture; times kept in <library>/splits).
    private SplitsSetting? splitsSetting;
    private SplitsStore? splitsStore;
    private SplitsGameState? splitsState;
    private SplitRunTracker? splitsTracker;

    // Task V17-4d4: rewind (pause-menu row for Game Boy, Color and Advance; hold R steps back through a ring of core save states).
    private RewindSetting? rewindSetting;

    // Task V130-4: volume for all games, this game's own volume and mute in the background (pause-menu rows; SDL stream gain).
    private SoundSetting? soundSetting;

    // Task V131-1: pause while the window is behind another one (pause-menu row; the tracker holds the pause it started itself).
    private FocusPauseSetting? focusPauseSetting;
    private readonly FocusPauseTracker focusTracker = new();
    private int focusPauses;

    // Task V131-2: the break reminder (pause-menu row; counts play time while the window has focus and the game runs).
    private BreakReminderSetting? breakSetting;
    private readonly BreakReminderTracker breakTracker = new();
    private TimeSpan breakLastTick;

    // Task V135-4: the self-set play-time limit (Settings > Play; read once at start; the Player warns, then quits through the normal save path).
    private PlayTimeLimitTracker? limitTracker;
    private PlayTimeToday? limitStore;
    private readonly string limitSessionId = Guid.NewGuid().ToString("N");
    private TimeSpan limitLastTick;
    private TimeSpan limitLastStored;
    private bool? lastFocus;
    private bool soundFocusReported;

    // Task V200-23b: the player's hotkeys (Settings > Controls), read once at game start; defaults until then.
    private HotkeyMap hotkeys = new();
    private readonly PadChord chord;             // V200-23b: hold Start + Select on any pad for the pause menu
    private int chordFires;
    private GameRumble? gameRumble;              // V200-23b: the game's rumble (env 23), sent to the pads each frame
    private int rumbleSends;

    // Task V17-4d5: the Controls legend is open over the pause panel (any menu input closes it).
    private bool controlsShown;
    private bool eggsShown;                      // task V132-3: the egg steps card is up in the pause panel place
    private IReadOnlyList<EggStatus> eggsSeen = [];
    private bool typeChartShown;                 // task V132-1: the type chart card is up in the pause panel's place
    private IReadOnlyList<TypeChartSubject> typeChartSubjects = [];
    private int typeChartGeneration;
    private RewindBuffer? rewindBuffer;
    private bool rewindHeld;
    private long rewindFrames;      // frames spent rewinding: the script clock counts them like paused ticks, so a held R can end
    private int rewindSteps;        // snapshots restored, for the report line
    private IReadOnlyList<SplitDef>? splitsDefs;
    private SplitGhost? splitsGhost;        // Task V110-4: the earlier run raced on the overlay, picked again only when the run or the saved run count changes
    private SplitRunRecord? splitsGhostFor;
    private int splitsGhostRuns = -1;
    private double coreFps = 60;
    private int routeRows = 30;

    // Task V19-2: comfort switches (run anywhere, instant text); null unless this game supports them and one is on.
    private LiveComfortMap? comfortMap;
    private ComfortSwitches comfortSwitches = new();
    private bool holdToggle;                                // task V125-4: the play report adds the sent-button frames
    private TurboInput? turboInput;                       // task V126-5: auto-fire / hold to run; null when off, in Classic, or not offered
    private MacroInput? macroInput;                       // task V126-5b: the backslash key runs this game's macro; null when none is set, in Classic, or invalid
    private InputRecorder? recorder;                      // task V133-3: --record-input; null when not asked for, in Classic, or in a rules run
    private bool recordedComfortWrites;                   // task V133-3: cheats or comfort memory writes ran while recording
    private InputReplayer? replayer;                      // task V133-4: --replay-input; null when not asked for or refused
    private bool replayReadsClock;                        // whether the replayed game reads the clock, for the note when a replay drifts
    private bool replayEnded;                             // task V133-4: the end line and toast were given
    private Func<ulong>? frameHash;                       // task V133-4: the core's last-picture hash, for checkpoints taken at a jump
    private bool lastStepDrew;                            // task V133-4: the last frame run drew its picture (frame skip off for it)
    private OneHandedSide? oneHandedSide;                // task V125-4: the Controls legend shows this layout
    private int resolutionFactor = 1;                   // task V125-7: this 3DS game's 3D resolution (1 = the usual)
    private ThreeDsQuality quality3ds;                  // task V183-5: the 3DS quality preset (Balanced sets no extra core option)
    private bool frameSkip;                             // task V125-7: skip drawing the frames played to catch up
    private HandheldFilter displayFilter;                 // task V19-5
    private GbPalette? gbPalette;                         // task V1201-3: null = as the game draws it
    private GameCheatsStore? cheatsStore;                // task V1201-5: the game's saved codes; every start is cheats-off
    private CheatsSetting? cheatsSetting;
    private readonly CheatSession cheatSession = new();
    private ScreenBorder? screenBorder;                   // task V1201-4: null = black around the picture as today
    private byte[] paletteScratch = [];                   // task V1201-3: reusable recoloured copy of the frame
    private ScreenSmoothing displaySmoothing;
    private HandheldLookChoice look = HandheldLookChoice.Default; // task V200-25b: this system's handheld look
    private LibretroGameMemory? comfortRead;
    private IGameMemoryWriter? comfortWrite;
    private int comfortRunFrames;
    private long comfortPrintersSped;
    private int comfortIntroSkips;
    private int comfortAnimationFrames;
    private long comfortBarsJumped;

    private GbPrinterSetting? printerSetting;   // task V18-2: pause-menu row; applies the next time the game starts
    private GbPrinterServer? printerServer;
    private bool printerCore;                    // this session runs on gambatte so prints can be saved
    private StreamOverlaySetting? streamSetting; // task V18-1: pause-menu row; on = the local overlay server below is running
    private StreamOverlayServer? streamServer;
    private string? streamPngPath;
    private double streamPngAtMs = -10_000;
    private LiveSnapshot? liveSnapshot;        // the last read that passed the sane checks; null = show "waiting for game data"
    private int livePolls;
    private int liveSane;
    private int liveRejected;
    private readonly Dictionary<string, int> liveRejectReasons = [];
    private int liveUnreadable;
    private string liveLast = "none";

    // Task V14-3b: Nuzlocke run tracking on top of the live reads (a second column in the panel strip).
    private NuzlockeSetting? nuzlockeSetting;
    private SoulLinkPanelSetting? soulLinkSetting;      // V116-2: null unless Soul Link is on in the app and a Nuzlocke run exists for this game
    private SoulLinkView? soulLinkView;
    private double soulLinkRefreshAtMs;
    private NuzlockeStore? nuzlockeStore;
    private NuzlockeTracker? nuzlocke;
    private NuzlockeFixSetting? nuzlockeFixes;   // V200-32: the pause menu's fix rows (add catch, mark fainted, mark route, undo)
    private readonly NuzlockeCatchCheck catchCheck = new();   // V200-34: "May I catch this?" during a wild battle of an active run
    private CatchAnswer? catchAnswer;
    private bool catchToasted;   // V200-34: the first firm answer of each wild battle is also a toast
    private string nuzlockeGameId = "";
    private ChallengeSetting? challengeSetting;   // Task V110-5: Monotype / Small team / No evolutions on top of the live reads
    private ChallengeStore? challengeStore;
    private ChallengeTracker? challenge;
    private NuzlockeBossData? nuzlockeBosses;   // V14-3c1: boss levels for the level cap (Gen 3 games with a list; null elsewhere)
    private NuzlockeBossStatus? nuzlockeBoss;
    private bool nuzlockeHack;                  // the ROM is not an official dump: the cap comes from its base game and may differ
    private string? PlaceTableId => nuzlockeHack ? null : liveMap?.Id;   // a hack's maps may differ from its base game's: ids, not names

    // Task V14-5: milestones unlocked from the live reads, stored per game in <library>/milestones.
    private MilestoneStore? milestoneStore;
    private MilestoneState? milestones;
    private HashSet<string> milestonesSeenLast = [];
    private int milestonesUnlocked;

    // Task V14-4a: shiny hunt (encounter counter, odds, shiny banner) on top of the live reads.
    private ShinyHuntSetting? shinySetting;
    private ShinyHuntStore? shinyStore;
    private ShinyHuntTracker? shinyHunt;
    private BattleRecapDetector? battleRecap; // task V136-5: set only for a Gen 1-3 official game with the Battle recap switch on
    private BattleRecapStore? battleRecapStore;
    private string shinyGameId = "";
    private double flashUntilMs;
    private int shinyEncounters;
    private int shinyBanners;
    private int panelColumns;                  // how many panel columns the window has room for right now (0 = none)
    private readonly Dictionary<NuzlockeEventKind, int> nuzlockeEventCounts = [];
    private const int JournalTickFrames = 300;  // the recorder itself writes only every 30 s of wall time
    private JournalRecorder? journal;
    private const int LivePollFrames = 10;     // a read is ~60 byte copies; every 10th emulated frame keeps the panel current
    private const int LivePanelBasePixels = 232; // 29 characters of the 8x8 font; multiplied by the panel text scale

    private PlaySession(PlayOptions options)
    {
        this.options = options;
        menu = new PauseMenu(speed);
        chord = new PadChord(ChordHold, ChordClock);
    }

    /// <summary>Task V200-23b (D1): hold Start + Select this long on any pad to open (or close) the pause menu.</summary>
    private static readonly TimeSpan ChordHold = TimeSpan.FromMilliseconds(500);

    /// <summary>Task V200-23b: the start toast names the player's own keys, and the pad chord when a pad is open.</summary>
    private string StartToast(bool padOpen)
    {
        string Key(HotkeyAction action) => hotkeys.KeyName(action);
        var menuKeys = hotkeys.KeysFor(HotkeyAction.Menu).Count == 0 ? "Esc" : $"Esc/{Key(HotkeyAction.Menu)}";
        var text = ds is null
            ? $"{menuKeys}: menu   {Key(HotkeyAction.FastForward)}: fast-forward   {Key(HotkeyAction.Fullscreen)}: fullscreen"
            : $"{menuKeys}: menu  {Key(HotkeyAction.FastForward)}: fast  {Key(HotkeyAction.Fullscreen)}: full  {Key(HotkeyAction.DsLayout)}: screens";
        return padOpen ? $"{text}{(ds is null ? "   " : "  ")}{PauseHint.PadChip.Keys}: {PauseHint.PadChip.Action}" : text;
    }

    /// <summary>Wall time; under --script, script frames at 60 a second, so a scripted hold is exact.</summary>
    private TimeSpan ChordClock() => options.ScriptPath is null ? clock.Elapsed : TimeSpan.FromSeconds(ScriptFrame() / 60.0);

    public static int Run(PlayOptions options) => new PlaySession(options).Run();

    private int Run()
    {
        Directory.CreateDirectory(options.OutDir);
        report.Add($"Tallgrass play session (task 1.1 / V1-2) {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        report.Add($"game: {Path.GetFileName(options.RomPath)}");

        if (!File.Exists(options.CorePath))
        {
            return Finish($"FAILED: core not found: {options.CorePath} (run tools\\win\\get-cores.ps1)");
        }

        // Task V13-2: a 3DS game is loaded from disk by the core (RunInitialized), never read into memory (gigabytes).
        romInfo = RomInfo.Identify(options.RomPath);
        var system = romInfo.System;
        var rom = SystemCores.LoadsFromDisk(system) ? [] : RomFile.Read(options.RomPath);
        if (rom is null)
        {
            return Finish($"FAILED: no .gb/.gbc/.gba/.nds game in {options.RomPath}");
        }

        // Review D1-8 (M3): CoreFor falls back to the mGBA DLL when a system's own core is missing; say so plainly
        // rather than letting the wrong core fail with a bare "retro_load_game failed".
        var neededCore = SystemCores.CoreFileName(system);
        if (system is GameSystem.GameBoy or GameSystem.GameBoyColor)
        {
            // Task V18-2: with the Game Boy Printer on, the game runs on gambatte (the one core with a link port we can attach a printer to).
            // A missing gambatte DLL is reported and the game plays on mGBA as before.
            var libraryForPrinter = LibraryPaths.RootFor(options.RomPath);
            playerSettings ??= new PlayerSettingsStore(libraryForPrinter);
            printerSetting = new GbPrinterSetting(playerSettings.ReadGameBoyPrinter());
            if (printerSetting.On)
            {
                var gambatte = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(options.CorePath)) ?? "", SystemCores.GambatteFileName);
                if (File.Exists(gambatte))
                {
                    options = options with { CorePath = gambatte };
                    printerCore = true;
                    neededCore = null;
                    report.Add($"game boy printer: on; playing on {SystemCores.GambatteFileName} (no live party panel, clock offset or mGBA save states in this mode)");
                }
                else
                {
                    report.Add($"game boy printer: on, but {SystemCores.GambatteFileName} was not found next to Tallgrass; playing without a printer");
                }
            }
        }

        if (neededCore is not null && !string.Equals(Path.GetFileName(options.CorePath), neededCore, StringComparison.OrdinalIgnoreCase))
        {
            var buildScript = system == GameSystem.Nintendo3DS ? "build-azahar.ps1" : "build-melonds.ps1";
            return Finish($"FAILED: the {neededCore} core this game needs was not found next to Tallgrass (reinstall Tallgrass; in a dev checkout run tools\\win\\{buildScript})");
        }

        if (!Sdl3.SDL_Init(Sdl3.InitVideo | Sdl3.InitGamepad))
        {
            return Finish("FAILED: SDL_Init: " + Sdl3.GetError());
        }

        try
        {
            return RunInitialized(rom, system);
        }
        finally
        {
            Sdl3.SDL_Quit();
        }
    }

    /// <summary>Task V120-4: this game's own settings file; an unreadable one means "no overrides" (the game still starts).</summary>
    private GameSettings ReadGameOverrides(string libraryRoot)
    {
        try
        {
            return new GameSettingsStore(libraryRoot).Read(options.RomPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            return new GameSettings();
        }
    }

    private int RunInitialized(byte[] rom, GameSystem system)
    {
        // Task D1-4: a per-game scratch dir, not one shared by every game — melonDS writes a DS game's
        // battery save directly into this directory under its own filename (NdsSavePaths.ExpectedPath),
        // so two DS games that happened to share a basename would otherwise silently clobber each other's save.
        // Task V13-5b: a 3DS game's scratch dir holds its shader cache (the 2nd visit to a scene stalls 150 ms instead of
        // 2.4 s) and SD card, so it lives under the user's local app data where nothing sweeps it, not in %TEMP%.
        var scratchRoot = ScratchRootFor(system, Environment.GetEnvironmentVariable(PlayFolderVariable));
        var scratchDir = Path.Combine(scratchRoot, ScratchKeyFor(options.RomPath));
        Directory.CreateDirectory(scratchDir);
        // Task V13-3: a 3DS game gets the same screen layouts, swap and stylus as a DS game, over its own screen sizes.
        var libraryRoot = LibraryPaths.RootFor(options.RomPath);
        // Task V19-5: the display choice for this system (render only; the default is the classic look).
        var displayPrefs = new AppPrefsStore(libraryRoot).Read().Display;
        // Task V120-4: this game's own controls/screen rows win where set; a game with none runs the global path unchanged.
        var gameOverrides = ReadGameOverrides(libraryRoot);
        oneHandedSide = gameOverrides.OneHandedLayout;
        holdToggle = gameOverrides.HoldToToggle;
        // Task V183-5: the game's own choices win; the rest comes from the 3DS quality preset (Balanced = what every game had before).
        var performance = GameOverrides.EffectivePerformance(displayPrefs, gameOverrides, system);
        resolutionFactor = performance.ResolutionFactor;
        frameSkip = performance.FrameSkip;
        quality3ds = system == GameSystem.Nintendo3DS ? displayPrefs.Quality3ds : ThreeDsQuality.Balanced;
        if (resolutionFactor > 1 || frameSkip || quality3ds != ThreeDsQuality.Balanced)
        {
            var preset = quality3ds != ThreeDsQuality.Balanced ? $"preset {DisplayFilter.Label(quality3ds)}, " : string.Empty;
            report.Add($"performance: {preset}3D resolution {resolutionFactor}x, frame skip {(frameSkip ? "on" : "off")}");
        }

        displayFilter = GameOverrides.EffectiveFilter(displayPrefs, gameOverrides, system);
        displaySmoothing = GameOverrides.EffectiveSmoothing(displayPrefs, gameOverrides, system);
        // Task V200-25b: the handheld look (Game Boy, Color, Advance only; DS and 3DS keep the default). The printer core gets no
        // mGBA keys (D10); its scale and LCD pass still apply.
        look = HandheldLook.HasLook(system) ? displayPrefs.LookFor(system) : HandheldLookChoice.Default;
        var lookNote = printerCore && (look.Colour != ColourCorrection.Off || look.Blending != FrameBlending.Off) ? " (colour and blending not applied (printer core))" : string.Empty;
        report.Add($"display: filter {DisplayFilter.Label(displayFilter)}, screens {DisplayFilter.Label(displaySmoothing)}" +
            (HandheldLook.HasLook(system) ? $", look {HandheldLook.Label(look)}{lookNote}" : string.Empty));
        // Task V1201-3: a Game Boy palette needs the core in its original-model four-grey mode, which a Color-only cartridge cannot run.
        // Palette and border are Comfort features (review V1201-6 finding 2): a Classic player gets the game as drawn.
        // V200-6: palette, border and turbo are always on (the start-up upgrade cleared a Classic player's own choices); the macro is an Extra.
        var lookPrefs = new AppPrefsStore(libraryRoot).Read();
        var comfortLook = Extras.IsOn(lookPrefs, "display-palette");
        gbPalette = comfortLook && GameOverrides.EffectivePalette(displayPrefs, gameOverrides, system) is { } wantedPalette && GbPalettes.CanRunInOriginalModel(rom) ? wantedPalette : null;
        report.Add($"palette: {(gbPalette is null ? "as the game draws it" : gbPalette.Name)}");
        screenBorder = Extras.IsOn(lookPrefs, "display-border") ? GameOverrides.EffectiveBorder(displayPrefs, gameOverrides, system) : null;
        report.Add($"border: {ScreenBorders.Label(screenBorder?.Name)}");
        // Task V126-5: auto-fire and hold to run are Comfort features (a Classic player gets plain buttons) and stay off for a system that cannot run.
        var turboWanted = new TurboInput(gameOverrides.TurboButtons, gameOverrides.HoldToRun && TurboRules.SupportsRun(system));
        turboInput = Extras.IsOn(lookPrefs, "turbo-input") && turboWanted.Enabled ? turboWanted : null;
        if (gameOverrides.TurboButtons != TurboChoice.Off || gameOverrides.HoldToRun)
        {
            report.Add($"turbo input: auto-fire {TurboRules.Label(gameOverrides.TurboButtons)}, hold to run {(gameOverrides.HoldToRun ? "on" : "off")}; {(turboInput is null ? "NOT active (Classic or not offered for this system)" : "active")}");
        }

        // Task V126-5b: a macro is a Comfort feature too; invalid text (the app only stores valid text) is ignored.
        var (macroPlan, _) = MacroRules.Parse(gameOverrides.MacroText, system);
        macroInput = Extras.IsOn(lookPrefs, "macro-input") && macroPlan is not null ? new MacroInput(macroPlan) : null;
        if (macroPlan is not null)
        {
            report.Add($"macro: {macroPlan.Steps.Count} steps, {macroPlan.TotalFrames} frames; {(macroInput is null ? "NOT active (the Macro extra is off)" : "active, backslash key runs it")}");
        }

        if (gameOverrides.HoldToToggle || gameOverrides.OneHandedLayout is not null)
        {
            report.Add($"accessible input: hold to toggle {(gameOverrides.HoldToToggle ? "on" : "off")}, one-handed {(gameOverrides.OneHandedLayout is { } hand ? OneHandedLayouts.Label(hand) : "off")}");
        }

        if (GameOverrides.HasAny(gameOverrides))
        {
            report.Add($"game overrides: controller {(gameOverrides.ControllerOverride is null ? "global" : "own")}, filter {(gameOverrides.FilterOverride is null ? "global" : "own")}, smoothing {(gameOverrides.SmoothingOverride is null ? "global" : "own")}, layout {(gameOverrides.DsLayoutOverride is null ? "default" : GameOverrides.Label(gameOverrides.DsLayoutOverride.Value))}");
        }

        if (DualScreenGeometry.For(system) is { } geometry)
        {
            ds = new DsViewState(geometry);
            ds.StartOn(GameOverrides.EffectiveLayout(gameOverrides));
            menu = new PauseMenu(speed, ds);
        }

        // Task V13-6: a 3DS game starts in the 3D mode last chosen in the pause menu (player-settings.json), or --stereo's.
        if (system == GameSystem.Nintendo3DS && ds is not null)
        {
            playerSettings = new PlayerSettingsStore(libraryRoot);
            stereo = new StereoSetting(options.Stereo is { } forced ? StereoSetting.Parse(forced) : playerSettings.ReadStereo());
            ds.Geometry = DualScreenGeometry.ThreeDsFor(stereo.Mode, resolutionFactor);
            menu = new PauseMenu(speed, ds, stereo);
            report.Add($"3d: {stereo.Label} ({(options.Stereo is null ? "saved setting" : "--stereo")})");
        }

        // Task V13-2: Azahar renders only through OpenGL 4.3 core; LibretroCore then gives it a hidden WGL context
        // and reads each frame back (XRGB8888), so the SDL texture path below stays the same for every system.
        gameRumble = new GameRumble(() => clock.Elapsed) { Enabled = ReadGameRumble(new PlayerSettingsStore(libraryRoot)) };
        using var core = new LibretroCore { AllowOpenGl = SystemCores.UsesHardwareRender(system), CanDupeFrames = printerCore, Rumble = gameRumble };
        RomFile.ApplyCoreOptions(core, system, options.CorePath);
        if (gbPalette is not null)
        {
            foreach (var (key, value) in GbPalettes.CoreOptions)
            {
                core.Variables[key] = value;
            }
        }

        // Task V200-25b: the look's mGBA keys (none at defaults, none for the printer core), before --core-option so a check run
        // can still override one. Set at load only: the Settings card says a change applies the next time a game starts.
        foreach (var (key, value) in HandheldLook.CoreOptions(system, look, printerCore))
        {
            core.Variables[key] = value;
        }

        // Task V112-5 check aid: --core-option key=value overrides one core option for this run (e.g. a second melonDS
        // instance with melonds_randomize_mac_address=enabled, so two local wireless instances do not share a MAC).
        foreach (var pair in options.CoreOptions ?? [])
        {
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0)
            {
                core.Variables[pair[..eq]] = pair[(eq + 1)..];
                report.Add($"core option: {pair}");
            }
        }

        if (stereo is not null)
        {
            foreach (var (key, value) in AzaharCoreOptions.Stereo(stereo.Mode))
            {
                core.Variables[key] = value;
            }

            core.Variables[AzaharCoreOptions.ResolutionKey] = resolutionFactor.ToString(CultureInfo.InvariantCulture);
            foreach (var (key, value) in AzaharCoreOptions.Preset(quality3ds))
            {
                core.Variables[key] = value;
            }
        }
        if (printerCore)
        {
            // The printer must be listening before the core loads: gambatte connects the moment the game starts.
            printerServer = GbPrinterServer.TryStart(PrintsFolder.Path(libraryRoot), out var printerNotice);
            if (printerServer is not null)
            {
                foreach (var (key, value) in printerServer.CoreOptions())
                {
                    core.Variables[key] = value;
                }

                report.Add($"game boy printer: listening on 127.0.0.1:{printerServer.Port}; pictures go to {printerServer.PrintsFolder}");
            }
            else
            {
                // V116-7: a PC that refuses the whole printer port range gets a plain start toast instead of a silent no-printer game.
                startNotice = printerNotice;
                report.Add($"game boy printer: could not start ({printerNotice}); playing without a printer");
            }
        }

        core.Load(options.CorePath, scratchDir);

        // V200-27: the legacy melonDS core keeps its own save file (NdsSaveSync); melonDS DS keeps none and gets the save through
        // SAVE_RAM (DsSaveRam below). Before its first game load, every save and state of this game is copied (DsSaveMigration);
        // no copy = no start, nothing changed. core.Load only loads the dll: no save is read or written before this point.
        var legacyDs = system == GameSystem.NintendoDS && SystemCores.IsLegacyDsCore(options.CorePath);
        var newDs = system == GameSystem.NintendoDS && !legacyDs;
        if (newDs)
        {
            var migration = DsSaveMigration.Run(options.RomPath, NdsSavePaths.ExpectedPath(scratchDir, options.RomPath),
                LibrarySavePaths.SaveStateFolder(options.RomPath), Program.ReadAnsi(core.GetSystemInfo().LibraryVersion));
            report.Add($"ds save migration: {migration.Outcome}: {migration.Detail}");
            if (!migration.MayStart)
            {
                return Finish("FAILED: " + DsSaveMigration.FailedText);
            }
        }

        // Task D1-4: melonDS reads its save file itself the moment retro_load_game runs, so the library's
        // copy (if any) must already be sitting where melonDS will look for it, before RomFile.LoadInto.
        var hadDsSave = legacyDs && NdsSaveSync.SyncBeforeSession(scratchDir, options.RomPath);
        if (legacyDs && !hadDsSave)
        {
            // Review D1-8 (M1): the library has no save (never made, or the player deleted it to start over), so an old copy
            // left in the scratch dir must not come back to life.
            NdsSaveSync.ClearScratchSave(scratchDir, options.RomPath);
        }

        // Task V13-4: Azahar keeps a 3DS game's save as files on its SD card in the scratch dir; the library's pack is put
        // there before the game loads (or the card is emptied when the library has no save).
        var threeDsSave = system == GameSystem.Nintendo3DS ? new ThreeDsSaveSync(scratchDir, options.RomPath) : null;
        var had3dsSave = false;
        try
        {
            had3dsSave = threeDsSave?.SyncBeforeSession() ?? false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Review V13-7 (M2): the library's pack is never touched here; say what is wrong instead of dying.
            return Finish($"FAILED: this game's save could not be put on the 3DS card ({e.Message}). Your save file {Path.GetFileName(threeDsSave!.Pack)} is untouched; close other programs using Tallgrass's play folder and try again, or restore an earlier copy from the .history folder beside the game.");
        }


        if (SystemCores.LoadsFromDisk(system))
        {
            var unpack = Stopwatch.StartNew();
            var gamePath = ThreeDsGameFile.Resolve(options.RomPath, scratchDir, out var extracted);
            if (gamePath is null)
            {
                return Finish($"FAILED: no .3ds/.cci/.cxi game in {options.RomPath}");
            }

            if (ThreeDsCrypto.Inspect(gamePath).State == ThreeDsCryptoState.Encrypted)
            {
                // Review V13-7 (M3): an encrypted dump needs console keys, which Tallgrass never obtains; say so plainly.
                return Finish("FAILED: this 3DS game file is encrypted. Tallgrass plays decrypted dumps only (it never uses or asks for console keys).");
            }

            report.Add(string.Create(CultureInfo.InvariantCulture, $"game file: {Path.GetFileName(gamePath)} ({(extracted ? $"unpacked in {unpack.Elapsed.TotalSeconds:F1} s" : "cached")})"));
            if (!core.LoadGame(gamePath, null))
            {
                // Name the reason (usually a GPU without OpenGL 4.3) instead of a bare failure.
                report.AddRange(core.Diagnostics.Where(d => d.Contains("SET_HW_RENDER", StringComparison.Ordinal) || d.Contains("Critical", StringComparison.Ordinal) || d.Contains("<Error>", StringComparison.Ordinal)).Take(10));
                var declined = core.Diagnostics.FirstOrDefault(d => d.StartsWith("SET_HW_RENDER", StringComparison.Ordinal) && d.Contains("declined", StringComparison.Ordinal));
                return Finish(declined is null
                    ? "FAILED: retro_load_game failed"
                    : "FAILED: this game needs a graphics card that supports OpenGL 4.3, and Tallgrass could not start one (" + declined + "). Update your graphics driver, or play it on a PC with a newer graphics card.");
            }

            report.Add("gpu: " + (core.Diagnostics.FirstOrDefault(d => d.StartsWith("SET_HW_RENDER", StringComparison.Ordinal)) ?? "no SET_HW_RENDER"));
        }
        else if (!RomFile.LoadInto(core, system, options.RomPath, rom, withPath: printerCore))
        {
            report.AddRange(core.Diagnostics.Where(d => d.StartsWith("log[", StringComparison.Ordinal)).TakeLast(6));
            return Finish("FAILED: retro_load_game failed");
        }

        var batteryPath = LibrarySavePaths.BatterySavePath(options.RomPath);
        // Task V18-2: gambatte's clock and save-state formats are not mGBA's, so a printer session keeps its own beside them and never
        // overwrites mGBA's (the battery save itself is the same raw SRAM in both).
        var rtcPath = LibrarySavePaths.RtcStatePath(options.RomPath) + (printerCore ? ".gambatte" : "");
        var stateFolder = LibrarySavePaths.SaveStateFolder(options.RomPath) + (printerCore ? LibrarySavePaths.PrinterStatesSuffix : "");
        slotFolder = stateFolder;
        var historyFolder = LibrarySavePaths.HistoryFolder(options.RomPath);
        // V200-27: melonDS DS writes nothing until DsSaveRam sets the baseline, and flushes after 2 s of quiet like the legacy core.
        using var battery = new BatterySaveManager(new CachingSaveRamCore(core), batteryPath, quietFlush: newDs, waitForStart: newDs);
        // Task V14-6: a game's clock offset moves its clock by the change since it was last applied (never the PC clock).
        var gameSettingsStore = new GameSettingsStore(libraryRoot);
        var clockTarget = 0;
        var clockShift = TimeSpan.Zero;
        var clockSource = "none";
        if (system is GameSystem.GameBoy or GameSystem.GameBoyColor && !printerCore)
        {
            try
            {
                (clockTarget, clockSource) = gameSettingsStore.EffectiveClockOffset(options.RomPath, new LibraryImporter(libraryRoot).ReadManifest());
                clockShift = TimeSpan.FromMinutes(clockTarget - gameSettingsStore.Read(options.RomPath).ClockAppliedMinutes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
            {
                report.Add($"game clock: settings unreadable ({ex.Message}); clock left as it is");
            }
        }

        // V14-8 M4: record the shift as applied BEFORE the .rtc is shifted (the load flushes the shifted file at once), so a failed or
        // interrupted settings write can only lose a shift, never apply it twice. If it cannot be recorded the clock is left alone.
        var clockPrevious = 0;
        var clockRecorded = false;
        if (clockShift != TimeSpan.Zero && File.Exists(rtcPath))
        {
            try
            {
                var own = gameSettingsStore.Read(options.RomPath);
                clockPrevious = own.ClockAppliedMinutes;
                own.ClockAppliedMinutes = clockTarget;
                gameSettingsStore.Save(options.RomPath, own);
                clockRecorded = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
            {
                report.Add($"game clock: could not record the offset ({ex.Message}); clock left as it is");
                clockShift = TimeSpan.Zero;
            }
        }

        using var rtc = new RtcManager(core, rtcPath) { Shift = clockShift };
        // V200-24 (24b): every state this core writes is stamped, so a later build can tell an older state and keep a copy first.
        var coreVersion = Program.ReadAnsi(core.GetSystemInfo().LibraryVersion);
        var states = PlaySessionInit.CreateStateManager(stateFolder, options.CorePath, coreVersion, Program.AppVersion);
        menuStates = states;
        oldDsCoreStates = newDs ? stateFolder : null;
        var history = new SaveHistory(historyFolder);

        // Task V1-3: battery save and RTC (if the cartridge has one) load first, same as a relaunch would;
        // then the quick auto-state (if task V1-3's "auto-state on quit" ever ran before) loads on top for
        // an exact resume, since it's a full core snapshot rather than just the cartridge's own save data.
        // V200-27 (challenge note 2): never LoadIfPresent on melonDS DS: an odd-size .sav would become the baseline and the
        // first Tick would rewrite it with no game write. DsSaveRam backs it up, pads it and sets the baseline instead.
        var hadBattery = !newDs && battery.LoadIfPresent();
        DsSaveRamResult? dsRam = null;
        if (newDs)
        {
            dsRam = DsSaveRam.Prepare(core, options.RomPath);
            report.Add("ds save ram: " + dsRam.Detail);
            if (!dsRam.MayStart)
            {
                return Finish("FAILED: " + DsSaveMigration.FailedText);
            }

            if (dsRam.Baseline is { } baseline)
            {
                battery.StartFrom(baseline);
            }
        }

        var hadRtc = rtc.LoadIfPresent();
        // Quit writes the auto slot (V1-11: F5 quick-saves are never overwritten); a library from before that only has a quick state.
        var resumeSlot = states.HasSlot(SaveStateManager.AutoSlot) ? SaveStateManager.AutoSlot : SaveStateManager.QuickSlot;
        // The auto-state holds its own clock (an MBC3 cartridge's last-latch time), so the same shift goes into it.
        var stateShift = hadRtc && clockShift != TimeSpan.Zero && core.GetRtcState().Length == GameClock.RtcBufferLength;
        Func<byte[], byte[]>? resumeTransform = stateShift ? state => GameClock.ShiftState(state, clockShift) : null;
        // Task V17-4c4: the game page's slot buttons start the game from one numbered (or the quick) slot instead of the resume state.
        // V200-24 (24b): a start load says what happened; a failed one boots from power-on with the notice (resume may still follow).
        bool StartLoad(int slot)
        {
            var outcome = StateActions.StartLoad(states, core, slot, resumeTransform, oldDsCoreStates);
            if (outcome.ResetCore)
            {
                core.Reset();
                report.Add($"start state {PauseMenu.SlotLabel(slot)}: {outcome.Result}; core reset");
            }

            startNotice = StateActions.StartNotice(outcome) ?? startNotice;
            return outcome.Loaded;
        }

        var slotLoaded = false;
        if (options.LoadSlot is { } asked)
        {
            if (asked is >= 0 and < SaveStateManager.SlotCount or SaveStateManager.QuickSlot)
            {
                slotLoaded = StartLoad(asked);
            }

            report.Add($"load slot: {asked} {(slotLoaded ? "loaded" : "not loaded (empty, refused or invalid); normal start")}");
        }

        // V200-27 (B6): read before the load, which moves a refused resume state aside.
        var oldDsResume = newDs && StateStamp.Read(stateFolder, SaveStateManager.AutoSlot) is var autoStamp && states.HasSlot(SaveStateManager.AutoSlot)
            && (autoStamp is null || SystemCores.IsLegacyDsCore(autoStamp.CoreFile));
        var resumeResult = !slotLoaded && resumeSlot == SaveStateManager.AutoSlot && KeepsResumeState(options) ? states.LoadResume(core, resumeTransform, LibrarySavePaths.ResumeSavePath(options.RomPath, system)) : ResumeResult.None;
        var resumed = slotLoaded || resumeResult is ResumeResult.Resumed or ResumeResult.OldResumed
            || (!slotLoaded && resumeSlot == SaveStateManager.QuickSlot && KeepsResumeState(options) && StartLoad(resumeSlot));
        if (resumeResult == ResumeResult.OldResumed)
        {
            report.Add("resume state: from an older version; resumed, a copy kept as auto.state.old");
            startNotice = StateActions.OldResumeNotice;
        }
        else if (resumeResult == ResumeResult.Corrupt)
        {
            // V19-1: the core refused the resume state. Start the game from its own power-on rather than from whatever half-loaded state is left.
            core.Reset();
            report.Add("resume state: unreadable, moved aside as auto.state.bad; normal boot from the save");
            startNotice = "Resume point unreadable: starting from the save";
            if (oldDsResume && !DsSaveMigration.ResumeNoticeShown(options.RomPath))
            {
                // V200-27 (B6): once per game; the copy was made in old-ds-core/ by DsSaveMigration before the core loaded.
                report.Add("resume state: made by the old DS core: " + StateWords.DsOldCoreResume);
                startNotice = StateWords.DsOldCoreResumeToast;
                DsSaveMigration.MarkResumeNoticeShown(options.RomPath);
            }
        }
        else if (resumeResult == ResumeResult.Stale)
        {
            // V19-6 (M1): the save changed since the state was written (played elsewhere, restored, synced), and a state carries its own save RAM.
            report.Add("resume state: older than the save file, moved aside as auto.state.stale; normal boot from the save");
            startNotice = "Save changed since last time: starting from the save";
        }
        if (newDs && !resumed && dsRam?.Baseline is { } cartSave)
        {
            // V200-27 (challenge note 5): no state was loaded (none, refused or a reset): put the save back exactly, so a state the
            // core refused half way can never reach the .sav.
            core.SetSaveRam(cartSave);
        }

        if (clockRecorded && !rtc.ShiftApplied)
        {
            // The shift was recorded but the file could not take it (unexpected size): put the old value back.
            try
            {
                var own = gameSettingsStore.Read(options.RomPath);
                own.ClockAppliedMinutes = clockPrevious;
                gameSettingsStore.Save(options.RomPath, own);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
            {
                report.Add($"game clock: could not undo the recorded offset ({ex.Message})");
            }
        }

        if (hadRtc && core.GetRtcState() is { Length: GameClock.RtcBufferLength } clockBuffer)
        {
            report.Add($"game clock: offset {GameClock.Format(clockTarget)} ({clockSource}); moved by {GameClock.Format((int)clockShift.TotalMinutes)} this launch ({(rtc.ShiftApplied ? "rtc file" + (stateShift && resumed ? " and resume state" : "") : "not applied")}); rtc regs after load {GameClock.Describe(clockBuffer)}");
        }

        playerSettings ??= new PlayerSettingsStore(libraryRoot);

        var av = core.GetSystemAvInfo();
        var fps = av.Timing.Fps;
        if (fps > 1)
        {
            coreFps = fps;
        }

        var sampleRate = (int)Math.Round(av.Timing.SampleRate);
        report.Add(string.Create(CultureInfo.InvariantCulture, $"core av: {av.Geometry.BaseWidth}x{av.Geometry.BaseHeight} fps={fps:F4} sample rate={av.Timing.SampleRate}"));
        var batteryLoadLabel = system switch
        {
            GameSystem.NintendoDS when newDs => dsRam?.Detail ?? "none (ds)",
            GameSystem.NintendoDS => hadDsSave ? "loaded (ds)" : "none (ds)",
            GameSystem.Nintendo3DS => had3dsSave ? "loaded (3ds pack)" : "none (3ds)",
            _ => hadBattery ? "loaded" : "none",
        };
        // Task V15-1: every session of every system goes in the journal (start now, end moved on at each tick, final write at quit).
        // V200-27c: ticks write on the background writer, so its notes queue here and join the report on this thread.
        journal = JournalRecorder.TryBegin(libraryRoot, options.RomPath, romInfo!.Title, system, DateTimeOffset.Now, journalNotes.Enqueue);
        DrainJournalNotes();
        if (journal is not null)
        {
            report.Add($"journal: session opened {journal.Session.Start}");
        }
        report.Add($"save on load: battery {batteryLoadLabel}; rtc {(hadRtc ? "loaded" : "none (no RTC chip, or none saved yet)")}; resumed from {(resumeSlot == SaveStateManager.AutoSlot ? "auto" : "quick")}-state: {resumed}");

        // Task V14-2: Game Boy / GBA games the live reader has a map for get the party panel row in the pause menu (DS is not
        // offered yet). A hack the map does not know has no row and no panel; the saved on/off setting is per library.
        if (system is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance && !printerCore && LiveMap.For(romInfo!) is { } map)
        {
            liveMap = map;
            gameSystem = system;
            playerSettings ??= new PlayerSettingsStore(libraryRoot);
            livePanel = new LivePanelSetting(playerSettings.ReadLivePanel());
            report.Add($"live panel: map {map.Id}; {livePanel.Label} (saved setting)");
            streamSetting = new StreamOverlaySetting(playerSettings.ReadStreamOverlay());
            streamPngPath = Path.Combine(libraryRoot, StreamOverlayPngName);
            if (streamSetting.On)
            {
                StartStreamOverlay();
            }

            milestoneStore = new MilestoneStore(libraryRoot);
            milestones = ReadStore("milestones", () => milestoneStore.Read(milestoneStore.KeyFor(options.RomPath), msg => report.Add($"milestones: {msg}")), () => new MilestoneState());
            report.Add($"milestones: {milestones.Unlocked.Count} unlocked so far");

            // Task V14-3b: a run saved for this game and left on carries on (its column needs the panel, so the panel comes on too).
            nuzlockeStore = new NuzlockeStore(libraryRoot);
            nuzlockeBosses = NuzlockeBossData.For(map.Id);
            nuzlockeHack = NuzlockeBossData.IsHackHash(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)));
            report.Add($"nuzlocke: boss list {(nuzlockeBosses is null ? "none for this game" : nuzlockeBosses.Id)}{(nuzlockeHack ? " (hack: base game's cap, may differ)" : "")}");
            nuzlockeGameId = $"{map.Id}-{Path.GetFileNameWithoutExtension(options.RomPath)}";
            var saved = ReadStore<NuzlockeState?>("nuzlocke", () => nuzlockeStore.Read(nuzlockeGameId, msg => report.Add($"nuzlocke: {msg}")), () => null);
            nuzlockeSetting = new NuzlockeSetting(saved is { Active: true } ? saved.Rules.Preset : "Off");
            if (saved is { Active: true })
            {
                nuzlockeSetting.SetCustomRules(saved.Rules); // V200-33: a Custom run's switches show its own rules
                saved.Hack = nuzlockeHack;
                nuzlocke = new NuzlockeTracker(saved, map.Generation);
                if (!livePanel.On)
                {
                    livePanel.Toggle();
                }

                report.Add($"nuzlocke: {nuzlockeSetting.Label} (saved run: {saved.Routes.Count} routes, {saved.Mons.Count(m => !m.Alive)} in the graveyard)");
            }
            else
            {
                report.Add("nuzlocke: Off");
            }

            // Task V110-5: a challenge saved for this game and left on carries on (a banner on the picture, no panel needed).
            challengeStore = new ChallengeStore(libraryRoot);
            var savedChallenge = ReadStore<ChallengeState?>("challenges", () => challengeStore.Read(nuzlockeGameId, msg => report.Add($"challenges: {msg}")), () => null);
            challengeSetting = new ChallengeSetting(savedChallenge is { Active: true } ? savedChallenge.Mode : "Off");
            if (savedChallenge is { Active: true })
            {
                challenge = new ChallengeTracker(savedChallenge, map.Generation);
            }

            report.Add($"challenges: {challengeSetting.Label}");

            // Task V14-4a: a game with an encounter map also gets the shiny hunt rows; a hunt left on carries on (panel on).
            if (map.Encounter is not null)
            {
                shinyStore = new ShinyHuntStore(libraryRoot);
                shinyGameId = nuzlockeGameId;
                var hunt = ReadStore<ShinyHuntState?>("shiny hunt", () => shinyStore.Read(shinyGameId, msg => report.Add($"shiny hunt: {msg}")), () => null);
                shinySetting = new ShinyHuntSetting(hunt is { Active: true } ? hunt.Mode : "Off") { QuickReset = playerSettings.ReadQuickReset() };
                if (hunt is { Active: true })
                {
                    shinyHunt = new ShinyHuntTracker(hunt, map.Generation);
                    shinySetting.LockName = hunt.TargetName;
                    if (!livePanel.On)
                    {
                        livePanel.Toggle();
                    }

                    report.Add($"shiny hunt: {shinySetting.Label} (saved hunt: count {hunt.Count}, found {hunt.ShinyFound})");
                }
                else
                {
                    report.Add("shiny hunt: Off");
                }

                // Task V19-4: the battle helper reads the same encounter map; a helper left on keeps the panel on.
                battleSetting = new BattleHelperSetting(playerSettings.ReadBattleHelper());
                if (battleSetting.On && !livePanel.On)
                {
                    livePanel.Toggle();
                }

                report.Add($"battle helper: {battleSetting.Label} (saved setting)");
                if (BattleHelper.SwitchAdviceGeneration(map.Generation))
                {
                    switchSetting = new BattleHelperSetting(playerSettings.ReadSwitchAdvice());
                    report.Add($"switch advice: {switchSetting.Label} (saved setting)");
                }

                // Task V110-2: the route helper reads the live map and the Living Dex; a helper left on keeps the panel on.
                routeLibraryRoot = libraryRoot;
                routeSetting = new RouteHelperSetting(playerSettings.ReadRouteHelper());
                if (routeSetting.On && !livePanel.On)
                {
                    livePanel.Toggle();
                }

                if (routeSetting.On)
                {
                    StartRouteDexLoad();
                }

                report.Add($"route helper: {routeSetting.Label} (saved setting;{(RouteHelper.Has(liveMap.Id) ? "table for " + liveMap.Id : "no table for " + liveMap.Id)})");

                // Task V111-6: the training helper reads IVs and EVs from the same party structs; a helper left on keeps the panel on.
                trainingSetting = new TrainingHelperSetting(playerSettings.ReadTrainingHelper());
                if (trainingSetting.On && !livePanel.On)
                {
                    livePanel.Toggle();
                }

                report.Add($"training helper: {trainingSetting.Label} (saved setting)");

                // Task V110-3: speedrun splits for official dumps of the games with a split list (a hack's memory may differ, so no splits).
                splitsDefs = nuzlockeHack ? null : SpeedrunSplits.For(liveMap.Id);
                if (splitsDefs is not null)
                {
                    splitsSetting = new SplitsSetting(playerSettings.ReadSplits());
                    splitsStore = new SplitsStore(libraryRoot);
                    splitsTracker = new SplitRunTracker(splitsDefs);
                    var splitsKey = splitsStore.KeyFor(options.RomPath);
                    splitsState = ReadStore("splits", () => splitsStore.Read(splitsKey, msg => report.Add($"splits: {msg}")), () => new SplitsGameState { GameId = splitsKey });
                    splitsState.GameId = splitsKey;
                    report.Add($"splits: {splitsSetting.Label} (saved setting; {splitsDefs.Count} splits, {splitsState.Runs.Count} saved runs)");
                }
            }

            // Task V17-1b: Classic players see no helper rows; a panel left on, a Nuzlocke run or a hunt in progress keeps them.
            var appPrefs = new AppPrefsStore(libraryRoot).Read();
            memoryWatchOn = appPrefs.MemoryWatchOn;
            if (appPrefs.BattleRecapOn && map.Generation <= 3 && map.Encounter is not null && !nuzlockeHack)
            {
                battleRecap = new BattleRecapDetector();
                battleRecapStore = new BattleRecapStore(libraryRoot);
                report.Add("battle recap: on (one Journal line per finished battle)");
            }
            watchStore = new MemoryWatchStore(libraryRoot);
            watchRomPath = options.RomPath;
            if (HelperTools.ShowRows(appPrefs, livePanel.On, nuzlockeSetting?.Active == true, shinySetting?.Active == true, streamSetting.On, printerSetting?.On == true, battleSetting?.On == true, routeSetting?.On == true, splitsSetting?.On == true, challengeSetting?.Active == true, trainingSetting?.On == true))
            {
                // V200-6: each helper row is offered on its own: its Extra is on, or the thing is running so it can be switched off.
                var battleRow = battleSetting is not null && HelperTools.ShowRow(appPrefs, "battle-helper", battleSetting.On || switchSetting?.On == true);
                var nuzlockeRow = nuzlockeSetting is not null && HelperTools.ShowRow(appPrefs, "nuzlocke", nuzlockeSetting.Active);
                menu = new PauseMenu(speed, ds, stereo,
                    HelperTools.ShowRow(appPrefs, "party-panel", livePanel.On) ? livePanel : null,
                    nuzlockeRow ? nuzlockeSetting : null,
                    shinySetting is not null && HelperTools.ShowRow(appPrefs, "shiny-hunt", shinySetting.Active) ? shinySetting : null,
                    HelperTools.ShowRow(appPrefs, "stream-overlay", streamSetting.On) ? streamSetting : null,
                    printerSetting is not null && HelperTools.ShowRow(appPrefs, "game-boy-printer", printerSetting.On) ? printerSetting : null,
                    battleRow ? battleSetting : null,
                    routeSetting is not null && HelperTools.ShowRow(appPrefs, "route-helper", routeSetting.On) ? routeSetting : null,
                    splitsSetting is not null && HelperTools.ShowRow(appPrefs, "splits", splitsSetting.On) ? splitsSetting : null,
                    trainingSetting is not null && HelperTools.ShowRow(appPrefs, "training-helper", trainingSetting.On) ? trainingSetting : null);
                if (nuzlockeRow)
                {
                    nuzlockeFixes = new NuzlockeFixSetting(map.Generation);
                    menu.AddNuzlockeFixes(nuzlockeFixes);
                }

                if (switchSetting is not null && battleRow)
                {
                    menu.AddSwitchAdvice(switchSetting);
                }

                if (challengeSetting is not null && HelperTools.ShowRow(appPrefs, "challenges", challengeSetting.Active))
                {
                    menu.AddChallenge(challengeSetting);
                }

                // Task V116-2: the Soul Link panel row, only for a Nuzlocke game while Soul Link is on in the app.
                if (appPrefs.SoulLink && nuzlockeSetting is not null)
                {
                    soulLinkSetting = new SoulLinkPanelSetting(playerSettings!.ReadSoulLinkPanel());
                    menu.AddSoulLinkPanel(soulLinkSetting);
                    report.Add($"soul link panel: {soulLinkSetting.Label} (saved setting)");
                }
            }
            else
            {
                report.Add("helper tools: hidden from the pause menu (no helper Extra is on and none is running)");
            }
        }
        else
        {
            report.Add(printerCore
                ? "live panel: unavailable while the Game Boy Printer is on (gambatte has no live map)"
                : "live panel: unavailable (no live map for this game)");
            // Task V18-2: a Game Boy game with no live map (a hack, or a printer session) still gets the printer row for Helper players
            // and whenever the printer is on, so it can always be switched off.
            if (printerSetting is not null && HelperTools.ShowRow(new AppPrefsStore(libraryRoot).Read(), "game-boy-printer", printerSetting.On))
            {
                menu = new PauseMenu(speed, ds, stereo, printer: printerSetting);
            }
        }

        // Task V17-4d4: the Rewind row (Game Boy family, Comfort players, or already on so it can be switched off).
        playerSettings ??= new PlayerSettingsStore(libraryRoot);
        hotkeys = ReadHotkeys(playerSettings);
        var rewindOn = playerSettings.ReadRewind();
        if (RewindSupport.ShowRow(system, new AppPrefsStore(libraryRoot).Read(), rewindOn))
        {
            rewindSetting = new RewindSetting(rewindOn);
            rewindBuffer = new RewindBuffer();
            menu.AddRewind(rewindSetting);
            report.Add($"rewind: {rewindSetting.Label} (saved setting; hold R, ring {rewindBuffer.MaxBytes / (1024 * 1024)} MB every {rewindBuffer.IntervalFrames} frames)");
        }

        // Task V131-1: the "Pause in background" row (Comfort players, or already on so it can be switched off). The pause itself needs only the saved setting.
        var focusPauseOn = PlaySessionInit.PauseInBackground(options.Bench is not null, playerSettings.ReadPauseInBackground); // V200-20: the pacing bench never pauses
        focusPauseSetting = new FocusPauseSetting(focusPauseOn);
        if (FocusPauseSetting.ShowRow(new AppPrefsStore(libraryRoot).Read(), focusPauseOn))
        {
            menu.AddFocusPause(focusPauseSetting);
        }

        report.Add($"focus pause: {focusPauseSetting.Label} ({(options.Bench is null ? "saved setting" : "forced off for the pacing bench")})");

        // Task V131-2: the "Break reminder" row (Comfort players, or a length already set so it can be put back to Off).
        breakSetting = new BreakReminderSetting(playerSettings.ReadBreakReminderMinutes());
        if (BreakReminderSetting.ShowRow(new AppPrefsStore(libraryRoot).Read(), breakSetting.On))
        {
            menu.AddBreakReminder(breakSetting);
        }

        report.Add($"break reminder: {breakSetting.Label} (saved setting)");
        StartPlayLimit();

        // Task V130-4: the sound rows (Comfort players, or any non-default value so it can be put back). The gain applies either way.
        soundSetting = new SoundSetting(playerSettings.ReadVolume(), gameOverrides.VolumeOverride, playerSettings.ReadMuteInBackground());
        if (SoundSupport.ShowRows(new AppPrefsStore(libraryRoot).Read(), soundSetting))
        {
            menu.AddSound(soundSetting);
        }

        report.Add($"sound: volume {soundSetting.MasterLabel}, this game {soundSetting.GameLabel}, mute in background {soundSetting.BackgroundLabel}, gain {soundSetting.Gain:0.00}");

        SetUpCheats(core, system, libraryRoot);
        if (liveMap is not null && EggHelper.Supports(liveMap.Generation) && EggHelper.ShowRow(new AppPrefsStore(libraryRoot).Read()))
        {
            menu.AddEggs();
        }

        if (TypeChartCard.ShowRow(new AppPrefsStore(libraryRoot).Read()))
        {
            menu.AddTypeChart();
        }

        menu.AddControls();

        SetUpComfort(core, system, libraryRoot, rom);

        var title = "Tallgrass - " + Path.GetFileNameWithoutExtension(options.RomPath);
        // No --scale: 3x, or 2x for DS and 3DS (V200-29c: PlaySessionInit).
        var startScale = PlaySessionInit.StartScale(options.Scale, twoScreens: ds is not null);
        (int, int) SizeAt(int scale) => ds?.WindowSize(scale) ?? ((int)av.Geometry.BaseWidth * scale, (int)av.Geometry.BaseHeight * scale);
        if (PlaySessionInit.FitsToDisplay(options.Scale) && Sdl3.SDL_GetDisplayUsableBounds(Sdl3.SDL_GetPrimaryDisplay(), out var usable))
        {
            // Task V13-3: step down until the window fits the desktop (3DS stacked at 2x is 960 tall).
            startScale = StartWindow.Scale(startScale, SizeAt, usable.W, usable.H);
            report.Add($"display usable area {usable.W}x{usable.H}: start scale {startScale}x");
        }

        var (startWidth, startHeight) = SizeAt(startScale);
        if (livePanel?.On == true)
        {
            panelColumns = PanelColumnsWanted();
            startWidth = HudRail.WindowWidthFor(startWidth, startHeight, panelColumns > 0);
        }

        if (!Sdl3.SDL_CreateWindowAndRenderer(title, startWidth, startHeight, Sdl3.WindowResizable, out window, out renderer))
        {
            return Finish("FAILED: SDL_CreateWindowAndRenderer: " + Sdl3.GetError());
        }

        try
        {
            // Pacing comes from FramePacer against the wall clock, not the display's refresh rate.
            Sdl3.SDL_SetRenderVSync(renderer, 0);
            if (options.Fullscreen)
            {
                ApplyFullscreen(on: true, startup: true);
            }
            using var audio = AudioFallback.TryOpen(() => new SdlAudioOutput(sampleRate, fps, clock), new DiagnosticsLog(LogPaths.DefaultFolder, "player").Warn);
            if (audio is not null)
            {
                core.AudioSink = audio.Write;
            }

            // Task V1-4: a gamepad's real per-device mapping (if the player remapped it via --controller-setup)
            // comes from the same library-root controllers.json the setup screen writes to; the library root is
            // just the ROM's own directory, same convention LibrarySavePaths already uses for save/state/history
            // files sitting next to it.
            // Task V13-6: the library root, not the game's per-system subfolder (Nintendo3DS\ etc.), which is where the
            // App's --controller-setup writes controllers.json.
            using var input = new PlayerInput(new ControllerProfileStore(libraryRoot), system, gameOverrides) { Turbo = turboInput, Macro = macroInput };
            using var script = options.ScriptPath is null ? null : new ScriptedInput(File.ReadAllText(options.ScriptPath), options.ScriptViaGamepad, system, oneHandedSide);
            script?.AttachVirtualGamepad();
            if (!StartReplay(core, system, rom, batteryPath))
            {
                StartRecording(core, system, rom, fps, batteryPath, resumed);
            }

            var start = DateTimeOffset.UtcNow;
            Func<DateTimeOffset> wallNow = () => start + clock.Elapsed;
            FramePacer? pacer = null;               // rebuilt whenever the speed changes or the game resumes (no catch-up burst)
            var pacerMultiplier = 1.0;
            FramePacer? pausedPacer = null;         // ticks the script clock at 60 Hz while the pause menu is open
            var dropLogPath = Path.Combine(options.OutDir, "dropped-frames.log");
            File.Delete(dropLogPath);
            var dropLog = new DroppedFrameLog(dropLogPath);
            using var writes = new SerialWorker("tallgrass play writes"); // V200-27c: journal ticks and the drop log, never saves
            var dropEvents = 0;
            long droppedAtNormalSpeed = 0;
            long framesRun = 0;
            var loopStart = clock.Elapsed;
            pacingFromMs = loopStart.TotalMilliseconds + ((options.Bench?.WarmupSeconds ?? 0) * 1000);
            var benchIdleAtStart = options.Bench is null ? null : PacingReport.SecondsSinceLastInput();
            benchWindow = options.Bench is null ? null : new WindowShare();
            AudioCounts? benchAudioAtStart = null;   // V200-21: audio ring counters when the measured part begins
            var nextSaveTick = clock.Elapsed + TimeSpan.FromSeconds(1);
            var segments = new SpeedSegments(fps, clock);
            speedSegments = segments;
            var lastRenderMs = -1000.0;
            if (script is null)
            {
                Toast(startNotice ?? StartToast(input.OpenGamepads > 0), 4000);
            }

            // One emulated frame: script steps due now, events, input, the core, audio rate control.
            void StepFrame()
            {
                var handBack = script?.Fire(ScriptFrame(), arg => ScriptPixelMatches(core, arg)) ?? [];
                var pumpStart = clock.Elapsed.TotalMilliseconds;
                PumpEvents(input, core, states);
                NoteSlow("events", framesRun, clock.Elapsed.TotalMilliseconds - pumpStart);
                stall.Add("events", clock.Elapsed.TotalMilliseconds - pumpStart);
                foreach (var step in handBack)
                {
                    DoScriptStep(step, core, framesRun);
                }

                if (quit || paused)
                {
                    return;
                }

                if (rewindSetting is { On: true } && rewindHeld && rewindBuffer is not null)
                {
                    // Task V17-4d4: every second frame goes back one snapshot (3x speed); the other frames just draw. The game's own clock
                    // (framesRun, comfort, live polls, splits) does not move while rewinding.
                    if (PlayLoop.RewindStepsBack(rewindFrames++) && rewindBuffer.StepBack() is { } past && core.Unserialize(past))
                    {
                        InvalidateComfort();
                        rewindSteps++;
                    }

                    core.Run();
                    audio?.OnVideoFrame(fps);
                    return;
                }

                input.TurboAllowed = TurboRules.Allowed(nuzlockeSetting?.Active == true, challengeSetting?.Active == true);
                input.Apply(core);
                ReplayFrame(core);
                RecordFrame(core);
                var runStart = clock.Elapsed.TotalMilliseconds;
                core.Run();
                overrideFrameBytes = null;
                CheckpointFrame(core);
                if (pendingGeometry is not null && ds is not null)
                {
                    // Task V13-6: the core re-read its 3D option during this Run, so this frame has the new shape.
                    ds.Geometry = pendingGeometry;
                    pendingGeometry = null;
                }

                NoteSlow("core.Run", framesRun, clock.Elapsed.TotalMilliseconds - runStart);
                stall.Add("core.Run", clock.Elapsed.TotalMilliseconds - runStart);
                ApplyComfort(core, framesRun);
                var audioStart = clock.Elapsed.TotalMilliseconds;
                audio?.OnVideoFrame(fps);
                stall.Add("audio sync", clock.Elapsed.TotalMilliseconds - audioStart);
                framesRun++;
                emulatedFrames = framesRun;
                if (rewindSetting is { On: true } && rewindBuffer is { } ring && ring.Tick())
                {
                    ring.Add(core.Serialize());
                }

                var tickStart = clock.Elapsed.TotalMilliseconds;
                if (framesRun % LivePollFrames == 0)
                {
                    PollLive(core);
                    PollWatch(core);
                }

                stall.Add("live", clock.Elapsed.TotalMilliseconds - tickStart);
                if (framesRun % JournalTickFrames == 0 && journal is { } openJournal)
                {
                    // V200-27c: the journal's flushed write took 11.4 s once (pacing legacy r3), so it runs off the play loop.
                    var now = DateTimeOffset.Now;
                    writes.Post(() => openJournal.Tick(now));
                }

                segments.Frame();
            }

            // Task V200-21: --qos on only (default off: no QoS call at all); undone when this scope ends, on this thread.
            using var qos = options.Qos ? PlayQos.Apply() : null;
            DsLinkBegin(core); // V200-27 (B8)
            while (!quit)
            {
                if (PlayLoop.TimeUp(clock.Elapsed, options.Seconds, options.Bench?.Seconds, pacingFromMs))
                {
                    break;
                }

                if (script is not null && PlayLoop.ScriptDone(options.Seconds is not null, script.Finished, ScriptFrame(), script.EndFrame))
                {
                    break;
                }

                if (clock.Elapsed >= nextSaveTick)
                {
                    var saveStart = clock.Elapsed.TotalMilliseconds;
                    if (newDs)
                    {
                        // V200-27 step 10: a write error keeps the game running; the buffer stays dirty and the next tick retries.
                        if (!battery.TryTick() && battery.LastError is { } saveError && clock.Elapsed.TotalMilliseconds - saveErrorToastMs >= DsSaveRam.RetryToastGap.TotalMilliseconds)
                        {
                            saveErrorToastMs = clock.Elapsed.TotalMilliseconds;
                            Toast(DsSaveRam.RetryToast, 4000);
                            report.Add("save: could not write the .sav (" + saveError + "); retrying");
                        }
                    }
                    else
                    {
                        battery.Tick();
                    }

                    rtc.Tick();
                    if (legacyDs)
                    {
                        // melonDS keeps its own save file current on disk already; this just mirrors it into
                        // the library so a crash mid-session loses at most ~1 s, same as GB/GBA's battery.Tick().
                        try
                        {
                            NdsSaveSync.SyncAfterSession(scratchDir, options.RomPath);
                        }
                        catch (IOException)
                        {
                            // A locked or briefly unavailable file: the next tick (or the final sync on quit) retries.
                        }
                    }

                    try
                    {
                        if (threeDsSave?.Tick() == true)
                        {
                            threeDsPacks++;
                        }
                    }
                    catch (IOException)
                    {
                        // Same as DS: the next tick or the final flush on quit retries.
                    }

                    nextSaveTick = clock.Elapsed + TimeSpan.FromSeconds(1);
                    stall.Add("save tick", clock.Elapsed.TotalMilliseconds - saveStart);
                }

                var windowFlags = Sdl3.SDL_GetWindowFlags(window);
                var hasFocus = (windowFlags & Sdl3.WindowInputFocus) != 0;
                if (benchWindow is not null && clock.Elapsed.TotalMilliseconds >= pacingFromMs)
                {
                    benchWindow.Note(windowFlags, clock.Elapsed.TotalMilliseconds);
                    benchAudioAtStart ??= audio?.Counts();
                }

                FocusPauseStep(hasFocus, input);
                BreakReminderStep(hasFocus && !paused && !focusTracker.Paused);
                PlayLimitStep(hasFocus && !paused && !focusTracker.Paused);
                DsLinkStep(core);
                if (DsLinkLive)
                {
                    (speed.Held, speed.Toggled) = (false, false); // V200-27 (B8): no fast-forward while linked
                }

                var held = PlayLoop.Held(paused, focusTracker.Paused);
                var multiplier = PlayLoop.Multiplier(held, speed.Multiplier);
                segments.Set(multiplier);
                audio?.SetMuted(PlayLoop.Muted(held, speed.Active, rewindHeld && rewindSetting?.On == true));
                audio?.SetGain(soundSetting!.GainWhen(hasFocus));
                if (!soundFocusReported && audio != null)
                {
                    soundFocusReported = true;
                    report.Add($"sound: window input focus {hasFocus}, gain applied {soundSetting!.GainWhen(hasFocus):0.00}");
                }

                var mode = PlayLoop.Mode(held, speed.IsUnlimited);
                if (mode == FrameMode.Held)
                {
                    pacer = null;
                    pausedPacer ??= new FramePacer(60, wallNow);
                    if (pausedPacer.FramesDueNow(1) == 0)
                    {
                        PumpEvents(input, core, states);
                        Sdl3.SDL_DelayPrecise(500_000);
                        continue;
                    }

                    pausedTicks++;
                    var pausedSteps = script?.Fire(ScriptFrame(), arg => ScriptPixelMatches(core, arg)) ?? [];
                    PumpEvents(input, core, states);
                    foreach (var step in pausedSteps)
                    {
                        DoScriptStep(step, core, framesRun);
                    }

                    presentIsNormal = false;
                    Render(core, captureTo: null);
                    continue;
                }

                pausedPacer = null;
                if (mode == FrameMode.Unlimited)
                {
                    // No pacing: run as many frames as fit in a 12 ms slice, then show the newest one.
                    pacer = null;
                    var sliceEnd = clock.Elapsed.TotalMilliseconds + PlayLoop.UnlimitedSliceMs;
                    do
                    {
                        StepFrame();
                    }
                    while (PlayLoop.KeepSlicing(quit, paused, speed.IsUnlimited, clock.Elapsed.TotalMilliseconds, sliceEnd));
                }
                else
                {
                    if (PlayLoop.RebuildPacer(pacer, multiplier, pacerMultiplier))
                    {
                        pacer = new FramePacer(fps * multiplier, wallNow);
                        pacerMultiplier = multiplier;
                    }

                    var due = pacer.FramesDueNow();
                    if (due == 0)
                    {
                        var waitStart = clock.Elapsed.TotalMilliseconds;
                        PumpEvents(input, core, states);
                        var sleepStart = clock.Elapsed.TotalMilliseconds;
                        stall.Add("events", sleepStart - waitStart);
                        Sdl3.SDL_DelayPrecise(500_000);
                        stall.Sleep(clock.Elapsed.TotalMilliseconds - sleepStart);
                        continue;
                    }

                    var dropped = PlayLoop.DroppedFrames(due, multiplier);
                    if (dropped > 0)
                    {
                        dropEvents++;
                        droppedAtNormalSpeed += dropped;
                        var (dropFrame, dropCount, dropAt) = (framesRun, dropped, start + clock.Elapsed);
                        writes.Post(() => dropLog.Record(dropFrame, dropCount, dropAt)); // V200-27c: a file append, off the play loop
                    }

                    if (PlayLoop.CountsForPacing(multiplier, clock.Elapsed.TotalMilliseconds, pacingFromMs))
                    {
                        pacing.AddFrames(due);
                    }

                    for (var i = 0; i < due && !quit && !paused; i++)
                    {
                        // Task V125-7: with frame skip on, only the newest of the frames played to catch up is drawn.
                        // V133-4: a recording or replay checkpoint frame is always drawn, so its picture hash is real.
                        core.VideoEnabled = PlayLoop.DrawCatchUpFrame(frameSkip, i, due) || recorder is { CheckpointNext: true } || replayer is { CheckNext: true };
                        StepFrame();
                    }

                    core.VideoEnabled = true;
                }

                // The pause menu opened during this pass: end the speed segment now, so the menu's first (slow, 100-200 ms) draw
                // below is not charged to the play stretch before it (V143-5: it made the last 1x segment read 0.91-0.96).
                if (paused)
                {
                    segments.Set(0);
                }

                // Fast-forward shows about 80 pictures a second at most; the frames in between only cost time.
                if (PlayLoop.SkipRender(multiplier, clock.Elapsed.TotalMilliseconds, lastRenderMs))
                {
                    continue;
                }

                var renderStart = clock.Elapsed.TotalMilliseconds;
                presentIsNormal = PlayLoop.PresentIsNormal(multiplier, paused, speed.IsUnlimited);
                Render(core, captureTo: null);
                lastRenderMs = renderStart;
                NoteSlow("render+present", framesRun, clock.Elapsed.TotalMilliseconds - renderStart);
            }

            // V200-21: the measured part ends here; underruns during shutdown (saves, no more samples) are not counted.
            AudioCounts? benchAudio = options.Bench is not null && benchAudioAtStart is { } audioStart ? audio?.Counts().Minus(audioStart) : null;
            segments.Set(-1);
            EndInputChecks();
            var seconds = (clock.Elapsed - loopStart).TotalSeconds;
            core.AudioSink = null;
            DsLinkEnd(core, "session ended");
            writes.Drain(); // V200-27c: the last journal tick and drop-log lines land before the final writes below
            if (writes.Failed > 0)
            {
                report.Add($"background writes: {writes.Failed} failed (journal tick or dropped-frame log)");
            }

            // Task V1-3: flush battery/RTC first so the history snapshot below copies the freshest bytes,
            // then the quick auto-state so quitting always leaves an exact "resume where you left off" —
            // regardless of how the loop ended (window closed, --seconds elapsed, or the script finished).
            // V200-29c: PlaySaveFlush holds the order and the conditions; each step below is the statement that ran inline.
            var (batteryFlushed, rtcFlushed, autoStateSaved, historySnapshot) = PlaySaveFlush.Run(new SaveFlushSteps
            {
                WaitLegacyDsChip = () =>
                {
                    // Review D1-8 (H1): the libretro melonDS build writes its save chip to disk only from retro_run, and only
                    // once more than 2 whole seconds have passed since the game's last write (NDSCart_SRAMManager::Flush).
                    // A save made in the last ~3 s before quitting would still sit in memory, so wait it out and run one frame.
                    Thread.Sleep(3100);
                    core.Run();
                },
                SyncLegacyDs = () => NdsSaveSync.SyncAfterSession(scratchDir, options.RomPath),
                FlushMelonDs = () => FlushNewDs(battery),
                FlushThreeDs = () => FlushThreeDs(threeDsSave!),
                FlushBattery = () => battery.FlushNow(),
                NoteComfort = () =>
                {
                    if (comfortMap is not null)
                    {
                        report.Add($"comfort: at quit; run-anywhere applied on {comfortRunFrames} frames, text printers sped {comfortPrintersSped} times, intro skipped {comfortIntroSkips} times, battle animations switched off on {comfortAnimationFrames} frames, bars jumped {comfortBarsJumped} times");
                    }
                },
                SaveSplits = SaveSplits,
                CheatsOff = () =>
                {
                    try
                    {
                        cheatsStore?.TurnAllOff(options.RomPath);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
                    {
                        report.Add($"cheats: could not switch the codes off at quit: {ex.Message}");
                    }
                },
                StorePlayLimit = () => StorePlayLimit("quit"),
                EndJournal = () =>
                {
                    journal?.End(DateTimeOffset.Now);
                    DrainJournalNotes();
                    report.Add($"journal: session closed {journal?.Session.End}; {journal?.Session.Length.TotalSeconds:F0} s");
                },
                NoteClock = () =>
                {
                    if (core.GetRtcState() is { Length: GameClock.RtcBufferLength } clockAtQuit)
                    {
                        report.Add($"game clock at quit: rtc regs {GameClock.Describe(clockAtQuit)}");
                    }
                },
                FlushRtc = rtc.FlushNow,
                SaveResumeState = () => states.SaveResume(core, LibrarySavePaths.ResumeSavePath(options.RomPath, system)),
                SnapshotHistory = () => history.SnapshotSaveEnd(threeDsSave?.Pack ?? batteryPath),
            }, system, legacyDs, KeepsResumeState(options));
            if (threeDsSave is not null)
            {
                report.Add($"3ds save: {threeDsPacks} packs while playing; library pack {(File.Exists(threeDsSave.Pack) ? new FileInfo(threeDsSave.Pack).Length + " bytes" : "none")}");
            }
            report.Add($"save on quit: battery flushed: {batteryFlushed}; rtc flushed: {rtcFlushed}; auto-state saved: {autoStateSaved};" +
                $"history snapshot: {(historySnapshot is null ? "none (no battery save yet)" : historySnapshot.FileName)}");
            report.Add(string.Create(CultureInfo.InvariantCulture, $"ran {framesRun} frames in {seconds:F1} s wall clock = {framesRun / seconds:F3} fps (target {fps:F4})"));
            report.Add(string.Create(CultureInfo.InvariantCulture, $"frame pacing (normal speed): {droppedAtNormalSpeed} dropped frames in {dropEvents} drop events (log: dropped-frames.log); {presents} presents, worst gap {worstPresentGapMs:F1} ms, gaps > 25 ms: {presentGapsOver25Ms}"));
            report.Add(PacingReport.Line(pacing)); // task V200-20: added beside the old line, which stays byte-for-byte
            if (qos is not null)
            {
                report.Add(qos.ReportLine);
            }

            if (options.Bench is { } bench)
            {
                benchWindow!.Note(Sdl3.SDL_GetWindowFlags(window), clock.Elapsed.TotalMilliseconds);
                var mode = Sdl3.SDL_GetCurrentDisplayMode(Sdl3.SDL_GetDisplayForWindow(window));
                var benchPath = Path.Combine(options.OutDir, PacingReport.BenchFileName);
                File.WriteAllText(benchPath, PacingReport.BenchFile(new PacingBenchResult(
                    Game: Path.GetFileName(options.RomPath),
                    CoreFps: fps,
                    PanelHz: mode is null || mode->RefreshRate <= 0 ? null : mode->RefreshRate,
                    WarmupSeconds: bench.WarmupSeconds,
                    RequestedSeconds: bench.Seconds,
                    MeasuredSeconds: Math.Max(0, clock.Elapsed.TotalMilliseconds - pacingFromMs) / 1000,
                    Window: benchWindow,
                    Presents: presentsMeasured,
                    Stats: pacing,
                    IdleAtStartSeconds: benchIdleAtStart,
                    IdleAtEndSeconds: PacingReport.SecondsSinceLastInput(),
                    Qos: qos is null ? "off" : "on; " + qos.Summary,
                    Audio: audio is null ? PacingReport.NoAudio : PacingReport.AudioLine(benchAudio))));
                report.Add($"pacing bench: wrote {benchPath}");
            }
            if (frameSkip)
            {
                report.Add($"frame skip: {core.VideoSkippedFrames} frames run without drawing");
            }

            report.AddRange(segments.Lines);
            report.Add($"comfort: menu opened {menuOpens} times; pad chord fired {chordFires} times; fullscreen toggled {fullscreenToggles} times; fast-forward setting {PlaySpeed.Label(speed.Setting)}");
            var rumbleAsk = core.Diagnostics.FirstOrDefault(d => d.StartsWith($"env {LibretroCore.EnvGetRumbleInterface}:", StringComparison.Ordinal));
            report.Add($"rumble: {rumbleAsk ?? "the core never asked (env 23)"}; {rumbleSends} sends to {input.OpenGamepads} pad(s)");
            if (liveMap is not null)
            {
                report.Add($"live panel: {livePanel!.Label} at quit; {livePolls} reads ({liveSane} sane, {liveRejected} rejected by the sane checks, {liveUnreadable} unreadable); last: {liveLast}");
                if (liveRejectReasons.Count > 0)
                {
                    report.Add($"live panel rejections: {string.Join("; ", liveRejectReasons.OrderByDescending(r => r.Value).Select(r => $"{r.Key} x{r.Value}"))}");
                }

                report.Add($"place: {(nuzlockeHack ? null : MapNames.For(liveSnapshot)) ?? "unknown (no name for this map)"} (map {liveSnapshot?.MapGroup}:{liveSnapshot?.MapNumber})");
                report.Add($"milestones: {milestonesUnlocked} unlocked this session, {milestones?.Unlocked.Count ?? 0} in all ({string.Join(", ", milestones?.Unlocked.Select(u => u.Id) ?? [])})");
            }

            if (challengeSetting is not null)
            {
                report.Add($"challenges: {challengeSetting.Label} at quit; type {(string.IsNullOrEmpty(challenge?.State.TypeName) ? "none" : challenge.State.TypeName)}; offenders {challenge?.Offenders.Count ?? 0}; banner \"{challenge?.Banner}\"");
            }

            if (nuzlockeSetting is not null)
            {
                report.Add($"nuzlocke: {nuzlockeSetting.Label} at quit; events {(nuzlockeEventCounts.Count == 0 ? "none" : string.Join(", ", nuzlockeEventCounts.Select(kv => $"{kv.Key} {kv.Value}")))}; routes {nuzlocke?.State.Routes.Count ?? 0}; graveyard {nuzlocke?.Graveyard.Count() ?? 0}");
            }

            if (shinySetting is not null)
            {
                report.Add($"shiny hunt: {shinySetting.Label} at quit; count {shinyHunt?.State.Count ?? 0}; found {shinyHunt?.State.ShinyFound ?? 0}; {shinyEncounters} encounters and {shinyBanners} shiny banners this run");
            }

            if (ds is not null)
            {
                report.Add($"ds screens: layout {ds.Label}, {ds.SwapLabel.ToLowerInvariant()}; {layoutChanges} layout changes; stylus presses {stylusPresses}, last touch {lastTouch}{(stereo is null ? "" : $"; 3d {stereo.Label}")}");
            }

            if (audio is null)
            {
                report.Add("audio: none (no usable audio device; played silent, see player.log)");
            }
            else
            {
                report.Add(string.Create(CultureInfo.InvariantCulture, $"audio: {audio.SampleRate} Hz stereo s16 via SDL audio stream, started at {audio.StartedAtSeconds:F2} s after {audio.PrefillFrames} frames prefill; {audio.FramesWritten} frames from core ({audio.FramesWritten / Math.Max(seconds, 0.001):F0}/s); {audio.DevicePulls} device pulls; rate-control ratio {audio.MinRatio:F4}..{audio.MaxRatio:F4} (last {audio.CurrentRatio:F4})"));
                report.Add($"audio ring: underrun {audio.UnderrunFrames} frames in {audio.UnderrunEvents} events, overrun {audio.OverrunFrames} frames, max buffered {audio.MaxBufferedFrames} frames" +
                    (audio.FirstUnderrunTimes.Count > 0 ? "; first underruns at s: " + string.Join(", ", audio.FirstUnderrunTimes.Select(t => t.ToString("F2", CultureInfo.InvariantCulture))) : ""));
            }

            report.Add("slowest steps over 20 ms: " + (slowest.Count == 0 ? "none" : string.Join("; ", slowest.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.What} {s.Ms:F0} ms @ frame {s.Frame}")))));
            report.Add($"stalls over 1 s between presents: {stall.Count}");
            report.AddRange(stall.Lines);
            report.Add($"input: {input.KeyDownEvents} key-down events; keyboard presses {Describe(input.KeyboardPresses)}; gamepad presses {Describe(input.GamepadPresses)}");
            if (macroInput is not null)
            {
                report.Add($"macro: started {macroInput.Starts} time(s)");
            }

            if (holdToggle || oneHandedSide is not null || turboInput is not null || macroInput is not null)
            {
                report.Add($"buttons sent (frames): {Describe(input.SentFrames)}");
            }

            if (system == GameSystem.Nintendo3DS)
            {
                report.Add($"circle pad: pushed on {input.CirclePadFrames} frames; last ({input.CirclePad.X},{input.CirclePad.Y})");
            }

            report.Add("gamepads seen: " + (input.GamepadsSeen.Count == 0 ? "none" : string.Join("; ", input.GamepadsSeen)));
            if (script is not null)
            {
                report.Add($"script: {options.ScriptPath} via {script.Mode}, end frame {script.EndFrame}, finished={script.Finished}");
                report.AddRange(script.UntilLog);
            }

            // V200-25b: the look textures go before the report is written (Finish); the finally destroys again only after a throw.
            DestroyLookTextures();
            report.Add($"display: look textures at quit {lookTexturesLive}");
            report.Add("integer scaling (output size -> scale, dest rect): " + string.Join("; ", scaleChanges));
            if (printerServer is { SaveFailures: > 0 } failedPrinter)
            {
                report.Add($"game boy printer: {failedPrinter.SaveFailures} write failure(s), {failedPrinter.UnsavedPictures} picture(s) not saved: {failedPrinter.LastSaveError}");
            }

            return Finish(quit ? "PASSED (window closed by user)" : "PASSED");
        }
        finally
        {
            // V200-29c: PlayTeardown holds the order; each step is the statement this finally ran before.
            PlayTeardown.Run(new TeardownSteps
            {
                StopStreamOverlay = StopStreamOverlayServer,
                DisposeDsLink = DsLinkDispose,
                DisposePrinter = () => printerServer?.Dispose(),
                DestroyLookTextures = DestroyLookTextures,
                HasFrameTexture = () => texture != 0,
                DestroyFrameTexture = () => Sdl3.SDL_DestroyTexture(texture),
                DestroySlotPictures = () =>
                {
                    foreach (var picture in slotPictures.Values)
                    {
                        Sdl3.SDL_DestroyTexture(picture.Texture);
                    }
                },
                DisposeUi = () => ui?.Dispose(),
                DestroyRenderer = () => Sdl3.SDL_DestroyRenderer(renderer),
                DestroyWindow = () => Sdl3.SDL_DestroyWindow(window),
            });
        }
    }

    private readonly List<(double Ms, string What, long Frame)> slowest = [];
    private readonly StallMeter stall = new(); // V200-27c: where a gap over 1 s between presents went
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> journalNotes = new();

    private void DrainJournalNotes()
    {
        while (journalNotes.TryDequeue(out var note))
        {
            report.Add(note);
        }
    }

    /// <summary>Keeps the 8 slowest single steps (> 20 ms) so a stall can be pinned on the core or the renderer.</summary>
    private void NoteSlow(string what, long frame, double ms)
    {
        if (ms < 20)
        {
            return;
        }

        slowest.Add((ms, what, frame));
        slowest.Sort((a, b) => b.Ms.CompareTo(a.Ms));
        if (slowest.Count > 8)
        {
            slowest.RemoveAt(8);
        }
    }

    /// <summary>V200 S0: the setting a worktree track sets (track-env.cmd) so its 3DS runs never write %LocalAppData%\Tallgrass\play.</summary>
    internal const string PlayFolderVariable = "TALLGRASS_PLAY";

    /// <summary>Where a game's scratch folders live: a 3DS game under <paramref name="playOverride"/> when set, else the user's local
    /// app data play folder (V13-5b); any other game in this instance's shared %TEMP% play folder (<see cref="TempScratch.Shared"/>:
    /// kept across sessions, a resumed DS game finds the save melonDS left there).</summary>
    internal static string ScratchRootFor(GameSystem system, string? playOverride) =>
        system == GameSystem.Nintendo3DS
            ? AppDataRoot.ForThisRun("play", playOverride, local: true)
            : TempScratch.Shared("play");

    /// <summary>Task D1-4: a short, stable, filesystem-safe key for a ROM's own scratch/save directory,
    /// derived from its full path so the same game always reuses the same directory across sessions
    /// (needed so a resumed DS game finds the save melonDS wrote there last time).</summary>
    private static string ScratchKeyFor(string romPath) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(romPath))))[..16];

    /// <summary>Task V13-4: Azahar runs file-system work on its own thread (async_fs_operations is on by default), so a save
    /// the game made on its last frames may still be landing on the SD card: wait a moment before the final pack.</summary>
    private static bool FlushThreeDs(ThreeDsSaveSync save)
    {
        Thread.Sleep(500);
        var kept = save.Flush();
        SaveWarning = save.Problem;
        return kept;
    }

    /// <summary>V200-27 step 10: the quit flush on melonDS DS. A write error is reported and shown after the game closes; the
    /// auto-state and history still run.</summary>
    private bool FlushNewDs(BatterySaveManager battery)
    {
        var flushed = battery.TryFlushNow();
        if (battery.LastError is { } error)
        {
            report.Add("save on quit: could not write the .sav (" + error + ")");
            SaveWarning = "Tallgrass couldn't write this game's save file when it closed (" + error + "). The last saved copy is untouched.";
        }

        return flushed;
    }

    /// <summary>Review V13-7 (M1): set when the final 3DS save pack could not be written; Program shows it after the game closes.</summary>
    public static string? SaveWarning { get; private set; }

    private static string Describe(Dictionary<JoypadButton, int> counts) =>
        counts.Count == 0 ? "none" : string.Join(" ", counts.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}x{kv.Value}"));


    private void Toast(string text, int milliseconds)
    {
        toast = text;
        toastUntilMs = clock.Elapsed.TotalMilliseconds + milliseconds;
    }

    /// <summary>The script clock: emulated frames plus the 60 Hz ticks spent in the pause menu, so a script can drive the menu.</summary>
    private long ScriptFrame() => emulatedFrames + pausedTicks + rewindFrames;


    public static string LastResult { get; private set; } = "";

    private int Finish(string result)
    {
        LastResult = result;
        WriteRecording();
        if (rewindSetting is { On: true })
        {
            report.Add($"rewind: {rewindSteps} steps back, {rewindFrames} ticks rewinding, {rewindBuffer?.Count ?? 0} snapshots kept at the end");
        }

        report.Add("RESULT " + result);
        var text = string.Join('\n', report) + "\n";
        File.WriteAllText(Path.Combine(options.OutDir, "play-report.txt"), text);
        Console.Write(text);
        return result.StartsWith("PASSED", StringComparison.Ordinal) ? 0 : 1;
    }
}
