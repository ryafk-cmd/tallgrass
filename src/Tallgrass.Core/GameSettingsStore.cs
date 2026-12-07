namespace Tallgrass.Core;

/// <summary>Task V14-6: one game's own settings. <see cref="ClockOffsetMinutes"/> is null when the game has none of its own (a
/// hack then uses its base game's, everything else 0). <see cref="ClockAppliedMinutes"/> is the shift this game's own clock
/// already carries, so a changed offset moves the clock by the difference only.</summary>
public sealed class GameSettings
{
    public string GameId { get; set; } = "";
    public int? ClockOffsetMinutes { get; set; }
    public int ClockAppliedMinutes { get; set; }

    /// <summary>Task V19-2: this game's comfort switches (runtime only, off by default).</summary>
    public bool ComfortInstantText { get; set; }

    public bool ComfortRunAnywhere { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public ComfortSwitches Comfort => new(ComfortInstantText, ComfortRunAnywhere, ComfortSkipIntro, ComfortFastBars, ComfortNoBattleAnimations);

    /// <summary>Task V19-3: skip the intro, jump HP/EXP bars, battle move animations off (runtime only, off by default).</summary>
    public bool ComfortSkipIntro { get; set; }

    public bool ComfortFastBars { get; set; }

    public bool ComfortNoBattleAnimations { get; set; }

    /// <summary>Task V120-3: the Pokemon reference card also shows evolutions and level-up moves (off by default: they are spoilers).</summary>
    public bool ReferenceSpoilers { get; set; }

    /// <summary>Task V161-2: the last five finder searches on this game's Pokémon reference, newest first (not written while empty).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<RecentFinderSearch>? FinderRecent { get; set; }

    /// <summary>Task V120-4: this game's own gamepad mapping (any pad), or null for "same as all games". Unset fields are not written,
    /// so a file of a game with no override is the same as before.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<GamepadButton, JoypadButton>? ControllerOverride { get; set; }

    /// <summary>Task V120-4: this game's Game Boy / Color / Advance screen filter, or null for the Settings choice.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HandheldFilter? FilterOverride { get; set; }

    /// <summary>Task V1201-3: this game's Game Boy screen palette name, "None" for as the game draws it, or null for the Settings choice.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PaletteOverride { get; set; }

    /// <summary>Task V1201-4: this game's screen border name, "None" for no border, or null for the Settings choice.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BorderOverride { get; set; }

    /// <summary>Task V120-4: this game's DS / 3DS screen smoothing, or null for the Settings choice.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ScreenSmoothing? SmoothingOverride { get; set; }

    /// <summary>Task V130-4: this game's own volume (0-100 in steps of 10), or null for the all-games volume.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? VolumeOverride { get; set; }

    /// <summary>Task V120-4: the DS / 3DS screen layout this game starts on, or null for Stacked.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DsLayoutChoice? DsLayoutOverride { get; set; }

    /// <summary>Task V125-4: one press switches a button on and the next press off (off by default; not written while off).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool HoldToToggle { get; set; }

    /// <summary>Task V126-5: the buttons that fire again and again while held (off by default; not written while off).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public TurboChoice TurboButtons { get; set; }

    /// <summary>Task V126-5: B is sent for you while a direction is held (off by default; not written while off).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool HoldToRun { get; set; }

    /// <summary>Task V126-5b: this game's macro as text (see <see cref="MacroRules.Parse"/>); null while there is none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? MacroText { get; set; }

    /// <summary>Task V125-4: play with one hand on this half of the keyboard or pad, or null for the usual layout.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OneHandedSide? OneHandedLayout { get; set; }

    /// <summary>Task V122-2: the run recipe this game's next run starts with (a <see cref="RunRecipe"/> name), or null for none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? NextRunRecipe { get; set; }

    /// <summary>Task V125-7: how big this 3DS game's 3D screens are drawn (1x to <see cref="AzaharCoreOptions.MaxResolutionFactor"/>x), or null
    /// for the 3DS quality preset's (V183-5; 1x under Balanced).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ResolutionFactor { get; set; }

    /// <summary>Task V125-7: when the Player falls behind it skips drawing the frames in between. Null (not written) follows the 3DS
    /// quality preset (V183-5; off under Balanced and for every other system), so an older file that never wrote "off" reads the same.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? FrameSkip { get; set; }

    /// <summary>Task V125-7: the performance choices in force under the Balanced preset, in the shape <see cref="PerformanceAdvisor"/>
    /// reads; <see cref="GameOverrides.EffectivePerformance"/> applies the player's preset.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public PerformanceSettings Performance => new(AzaharCoreOptions.ClampFactor(ResolutionFactor ?? 1), FrameSkip ?? false);
}

/// <summary>Per-game settings as JSON under the library's game-settings folder (never inside a save); backed up with the saves.</summary>
public sealed class GameSettingsStore(string libraryRoot)
{
    public const string FolderName = "game-settings";

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string PathFor(string romPath) => Path.Combine(FolderPath, SafeFileName(keys.KeyFor(romPath)));

    /// <summary>The per-game JSON file name for a game id (shared with <see cref="GameNotesStore"/> so both key a game the same way).</summary>
    public static string SafeFileName(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return (safe.Length == 0 ? "game" : safe) + ".json";
    }

    public GameSettings Read(string romPath, Action<string>? onQuarantined = null)
    {
        var path = PathFor(romPath);
        var settings = File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<GameSettings?>(path, null, onQuarantined) : null;
        return settings ?? new GameSettings { GameId = keys.KeyFor(romPath) };
    }

    public void Save(string romPath, GameSettings settings)
    {
        settings.GameId = keys.KeyFor(romPath);
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(romPath), settings);
    }

    /// <summary>Task V19-2: stores a game's comfort switches without touching its other settings.</summary>
    public void SaveComfort(string romPath, ComfortSwitches comfort)
    {
        var settings = Read(romPath);
        settings.ComfortInstantText = comfort.InstantText;
        settings.ComfortRunAnywhere = comfort.RunAnywhere;
        settings.ComfortSkipIntro = comfort.SkipIntro;
        settings.ComfortFastBars = comfort.FastBars;
        settings.ComfortNoBattleAnimations = comfort.NoBattleAnimations;
        Save(romPath, settings);
    }

    /// <summary>Task V122-2: remembers the run recipe this game's next run starts with (null clears it), without touching its other settings.</summary>
    public void SaveNextRunRecipe(string romPath, string? recipeName)
    {
        var settings = Read(romPath);
        settings.NextRunRecipe = string.IsNullOrWhiteSpace(recipeName) ? null : recipeName.Trim();
        Save(romPath, settings);
    }

    /// <summary>Task V125-4: remembers this game's hold-to-toggle and one-handed choices (null side = the usual layout), without touching its other settings.</summary>
    public void SaveAccessibleInput(string romPath, bool holdToToggle, OneHandedSide? oneHanded)
    {
        var settings = Read(romPath);
        settings.HoldToToggle = holdToToggle;
        settings.OneHandedLayout = oneHanded;
        Save(romPath, settings);
    }

    /// <summary>Task V126-5: remembers this game's auto-fire and hold-to-run choices, without touching its other settings.</summary>
    public void SaveTurbo(string romPath, TurboChoice turbo, bool holdToRun)
    {
        var settings = Read(romPath);
        settings.TurboButtons = turbo;
        settings.HoldToRun = holdToRun;
        Save(romPath, settings);
    }

    /// <summary>Task V126-5b: remembers this game's macro text (blank = none), without touching its other settings.</summary>
    public void SaveMacro(string romPath, string? text)
    {
        var settings = Read(romPath);
        settings.MacroText = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        Save(romPath, settings);
    }

    /// <summary>Task V125-7: remembers this game's 3D resolution and frame skip, without touching its other settings. A value equal to
    /// <paramref name="preset"/>'s (the 3DS quality preset in force, V183-5; Balanced = 1x, off) is stored as nothing, so the game
    /// follows Settings again.</summary>
    public void SavePerformance(string romPath, PerformanceSettings performance, PerformanceSettings? preset = null)
    {
        preset ??= new PerformanceSettings();
        var settings = Read(romPath);
        var factor = AzaharCoreOptions.ClampFactor(performance.ResolutionFactor);
        settings.ResolutionFactor = factor != preset.ResolutionFactor ? factor : null;
        settings.FrameSkip = performance.FrameSkip != preset.FrameSkip ? performance.FrameSkip : null;
        Save(romPath, settings);
    }

    /// <summary>Task V130-4: remembers this game's volume (null = same as all games), without touching its other settings.</summary>
    public void SaveVolume(string romPath, int? percent)
    {
        var settings = Read(romPath);
        settings.VolumeOverride = percent is { } p ? SoundSetting.Snap(p) : null;
        Save(romPath, settings);
    }

    /// <summary>Task V120-3: remembers whether this game's reference card shows spoilers, without touching its other settings.</summary>
    public void SaveReferenceSpoilers(string romPath, bool show)
    {
        var settings = Read(romPath);
        settings.ReferenceSpoilers = show;
        Save(romPath, settings);
    }

    /// <summary>Task V161-2: remembers this game's recent finder searches (tidied by <see cref="RecentFinderSearches.Tidy"/>: five recent plus up to three pinned), without touching its other settings.</summary>
    public void SaveFinderRecent(string romPath, IReadOnlyList<RecentFinderSearch> recent)
    {
        var settings = Read(romPath);
        settings.FinderRecent = recent.Count == 0 ? null : [.. RecentFinderSearches.Tidy(recent)];
        Save(romPath, settings);
    }

    /// <summary>Task V120-4: changes this game's controls/screen overrides without touching its other settings. A null argument leaves
    /// that row alone; use <see cref="ResetOverrides"/> to clear rows.</summary>
    public void SaveOverrides(string romPath, Dictionary<GamepadButton, JoypadButton>? controller = null, HandheldFilter? filter = null, ScreenSmoothing? smoothing = null, DsLayoutChoice? layout = null, string? palette = null, string? border = null)
    {
        var settings = Read(romPath);
        settings.PaletteOverride = palette is null ? settings.PaletteOverride : GbPalettes.Find(palette)?.Name ?? GbPalettes.None;
        settings.BorderOverride = border is null ? settings.BorderOverride : ScreenBorders.Find(border)?.Name ?? ScreenBorders.None;
        settings.ControllerOverride = controller ?? settings.ControllerOverride;
        settings.FilterOverride = filter ?? settings.FilterOverride;
        settings.SmoothingOverride = smoothing ?? settings.SmoothingOverride;
        settings.DsLayoutOverride = layout ?? settings.DsLayoutOverride;
        Save(romPath, settings);
    }

    /// <summary>Task V120-4: puts the chosen rows back to "same as all games".</summary>
    public void ResetOverrides(string romPath, bool controller = false, bool filter = false, bool smoothing = false, bool layout = false, bool palette = false, bool border = false)
    {
        var settings = Read(romPath);
        if (palette)
        {
            settings.PaletteOverride = null;
        }

        if (border)
        {
            settings.BorderOverride = null;
        }

        if (controller)
        {
            settings.ControllerOverride = null;
        }

        if (filter)
        {
            settings.FilterOverride = null;
        }

        if (smoothing)
        {
            settings.SmoothingOverride = null;
        }

        if (layout)
        {
            settings.DsLayoutOverride = null;
        }

        Save(romPath, settings);
    }

    /// <summary>The game's own clock offset, or null when it has none.</summary>
    public int? OwnClockOffset(string romPath) => Read(romPath).ClockOffsetMinutes;

    /// <summary>The offset in force: the game's own, else (for a hack) its base game's, else 0. The base is found in
    /// <paramref name="manifest"/> by the hack's BaseSha256.</summary>
    public (int Minutes, string Source) EffectiveClockOffset(string romPath, IReadOnlyList<LibraryEntry> manifest)
    {
        if (OwnClockOffset(romPath) is { } own)
        {
            return (own, "own");
        }

        var root = Path.GetFullPath(libraryRoot);
        var entry = manifest.FirstOrDefault(e => string.Equals(Path.GetFullPath(Path.Combine(root, e.LibraryFileName)), Path.GetFullPath(romPath), StringComparison.OrdinalIgnoreCase));
        if (entry is { IsHack: true, BaseSha256: { Length: > 0 } baseHash }
            && manifest.FirstOrDefault(e => !e.IsHack && string.Equals(e.Sha256, baseHash, StringComparison.OrdinalIgnoreCase)) is { } baseEntry
            && OwnClockOffset(Path.Combine(root, baseEntry.LibraryFileName)) is { } inherited)
        {
            return (inherited, "base game " + baseEntry.Title);
        }

        return (0, "none");
    }

    /// <summary>Which clock this game has: Gold/Silver/Crystal (and hacks on them) can be shifted; the GBA and DS cores read the PC
    /// clock themselves; everything else has no clock.</summary>
    public static ClockSupport SupportFor(LibraryEntry entry) => entry.System switch
    {
        GameSystem.GameBoy or GameSystem.GameBoyColor when entry.Generation == 2 => ClockSupport.Shiftable,
        GameSystem.GameBoyAdvance when entry.GameCode.StartsWith("AXV", StringComparison.Ordinal)
            || entry.GameCode.StartsWith("AXP", StringComparison.Ordinal)
            || entry.GameCode.StartsWith("BPE", StringComparison.Ordinal) => ClockSupport.CoreReadsPcClock,
        GameSystem.NintendoDS => ClockSupport.CoreReadsPcClock,
        _ => ClockSupport.NoClock,
    };
}

public enum ClockSupport
{
    NoClock,
    Shiftable,
    CoreReadsPcClock,
}
