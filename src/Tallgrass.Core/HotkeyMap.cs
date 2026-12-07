namespace Tallgrass.Core;

/// <summary>Task V200-23a (decision D2): the player-window keys a player may move. Esc (menu), Alt+Enter (fullscreen),
/// [ and ] (HUD tabs) and the numbered save-slot keys stay fixed.</summary>
public enum HotkeyAction
{
    Menu,
    FastForward,
    FastForwardToggle,
    Rewind,
    Clip,
    HudRail,
    Snooze,
    Macro,
    DsLayout,
    DsSwap,
    QuickReset,
    Fullscreen,
    QuickSave,
    QuickLoad,
}

public enum RemapOutcome
{
    Done,
    TakenBy,
    GameKey,
    Reserved,
}

/// <summary>What a remap did; <see cref="Holder"/> names the action that already has the key when the outcome is TakenBy.</summary>
public readonly record struct RemapResult(RemapOutcome Outcome, HotkeyAction? Holder = null);

/// <summary>
/// Task V200-23a: the player window's remappable hotkeys (SDL3 scancodes). Defaults match <see cref="PlayerShortcuts"/>
/// exactly; a remap replaces an action's keys with one key and refuses a reserved key, a key any game uses, or a key
/// another action holds. The App saves the map (Settings > Controls); the Player reads it at each game start (23b).
/// </summary>
public sealed class HotkeyMap
{
    /// <summary>True since 23b wired the Player to this map; the Settings card is hidden while it is false.</summary>
    public static bool PlayerReadsMap => true;

    public const int ScancodeF5 = 62;
    public const int ScancodeF9 = 66;

    private static readonly Dictionary<HotkeyAction, int[]> Defaults = new()
    {
        [HotkeyAction.Menu] = [],
        [HotkeyAction.FastForward] = [PlayerShortcuts.ScancodeTab],
        [HotkeyAction.FastForwardToggle] = [PlayerShortcuts.ScancodeSpace],
        [HotkeyAction.Rewind] = [PlayerShortcuts.ScancodeR],
        [HotkeyAction.Clip] = [PlayerShortcuts.ScancodeC],
        [HotkeyAction.HudRail] = [PlayerShortcuts.ScancodeP],
        [HotkeyAction.Snooze] = [PlayerShortcuts.ScancodeN],
        [HotkeyAction.Macro] = [PlayerShortcuts.ScancodeBackslash, PlayerShortcuts.ScancodeNonUsBackslash],
        [HotkeyAction.DsLayout] = [PlayerShortcuts.ScancodeF12],
        [HotkeyAction.DsSwap] = [PlayerShortcuts.ScancodeGrave],
        [HotkeyAction.QuickReset] = [PlayerShortcuts.ScancodeF12],
        [HotkeyAction.Fullscreen] = [PlayerShortcuts.ScancodeF11],
        [HotkeyAction.QuickSave] = [ScancodeF5],
        [HotkeyAction.QuickLoad] = [ScancodeF9],
    };

    /// <summary>Keys no hotkey may take: Esc, Enter, the arrows, the numbered save-slot keys (F1-F4, F6-F8, F10) and the HUD tab keys [ ].</summary>
    public static readonly IReadOnlySet<int> Reserved = new HashSet<int>
    {
        PlayerShortcuts.ScancodeEscape, PlayerShortcuts.ScancodeReturn,
        PlayerShortcuts.ScancodeUp, PlayerShortcuts.ScancodeDown, PlayerShortcuts.ScancodeLeft, PlayerShortcuts.ScancodeRight,
        58, 59, 60, 61, 63, 64, 65, 67,
        PlayerShortcuts.ScancodeLeftBracket, PlayerShortcuts.ScancodeRightBracket,
    };

    private readonly Dictionary<HotkeyAction, HashSet<int>> keys = [];

    public HotkeyMap() => ResetAll();

    public static IReadOnlyList<HotkeyAction> Actions { get; } = Enum.GetValues<HotkeyAction>();

    public static IReadOnlySet<int> DefaultKeys(HotkeyAction action) => new HashSet<int>(Defaults[action]);

    /// <summary>What the action does, for the Settings card and refusal notes.</summary>
    public static string Label(HotkeyAction action) => action switch
    {
        HotkeyAction.Menu => "Pause menu (extra key; Esc always works)",
        HotkeyAction.FastForward => "Fast-forward while held",
        HotkeyAction.FastForwardToggle => "Fast-forward on or off",
        HotkeyAction.Rewind => "Rewind while held",
        HotkeyAction.Clip => "Save a GIF clip",
        HotkeyAction.HudRail => "Show or hide the side panel",
        HotkeyAction.Snooze => "Snooze the break reminder",
        HotkeyAction.Macro => "Start or stop the macro",
        HotkeyAction.DsLayout => "Next DS screen layout",
        HotkeyAction.DsSwap => "Swap the DS screens",
        HotkeyAction.QuickReset => "Quick reset (shiny hunt)",
        HotkeyAction.Fullscreen => "Full screen (Alt+Enter always works)",
        HotkeyAction.QuickSave => "Quick save",
        HotkeyAction.QuickLoad => "Quick load",
        _ => action.ToString(),
    };

    /// <summary>Every key a game uses on any system, in the normal and both one-handed layouts (scancodes).</summary>
    public static IReadOnlySet<int> GameKeys()
    {
        var set = new HashSet<int>();
        void Add(KeyboardMapping mapping)
        {
            foreach (var key in mapping.Bindings.Keys.Concat(mapping.StickKeys.Keys))
            {
                set.Add(PlayerKeyCodes.Scancode(key));
            }
        }

        Add(KeyboardMapping.Default);
        foreach (var system in Enum.GetValues<GameSystem>())
        {
            Add(KeyboardMapping.For(system));
            Add(OneHandedLayouts.Keys(OneHandedSide.Left, system));
            Add(OneHandedLayouts.Keys(OneHandedSide.Right, system));
        }

        return set;
    }

    public bool Is(HotkeyAction action, int scancode) => keys[action].Contains(scancode);

    public IReadOnlySet<int> KeysFor(HotkeyAction action) => keys[action];

    public bool IsDefault(HotkeyAction action) => keys[action].SetEquals(Defaults[action]);

    /// <summary>The keys' names for the screen ("Tab", "\ or \"), or "None" for an action with no key.</summary>
    public string KeyName(HotkeyAction action) =>
        keys[action].Count == 0 ? "None" : string.Join(" or ", keys[action].Order().Select(HotkeyKeys.Name).Distinct());

    /// <summary>Gives the action one key. An action's own default is always allowed back (C clip and N snooze are
    /// one-handed game keys; F12 is shared by the DS layout and quick reset).</summary>
    public RemapResult Remap(HotkeyAction action, int scancode, IReadOnlySet<int> gameKeys)
    {
        var ownDefault = Defaults[action].Contains(scancode);
        if (!ownDefault)
        {
            if (Reserved.Contains(scancode))
            {
                return new(RemapOutcome.Reserved);
            }

            if (gameKeys.Contains(scancode))
            {
                return new(RemapOutcome.GameKey);
            }
        }

        foreach (var other in Actions)
        {
            if (other != action && keys[other].Contains(scancode) && !(ownDefault && Defaults[other].Contains(scancode)))
            {
                return new(RemapOutcome.TakenBy, other);
            }
        }

        keys[action] = [scancode];
        return new(RemapOutcome.Done);
    }

    public void Reset(HotkeyAction action) => keys[action] = [.. Defaults[action]];

    public void ResetAll()
    {
        foreach (var action in Actions)
        {
            Reset(action);
        }
    }

    /// <summary>
    /// Builds a map from saved keys (one per action; player-settings.json may be hand-edited). A reserved key or a game
    /// key is dropped (the action keeps its default). Then, while two actions share a key, one saved key is dropped:
    /// the one that took a default holder's key, or else the later action's, so the first keeps it.
    /// </summary>
    public static HotkeyMap Restore(IReadOnlyDictionary<HotkeyAction, int> saved, IReadOnlySet<int> gameKeys)
    {
        var valid = saved
            .Where(p => Defaults[p.Key].Contains(p.Value) || !(Reserved.Contains(p.Value) || gameKeys.Contains(p.Value)))
            .ToDictionary(p => p.Key, p => p.Value);
        while (true)
        {
            var map = new HotkeyMap();
            foreach (var (action, scancode) in valid)
            {
                map.keys[action] = [scancode];
            }

            var clash = map.FirstClash();
            if (clash is not { } pair)
            {
                return map;
            }

            valid.Remove(valid.ContainsKey(pair.Later) ? pair.Later : pair.Earlier);
        }
    }

    private (HotkeyAction Earlier, HotkeyAction Later)? FirstClash()
    {
        for (var i = 0; i < Actions.Count; i++)
        {
            for (var j = i + 1; j < Actions.Count; j++)
            {
                var (a, b) = (Actions[i], Actions[j]);
                if (keys[a].Any(sc => keys[b].Contains(sc) && !(Defaults[a].Contains(sc) && Defaults[b].Contains(sc))))
                {
                    return (a, b);
                }
            }
        }

        return null;
    }
}

/// <summary>Task V200-23a: names for keys, and the SDL3 scancode of an Avalonia PhysicalKey name ("P" -> 19).</summary>
public static class HotkeyKeys
{
    private static readonly (string Code, int Scancode, string Name)[] Table = Build();

    private static (string, int, string)[] Build()
    {
        var list = new List<(string, int, string)>();
        for (var i = 0; i < 26; i++)
        {
            var letter = (char)('A' + i);
            list.Add((letter.ToString(), 4 + i, letter.ToString()));
        }

        for (var d = 1; d <= 9; d++)
        {
            list.Add(($"Digit{d}", 29 + d, d.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        list.Add(("Digit0", 39, "0"));
        for (var f = 1; f <= 12; f++)
        {
            list.Add(($"F{f}", 57 + f, $"F{f}"));
        }

        list.AddRange(
        [
            ("Enter", 40, "Enter"), ("Escape", 41, "Esc"), ("Backspace", 42, "Backspace"), ("Tab", 43, "Tab"),
            ("Space", 44, "Space"), ("Minus", 45, "-"), ("Equal", 46, "="), ("BracketLeft", 47, "["),
            ("BracketRight", 48, "]"), ("Backslash", 49, "\\"), ("Semicolon", 51, ";"), ("Quote", 52, "'"),
            ("Backquote", 53, "`"), ("Comma", 54, ","), ("Period", 55, "."), ("Slash", 56, "/"),
            ("Insert", 73, "Insert"), ("Home", 74, "Home"), ("PageUp", 75, "Page Up"), ("Delete", 76, "Delete"),
            ("End", 77, "End"), ("PageDown", 78, "Page Down"), ("ArrowRight", 79, "Right"), ("ArrowLeft", 80, "Left"),
            ("ArrowDown", 81, "Down"), ("ArrowUp", 82, "Up"), ("NumPadDivide", 84, "Num /"), ("NumPadMultiply", 85, "Num *"),
            ("NumPadSubtract", 86, "Num -"), ("NumPadAdd", 87, "Num +"), ("NumPadEnter", 88, "Num Enter"),
        ]);
        for (var n = 1; n <= 9; n++)
        {
            list.Add(($"NumPad{n}", 88 + n, $"Num {n}"));
        }

        list.Add(("NumPad0", 98, "Num 0"));
        list.Add(("NumPadDecimal", 99, "Num ."));
        list.Add(("IntlBackslash", 100, "\\"));
        return [.. list];
    }

    /// <summary>Every key code this table knows (for tests).</summary>
    public static IEnumerable<string> Codes => Table.Select(t => t.Code);

    /// <summary>The scancode for an Avalonia PhysicalKey name, or null for a key the Player cannot see.</summary>
    public static int? FromCode(string code)
    {
        foreach (var t in Table)
        {
            if (string.Equals(t.Code, code, StringComparison.Ordinal))
            {
                return t.Scancode;
            }
        }

        return null;
    }

    public static string? CodeOf(int scancode)
    {
        foreach (var t in Table)
        {
            if (t.Scancode == scancode)
            {
                return t.Code;
            }
        }

        return null;
    }

    public static string Name(int scancode)
    {
        foreach (var t in Table)
        {
            if (t.Scancode == scancode)
            {
                return t.Name;
            }
        }

        return $"Key {scancode}";
    }
}
