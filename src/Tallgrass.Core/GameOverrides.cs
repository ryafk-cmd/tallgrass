namespace Tallgrass.Core;

/// <summary>Task V120-4: what this one game changes about controls and screen. Every field is null until the player sets it on the
/// Game page; null means "same as all games", so the global Settings stay untouched. Pure functions, no window needed.</summary>
public static class GameOverrides
{
    /// <summary>True when any row of the game has its own value.</summary>
    public static bool HasAny(GameSettings settings) =>
        settings.ControllerOverride is not null || settings.FilterOverride is not null || settings.SmoothingOverride is not null || settings.DsLayoutOverride is not null || settings.PaletteOverride is not null || settings.BorderOverride is not null;

    /// <summary>The Game Boy / Color / Advance screen filter in force: the game's own, else the system's global choice.</summary>
    public static HandheldFilter EffectiveFilter(DisplayPrefs prefs, GameSettings settings, GameSystem system) =>
        settings.FilterOverride ?? prefs.FilterFor(system);

    /// <summary>Task V1201-3: the Game Boy palette in force, or null for "as the game draws it": the game's own choice ("None" = as
    /// drawn), else the system's Settings choice. Always null for a system without palettes.</summary>
    public static GbPalette? EffectivePalette(DisplayPrefs prefs, GameSettings settings, GameSystem system) =>
        GbPalettes.HasPalette(system) ? GbPalettes.Find(settings.PaletteOverride ?? prefs.PaletteFor(system)) : null;

    /// <summary>Task V1201-4: the screen border in force, or null for none: the game's own choice ("None" = no border), else the system's
    /// Settings choice.</summary>
    public static ScreenBorder? EffectiveBorder(DisplayPrefs prefs, GameSettings settings, GameSystem system) =>
        ScreenBorders.Find(settings.BorderOverride ?? prefs.BorderFor(system));

    /// <summary>The DS / 3DS screen smoothing in force: the game's own, else the system's global choice.</summary>
    public static ScreenSmoothing EffectiveSmoothing(DisplayPrefs prefs, GameSettings settings, GameSystem system) =>
        settings.SmoothingOverride ?? prefs.SmoothingFor(system);

    /// <summary>Task V183-5: the 3D resolution and frame skip in force: the game's own Game performance choices where set, else the
    /// 3DS quality preset's (3DS only; every other system draws at 1x with frame skip off unless the game turned it on).</summary>
    public static PerformanceSettings EffectivePerformance(DisplayPrefs prefs, GameSettings settings, GameSystem system)
    {
        var preset = PresetPerformance(prefs, system);
        var factor = system == GameSystem.Nintendo3DS ? AzaharCoreOptions.ClampFactor(settings.ResolutionFactor ?? preset.ResolutionFactor) : 1;
        return new PerformanceSettings(factor, settings.FrameSkip ?? preset.FrameSkip);
    }

    /// <summary>Task V183-5: what <see cref="EffectivePerformance"/> falls back to for this system (Game performance stores only differences).</summary>
    public static PerformanceSettings PresetPerformance(DisplayPrefs prefs, GameSystem system) =>
        system == GameSystem.Nintendo3DS ? AzaharCoreOptions.PresetPerformance(prefs.Quality3ds) : new PerformanceSettings();

    /// <summary>The DS / 3DS layout the game starts on: the game's own, else Stacked (what every game starts on today).</summary>
    public static DsLayoutChoice EffectiveLayout(GameSettings settings) => settings.DsLayoutOverride ?? DsLayoutChoice.Stacked;

    /// <summary>Task V125-4: the keyboard layout in force: the one-handed half the game chose, else the system's usual keys.</summary>
    public static KeyboardMapping EffectiveKeyboard(GameSettings? settings, GameSystem system) =>
        settings?.OneHandedLayout is { } side ? OneHandedLayouts.Keys(side, system) : KeyboardMapping.For(system);

    /// <summary>The gamepad mapping in force: the game's own for every pad when set, else <paramref name="fallback"/> (the pad's saved
    /// or default mapping, computed the way it always was). A GBA game keeps L and R on the shoulders where the player bound
    /// nothing to them, like <see cref="ControllerProfileStore.GetMapping"/>.</summary>
    public static ControllerMapping EffectiveMapping(ControllerMapping fallback, GameSettings settings, GameSystem system)
    {
        if (settings.OneHandedLayout is { } side)
        {
            return OneHandedLayouts.Pad(side); // V125-4: the one-handed choice outranks the game's own mapping
        }

        if (settings.ControllerOverride is not { Count: > 0 } own)
        {
            return fallback;
        }

        var bindings = new Dictionary<GamepadButton, JoypadButton>(own);
        if (system == GameSystem.GameBoyAdvance)
        {
            foreach (var (physical, action) in new[] { (GamepadButton.LeftShoulder, JoypadButton.L), (GamepadButton.RightShoulder, JoypadButton.R) })
            {
                if (!bindings.ContainsValue(action) && !bindings.ContainsKey(physical))
                {
                    bindings[physical] = action;
                }
            }
        }

        if (system == GameSystem.Nintendo3DS)
        {
            // The setup screen has no ZL / ZR step; keep them on the triggers where the player bound nothing to them.
            foreach (var (physical, action) in new[] { (GamepadButton.LeftTrigger, JoypadButton.L2), (GamepadButton.RightTrigger, JoypadButton.R2) })
            {
                if (!bindings.ContainsValue(action) && !bindings.ContainsKey(physical))
                {
                    bindings[physical] = action;
                }
            }
        }

        return new ControllerMapping(bindings);
    }

    /// <summary>Which rows the card shows for a system: the filter for Game Boy / Color / Advance, smoothing and layout for DS and 3DS.</summary>
    public static bool HasFilter(GameSystem system) => system is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance;

    public static bool HasScreens(GameSystem system) => system is GameSystem.NintendoDS or GameSystem.Nintendo3DS;

    public static string Label(DsLayoutChoice layout) => layout switch
    {
        DsLayoutChoice.SideBySide => "Side by side",
        DsLayoutChoice.SingleScreen => "Single screen",
        _ => "Stacked",
    };
}
