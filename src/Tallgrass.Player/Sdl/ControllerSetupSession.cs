using Tallgrass.Core;

namespace Tallgrass.Player.Sdl;

/// <summary>
/// The interactive "press a button for each action" controller setup screen (task V1-4), run as its own
/// small SDL window via `Tallgrass.Player --controller-setup &lt;libraryRoot&gt;`. Drives
/// ControllerSetupController by POLLING SDL_GetGamepadButton for a rising edge on each of the 12
/// GamepadButton values, every loop tick — the same technique PlayerInput.Apply already uses for real
/// gameplay input, not SDL's button-down/up events: those never fire for an SDL_AttachVirtualJoystick-backed
/// pad (confirmed while building this screen's own verification — state polling is the proven mechanism in
/// this codebase, event-based detection is not). The current prompt is drawn in the window (V115-13e, SDL debug text scaled up) and named in the title bar
/// as well. On completion, saves the finished mapping under
/// every GameSystem in <paramref name="system"/>'s own target set (task D1-6: Gen 1-3 GameBoy/GameBoyColor/
/// GameBoyAdvance share one 8-button layout and one setup run per ControllerMapping's own doc; NintendoDS has
/// its own 12-button layout and target set, run separately via --controller-setup-ds) so it applies the next
/// time any of those games is played, regardless of which one this was opened from. Escape or closing the
/// window cancels without saving; so does a timeout with no gamepad or no button press.
/// </summary>
internal static class ControllerSetupSession
{
    private static readonly GameSystem[] Gen1To3 =
        [GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance];

    private static readonly GamepadButton[] AllPhysicalButtons = Enum.GetValues<GamepadButton>();

    /// <param name="system">Which button layout to ask for and which GameSystem(s) to save under: the
    /// default (GameSystem.Unknown) asks Gen 1-3's 8 buttons and saves under GameBoy/GameBoyColor/
    /// GameBoyAdvance; GameSystem.NintendoDS asks the 12-button DS layout (adds X, Y, L, R) and saves only
    /// under NintendoDS.</param>
    /// <param name="beforeLoop">Verification only: runs once after the window is created but before the event
    /// loop starts, so a test driver can attach a virtual gamepad (it then arrives as a normal
    /// SDL_EVENT_GAMEPAD_ADDED, same as ScriptedInput's --script-gamepad).</param>
    /// <param name="onPromptShown">Verification only: fires every time a new prompt is shown (including the
    /// first, right after the pad opens) with the action currently being asked for. A driver presses that
    /// action's physical button from here, one prompt at a time.</param>
    public static int Run(string libraryRoot, TimeSpan? timeout = null, Action? beforeLoop = null, Action<JoypadButton?>? onPromptShown = null, GameSystem system = GameSystem.Unknown, string? forGameRom = null)
    {
        if (!Sdl3.SDL_Init(Sdl3.InitVideo | Sdl3.InitGamepad))
        {
            Console.WriteLine("FAILED: SDL_Init: " + Sdl3.GetError());
            return 1;
        }

        try
        {
            return RunInitialized(libraryRoot, timeout ?? TimeSpan.FromSeconds(30), beforeLoop, onPromptShown, system, forGameRom);
        }
        finally
        {
            Sdl3.SDL_Quit();
        }
    }

    private static int RunInitialized(string libraryRoot, TimeSpan timeout, Action? beforeLoop, Action<JoypadButton?>? onPromptShown, GameSystem system, string? forGameRom)
    {
        if (!Sdl3.SDL_CreateWindowAndRenderer("Tallgrass Controller setup", WindowWidth, WindowHeight, 0, out var window, out var renderer))
        {
            Console.WriteLine("FAILED: SDL_CreateWindowAndRenderer: " + Sdl3.GetError());
            return 1;
        }

        var painter = UiPainter.Create(renderer);
        try
        {
            Render(renderer, painter);
            beforeLoop?.Invoke();
            var controller = new ControllerSetupController(system: system);
            var candidates = new Dictionary<uint, (nint Handle, string DeviceKey, string Name)>();
            var heldByPad = new Dictionary<uint, HashSet<GamepadButton>>();
            uint? latchedId = null;
            var promptShown = false;
            var deadline = DateTime.UtcNow + timeout;

            try
            {
                while (true)
                {
                    while (Sdl3.SDL_PollEvent(out var e))
                    {
                        if (e.Type is Sdl3.EventQuit or Sdl3.EventWindowCloseRequested)
                        {
                            Console.WriteLine("CANCELLED: window closed");
                            return 1;
                        }

                        if (e.Type == Sdl3.EventKeyDown && e.KeyScancode == Sdl3.ScancodeEscape)
                        {
                            Console.WriteLine("CANCELLED: escape pressed");
                            return 1;
                        }

                        if (e.Type == Sdl3.EventGamepadAdded && !candidates.ContainsKey(e.GamepadWhich) && Sdl3.SDL_IsGamepad(e.GamepadWhich))
                        {
                            var handle = Sdl3.SDL_OpenGamepad(e.GamepadWhich);
                            if (handle != 0)
                            {
                                if (!PlayerInput.IsUsableGamepad(handle))
                                {
                                    Sdl3.SDL_CloseGamepad(handle);
                                    continue;
                                }

                                var key = Sdl3.SDL_GetGamepadGUIDForID(e.GamepadWhich).ToString("N");
                                var name = Sdl3.GetGamepadName(handle);
                                candidates[e.GamepadWhich] = (handle, key, name);
                                heldByPad[e.GamepadWhich] = [];
                                if (!promptShown)
                                {
                                    promptShown = true;
                                    deadline = DateTime.UtcNow + timeout;
                                    ShowPrompt(window, renderer, painter, controller, name, system);
                                    onPromptShown?.Invoke(controller.CurrentPrompt);
                                }
                            }
                        }
                        else if (e.Type == Sdl3.EventGamepadRemoved && candidates.Remove(e.GamepadWhich, out var removed))
                        {
                            Sdl3.SDL_CloseGamepad(removed.Handle);
                            heldByPad.Remove(e.GamepadWhich);
                            if (latchedId == e.GamepadWhich)
                            {
                                latchedId = null;
                            }
                        }
                    }

                    if (candidates.Count > 0)
                    {
                        // Latch on the first pad that sends a real button press so microphones/dongles can never steal setup.
                        foreach (var (id, pad) in candidates)
                        {
                            if (latchedId is { } locked && locked != id)
                            {
                                continue;
                            }

                            var held = heldByPad[id];
                            foreach (var physical in AllPhysicalButtons)
                            {
                                var down = PlayerInput.IsDown(pad.Handle, physical);
                                if (!down)
                                {
                                    held.Remove(physical);
                                    continue;
                                }

                                if (!held.Add(physical))
                                {
                                    continue;
                                }

                                latchedId ??= id;
                                controller.OnButtonPressed(physical);
                                deadline = DateTime.UtcNow + timeout;
                                if (controller.IsComplete)
                                {
                                    Save(libraryRoot, pad.DeviceKey, controller, system, forGameRom);
                                    Console.WriteLine("DONE");
                                    return 0;
                                }

                                ShowPrompt(window, renderer, painter, controller, pad.Name, system);
                                onPromptShown?.Invoke(controller.CurrentPrompt);
                                break;
                            }

                            if (latchedId == id)
                            {
                                break;
                            }
                        }
                    }

                    if (DateTime.UtcNow >= deadline)
                    {
                        Console.WriteLine(candidates.Count == 0 ? "CANCELLED: no gamepad connected" : "CANCELLED: no button pressed in time");
                        return 1;
                    }

                    Sdl3.SDL_DelayPrecise(10_000_000); // 10 ms
                }
            }
            finally
            {
                foreach (var pad in candidates.Values)
                {
                    Sdl3.SDL_CloseGamepad(pad.Handle);
                }
            }
        }
        finally
        {
            painter.Dispose();
            Sdl3.SDL_DestroyRenderer(renderer);
            Sdl3.SDL_DestroyWindow(window);
        }
    }

    private static void ShowPrompt(nint window, nint renderer, UiPainter painter, ControllerSetupController controller, string padName, GameSystem system)
    {
        // The title bar still names the prompt (a screen reader or a taskbar hover reads it); the picture is drawn below.
        Sdl3.SDL_SetWindowTitle(window, $"Tallgrass Controller setup - press {ControllerSetupController.PromptLabel(controller.CurrentPrompt)}");
        var prompts = ControllerSetupController.PromptsFor(system);
        var step = controller.CurrentPrompt is { } current ? Math.Max(0, prompts.ToList().IndexOf(current)) : prompts.Count;
        Render(renderer, painter, padName, ControllerSetupController.PromptLabel(controller.CurrentPrompt), step, prompts.Count);
    }

    // Window size and the layout grid (multiples of 4); colours are the Dark palette tokens (Back, Surface1, Track, Text, Body, Dim, Accent).
    private const int WindowWidth = 560;
    private const int WindowHeight = 280;
    private const int Margin = 40;

    private static readonly Rgba Back = new(0x07, 0x09, 0x0C);
    private static readonly Rgba Surface = new(0x10, 0x15, 0x1C);
    private static readonly Rgba Track = new(0x20, 0x29, 0x36);
    private static readonly Rgba Ink = new(0xF3, 0xF6, 0xF8);
    private static readonly Rgba Body = new(0xC9, 0xD3, 0xDC);
    private static readonly Rgba Dim = new(0x9F, 0xAA, 0xB5);
    private static readonly Rgba Accent = new(0x3D, 0xDC, 0x97);
    private static readonly Rgba Warn = new(0xF2, 0xC8, 0x3A);

    /// <summary>V115-G4 (D-24): draws the whole setup screen with the Player's UiPainter (Plus Jakarta Sans, rounded card and bar).
    /// No pad yet (<paramref name="padName"/> null) shows the instructions; otherwise the pad (cut with an ellipsis when it is
    /// too long for the card), the step and the button to press.</summary>
    private static void Render(nint renderer, UiPainter p, string? padName = null, string prompt = "", int step = 0, int steps = 0)
    {
        Sdl3.SDL_SetRenderScale(renderer, 1, 1);
        Sdl3.SDL_SetRenderDrawBlendMode(renderer, Sdl3.BlendModeBlend);
        Sdl3.SDL_SetRenderDrawColor(renderer, Back.R, Back.G, Back.B, 255);
        Sdl3.SDL_RenderClear(renderer);
        p.FillRounded(16, 16, WindowWidth - 32, WindowHeight - 32, 12, Surface);

        const int textW = WindowWidth - (2 * Margin);
        p.Text("Controller setup", Margin, 36, 22, Ink, UiWeight.SemiBold);
        if (padName is null)
        {
            p.Text("No controller found", Margin, 92, 18, Warn, UiWeight.SemiBold);
            p.Text("Plug in or switch on your controller.", Margin, 128, 14, Body);
            p.Text("Tallgrass picks it up on its own, then", Margin, 150, 14, Body);
            p.Text("asks for one button at a time.", Margin, 172, 14, Body);
        }
        else
        {
            p.Text(p.Fit(padName, textW, 14, UiWeight.Medium), Margin, 72, 14, Dim, UiWeight.Medium);
            p.Text("Press the button you want to use for", Margin, 104, 14, Body);
            p.Text(p.Fit(prompt, textW, 44, UiWeight.Bold), Margin, 128, 44, Accent, UiWeight.Bold);
            p.FillRounded(Margin, 200, textW, 8, 4, Track);
            var done = (int)(textW * (long)Math.Min(step, steps) / Math.Max(1, steps));
            if (done >= 8)
            {
                p.FillRounded(Margin, 200, done, 8, 4, Accent);
            }

            p.Text($"Step {Math.Min(step + 1, steps)} of {steps}", Margin, 220, 12, Dim);
        }

        const string cancel = "Esc to cancel";
        p.Text(cancel, WindowWidth - Margin - p.Measure(cancel, 12).W, 220, 12, Dim);
        Sdl3.SDL_RenderPresent(renderer);
    }

    private static void Save(string libraryRoot, string deviceKey, ControllerSetupController controller, GameSystem system, string? forGameRom)
    {
        var mapping = controller.BuildMapping();
        if (forGameRom is not null)
        {
            // Task V120-4: a per-game setup writes only this game's settings file, never controllers.json.
            new GameSettingsStore(libraryRoot).SaveOverrides(forGameRom, controller: new Dictionary<GamepadButton, JoypadButton>(mapping.Bindings));
            return;
        }

        var store = new ControllerProfileStore(libraryRoot);
        GameSystem[] targets = system == GameSystem.NintendoDS ? [GameSystem.NintendoDS] : Gen1To3;
        foreach (var target in targets)
        {
            store.SaveMapping(deviceKey, target, mapping);
        }
    }
}
