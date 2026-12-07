using System.Globalization;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player.Sdl;

internal sealed unsafe partial class PlaySession
{
    private void PumpEvents(PlayerInput input, LibretroCore core, SaveStateManager states)
    {
        while (Sdl3.SDL_PollEvent(out var e))
        {
            if (e.Type is Sdl3.EventQuit or Sdl3.EventWindowCloseRequested)
            {
                quit = true;
                continue;
            }

            NoteLookEvent(e.Type); // V200-25b: size settle time, render resets
            switch (e.Type)
            {
                case Sdl3.EventKeyDown:
                    if (HandleKeyDown(e, input, core, states))
                    {
                        continue; // a window shortcut: the game never sees the key
                    }

                    break;
                case Sdl3.EventKeyUp:
                    if (hotkeys.Is(HotkeyAction.FastForward, e.KeyScancode))
                    {
                        speed.Held = false;
                    }
                    else if (hotkeys.Is(HotkeyAction.Rewind, e.KeyScancode))
                    {
                        rewindHeld = false;
                    }

                    break;
                case Sdl3.EventGamepadButtonDown:
                    HandlePadButton(e.GamepadWhich, e.GamepadButton, down: true, input, core, states);
                    break;
                case Sdl3.EventGamepadButtonUp:
                    HandlePadButton(e.GamepadWhich, e.GamepadButton, down: false, input, core, states);
                    break;
                case Sdl3.EventGamepadRemoved:
                    chord.Reset(); // its button-ups never come
                    break;
                case Sdl3.EventMouseButtonDown or Sdl3.EventMouseButtonUp when e.MouseButton == Sdl3.MouseButtonLeft:
                    Stylus(core, e.MouseX, e.MouseY, e.Type == Sdl3.EventMouseButtonDown);
                    break;
                case Sdl3.EventMouseMotion when stylusDown:
                    Stylus(core, e.MouseX, e.MouseY, (e.MouseMotionState & Sdl3.MouseButtonLeftMask) != 0);
                    break;
            }

            input.Handle(e);
        }

        // V200-23b: the pad chord opens the menu, or goes back one level while it is open (like Guide).
        if (chord.Tick())
        {
            chordFires++;
            lastMenuInputWasPad = true;
            report.Add($"menu: pad chord held (script frame {ScriptFrame()})");
            if (paused)
            {
                HandleMenuInput(MenuInput.Back, input, core, states);
            }
            else
            {
                OpenMenu(core);
            }

            input.MaskHeldUntilReleased();
        }

        RumbleStep(input);
    }

    /// <summary>Task V200-23b: the motors stop while the menu is open, the game is focus-paused or the window is in the background;
    /// otherwise the game's port-0 rumble goes to every open pad (refreshed every 100 ms, so a stalled Player stops within 200 ms).</summary>
    private void RumbleStep(PlayerInput input)
    {
        if (gameRumble is null)
        {
            return;
        }

        if (paused || focusTracker.Paused || lastFocus == false)
        {
            gameRumble.StopAll();
        }

        if (gameRumble.Take(0) is { } output)
        {
            rumbleSends++;
            var refusedBefore = input.RumbleRefused.Count;
            input.Rumble(output);
            for (var i = refusedBefore; i < input.RumbleRefused.Count; i++)
            {
                report.Add($"rumble: {input.RumbleRefused[i]} has no rumble motors");
            }
        }
    }

    /// <summary>Task V200-23b: the "Rumble in games" setting; a file that cannot be read leaves it on (D4).</summary>
    private bool ReadGameRumble(PlayerSettingsStore store)
    {
        try
        {
            var on = store.ReadGameRumble();
            report.Add($"rumble in games: {(on ? "on" : "off")} (saved setting)");
            return on;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            report.Add($"rumble in games: could not read the settings ({ex.Message}); on");
            return true;
        }
    }

    /// <summary>Task D1-3: the left mouse button is the DS stylus. A press (or drag) on the touch screen touches that
    /// pixel; anywhere else, or letting go, lifts the stylus. Window points become renderer pixels first, so the
    /// mapping holds on high-DPI displays and in fullscreen.</summary>
    private void Stylus(LibretroCore core, float windowX, float windowY, bool down)
    {
        if (ds is null)
        {
            return;
        }

        StylusMapping.TouchPoint? touch = null;
        if (down && !paused && Sdl3.SDL_RenderCoordinatesFromWindow(renderer, windowX, windowY, out var x, out var y))
        {
            var (tw, th) = ds.Geometry.Size(2);
            touch = StylusMapping.MapWindowPointToTouch((int)x, (int)y, dsPlacement.Screen2, tw, th);
        }

        if (touch is { } t)
        {
            var (px, py) = ds.Geometry.FramePointer(t.NativeX, t.NativeY);
            core.SetPointer(px, py, pressed: true);
            if (!stylusDown)
            {
                stylusPresses++;
                report.Add($"stylus: touch at ({t.NativeX},{t.NativeY}) (script frame {ScriptFrame()})");
            }

            stylusDown = true;
            lastTouch = $"({t.NativeX},{t.NativeY})";
        }
        else
        {
            LiftStylus(core);
        }
    }

    private void LiftStylus(LibretroCore core)
    {
        if (stylusDown)
        {
            core.ReleasePointer();
            stylusDown = false;
        }
    }

    /// <summary>Task D1-3: after a layout or swap change, say so and, in a normal window, resize it to show the new
    /// layout at the scale the screens had, so side by side doesn't shrink to 1x in a tall window.</summary>
    private void ScreensChanged(LibretroCore core)
    {
        layoutChanges++;
        LiftStylus(core);
        report.Add($"screens: {ds!.Label}, {ds.SwapLabel.ToLowerInvariant()} (script frame {ScriptFrame()})");
        Toast($"Screens: {ds.Label}{(ds.Swapped && ds.Layout != DsLayoutChoice.SingleScreen ? ", swapped" : "")}", 2500);
        if ((Sdl3.SDL_GetWindowFlags(window) & (Sdl3.WindowFullscreen | Sdl3.WindowMaximized)) != 0)
        {
            return;
        }

        var scale = Math.Max(1, (dsPlacement.Screen1 ?? dsPlacement.Screen2)?.Scale ?? 1);
        var (w, h) = ds.WindowSize(scale);
        Sdl3.SDL_SetWindowSize(window, w, h);
        Sdl3.SDL_SyncWindow(window);
    }

    /// <summary>Task V13-6: a new 3D mode from the pause menu. The core re-reads the option on its next frame; the screens
    /// are cut the new way from that frame on (until then the paused picture keeps the old cut). Saved for the next game.</summary>
    private void StereoChanged(LibretroCore core)
    {
        LiftStylus(core);
        foreach (var (key, value) in AzaharCoreOptions.Stereo(stereo!.Mode))
        {
            core.SetVariable(key, value);
        }

        pendingGeometry = DualScreenGeometry.ThreeDsFor(stereo.Mode, resolutionFactor);
        try
        {
            playerSettings!.SaveStereo(stereo.Mode);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Add($"3d: could not save the setting: {ex.Message}");
        }

        report.Add($"3d: {stereo.Label} (script frame {ScriptFrame()})");
        Toast($"3D: {stereo.Label}", 2500);
    }

    /// <summary>Returns true when the key was a window shortcut that must not reach the game.</summary>
    private bool HandleKeyDown(in Sdl3.Event e, PlayerInput input, LibretroCore core, SaveStateManager states)
    {
        var scancode = e.KeyScancode;
        var repeat = e.KeyRepeat != 0;
        // V200-23b: Alt+Enter always works; F11 (or the player's own key) comes from the hotkey map.
        if (((e.KeyMod & Sdl3.KeyModAlt) != 0 && scancode == PlayerShortcuts.ScancodeReturn) || hotkeys.Is(HotkeyAction.Fullscreen, scancode))
        {
            if (!repeat)
            {
                ToggleFullscreen();
                input.ReleaseKey(scancode);
            }

            return true;
        }

        if (paused)
        {
            lastMenuInputWasPad = false;
            var stepDelta = MenuStepDeltaForKey(scancode, menu.Selected);
            if (stepDelta != 0)
            {
                StepMenu(menu, stepDelta);
                report.Add($"menu: step {stepDelta} -> row {menu.Selected} (script frame {ScriptFrame()})");
                return false;
            }

            // Arrows repeat while held; choosing and going back fire once per press.
            // V200-23b: the player's extra menu key closes the menu (goes back) like Esc.
            var keyInput = PlayerShortcuts.MenuInputForKey(scancode) ?? (hotkeys.Is(HotkeyAction.Menu, scancode) ? (MenuInput?)MenuInput.Back : null);
            if (keyInput is { } menuInput && (!repeat || menuInput is MenuInput.Up or MenuInput.Down or MenuInput.Left or MenuInput.Right))
            {
                HandleMenuInput(menuInput, input, core, states);
            }

            return false;
        }

        if (repeat)
        {
            return false;
        }

        if (PlayerShortcuts.OpensMenu(scancode) || hotkeys.Is(HotkeyAction.Menu, scancode))
        {
            lastMenuInputWasPad = false;
            OpenMenu(core);
            return true;
        }

        if (hotkeys.Is(HotkeyAction.FastForward, scancode))
        {
            speed.Held = true;
            return true;
        }

        if (rewindSetting?.On == true && hotkeys.Is(HotkeyAction.Rewind, scancode))
        {
            rewindHeld = true;
            return true;
        }

        if (rewindSetting?.On == true && hotkeys.Is(HotkeyAction.Clip, scancode))
        {
            SaveClip(core);
            return true;
        }

        if (hotkeys.Is(HotkeyAction.Snooze, scancode) && breakTracker.Snooze())
        {
            report.Add($"break reminder: snoozed {BreakReminderTracker.SnoozeMinutes} min");
            return true;
        }

        if (hotkeys.Is(HotkeyAction.FastForwardToggle, scancode))
        {
            speed.Toggle();
            return true;
        }

        if (hotkeys.Is(HotkeyAction.HudRail, scancode))
        {
            RailToggle();
            return true;
        }

        if (PlayerShortcuts.HudTabStep(scancode) is var tabStep and not 0)
        {
            RailStep(tabStep);
            return true;
        }

        if (ds is not null && (hotkeys.Is(HotkeyAction.DsLayout, scancode) || hotkeys.Is(HotkeyAction.DsSwap, scancode)))
        {
            if (hotkeys.Is(HotkeyAction.DsLayout, scancode))
            {
                ds.Cycle();
            }
            else
            {
                ds.Swap();
            }

            ScreensChanged(core);
            return true;
        }

        if (shinySetting?.QuickReset == true && hotkeys.Is(HotkeyAction.QuickReset, scancode))
        {
            QuickReset(core);
            return true;
        }

        if (macroInput is not null && hotkeys.Is(HotkeyAction.Macro, scancode))
        {
            macroInput.Toggle();
            return true;
        }

        HandleFunctionKey(scancode, core, states);
        return false;
    }

    private void HandlePadButton(uint pad, int button, bool down, PlayerInput input, LibretroCore core, SaveStateManager states)
    {
        chord.Press(pad, button, down);
        if (button == PlayerShortcuts.ButtonLeftStick)
        {
            leftStickHeld = down;
        }
        else if (button == PlayerShortcuts.ButtonRightStick)
        {
            rightStickHeld = down;
        }

        if (!down)
        {
            if (PlayerShortcuts.PadIsFastForwardHold(button))
            {
                speed.Held = false;
            }

            return;
        }

        if (!paused && PlayerShortcuts.PadTogglesHudRail(leftStickHeld, rightStickHeld))
        {
            // Task LF3-6: both stick clicks collapse the rail; take back the fast-forward the first click started.
            speed.Held = false;
            if (button == PlayerShortcuts.ButtonRightStick)
            {
                speed.Toggle();   // the left click came first and switched fast-forward; undo it
            }

            RailToggle();
            return;
        }

        if (paused)
        {
            lastMenuInputWasPad = true;
            var stepDelta = MenuStepDeltaForPadButton(button, menu.Selected);
            if (stepDelta != 0)
            {
                StepMenu(menu, stepDelta);
                report.Add($"menu: pad step {stepDelta} -> row {menu.Selected} (script frame {ScriptFrame()})");
                return;
            }

            if (PlayerShortcuts.MenuInputForPadButton(button) is { } menuInput)
            {
                HandleMenuInput(menuInput, input, core, states);
            }
        }
        else if (PlayerShortcuts.PadOpensMenu(button))
        {
            lastMenuInputWasPad = true;
            OpenMenu(core);
        }
        else if (PlayerShortcuts.PadIsFastForwardHold(button))
        {
            speed.Held = true;
        }
        else if (PlayerShortcuts.PadIsFastForwardToggle(button))
        {
            speed.Toggle();
        }
    }

    private void OpenMenu(LibretroCore core)
    {
        paused = true;
        controlsShown = false;
        typeChartShown = false;
        eggsShown = false;
        menu.Reset();
        if (menuStates is not null)
        {
            StateActions.ShowUndo(menu, menuStates);
        }

        RefreshNuzlockeFixes(core);
        menuOpens++;
        report.Add("menu: opened");
    }

    private void HandleMenuInput(MenuInput menuInput, PlayerInput input, LibretroCore core, SaveStateManager states)
    {
        if (controlsShown)
        {
            controlsShown = false;
            report.Add($"menu: controls legend closed ({menuInput})");
            return;
        }

        if (typeChartShown)
        {
            typeChartShown = false;
            report.Add($"menu: type chart closed ({menuInput})");
            return;
        }

        if (eggsShown)
        {
            eggsShown = false;
            report.Add($"menu: egg steps closed ({menuInput})");
            return;
        }

        var action = menu.Handle(menuInput);
        report.Add($"menu: {menuInput} -> row {menu.Selected} (script frame {ScriptFrame()})");
        LiftStylus(core);
        switch (action)
        {
            case MenuAction.Resume:
                Resume(input);
                break;
            case MenuAction.SaveState:
                Toast(StateActions.Save(states, core, menu.Slot, CurrentStateLabel()), 2500);
                slotPicturesAtMs = double.NegativeInfinity; // the pause panel re-reads the pictures at once
                report.Add($"menu: saved state {PauseMenu.SlotLabel(menu.Slot)}");
                StateActions.ShowUndo(menu, states);
                break;
            case MenuAction.UndoLoad:
            {
                // V200-24 (24b): a toggle; a failed undo leaves the core and the pending undo as they were.
                var undone = StateActions.UndoLoad(states, core);
                Toast(undone.Toast, 2500);
                report.Add($"menu: undo load: {undone.Toast}");
                if (undone.Done)
                {
                    InvalidateComfort();
                    rewindBuffer?.Clear();
                    SwapUndoFrame(core);
                }

                StateActions.ShowUndo(menu, states);
                break;
            }
            case MenuAction.UndoSave:
            {
                var undone = StateActions.UndoSave(states);
                Toast(undone.Toast, 2500);
                report.Add($"menu: undo save: {undone.Toast}");
                slotPicturesAtMs = double.NegativeInfinity; // the swapped picture shows at once
                StateActions.ShowUndo(menu, states);
                break;
            }
            case MenuAction.LoadState:
            {
                // V200-24 (24b): an empty slot, a refused state and an older one each get their own words; only a load that worked resumes.
                var beforeFrame = SnapshotDisplayedFrame(core);
                var loaded = StateActions.Load(states, core, menu.Slot, oldDsCoreStates);
                Toast(loaded.Toast, loaded.Result is StateLoadResult.Loaded or StateLoadResult.Empty ? 2500 : 5000);
                report.Add($"menu: load state {PauseMenu.SlotLabel(menu.Slot)}: {loaded.Result}");
                if (loaded.Loaded)
                {
                    (undoFrameBytes, undoFrameMeta) = beforeFrame;
                    overrideFrameBytes = null;
                    InvalidateComfort();
                    rewindBuffer?.Clear();
                    Resume(input);
                }

                break;
            }
            case MenuAction.Screenshot:
                TakeScreenshot(core);
                break;
            case MenuAction.Controls:
                controlsShown = true;
                report.Add("menu: controls legend opened");
                break;
            case MenuAction.TypeChart:
                OpenTypeChart(core);
                break;
            case MenuAction.Eggs:
                OpenEggs();
                break;
            case MenuAction.BackToLibrary:
                report.Add("menu: back to library");
                quit = true;
                break;
            case MenuAction.ScreensChanged:
                ScreensChanged(core);
                break;
            case MenuAction.StereoChanged:
                StereoChanged(core);
                break;
            case MenuAction.LivePanelChanged:
                panelOpenedByHelper = false;
                LivePanelChanged(core);
                break;
            case MenuAction.StreamOverlayChanged:
                StreamOverlayChanged();
                break;
            case MenuAction.GbPrinterChanged:
                GbPrinterChanged();
                break;
            case MenuAction.NuzlockeChanged:
                NuzlockeChanged(core);
                break;
            case MenuAction.NuzlockeEnded:
                NuzlockeEnded(core);
                break;
            case MenuAction.NuzlockeRulesChanged:
                NuzlockeRulesChanged();
                break;
            case MenuAction.NuzlockeFix:
                NuzlockeFix(core);
                break;
            case MenuAction.ChallengeChanged:
                ChallengeChanged(core);
                break;
            case MenuAction.SoulLinkPanelChanged:
                SoulLinkPanelChanged();
                break;
            case MenuAction.CheatsChanged:
                CheatsChanged(core);
                break;
            case MenuAction.ShinyHuntChanged:
                ShinyHuntChanged(core);
                break;
            case MenuAction.BattleHelperChanged:
                BattleHelperChanged(core);
                break;
            case MenuAction.SwitchAdviceChanged:
                SwitchAdviceChanged();
                break;
            case MenuAction.RouteHelperChanged:
                RouteHelperChanged(core);
                break;
            case MenuAction.TrainingHelperChanged:
                TrainingHelperChanged(core);
                break;
            case MenuAction.SplitsChanged:
                SplitsChanged();
                break;
            case MenuAction.RewindChanged:
                RewindChanged();
                break;
            case MenuAction.FocusPauseChanged:
                FocusPauseChanged();
                break;
            case MenuAction.BreakReminderChanged:
                BreakReminderChanged();
                break;
            case MenuAction.SoundChanged:
                SoundChanged();
                break;
            case MenuAction.ShinyHuntReset:
                ShinyHuntReset();
                break;
            case MenuAction.QuickResetChanged:
                QuickResetChanged();
                break;
        }
    }

    private void Resume(PlayerInput input)
    {
        paused = false;
        input.MaskHeldUntilReleased();
        report.Add("menu: resumed");
    }

    private void ApplyFullscreen(bool on, bool startup)
    {
        fullscreen = on;
        Sdl3.SDL_SetWindowFullscreen(window, fullscreen);
        Sdl3.SDL_SyncWindow(window);
        if (PlaySessionInit.ShouldHideCursor(fullscreen, ds is not null)) // a DS/3DS game keeps the pointer: it is the stylus
        {
            Sdl3.SDL_HideCursor();
        }
        else
        {
            Sdl3.SDL_ShowCursor();
        }

        report.Add(startup ? "fullscreen on (startup)" : $"fullscreen {(fullscreen ? "on" : "off")}");
    }

    private void ToggleFullscreen()
    {
        fullscreenToggles++;
        ApplyFullscreen(!fullscreen, startup: false);
    }

    /// <summary>Task V1-3's save-state keys: quick save and quick load (F5/F9 unless moved, V200-23b) use the quick slot;
    /// F1-F4 save slot 0-3, F6-F8 load slot 0-2, F10 loads slot 3 (<see cref="PlayerShortcuts.StateKey"/>).</summary>
    private void HandleFunctionKey(int scancode, LibretroCore core, SaveStateManager states)
    {
        if (PlayerShortcuts.StateKey(scancode, hotkeys) is not { } key)
        {
            return;
        }

        if (key.Kind == StateKeyKind.Save)
        {
            _ = StateActions.Save(states, core, key.Slot, CurrentStateLabel());
            report.Add($"F-key save: slot {key.Slot}");
            return;
        }

        // V200-24 (24b): F-key loads now say what happened too (an empty slot is a result, not a silent no-op).
        var beforeFrame = SnapshotDisplayedFrame(core);
        var loaded = StateActions.Load(states, core, key.Slot, oldDsCoreStates);
        Toast(loaded.Toast, loaded.Result is StateLoadResult.Loaded or StateLoadResult.Empty ? 2500 : 5000);
        report.Add($"F-key load: slot {key.Slot}: {loaded.Result}");
        if (loaded.Loaded)
        {
            (undoFrameBytes, undoFrameMeta) = beforeFrame;
            overrideFrameBytes = null;
            InvalidateComfort();
            rewindBuffer?.Clear();
        }
    }

    internal static int MenuStepDeltaForKey(int scancode, MenuRow selected) => selected == MenuRow.NuzlockeAddCatch
        ? scancode switch
        {
            Sdl3.ScancodePageUp => -10,
            Sdl3.ScancodePageDown => 10,
            _ => 0,
        }
        : 0;

    internal static int MenuStepDeltaForPadButton(int button, MenuRow selected) => selected == MenuRow.NuzlockeAddCatch
        ? button switch
        {
            Sdl3.GamepadButtonLeftShoulder => -10,
            Sdl3.GamepadButtonRightShoulder => 10,
            _ => 0,
        }
        : 0;

    internal static void StepMenu(PauseMenu targetMenu, int delta)
    {
        var direction = delta < 0 ? MenuInput.Left : MenuInput.Right;
        var count = Math.Abs(delta);
        for (var i = 0; i < count; i++)
        {
            _ = targetMenu.Handle(direction);
        }
    }

    private (byte[]? Bytes, (uint Width, uint Height, nuint Pitch, int Format) Meta) SnapshotDisplayedFrame(LibretroCore core)
    {
        if (overrideFrameBytes is { Length: > 0 })
        {
            return (overrideFrameBytes, overrideFrameMeta);
        }

        var raw = core.LastFrameBytes();
        return raw.Length > 0
            ? (raw.ToArray(), (core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat))
            : (null, default);
    }

    private void SwapUndoFrame(LibretroCore core)
    {
        var current = SnapshotDisplayedFrame(core);
        if (undoFrameBytes is { Length: > 0 })
        {
            overrideFrameBytes = undoFrameBytes;
            overrideFrameMeta = undoFrameMeta;
            (undoFrameBytes, undoFrameMeta) = current;
            return;
        }

        // Fallback when no pre-load frame was cached: run one buttons-released frame (audio is already muted while paused).
        foreach (var button in Enum.GetValues<JoypadButton>())
        {
            core.SetButton(button, false);
        }

        core.Run();
        overrideFrameBytes = null;
    }

    /// <summary>Task V200-23b: the player's hotkeys from player-settings.json; a file that cannot be read leaves the defaults.</summary>
    private HotkeyMap ReadHotkeys(PlayerSettingsStore store)
    {
        try
        {
            var map = store.ReadHotkeys(HotkeyMap.GameKeys());
            var moved = HotkeyMap.Actions.Where(a => !map.IsDefault(a)).Select(a => $"{a} {map.KeyName(a)}").ToList();
            report.Add($"hotkeys: {(moved.Count == 0 ? "defaults" : string.Join(", ", moved))}");
            return map;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            report.Add($"hotkeys: could not read the settings ({ex.Message}); using the defaults");
            return new HotkeyMap();
        }
    }

    /// <summary>Verification (V118-3b): an until step is met when core-frame pixel (X, Y) has exactly its RRGGBB colour
    /// (with "!RRGGBB": any other colour).</summary>
    private static bool ScriptPixelMatches(LibretroCore core, string arg)
    {
        var (x, y, r, g, b, _, _, not) = ScriptedInput.ParseUntil(arg);
        var pixel = FrameBufferPng.PixelAt(core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat, x, y);
        return (pixel == (r, g, b)) != not;
    }

    private void DoScriptStep(ScriptedInput.Step step, LibretroCore core, long frame)
    {
        switch (step.What)
        {
            case ScriptedInput.Kind.Snap:
                var png = FrameBufferPng.Encode(core.LastFrameBytes(), core.LastFrameWidth, core.LastFrameHeight, core.LastFramePitch, core.PixelFormat);
                File.WriteAllBytes(Path.Combine(options.OutDir, step.Arg + ".png"), png);
                Render(core, captureTo: Path.Combine(options.OutDir, step.Arg + "-window.png"));
                report.Add($"snap {step.Arg} @ frame {frame} (script frame {ScriptFrame()}): core frame hash {core.LastFrameHash()}; window {lastOutput.W}x{lastOutput.H} scale {lastFit.Unit}");
                Console.WriteLine($"snap {step.Arg} @ frame {frame}");
                break;
            case ScriptedInput.Kind.Sram:
                File.WriteAllBytes(Path.Combine(options.OutDir, step.Arg + ".sav"), core.GetSaveRam());
                break;
            case ScriptedInput.Kind.Live:
                File.WriteAllText(Path.Combine(options.OutDir, step.Arg + ".live.json"), LiveCheck.Dump(core, romInfo!));
                report.Add($"live {step.Arg} @ frame {frame}");
                break;
            case ScriptedInput.Kind.Ram:
                File.WriteAllBytes(Path.Combine(options.OutDir, step.Arg + ".ram"), LiveCheck.SystemRamCopy(core));
                report.Add($"ram {step.Arg} @ frame {frame}");
                break;
            case ScriptedInput.Kind.Resize:
                var wh = step.Arg.Split('x');
                Sdl3.SDL_SetWindowSize(window, int.Parse(wh[0], CultureInfo.InvariantCulture), int.Parse(wh[1], CultureInfo.InvariantCulture));
                Sdl3.SDL_SyncWindow(window);
                break;
            case ScriptedInput.Kind.TouchDown or ScriptedInput.Kind.TouchUp:
                PushScriptedTouch(step);
                break;
        }
    }

    /// <summary>Verification (task D1-3): turns a script's touch:X:Y step into a real left-button mouse event at the centre
    /// of that touch-screen pixel as it is drawn right now, so the whole window -> stylus path is exercised.</summary>
    private void PushScriptedTouch(ScriptedInput.Step step)
    {
        var xy = step.Arg.Split(';');
        var nx = int.Parse(xy[0], CultureInfo.InvariantCulture);
        var ny = int.Parse(xy[1], CultureInfo.InvariantCulture);
        if (dsPlacement.Screen2 is not { } p)
        {
            report.Add($"script touch ({nx},{ny}) skipped: the touch screen isn't showing");
            return;
        }

        var rx = p.X + (nx * p.Scale) + (p.Scale / 2f);
        var ry = p.Y + (ny * p.Scale) + (p.Scale / 2f);
        Sdl3.SDL_RenderCoordinatesToWindow(renderer, rx, ry, out var wx, out var wy);
        var down = step.What == ScriptedInput.Kind.TouchDown;
        var e = new Sdl3.Event { Type = down ? Sdl3.EventMouseButtonDown : Sdl3.EventMouseButtonUp };
        e.MouseButton = Sdl3.MouseButtonLeft;
        e.MouseButtonIsDown = down ? (byte)1 : (byte)0;
        e.MouseX = wx;
        e.MouseY = wy;
        if (!Sdl3.SDL_PushEvent(ref e))
        {
            report.Add("script touch: SDL_PushEvent failed: " + Sdl3.GetError());
        }
    }

}
