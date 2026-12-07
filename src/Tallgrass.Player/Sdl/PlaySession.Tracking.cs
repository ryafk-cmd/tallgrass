using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player.Sdl;

internal sealed unsafe partial class PlaySession
{

    /// <summary>Task LF3-6: one HUD rail (never two columns); 1 while the Party panel is on and the rail is not collapsed, 0 otherwise.
    /// The rail's width and text scale come from Core/HudRail (at most 30% of the window).</summary>
    private int PanelColumnsWanted() => livePanel?.On == true && railExpanded ? 1 : 0;

    private bool railExpanded = true;       // task LF3-6: P (keyboard) or both stick clicks (pad) collapse the rail
    private HudTab railTab = HudTab.Party;  // [ and ] step through the tabs on offer
    private bool leftStickHeld;
    private bool rightStickHeld;
    private const float RailTop = 20f;      // logical pixels under the tab strip where a tab's content starts

    /// <summary>The rail's tabs for what is on now: Run when a helper column is picked, Soul Link when its panel is on in a tracked run.</summary>
    private IReadOnlyList<HudTab> RailTabs() => HudRail.Tabs(
        LivePanelModel.PickSecondColumn(battleSetting?.On == true, battleAdvice is not null, routeSetting?.On == true, trainingSetting?.On == true, nuzlocke is not null) != SecondColumn.None,
        soulLinkSetting?.On == true && nuzlocke is not null,
        memoryWatchOn);

    // Task V136-3: the WATCH tab (Advanced; the list is edited on the game's page in the app). Read-only: the watcher only gets an IReadOnlyGameMemory.
    private bool memoryWatchOn;
    private MemoryWatchStore? watchStore;
    private string? watchRomPath;
    private MemoryWatcher? watcher;
    private IReadOnlyList<WatchEntry> watchEntries = [];
    private IReadOnlyList<WatchReading>? watchReadings;

    /// <summary>Reads the list again from disk (called when the tab opens, so an edit made in the app shows) and starts new baselines.</summary>
    private void RebuildWatch()
    {
        watchReadings = null;
        try
        {
            watchEntries = watchStore is null || watchRomPath is null ? [] : watchStore.Read(watchRomPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            watchEntries = [];
            report.Add($"memory watch: could not read the list: {ex.Message}");
        }

        watcher = new MemoryWatcher(watchEntries);
    }

    private void PollWatch(LibretroCore core)
    {
        if (!memoryWatchOn || livePanel?.On != true || HudRail.Resolve(railTab, RailTabs()) != HudTab.Watch)
        {
            return;
        }

        if (watcher is null)
        {
            RebuildWatch();
        }

        watchReadings = watcher!.Update(LibretroGameMemory.For(core, gameSystem));
    }


    /// <summary>Task LF3-6: P collapses or expands the rail. Does nothing while the Party panel is off.</summary>
    private void RailToggle()
    {
        if (livePanel?.On != true)
        {
            Toast("Turn the Party panel on in the pause menu first", 2500);
            return;
        }

        railExpanded = !railExpanded;
        ApplyPanelWidth();
        report.Add($"hud rail: {(railExpanded ? "expanded" : "collapsed")} (script frame {ScriptFrame()})");
        Toast(HudRail.Toast(railExpanded, hotkeys.KeyName(HotkeyAction.HudRail)), 2000);
    }

    /// <summary>Task LF3-6: [ and ] step the rail to the previous or next tab.</summary>
    private void RailStep(int step)
    {
        if (livePanel?.On != true || !railExpanded)
        {
            return;
        }

        var tabs = RailTabs();
        railTab = HudRail.Step(HudRail.Resolve(railTab, tabs), tabs, step);
        if (railTab == HudTab.Watch)
        {
            RebuildWatch();
        }

        report.Add($"hud rail: tab {HudRail.Label(railTab)} (script frame {ScriptFrame()})");
    }

    /// <summary>Gives the window the room the rail now wants (a normal window only; fullscreen and maximised keep their size).</summary>
    private void ApplyPanelWidth()
    {
        var wanted = PanelColumnsWanted();
        if ((Sdl3.SDL_GetWindowFlags(window) & (Sdl3.WindowFullscreen | Sdl3.WindowMaximized)) == 0 && wanted != panelColumns)
        {
            Sdl3.SDL_GetRenderOutputSize(renderer, out var ow, out var oh);
            var width = wanted == 1 ? HudRail.WindowWidthFor(ow, oh, expanded: true) : ow - HudRail.Width(ow, oh, expanded: true);
            Sdl3.SDL_SetWindowSize(window, Math.Max(1, width), oh);
            Sdl3.SDL_SyncWindow(window);
        }

        panelColumns = wanted;
    }

    /// <summary>Task V116-2: the pause menu switched the Soul Link panel row; the choice is saved. The panel draws inside the Nuzlocke column, so the window keeps its size.</summary>
    private void SoulLinkPanelChanged()
    {
        try
        {
            playerSettings!.SaveSoulLinkPanel(soulLinkSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"soul link panel: could not save the setting: {ex.Message}");
        }

        soulLinkRefreshAtMs = 0;
        report.Add($"soul link panel: {soulLinkSetting!.Label} (script frame {ScriptFrame()})");
        Toast($"Soul Link panel: {soulLinkSetting.Label}", 2500);
    }

    /// <summary>Task V122-3: Custom rules for this game: its "next run recipe" (Tools > Run recipes) when one is set and still exists, else plain Custom.</summary>
    private NuzlockeRules CustomRulesForGame()
    {
        try
        {
            var libraryRoot = LibraryPaths.RootFor(options.RomPath);
            var recipe = new GameSettingsStore(libraryRoot).Read(options.RomPath).NextRunRecipe;
            var rules = new RunRecipeStore(libraryRoot).CustomRules(recipe);
            report.Add($"nuzlocke: Custom rules from {(rules.RecipeName is null ? "the plain Custom preset" : $"run recipe \"{rules.RecipeName}\"")}");
            return rules;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            return NuzlockeRules.FromPreset("Custom");
        }
    }

    /// <summary>The pause menu switched the Nuzlocke row: Off pauses tracking (the run stays on disk); a mode starts or resumes the run with that preset.</summary>
    private void NuzlockeChanged(LibretroCore core)
    {
        var mode = nuzlockeSetting!.Mode;
        var state = nuzlocke?.State ?? ReadStore<NuzlockeState?>("nuzlocke", () => nuzlockeStore!.Read(nuzlockeGameId, msg => report.Add($"nuzlocke: {msg}")), () => null);
        if (mode == "Off")
        {
            if (state is not null)
            {
                state.Active = false;
                TrySaveNuzlocke(state);
            }

            nuzlocke = null;
        }
        else
        {
            state ??= new NuzlockeState { GameId = nuzlockeGameId };
            state.Active = true;
            state.Hack = nuzlockeHack;
            if (state.Rules.Preset != mode)
            {
                state.Rules = mode == "Custom" ? CustomRulesForGame() : NuzlockeRules.FromPreset(mode);
            }

            if (mode == "Custom")
            {
                nuzlockeSetting.SetCustomRules(state.Rules); // V200-33: the four switches show what this run uses
            }

            nuzlocke = new NuzlockeTracker(state, liveMap!.Generation);
            TrySaveNuzlocke(state);
            if (!livePanel!.On)
            {
                livePanel.Toggle();
                LivePanelChanged(core);
            }
        }

        ApplyPanelWidth();
        liveSnapshot = null;
        PollLive(core);
        report.Add($"nuzlocke: mode {mode} (script frame {ScriptFrame()}); {(state is null ? "no run" : $"{state.Routes.Count} routes, {state.Mons.Count(m => !m.Alive)} in the graveyard")}");
        Toast($"Nuzlocke: {mode}", 2500);
        RefreshNuzlockeFixes(core);
    }

    /// <summary>V200-32: gives the pause menu's fix rows the run, the map the game is on (last good read) and the wild foe if a battle is on.</summary>
    private void RefreshNuzlockeFixes(LibretroCore core)
    {
        if (nuzlockeFixes is null)
        {
            return;
        }

        var foe = nuzlocke is not null && liveMap?.Encounter is not null ? LiveEncounterReader.Read(LibretroGameMemory.For(core, gameSystem), liveMap)?.Foe : null;
        nuzlockeFixes.Refresh(nuzlocke?.State, liveSnapshot is { } snap ? NuzlockeTracker.MapKey(snap) : null, PlaceTableId, foe?.Species, foe?.Level);
    }

    /// <summary>V200-32: A on a pause menu fix row: the fix goes on the run's journal, the run is saved at once, and a toast says what changed.</summary>
    private void NuzlockeFix(LibretroCore core)
    {
        if (nuzlocke is null || nuzlockeFixes?.ApplyPending() is not { } text)
        {
            return;
        }

        SaveNuzlocke(nuzlocke);
        report.Add($"nuzlocke: fix by hand: {text}; {nuzlocke.State.Fixes.Count} fixes, {nuzlocke.State.Routes.Count} routes, {nuzlocke.Graveyard.Count()} in the graveyard (script frame {ScriptFrame()})");
        Toast(text, 3000);
        RefreshNuzlockeFixes(core);
    }

    /// <summary>Task V200-33: a Custom rule switch changed in the pause menu: the run takes the four switches' rules and is saved.</summary>
    private void NuzlockeRulesChanged()
    {
        if (nuzlocke?.State is not { } state)
        {
            return;
        }

        var rules = nuzlockeSetting!.CustomRules;
        state.Rules = rules;
        TrySaveNuzlocke(state);
        report.Add($"nuzlocke: custom rules dupes {rules.DupesClause}, first encounter {rules.FirstEncounterOnly}, level caps {rules.LevelCaps}, no items {rules.NoBattleItems} (script frame {ScriptFrame()})");
    }

    /// <summary>Task V110-5: the pause menu switched the Challenge row: Off pauses it (the file stays); a mode starts or resumes it, a different mode starts fresh.</summary>
    private void ChallengeChanged(LibretroCore core)
    {
        var mode = challengeSetting!.Mode;
        var state = challenge?.State ?? ReadStore<ChallengeState?>("challenges", () => challengeStore!.Read(nuzlockeGameId, msg => report.Add($"challenges: {msg}")), () => null);
        if (mode == "Off")
        {
            if (state is not null)
            {
                state.Active = false;
                TrySaveChallenge(state);
            }

            challenge = null;
        }
        else
        {
            state ??= new ChallengeState { GameId = nuzlockeGameId };
            if (state.Mode != mode)
            {
                state.Mode = mode;
                state.TypeName = "";
                state.Evolved = [];
            }

            state.Active = true;
            challenge = new ChallengeTracker(state, liveMap!.Generation);
            TrySaveChallenge(state);
        }

        liveSnapshot = null;
        PollLive(core);
        report.Add($"challenges: mode {mode} (script frame {ScriptFrame()})");
        Toast($"Challenge: {mode}", 2500);
    }

    private bool TrySaveChallenge(ChallengeState state)
    {
        try
        {
            challengeStore!.Save(state);
            return true;
        }
        catch (IOException ex)
        {
            report.Add($"challenges: could not save: {ex.Message}");
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            report.Add($"challenges: could not save: {ex.Message}");
            return false;
        }
    }

    /// <summary>Task V110-5: feeds the last sane read to the challenge tracker, tells the player about a break and saves when the state changed.</summary>
    private void TrackChallenges()
    {
        if (challenge is null)
        {
            return;
        }

        foreach (var e in challenge.Update(liveSnapshot))
        {
            report.Add($"challenge: {e.Kind} {e.Text} (script frame {ScriptFrame()})");
            Toast(e.Text, 4000);
        }

        if (challenge.Dirty && TrySaveChallenge(challenge.State))
        {
            challenge.MarkSaved();
        }
    }



    /// <summary>End run was confirmed: the saved run is erased and tracking stops.</summary>
    private void NuzlockeEnded(LibretroCore core)
    {
        try
        {
            nuzlockeStore!.End(nuzlockeGameId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"nuzlocke: could not erase the run: {ex.Message}");
        }

        nuzlocke = null;
        nuzlockeSetting!.Set("Off");
        if (nuzlockeFixes is not null)
        {
            menu.AddNuzlockeFixes(nuzlockeFixes); // V200-32: the fix rows go with the run
            RefreshNuzlockeFixes(core);
        }

        ApplyPanelWidth();
        report.Add($"nuzlocke: run ended and erased (script frame {ScriptFrame()})");
        Toast("Nuzlocke run ended", 2500);
    }

    /// <summary>Reads the running game through the core's memory and keeps it only if every value is believable
    /// (<see cref="LivePanelModel.IsSane"/>); otherwise the panel shows "waiting for game data", never a wrong party.</summary>
    /// <summary>Task V19-2: decides once, at load, whether this session applies comfort switches: a GBA game with a bundled comfort map,
    /// an official dump, Comfort features on in the library's play style and at least one switch on for the game. Everything is
    /// runtime RAM only; nothing here writes a file.</summary>
    private void SetUpComfort(LibretroCore core, GameSystem system, string libraryRoot, byte[] rom)
    {
        if (system != GameSystem.GameBoyAdvance || romInfo is null)
        {
            return;
        }

        try
        {
            if (ComfortRuntime.SupportingMap(romInfo.GameCode)?.Comfort is not { } map)
            {
                report.Add("comfort: unavailable (no comfort map for this game)");
                return;
            }

            var sha = Convert.ToHexString(SHA256.HashData(rom));
            if (!ComfortRuntime.SupportsDump(sha))
            {
                report.Add("comfort: unavailable (not an official dump; a hack may move the game's RAM)");
                return;
            }

            if (!Extras.IsOn(new AppPrefsStore(libraryRoot).Read(), "comfort-instant-text")) // V200-6: always on; a Classic player's switches were cleared by the upgrade
            {
                report.Add("comfort: hidden");
                return;
            }

            var switches = new GameSettingsStore(libraryRoot).Read(options.RomPath).Comfort;
            if (!switches.Any)
            {
                report.Add("comfort: all switches off for this game");
                return;
            }

            var read = LibretroGameMemory.For(core, system);
            comfortRead = read;
            comfortWrite = ComfortWriter(read.Regions);
            comfortMap = map;
            comfortSwitches = switches;
            report.Add($"comfort: on; instant text {(switches.InstantText ? "on" : "off")}, run anywhere {(switches.RunAnywhere ? "on" : "off")}, skip intro {(switches.SkipIntro ? "on" : "off")}, fast bars {(switches.FastBars ? "on" : "off")}, battle animations off {(switches.NoBattleAnimations ? "on" : "off")} (runtime RAM only, ROM and save untouched)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException or System.Text.Json.JsonException)
        {
            comfortMap = null;
            report.Add($"comfort: unavailable ({ex.Message})");
        }
    }

    // V19-6 (L4): comfort switches only ever write GBA work RAM, never the cartridge's save memory.
    private static RangeLimitedMemoryWriter ComfortWriter(IReadOnlyList<LibretroMemoryRegion> regions) =>
        new RangeLimitedMemoryWriter(new LibretroMemoryWriter(regions), RangeLimitedMemoryWriter.GbaWorkRam);

    // V17-8 (L8): a state load, rewind step or reset can move the core's host pointers, so the next ApplyComfort rebuilds the view.
    private void InvalidateComfort()
    {
        battleRecap?.Reset();   // V136-8: a jump in time must not read as a battle ending
        if (recorder is { Recording: true } && frameHash is not null && lastStepDrew)
        {
            recorder.Checkpoint(frameHash());   // V133-4: the picture is still the last recorded frame's, so it becomes the end checkpoint
        }

        if (recorder is { Recording: true })
        {
            Toast("Recording stopped: the game jumped in time (state load, rewind or reset). What was recorded so far is kept", 5000);   // V134-1
        }

        recorder?.Cut("the game jumped (state loaded, rewind, reset or clip)");   // V133-3: the frames after a jump no longer follow from the start
        replayer?.Stop("the game jumped (state loaded, rewind, reset or clip)");
        comfortRead = null;
        comfortWrite = null;
        challenge?.Rebase();   // V110-6a (M1): a jump in time must not read a changed slot as an evolution
    }

    /// <summary>Task V133-3: --record-input starts recording here, after boot or resume (plans/V133-3.md). The core's state now is kept as frame 0,
    /// so a recording made after a resume replays from the same point; a resumed game whose state cannot be kept is not recorded.</summary>
    private void StartRecording(LibretroCore core, GameSystem system, byte[] rom, double fps, string batteryPath, bool resumed)
    {
        if (options.RecordInputPath is null)
        {
            return;
        }

        var comfort = Extras.IsOn(new AppPrefsStore(LibraryPaths.RootFor(options.RomPath)).Read(), "input-recording"); // V200-6: an Extra
        if (!InputRecordingRules.Allowed(comfort, nuzlockeSetting?.Active == true, challengeSetting?.Active == true))
        {
            report.Add("input recording: NOT started (Classic, Nuzlocke or challenge)");
            startNotice = "Not recording: Classic, Nuzlocke and challenge games cannot be recorded";
            return;
        }

        var state = core.Serialize();
        if (state.Length == 0 || state.Length > InputRecording.MaxStartStateBytes)
        {
            if (resumed)
            {
                report.Add($"input recording: NOT started (the resumed state cannot be kept, {state.Length} bytes)");
                return;
            }

            state = [];
        }

        var info = core.GetSystemInfo();
        var header = new InputRecordingHeader(
            system,
            rom.Length > 0 ? Convert.ToHexString(SHA256.HashData(rom)) : RomInfo.ContentSha256(options.RomPath) ?? "",
            InputRecording.SaveSha256(batteryPath),
            DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            $"{Marshal.PtrToStringUTF8(info.LibraryName)} {Marshal.PtrToStringUTF8(info.LibraryVersion)}",
            fps,
            ComfortWrites: comfortMap is not null);
        recorder = new InputRecorder(header, state);
        frameHash = core.LastFrameHash64;
        report.Add($"input recording: started ({(state.Length > 0 ? $"from a {state.Length}-byte state" : "from power-on")}, core {header.Core})");
    }

    /// <summary>Task V133-3: records what the core reads this frame; a Nuzlocke or challenge switched on mid-play ends the recording.</summary>
    private void RecordFrame(LibretroCore core)
    {
        if (recorder is not { Recording: true })
        {
            return;
        }

        if (!InputRecordingRules.Allowed(true, nuzlockeSetting?.Active == true, challengeSetting?.Active == true))
        {
            if (lastStepDrew)
            {
                recorder.Checkpoint(core.LastFrameHash64());
            }

            recorder.Cut("a Nuzlocke or challenge was switched on");
            return;
        }

        recordedComfortWrites |= cheatSession.Cheated || comfortMap is not null;
        recorder.Add(core.InputSnapshot());
    }

    /// <summary>Task V133-4: --replay-input checks the recording against this game, save and core and loads its start state (plans/V133-4.md).
    /// False when there is nothing to replay (the session may record instead); a refusal is a plain toast and report line, and the game plays
    /// normally without recording.</summary>
    private bool StartReplay(LibretroCore core, GameSystem system, byte[] rom, string batteryPath)
    {
        if (options.ReplayInputPath is not { } path)
        {
            return false;
        }

        var comfort = Extras.IsOn(new AppPrefsStore(LibraryPaths.RootFor(options.RomPath)).Read(), "input-recording"); // V200-6: an Extra
        if (!InputRecordingRules.Allowed(comfort, nuzlockeSetting?.Active == true, challengeSetting?.Active == true))
        {
            report.Add("input replay: refused: Classic, Nuzlocke or challenge");
            startNotice = "Replay is not available in Classic, Nuzlocke and challenge games";
            return true;
        }

        InputRecording? recording;
        string? error;
        try
        {
            (recording, error) = InputRecording.Read(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (recording, error) = (null, ex.Message);
        }

        var info = core.GetSystemInfo();
        var coreName = $"{Marshal.PtrToStringUTF8(info.LibraryName)} {Marshal.PtrToStringUTF8(info.LibraryVersion)}";
        var refusal = recording is null
            ? "This recording could not be read."
            : InputReplayRules.Refusal(
                recording.Header,
                system,
                rom.Length > 0 ? Convert.ToHexString(SHA256.HashData(rom)) : RomInfo.ContentSha256(options.RomPath) ?? "",
                InputRecording.SaveSha256(batteryPath),
                coreName);
        if (refusal is null && recording!.StartState.Length > 0 && !core.Unserialize(recording.StartState))
        {
            refusal = "The recording's starting point could not be loaded.";
        }

        if (refusal is not null)
        {
            report.Add($"input replay: refused: {refusal}{(error is null ? "" : $" ({error})")}");
            startNotice = refusal;
            return true;
        }

        InvalidateComfort();
        replayer = new InputReplayer(recording!);
        replayReadsClock = InputReplayRules.ReadsClock(system, rom);
        frameHash = core.LastFrameHash64;
        if (recording!.Header.ComfortWrites != (comfortMap is not null))
        {
            report.Add($"input replay: warning: comfort memory writes were {(recording.Header.ComfortWrites ? "on" : "off")} when recorded and are {(comfortMap is not null ? "on" : "off")} now, so it may drift");
        }

        report.Add($"input replay: started ({recording.FrameCount} frames, {recording.Checkpoints.Count} checkpoints, {(recording.StartState.Length > 0 ? $"from a {recording.StartState.Length}-byte state" : "from power-on")})");
        startNotice = $"Replaying a recording ({recording.FrameCount / Math.Max(1, (int)Math.Round(recording.Header.Fps))} s)";
        return true;
    }

    /// <summary>Task V133-4: while a replay runs, the core reads the recorded frame instead of the player's input; when it ends the player's
    /// input takes over (the next frame).</summary>
    private void ReplayFrame(LibretroCore core)
    {
        if (replayer is null || replayEnded)
        {
            return;
        }

        if (replayer.TryNext(out var frame))
        {
            core.LoadInput(frame);
            return;
        }

        replayEnded = true;
        report.Add($"input replay: {replayer.Summary()}");
        if ((replayer.DesyncFrame is not null || replayer.StopReason is not null) && replayReadsClock)
        {
            report.Add("input replay: note: this game reads the clock (berries, tides, day and night), so a drift can come from the time of day rather than the buttons");
        }

        Toast(replayer.DesyncFrame is null && replayer.StopReason is null ? "Replay finished: it played back the same" : "Replay finished: it drifted from the recording (see the play report)", 5000);
    }

    /// <summary>Task V133-4: hashes the picture only on checkpoint frames (recording or replay).</summary>
    private void CheckpointFrame(LibretroCore core)
    {
        lastStepDrew = core.VideoEnabled;
        if (recorder is { CheckpointDue: true } && lastStepDrew)
        {
            recorder.Checkpoint(core.LastFrameHash64());
        }

        if (replayer is { CheckDue: true } && !replayEnded)
        {
            replayer.Check(core.LastFrameHash64());
        }
    }

    /// <summary>Task V133-4: when play ends, the recording gets its end checkpoint and an unfinished replay its report line.</summary>
    private void EndInputChecks()
    {
        if (recorder is { Recording: true } && frameHash is not null && lastStepDrew)
        {
            recorder.Checkpoint(frameHash());
        }

        if (replayer is not null && !replayEnded)
        {
            replayEnded = true;
            if (replayer.Played < replayer.Recording.FrameCount)
            {
                replayer.Stop("play ended before the recording did");
            }

            report.Add($"input replay: {replayer.Summary()}");
        }
    }

    /// <summary>Task V133-3: writes the recording when the session ends (nothing when no frame was recorded).</summary>
    private void WriteRecording()
    {
        if (recorder is null || options.RecordInputPath is not { } path)
        {
            return;
        }

        var recording = recorder.Finish(recordedComfortWrites);
        if (recording.FrameCount == 0)
        {
            report.Add("input recording: no frames recorded, nothing written");
            return;
        }

        try
        {
            recording.Write(path);
            report.Add($"input recording: {recording.FrameCount} frames, {recording.Runs.Count} runs, {new FileInfo(path).Length} bytes{(recorder.CutReason is { } why ? $", stopped early: {why}" : "")}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"input recording: could not write {path}: {ex.Message}");
        }
    }

    private void ApplyComfort(LibretroCore core, long frame)
    {
        if (comfortMap is null)
        {
            return;
        }

        // The core's memory map can arrive after load and its host pointers can move (a state load), so the view is rebuilt every
        // 30 frames, and every frame until the map has regions at all.
        if (comfortRead is null || comfortWrite is null || comfortRead.Regions.Count == 0 || frame % 30 == 0)
        {
            comfortRead = LibretroGameMemory.For(core, gameSystem);
            comfortWrite = ComfortWriter(comfortRead.Regions);
        }

        var change = ComfortRuntime.Apply(comfortRead, comfortWrite, comfortMap, comfortSwitches);
        if (change.RunningAllowed)
        {
            comfortRunFrames++;
        }

        comfortPrintersSped += change.PrintersSped;
        comfortBarsJumped += change.BarsJumped;
        if (change.IntroSkipped)
        {
            comfortIntroSkips++;
        }

        if (change.AnimationsOff)
        {
            comfortAnimationFrames++;
        }
    }

    /// <summary>V126-3: the name a state saved now gets, from the last live read (Gen 3/4 only; null otherwise, so the state shows its time only).</summary>
    private string? CurrentStateLabel() => liveMap is null ? null : StateLabel.For(liveSnapshot, liveMap.Generation, !nuzlockeHack);

    private void PollLive(LibretroCore core)
    {
        // V14-5: milestones are read from the live game whether or not the panel is on.
        if (liveMap is null)
        {
            return;
        }

        livePolls++;
        var snapshot = LiveGameReader.Read(LibretroGameMemory.For(core, gameSystem), liveMap);
        if (snapshot is null)
        {
            liveUnreadable++;
            liveSnapshot = null;
        }
        else if (LivePanelModel.RejectReason(snapshot, liveMap.Generation) is { } reason)
        {
            liveRejected++;
            liveRejectReasons[reason] = liveRejectReasons.GetValueOrDefault(reason) + 1;
            liveSnapshot = null;
        }
        else
        {
            liveSane++;
            liveSnapshot = snapshot;
        }

        liveLast = liveSnapshot is { } s
            ? $"{s.Party.Count} in party ({string.Join(", ", s.Party.Select(m => $"{m.SpeciesName}{(m.Shiny ? " (shiny)" : "")} Lv{m.Level} {m.Hp}/{m.MaxHp}"))}); badges {s.BadgeCount}; money {s.Money}"
            : snapshot is null ? "unreadable" : "rejected by the sane checks";
        streamServer?.Update(liveSnapshot, liveMap.Generation);
        if (trainingSetting is not null)
        {
            trainingSetting.PartyCount = liveSnapshot?.Party.Count ?? 0;
        }

        TrackBattle(core);
        TrackRoute();

        // Task V1201-5: once a cheat has been on, the run-keeping features record nothing for the rest of the session.
        if (CheatRules.PausesTrackers(cheatSession))
        {
            catchAnswer = null;
            return;
        }

        TrackNuzlocke(core);
        TrackCatchCheck(core);
        TrackChallenges();
        TrackShiny(core);
        TrackBattleRecap(core);
        TrackSplits();
        TrackMilestones();
    }

    /// <summary>Task V1201-5: the game's saved cheat codes. A game starts with only the codes the player switched on in the Game page
    /// (the quit below switches everything off again, so nothing carries over by itself). Only Game Boy / Color / Advance games with
    /// at least one code and a Comfort player get the pause-menu row; a Classic player never has the cheat file read.</summary>
    private void SetUpCheats(LibretroCore core, GameSystem system, string libraryRoot)
    {
        if (!CheatParser.Supports(system) || !Extras.IsOn(new AppPrefsStore(libraryRoot).Read(), "game-cheats")) // V200-6: an Extra
        {
            return;
        }

        cheatsStore = new GameCheatsStore(libraryRoot);
        try
        {
            var all = cheatsStore.Read(options.RomPath, msg => report.Add($"cheats: {msg}"));
            var codes = all.Where(c => c.Enabled).Select(c => c.CoreCode).ToList();
            report.Add($"cheats: {all.Count} saved code{(all.Count == 1 ? "" : "s")}, {codes.Count} on at start");
            if (all.Count > 0)
            {
                cheatsSetting = new CheatsSetting(all.Count, codes.Count);
                menu!.AddCheats(cheatsSetting);
            }

            if (codes.Count > 0)
            {
                var applied = core.ApplyCheats(codes);
                cheatSession.Update(codes.Count);
                report.Add($"cheats: {codes.Count} codes {(applied ? "set in the core" : "NOT set (core has no cheat support)")} at start; trackers paused");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            report.Add($"cheats: could not read the list: {ex.Message}");
        }
    }

    private void CheatsChanged(LibretroCore core)
    {
        var coreTookCheats = true;
        try
        {
            var path = options.RomPath;
            if (cheatsSetting!.On)
            {
                foreach (var cheat in cheatsStore!.Read(path))
                {
                    cheatsStore.SetEnabled(path, cheat.Id, true);
                }
            }
            else
            {
                cheatsStore!.TurnAllOff(path);
            }

            var codes = cheatsStore.Enabled(path).Select(c => c.CoreCode).ToList();
            var applied = core.ApplyCheats(codes);
            coreTookCheats = applied || codes.Count == 0;
            cheatSession.Update(codes.Count);
            report.Add($"cheats: {cheatsSetting.Label}; {codes.Count} codes {(applied ? "set in the core" : "NOT set (core has no cheat support)")}; trackers {(CheatRules.PausesTrackers(cheatSession) ? "paused" : "running")} (script frame {ScriptFrame()})");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            report.Add($"cheats: could not save the switch: {ex.Message}");
        }

        Toast(coreTookCheats ? $"Cheats: {cheatsSetting!.Label}" : "Cheats are not supported by this core", 2500);
    }

    private double SplitsClock() => emulatedFrames / coreFps;

    /// <summary>Task V110-3: feeds the live read to the splits tracker (emulated time, so fast-forward counts) and saves the run when a split fires. Read-only.</summary>
    private void TrackSplits()
    {
        if (splitsSetting?.On != true || splitsTracker is null || liveSnapshot is not { } snapshot)
        {
            return;
        }

        if (!splitsTracker.Observe(SplitsClock(), snapshot))
        {
            return;
        }

        if (splitsTracker.Current is { } run)
        {
            report.Add($"splits: clock {SplitsClock():F1} s; run {(run.Complete ? "complete" : "on")}: {string.Join(", ", run.Times.Select(t => $"{t.Id}={(t.Seconds is { } sec ? sec.ToString("F1", CultureInfo.InvariantCulture) : "had")}"))}");
        }

        SaveSplits();
    }

    private void SaveSplits()
    {
        if (splitsTracker is null || splitsState is null || splitsStore is null || splitsTracker.Current is not { HasTimed: true })
        {
            return;
        }

        splitsTracker.ApplyTo(splitsState);
        try
        {
            splitsStore.Save(splitsState);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"splits: could not save the runs: {ex.Message}");
        }
    }

    /// <summary>Task V130-4: the pause menu changed a sound row: remember the all-games choices and this game's own volume (the gain itself is applied each frame).</summary>
    private void SoundChanged()
    {
        try
        {
            playerSettings!.SaveSound(soundSetting!.MasterPercent, soundSetting.MuteInBackground);
            new GameSettingsStore(LibraryPaths.RootFor(options.RomPath)).SaveVolume(options.RomPath, soundSetting.GamePercent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            report.Add($"sound: could not save the setting: {ex.Message}");
        }

        report.Add($"sound: volume {soundSetting!.MasterLabel}, this game {soundSetting.GameLabel}, mute in background {soundSetting.BackgroundLabel}, gain {soundSetting.Gain:0.00}");
    }

    /// <summary>Task V131-1: the pause menu switched "Pause in background": remember the choice.</summary>
    private void FocusPauseChanged()
    {
        try
        {
            playerSettings!.SavePauseInBackground(focusPauseSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            report.Add($"focus pause: could not save the setting: {ex.Message}");
        }

        report.Add($"focus pause: {focusPauseSetting!.Label}");
        Toast($"Pause in background: {focusPauseSetting.Label}", 2500);
    }

    /// <summary>Task V131-2: the pause menu stepped "Break reminder": remember the length (the tracker starts its count over).</summary>
    private void BreakReminderChanged()
    {
        try
        {
            playerSettings!.SaveBreakReminderMinutes(breakSetting!.Minutes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            report.Add($"break reminder: could not save the setting: {ex.Message}");
        }

        report.Add($"break reminder: {breakSetting!.Label}");
        Toast($"Break reminder: {breakSetting.Label}", 2500);
    }

    /// <summary>Task V131-2: each frame, count play time (only while the game really runs) and note the moment the reminder is due.</summary>
    private void BreakReminderStep(bool running)
    {
        var now = clock.Elapsed;
        // The first call and any stall (a long save or window drag) must not count as play time: at most one second per step.
        var delta = breakLastTick == TimeSpan.Zero ? TimeSpan.Zero : TimeSpan.FromTicks(Math.Min((now - breakLastTick).Ticks, TimeSpan.TicksPerSecond));
        breakLastTick = now;
        var minutes = breakSetting?.Minutes ?? 0;
        // A hidden test option makes a minute of play last this many real seconds, so a check does not need half an hour.
        var speedUp = options.BreakTestSeconds is { } s and > 0 ? 60.0 / s : 1.0;
        if (breakTracker.Update(minutes, delta, running, speedUp))
        {
            report.Add($"break reminder: due after {minutes} min played");
        }
    }

    /// <summary>Task V135-4: at start, read the self-set limit (Settings > Play) and today's counted play time; no limit means no tracker work.</summary>
    private void StartPlayLimit()
    {
        var libraryRoot = LibraryPaths.RootFor(options.RomPath);
        var prefs = new AppPrefsStore(libraryRoot).Read();
        var minutes = PlayTimeLimit.Normalise(prefs.PlayLimitMinutes);
        if (minutes == 0)
        {
            report.Add("play limit: Off (saved setting)");
            return;
        }

        limitStore = new PlayTimeToday(libraryRoot);
        var today = DateOnly.FromDateTime(DateTime.Now);
        limitTracker = new PlayTimeLimitTracker(minutes, prefs.PlayLimitDaily, limitStore.Read(today), today);
        report.Add($"play limit: {PlayTimeLimit.Label(minutes)}, {PlayTimeLimit.ModeLabel(prefs.PlayLimitDaily)} (saved setting); {(int)limitTracker.Remaining.TotalSeconds} s left at start");
    }

    /// <summary>Task V135-4: each frame, count play time toward the limit; warn once, then quit through the normal save path.</summary>
    private void PlayLimitStep(bool running)
    {
        if (limitTracker is null)
        {
            return;
        }

        var now = clock.Elapsed;
        var delta = limitLastTick == TimeSpan.Zero ? TimeSpan.Zero : TimeSpan.FromTicks(Math.Min((now - limitLastTick).Ticks, TimeSpan.TicksPerSecond));
        limitLastTick = now;
        // A hidden test option makes a minute of play last this many real seconds, so a check does not need an hour.
        var speedUp = options.PlayLimitTestSeconds is { } s and > 0 ? 60.0 / s : 1.0;
        switch (limitTracker.Update(delta * speedUp, running, DateOnly.FromDateTime(DateTime.Now)))
        {
            case PlayLimitEvent.Warn:
                report.Add($"play limit: warning, {(int)limitTracker.Remaining.TotalSeconds} s left");
                break;
            case PlayLimitEvent.Close:
                report.Add("play limit: used up, saving and closing");
                quit = true;
                break;
        }

        if (now - limitLastStored >= TimeSpan.FromSeconds(30))
        {
            limitLastStored = now;
            StorePlayLimit("periodic");
        }
    }

    /// <summary>Task V135-4: keep today's counted time on disk (every ~30 s and at quit) so a daily limit survives closing the game.</summary>
    private void StorePlayLimit(string when)
    {
        if (limitTracker is null || limitStore is null || !limitTracker.Daily)
        {
            return;
        }

        if (!limitStore.WriteSession(DateOnly.FromDateTime(DateTime.Now), limitSessionId, limitTracker.Session))
        {
            report.Add($"play limit: could not store the time counted ({when}); play goes on");
        }
        else if (when == "quit")
        {
            report.Add($"play limit: stored {limitTracker.Counted.TotalSeconds:F0} s counted");
        }
    }

    /// <summary>Task V135-4: the same dark pill as the break reminder, with the limit's two lines.</summary>
    private void DrawPlayLimit(float vw, float vh)
    {
        var lines = limitTracker!.Lines();
        var width = (lines.Max(l => l.Length) * 8) + 12;
        var pill = new Sdl3.FRect { X = (vw - width) / 2, Y = vh - 34, W = width, H = 28 };
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
        Sdl3.SDL_SetRenderDrawColor(renderer, 10, 12, 16, 210);
        Sdl3.SDL_RenderFillRect(renderer, &pill);
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, 0);
        Text(lines[0], vw, vh - 30, 255, 220, 80, centered: true);
        Text(lines[1], vw, vh - 20, 255, 255, 255, centered: true);
    }

    /// <summary>Task V131-1: each frame, pause when the window lost focus and resume when it is back (only a pause this step made; the menu's own pause is left alone).</summary>
    private void FocusPauseStep(bool hasFocus, PlayerInput input)
    {
        if (lastFocus != hasFocus)
        {
            lastFocus = hasFocus;
            report.Add($"focus pause: window focus {(hasFocus ? "gained" : "lost")} at script frame {ScriptFrame()}");
            if (!hasFocus)
            {
                chord.Reset(); // V200-23b: button-ups may never arrive while the window is in the background
            }
        }

        switch (focusTracker.Update(focusPauseSetting?.On == true, hasFocus, paused))
        {
            case FocusPauseAction.Pause:
                focusPauses++;
                report.Add($"focus pause: paused, window lost focus (#{focusPauses})");
                break;
            case FocusPauseAction.Resume:
                input.MaskHeldUntilReleased();
                rewindHeld = false;
                report.Add("focus pause: resumed");
                break;
        }
    }

    /// <summary>Task V17-4d4: the pause menu switched Rewind: remember it and start the history afresh.</summary>
    private void RewindChanged()
    {
        try
        {
            playerSettings!.SaveRewind(rewindSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"rewind: could not save the setting: {ex.Message}");
        }

        rewindBuffer?.Clear();
        rewindHeld = false;
        report.Add($"rewind: {rewindSetting!.Label} (script frame {ScriptFrame()}, {rewindSteps} steps back so far)");
        Toast($"Rewind: {rewindSetting.Label}", 2500);
    }

    /// <summary>Task V110-3: the pause menu switched the splits: remember it; switching on starts a fresh run (splits already true count as carried).</summary>
    private void SplitsChanged()
    {
        try
        {
            playerSettings!.SaveSplits(splitsSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"splits: could not save the setting: {ex.Message}");
        }

        if (splitsSetting!.On && splitsDefs is not null)
        {
            SaveSplits();
            splitsTracker = new SplitRunTracker(splitsDefs);
        }

        report.Add($"splits: {splitsSetting.Label} (script frame {ScriptFrame()})");
        Toast($"Splits: {splitsSetting.Label}", 2500);
    }

    /// <summary>Task V110-3: the splits overlay at the top left of the game picture: the run clock and up to six rows around the next split.</summary>
    private void DrawSplits()
    {
        if (splitsDefs is null || splitsTracker?.Current is not { } run)
        {
            return;
        }

        if (!ReferenceEquals(splitsGhostFor, run) || splitsGhostRuns != (splitsState?.Runs.Count ?? 0))
        {
            splitsGhostFor = run;
            splitsGhostRuns = splitsState?.Runs.Count ?? 0;
            splitsGhost = SplitGhost.Pick(splitsState, run);
            report.Add($"splits: racing {(splitsGhost is null ? "no earlier run" : $"the {splitsGhost.Label} run ({splitsGhost.Run.Times.Count(t => t.Seconds is not null)} timed splits)")}");
        }

        var header = SplitsPanelModel.Header(splitsTracker.ElapsedAt(SplitsClock()), run.Complete, splitsGhost);
        var lines = SplitsPanelModel.Lines(splitsDefs, run, splitsGhost);
        var width = Math.Max(header.Length, lines.Count == 0 ? 0 : lines.Max(l => l.Text.Length)) * 8 + 8;
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
        Sdl3.SDL_SetRenderDrawColor(renderer, 0, 0, 0, 150);
        var back = new Sdl3.FRect { X = 2, Y = 2, W = width, H = ((lines.Count + 1) * 10) + 4 };
        Sdl3.SDL_RenderFillRect(renderer, &back);
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, 0);
        DrawText(header, 6, 5, run.Complete ? (byte)120 : (byte)255, run.Complete ? (byte)230 : (byte)255, run.Complete ? (byte)120 : (byte)255);
        for (var i = 0; i < lines.Count; i++)
        {
            var (r, g, b) = lines[i].Kind switch
            {
                SplitLineKind.Done => ((byte)120, (byte)230, (byte)120),
                SplitLineKind.Carried => ((byte)150, (byte)150, (byte)150),
                SplitLineKind.Next => ((byte)255, (byte)220, (byte)80),
                _ => ((byte)110, (byte)110, (byte)110),
            };
            DrawText(lines[i].Text, 6, 5 + ((i + 1) * 10), r, g, b);
        }
    }

    /// <summary>Task V110-2: refreshes the route helper's lines when the map, the party, the Living Dex or the column height changed. Read-only.</summary>
    private void TrackRoute()
    {
        if (routeSetting?.On != true)
        {
            return;
        }

        if (routeDexTask is { IsCompleted: true } done)
        {
            routeDexTask = null;
            try
            {
                var (dex, log) = done.Result;
                routeDex = dex;
                foreach (var line in log)
                {
                    report.Add($"route helper: {line}");
                }

                report.Add($"route helper: Living Dex {(dex is null ? "unavailable (owned marks hidden)" : $"loaded ({dex.Count} species)")}");
            }
            catch (AggregateException ex)
            {
                report.Add($"route helper: Living Dex could not be read: {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        // An empty party means no save is loaded yet (intro or boot): the map bytes are still zero and would read as map 0:0.
        var snapshot = liveSnapshot is { Party.Count: > 0 } ? liveSnapshot : null;
        var key = $"{snapshot?.GameId}|{snapshot?.MapGroup}:{snapshot?.MapNumber}|{string.Join(',', snapshot?.Party.Select(m => m.Species) ?? [])}|{routeDex?.Count}|{routeRows}|{routeDexTask is null}";
        if (key == routeLinesKey)
        {
            return;
        }

        routeLinesKey = key;
        var area = RouteHelper.For(snapshot);
        var name = nuzlockeHack ? null : MapNames.For(snapshot);
        var owned = RouteHelperPanelModel.OwnedLookup(routeDex, snapshot?.Party.Select(m => m.Species) ?? []);
        routeLines = RouteHelperPanelModel.Lines(snapshot is not null, name ?? (snapshot is null ? null : MapNames.IdText($"{snapshot.MapGroup}:{snapshot.MapNumber}")), area, owned, routeRows, nuzlockeHack);
        if (area is not null && snapshot is not null)
        {
            report.Add($"route helper: map {snapshot.MapGroup}:{snapshot.MapNumber} {name ?? "?"}: {string.Join("; ", routeLines.Skip(2).Select(l => l.Text))} (script frame {ScriptFrame()})");
        }
        else if (snapshot is not null)
        {
            report.Add($"route helper: map {snapshot.MapGroup}:{snapshot.MapNumber} {name ?? "?"}: no wild list (script frame {ScriptFrame()})");
        }
    }

    /// <summary>Task V110-2: the pause menu switched the route helper: remember it, turn the party panel on (the list lives in its second column), start loading the Living Dex once in the background.</summary>
    private void RouteHelperChanged(LibretroCore core)
    {
        try
        {
            playerSettings!.SaveRouteHelper(routeSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"route helper: could not save the setting: {ex.Message}");
        }

        if (routeSetting!.On && !livePanel!.On)
        {
            livePanel.Toggle();
            panelOpenedByHelper = true;
            LivePanelChanged(core);
        }
        else if (!routeSetting.On && panelOpenedByHelper && battleSetting?.On != true && trainingSetting?.On != true)
        {
            panelOpenedByHelper = false;
            if (livePanel!.On)
            {
                livePanel.Toggle();
                LivePanelChanged(core);
            }
        }

        routeLinesKey = "";
        if (routeSetting.On)
        {
            StartRouteDexLoad();
        }

        ApplyPanelWidth();
        PollLive(core);
        report.Add($"route helper: {routeSetting.Label} (script frame {ScriptFrame()})");
        Toast($"Route helper: {routeSetting.Label}", 2500);
    }

    /// <summary>Task V111-6: the pause menu stepped the training helper (Off, Lead, Slot 2..): remember it, turn the party panel on (the numbers live in its second column), close the panel again when it was the only reason it was open.</summary>
    private void TrainingHelperChanged(LibretroCore core)
    {
        try
        {
            playerSettings!.SaveTrainingHelper(trainingSetting!.Slot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"training helper: could not save the setting: {ex.Message}");
        }

        if (trainingSetting!.On && !livePanel!.On)
        {
            livePanel.Toggle();
            panelOpenedByHelper = true;
            LivePanelChanged(core);
        }
        else if (!trainingSetting.On && panelOpenedByHelper && battleSetting?.On != true && routeSetting?.On != true)
        {
            panelOpenedByHelper = false;
            if (livePanel!.On)
            {
                livePanel.Toggle();
                LivePanelChanged(core);
            }
        }

        trainingKey = "";
        ApplyPanelWidth();
        PollLive(core);
        report.Add($"training helper: {trainingSetting.Label} (script frame {ScriptFrame()})");
        Toast($"Training helper: {trainingSetting.Label}", 2500);
    }

    /// <summary>Task V110-2: the Living Dex is read once per run on a background thread (saves are only read, never written); a failure only hides the owned marks.</summary>
    private void StartRouteDexLoad()
    {
        if (routeDexTask is not null || routeDex is not null || routeLibraryRoot is null)
        {
            return;
        }

        var root = routeLibraryRoot;
        routeDexTask = Task.Run<(IReadOnlyDictionary<int, DexState>?, List<string>)>(() =>
        {
            var log = new List<string>();
            try
            {
                var manifest = new LibraryImporter(root).ReadManifest();
                var input = LivingDexService.Load(root, LivingDexService.Games(root, manifest), null, log.Add);
                return (RouteHelperPanelModel.DexStates(LivingDex.Build(input)), log);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                log.Add($"Living Dex could not be loaded: {ex.Message}");
                return (null, log);
            }
        });
    }

    /// <summary>Task V19-4: while the helper is on, reads the foe out now (wild or trainer battle, V163-2) and works out the matchups of the
    /// player's Pokemon out now (task V181-2: the slot the game names, else the lead). Read-only; no foe means no advice. The play report
    /// gets a line when advice starts and when the player's Pokemon out changes (a switch or a faint).</summary>
    private void TrackBattle(LibretroCore core)
    {
        if (battleSetting?.On != true)
        {
            battleAdvice = null;
            switchAdvice = null;
            return;
        }

        var encounter = LiveEncounterReader.Read(LibretroGameMemory.For(core, gameSystem), liveMap!);
        var lead = BattleHelper.Lead(liveSnapshot, encounter?.PlayerSlot);
        var advice = encounter?.Opponent is { } foe && lead is not null ? BattleHelper.Advise(liveMap!.Generation, lead, foe) : null;
        var fresh = BattleHelper.IsNewAdvice(battleAdvice, advice);
        if (advice is not null && fresh)
        {
            report.Add($"battle helper: {advice.FoeName} Lv{advice.FoeLevel} ({advice.FoeTypes}) vs {advice.AttackerName}: {string.Join("; ", BattleHelperPanelModel.Lines(advice).Skip(4))} (script frame {ScriptFrame()})");
        }

        var swap = advice is not null && switchSetting?.On == true ? BattleHelper.AdviseSwitch(liveMap!.Generation, liveSnapshot!.Party, encounter!.Opponent!, encounter.Doubles, encounter.PlayerSlot) : null;
        if (advice is not null && fresh && switchSetting?.On == true)
        {
            report.Add($"switch advice: {advice.FoeName} vs {advice.AttackerName}: {(encounter!.Doubles ? "double battle, lead only" : SwitchReport(swap))} (script frame {ScriptFrame()})");
        }

        battleAdvice = advice;
        switchAdvice = swap;
    }

    private static string SwitchReport(SwitchAdvice? swap) => swap switch
    {
        null => "no one else can switch in",
        { BetterThanLead: true, Best: { } m } => $"best switch-in {swap.Name} {m.Move} x{m.Multiplier.ToString("0.##", CultureInfo.InvariantCulture)} {m.MinPercent}-{m.MaxPercent}%",
        _ => "no better switch-in",
    };

    /// <summary>Task V178-2: the pause menu switched switch advice: remember it; the next read shows or drops the lines.</summary>
    private void SwitchAdviceChanged()
    {
        try
        {
            playerSettings!.SaveSwitchAdvice(switchSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"switch advice: could not save the setting: {ex.Message}");
        }

        switchAdvice = null;
        report.Add($"switch advice: {switchSetting!.Label} (script frame {ScriptFrame()})");
        Toast($"Switch advice: {switchSetting.Label}", 2500);
    }

    /// <summary>Task V19-4: the pause menu switched the battle helper: remember it, turn the party panel on (the helper lives in its second column; turning the helper off closes a panel the helper opened), read once.</summary>
    private void BattleHelperChanged(LibretroCore core)
    {
        try
        {
            playerSettings!.SaveBattleHelper(battleSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"battle helper: could not save the setting: {ex.Message}");
        }

        if (battleSetting!.On && !livePanel!.On)
        {
            livePanel.Toggle();
            panelOpenedByHelper = true;
            LivePanelChanged(core);
        }
        else if (!battleSetting.On && panelOpenedByHelper && trainingSetting?.On != true)
        {
            panelOpenedByHelper = false;
            if (livePanel!.On)
            {
                livePanel.Toggle();
                LivePanelChanged(core);
            }
        }

        ApplyPanelWidth();
        battleAdvice = null;
        PollLive(core);
        report.Add($"battle helper: {battleSetting.Label} (script frame {ScriptFrame()})");
        Toast($"Battle helper: {battleSetting.Label}", 2500);
    }

    /// <summary>Task V18-2: the pause menu switched the Game Boy Printer. Only the saved choice changes; the game moves to or from gambatte the
    /// next time it starts (no mid-game core swap, so nothing in the running game is ever put at risk).</summary>
    private void GbPrinterChanged()
    {
        try
        {
            playerSettings!.SaveGameBoyPrinter(printerSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"game boy printer: could not save the setting: {ex.Message}");
        }

        var applies = printerSetting!.On == printerCore ? "" : " (applies the next time the game starts)";
        report.Add($"game boy printer: {printerSetting.Label}{applies}");
        Toast($"Game Boy Printer: {printerSetting.Label}{applies}", 4000);
    }

    private const string StreamOverlayPngName = "stream-overlay.png";

    /// <summary>Task V18-1: starts the loopback-only overlay server (off until the pause-menu row is on). A failure to bind is reported, never fatal.</summary>
    private void StartStreamOverlay()
    {
        streamServer?.Dispose();
        streamServer = StreamOverlayServer.TryStart();
        if (streamServer is not null)
        {
            StreamOverlayServer.WriteAddress(LibraryPaths.RootFor(options.RomPath), streamServer.Address);
        }

        report.Add(streamServer is null
            ? "stream overlay: could not start (no free local port)"
            : $"stream overlay: serving {streamServer.Address} (127.0.0.1 only); fallback picture {streamPngPath}");
        if (streamServer is not null && liveMap is not null)
        {
            streamServer.Update(liveSnapshot, liveMap.Generation);
        }
    }

    private void StopStreamOverlayServer()
    {
        if (streamServer is null)
        {
            return;
        }

        streamServer.Dispose();
        streamServer = null;
        StreamOverlayServer.ClearAddress(LibraryPaths.RootFor(options.RomPath));
    }

    /// <summary>The pause menu switched the overlay: remember it, start or stop the local server, say where the address is.</summary>
    private void StreamOverlayChanged()
    {
        try
        {
            playerSettings!.SaveStreamOverlay(streamSetting!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"stream overlay: could not save the setting: {ex.Message}");
        }

        if (streamSetting!.On)
        {
            StartStreamOverlay();
            Toast(streamServer is null ? "Stream overlay: could not start" : $"Stream overlay: {streamServer.Address}", 4000);
        }
        else
        {
            StopStreamOverlayServer();
            report.Add("stream overlay: off");
            Toast("Stream overlay: Off", 2500);
        }
    }

    /// <summary>The fallback for a streaming program that cannot show a web page: the party panel as it is drawn in the window, written to one
    /// fixed file about every two seconds while the overlay and the party panel are both on.</summary>
    private void WriteStreamPng(int left, int outputHeight, int width)
    {
        var nowMs = clock.Elapsed.TotalMilliseconds;
        if (streamServer is null || streamPngPath is null || nowMs - streamPngAtMs < 2000)
        {
            return;
        }

        streamPngAtMs = nowMs;
        var rect = new Sdl3.Rect { X = left, Y = 0, W = width, H = outputHeight };
        try
        {
            CaptureWindow(streamPngPath + ".tmp", (nint)(&rect));
            File.Move(streamPngPath + ".tmp", streamPngPath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"stream overlay: picture not written: {ex.Message}");
        }
    }

    /// <summary>Task V14-5: unlocks milestones the live read proves (badges, full party, a shiny). An id must show in two reads in a
    /// row before it counts, so one garbled read cannot unlock anything; the Hall of Fame and Nuzlocke milestones come from the
    /// save (the library refresh). Nothing is ever written to game memory.</summary>
    private void TrackMilestones()
    {
        // V14-8 M3: a hack keeps its base game's header but may lay out its memory differently, and a milestone is never taken back,
        // so milestones come only from official dumps.
        if (milestones is null || nuzlockeHack || liveSnapshot is not { } snapshot)
        {
            return;
        }

        var facts = MilestoneRules.FromLive(snapshot);
        if (shinyHunt?.State.ShinyFound > 0)
        {
            facts = facts with { ShinyOwned = true };
        }

        var ids = MilestoneRules.Evaluate(facts).Where(id => milestones.Unlocked.All(u => u.Id != id)).ToList();
        var confirmed = ids.Where(milestonesSeenLast.Contains).ToList();
        milestonesSeenLast = [.. ids];
        if (confirmed.Count == 0)
        {
            return;
        }

        var added = MilestoneStore.Apply(milestones, confirmed, DateTimeOffset.Now, "live");
        try
        {
            milestoneStore!.Save(milestones);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"milestones: could not save: {ex.Message}");
        }

        milestonesUnlocked += added.Count;
        report.Add($"milestones: unlocked {string.Join(", ", added)} (script frame {ScriptFrame()})");
        Toast(added.Count == 1 ? $"Milestone: {MilestoneIds.TitleOf(added[0])}" : $"Milestones: {string.Join(", ", added.Select(MilestoneIds.TitleOf))}", 4000);
    }

    /// <summary>Task V14-4a: the shiny hunt turned to another mode. Off pauses (the count stays on disk); Any counts every wild encounter;
    /// Lock counts only the species of the last wild Pokémon seen (and says so when none has been seen yet).</summary>
    private void ShinyHuntChanged(LibretroCore core)
    {
        var mode = shinySetting!.Mode;
        var state = shinyHunt?.State ?? shinyStore!.Read(shinyGameId, msg => report.Add($"shiny hunt: {msg}"));
        if (mode == "Off")
        {
            if (state is not null)
            {
                state.Active = false;
                shinyStore!.Save(state);
            }

            shinyHunt = null;
            Toast("Shiny hunt: Off (count kept)", 2500);
        }
        else
        {
            state ??= new ShinyHuntState { GameId = shinyGameId, Started = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture) };
            if (mode == "Lock" && state.LastSeenSpecies == 0)
            {
                shinySetting.Set("Any");
                mode = "Any";
                Toast("Lock needs a wild Pokemon seen first: hunting any", 3500);
            }

            state.Active = true;
            shinyHunt = new ShinyHuntTracker(state, liveMap!.Generation);
            if (mode == "Lock")
            {
                shinyHunt.SetTarget(state.LastSeenSpecies, state.LastSeenName);
                state.Mode = "Lock";
                shinySetting.LockName = state.TargetName;
                Toast($"Shiny hunt: locked on {state.TargetName}", 3000);
            }
            else
            {
                shinyHunt.SetTarget(0, "");
                state.Mode = "Any";
                Toast("Shiny hunt: any species", 2500);
            }

            SaveShiny();
            if (!livePanel!.On)
            {
                livePanel.Toggle();
                LivePanelChanged(core);
            }
        }

        ApplyPanelWidth();
        report.Add($"shiny hunt: mode {shinySetting.Label} (script frame {ScriptFrame()}); count {shinyHunt?.State.Count ?? state?.Count ?? 0}");
    }

    private void QuickResetChanged()
    {
        try
        {
            playerSettings!.SaveQuickReset(shinySetting!.QuickReset);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"quick reset: could not save the setting: {ex.Message}");
        }

        report.Add($"quick reset: {shinySetting!.QuickResetLabel} (script frame {ScriptFrame()})");
        Toast(shinySetting.QuickReset ? $"Quick reset: On ({hotkeys.KeyName(HotkeyAction.QuickReset)})" : "Quick reset: Off", 2500);
    }

    /// <summary>Task V14-4b: the reset hotkey. retro_reset (no save-file write), then one attempt on the hunt count when a hunt is on.</summary>
    private void QuickReset(LibretroCore core)
    {
        core.Reset();
        InvalidateComfort();
        rewindBuffer?.Clear();
        if (shinyHunt is null)
        {
            report.Add($"quick reset: game reset, hunt Off so not counted (script frame {ScriptFrame()})");
            Toast("Reset (hunt is Off, not counted)", 2000);
            return;
        }

        shinyHunt.AddResetAttempt();
        SaveShiny();
        report.Add($"quick reset: game reset, count {shinyHunt.State.Count} (script frame {ScriptFrame()})");
        Toast($"Reset: attempt {shinyHunt.State.Count}", 1500);
    }

    private void ShinyHuntReset()
    {
        if (shinyHunt is null)
        {
            Toast("Shiny hunt is Off", 2000);
            return;
        }

        shinyHunt.Reset(DateTimeOffset.Now);
        SaveShiny();
        report.Add($"shiny hunt: count reset to 0 (script frame {ScriptFrame()})");
        Toast("Shiny hunt: count reset", 2500);
    }

    /// <summary>Reads the foe and feeds the hunt: counts each wild battle once, and raises the banner and flash for a shiny foe or party member.</summary>
    private void TrackShiny(LibretroCore core)
    {
        if (shinyHunt is null)
        {
            return;
        }

        var encounter = LiveEncounterReader.Read(LibretroGameMemory.For(core, gameSystem), liveMap!);
        foreach (var e in shinyHunt.Update(encounter, liveSnapshot))
        {
            report.Add($"shiny hunt: {e.Kind} {e.SpeciesName} Lv{e.Level} count {e.Count} (script frame {ScriptFrame()})");
            switch (e.Kind)
            {
                case ShinyEventKind.Encounter:
                    shinyEncounters++;
                    break;
                case ShinyEventKind.ShinyFoe:
                    shinyBanners++;
                    Toast($"SHINY {e.SpeciesName.ToUpperInvariant()} Lv{e.Level}!", 10000);
                    flashUntilMs = clock.Elapsed.TotalMilliseconds + 900;
                    break;
                case ShinyEventKind.ShinyParty:
                    shinyBanners++;
                    Toast($"Shiny {e.SpeciesName} joined the party!", 10000);
                    flashUntilMs = clock.Elapsed.TotalMilliseconds + 900;
                    break;
            }
        }

        if (shinyHunt.Dirty)
        {
            SaveShiny();
        }
    }

    /// <summary>Task V136-5: feeds the detector the same two reads the hunt uses and writes a Journal line when a battle ends.
    /// A failed write is reported and the game carries on.</summary>
    private void TrackBattleRecap(LibretroCore core)
    {
        if (battleRecap is null || battleRecapStore is null)
        {
            return;
        }

        var encounter = LiveEncounterReader.Read(LibretroGameMemory.For(core, gameSystem), liveMap!);
        if (battleRecap.Observe(encounter, liveSnapshot) is not { } recap)
        {
            return;
        }

        var saved = battleRecapStore.Add(options.RomPath, romInfo!.Title, recap, DateTimeOffset.Now, msg => report.Add($"battle recap: {msg}"));
        report.Add($"battle recap: {recap.Summary()}{(saved ? "" : " (not saved)")} (script frame {ScriptFrame()})");
    }

    private void SaveShiny()
    {
        if (shinyHunt is null)
        {
            return;
        }

        try
        {
            shinyStore!.Save(shinyHunt.State);
            shinyHunt.MarkSaved();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"shiny hunt: could not save the hunt: {ex.Message}");
        }
    }

    /// <summary>Feeds the last sane read (or its absence) to the Nuzlocke tracker, saves the run when it changed, and tells the player what happened.</summary>
    private void TrackNuzlocke(LibretroCore core)
    {
        if (nuzlocke is null)
        {
            return;
        }

        TrackBossCap();
        var killer = CurrentBattleKiller(core);
        foreach (var e in nuzlocke.Update(liveSnapshot, killer))
        {
            nuzlockeEventCounts[e.Kind] = nuzlockeEventCounts.GetValueOrDefault(e.Kind) + 1;
            report.Add($"nuzlocke: {e.Kind} {NuzlockePanelModel.RouteName(e.MapKey, PlaceTableId)} {e.SpeciesName} Lv{e.Level}{(e.Cap > 0 ? $" (cap {e.Cap})" : "")} (script frame {ScriptFrame()})");
            var dead = nuzlocke.Graveyard.Count();
            Toast(e.Kind switch
            {
                NuzlockeEventKind.FirstEncounter => $"{NuzlockePanelModel.RouteName(e.MapKey, PlaceTableId)}: {e.SpeciesName}",
                NuzlockeEventKind.DuplicateSkipped => $"{e.SpeciesName}: duplicate, route stays open",
                NuzlockeEventKind.ExtraEncounter => $"Extra catch: {e.SpeciesName} (route already used)",
                NuzlockeEventKind.Adopted => $"Party added: {e.SpeciesName}",
                NuzlockeEventKind.Faint => $"{e.SpeciesName} fainted (graveyard {dead})",
                NuzlockeEventKind.LevelCapBreach => $"{e.SpeciesName} Lv{e.Level} is over the cap (Lv{e.Cap})",
                _ => "Whiteout: the run has failed",
            }, 4000);
        }

        if (nuzlocke.Dirty)
        {
            SaveNuzlocke(nuzlocke);
        }
    }

    /// <summary>Returns the current battle opponent's species name (from Battle Helper advice or live encounter RAM) so a Nuzlocke faint records what felled the Pokémon.</summary>
    private string? CurrentBattleKiller(LibretroCore core)
    {
        if (!string.IsNullOrWhiteSpace(battleAdvice?.FoeName))
        {
            return battleAdvice.FoeName;
        }

        if (liveMap?.Encounter is null)
        {
            return null;
        }

        var encounter = LiveEncounterReader.Read(LibretroGameMemory.For(core, gameSystem), liveMap);
        var foe = encounter?.Opponent ?? encounter?.Foe;
        return !string.IsNullOrWhiteSpace(foe?.SpeciesName) ? foe.SpeciesName : null;
    }

    /// <summary>Task V200-34: during a wild battle of an active run, works out "May I catch this?" for the Nuzlocke column. The play
    /// report gets a line each time the answer changes; the first firm answer of a battle (not "Not sure") is also a toast.</summary>
    private void TrackCatchCheck(LibretroCore core)
    {
        var encounter = nuzlocke is not null && liveMap?.Encounter is not null ? LiveEncounterReader.Read(LibretroGameMemory.For(core, gameSystem), liveMap) : null;
        var answer = nuzlocke is null ? null : catchCheck.Update(nuzlocke.State, liveSnapshot, encounter, liveMap!.Generation);
        if (answer is null)
        {
            catchToasted = false;
        }
        else if (answer != catchAnswer)
        {
            report.Add($"nuzlocke: {answer.Question} {answer.Text} (script frame {ScriptFrame()})");
        }

        if (answer is { Verdict: not CatchVerdict.NotSure } && !catchToasted)
        {
            catchToasted = true;
            Toast(answer.ToastText, 4000);
        }

        catchAnswer = answer;
    }

    /// <summary>Task V14-3c1: sets the level cap from the next boss (first gym whose badge bit is unset, else the league) and raises
    /// the boss warning once when the player walks into the boss's room over the cap. A failed read keeps the last cap.</summary>
    private void TrackBossCap()
    {
        if (nuzlockeBosses is null || liveSnapshot is not { } snapshot || nuzlockeBosses.Status(snapshot, nuzlocke!.State.Rules.LevelCaps, nuzlockeHack) is not { } status)
        {
            return;
        }

        var previous = nuzlockeBoss;
        nuzlockeBoss = status;
        nuzlocke!.SetLevelCap(status.Cap);
        if (previous is null || previous.Next.Name != status.Next.Name)
        {
            report.Add($"nuzlocke: next boss {status.Next.Name} Lv{status.Next.Level}, level cap {status.Cap} (script frame {ScriptFrame()})");
        }

        if (status.Warning is { } warning && warning != previous?.Warning)
        {
            report.Add($"nuzlocke: boss warning: {warning} (script frame {ScriptFrame()})");
            Toast($"Boss ahead: {warning}", 4000);
        }
    }

    private void SaveNuzlocke(NuzlockeTracker tracker)
    {
        if (TrySaveNuzlocke(tracker.State))
        {
            tracker.MarkSaved();
        }
    }

    /// <summary>V14-8 M4: a run that cannot be written says so in the report and never ends the session (the quit-time saves still run).</summary>
    private bool TrySaveNuzlocke(NuzlockeState state)
    {
        try
        {
            nuzlockeStore!.Save(state);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"nuzlocke: could not save the run: {ex.Message}");
            return false;
        }
    }

    /// <summary>V14-8 M4: reads a per-game JSON store; a locked file or data from a newer Tallgrass starts this session without it
    /// (reported) instead of failing the launch.</summary>
    private T ReadStore<T>(string what, Func<T> read, Func<T> fresh)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            report.Add($"{what}: unreadable ({ex.Message}); this session starts without it");
            return fresh();
        }
    }

    /// <summary>The pause menu switched the panel: remember it, make room for it (or give the room back) in a normal window, read once.</summary>
    private void LivePanelChanged(LibretroCore core)
    {
        try
        {
            playerSettings!.SaveLivePanel(livePanel!.On);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"live panel: could not save the setting: {ex.Message}");
        }

        ApplyPanelWidth();
        liveSnapshot = null;
        PollLive(core);
        report.Add($"live panel: {livePanel!.Label} (script frame {ScriptFrame()}): {liveLast}");
        Toast($"Party panel: {livePanel.Label}", 2500);
    }

}
