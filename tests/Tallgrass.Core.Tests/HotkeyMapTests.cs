using System.Text.RegularExpressions;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-23a: the remappable player-window hotkeys.</summary>
public sealed partial class HotkeyMapTests
{
    private const int KeyY = 28;
    private const int KeyP = 19;

    private static readonly IReadOnlySet<int> GameKeys = HotkeyMap.GameKeys();

    [Fact]
    public void DefaultsMatchPlayerShortcuts()
    {
        var map = new HotkeyMap();
        for (var sc = 0; sc < 512; sc++)
        {
            Assert.False(map.Is(HotkeyAction.Menu, sc)); // Esc stays fixed; the extra menu key starts empty
            Assert.Equal(PlayerShortcuts.IsFastForwardHold(sc), map.Is(HotkeyAction.FastForward, sc));
            Assert.Equal(PlayerShortcuts.IsFastForwardToggle(sc), map.Is(HotkeyAction.FastForwardToggle, sc));
            Assert.Equal(PlayerShortcuts.IsRewindHold(sc), map.Is(HotkeyAction.Rewind, sc));
            Assert.Equal(PlayerShortcuts.SavesClip(sc), map.Is(HotkeyAction.Clip, sc));
            Assert.Equal(PlayerShortcuts.TogglesHudRail(sc), map.Is(HotkeyAction.HudRail, sc));
            Assert.Equal(PlayerShortcuts.IsSnoozeBreak(sc), map.Is(HotkeyAction.Snooze, sc));
            Assert.Equal(PlayerShortcuts.RunsMacro(sc), map.Is(HotkeyAction.Macro, sc));
            Assert.Equal(PlayerShortcuts.CyclesDsLayout(sc), map.Is(HotkeyAction.DsLayout, sc));
            Assert.Equal(PlayerShortcuts.SwapsDsScreens(sc), map.Is(HotkeyAction.DsSwap, sc));
            Assert.Equal(PlayerShortcuts.QuickResets(sc), map.Is(HotkeyAction.QuickReset, sc));
            Assert.Equal(PlayerShortcuts.TogglesFullscreen(sc, altDown: false), map.Is(HotkeyAction.Fullscreen, sc));
            Assert.Equal(sc == HotkeyMap.ScancodeF5, map.Is(HotkeyAction.QuickSave, sc));
            Assert.Equal(sc == HotkeyMap.ScancodeF9, map.Is(HotkeyAction.QuickLoad, sc));
        }

        Assert.Equal(14, HotkeyMap.Actions.Count);
    }

    [Fact]
    public void RemapMovesKey()
    {
        var map = new HotkeyMap();
        Assert.Equal(new RemapResult(RemapOutcome.Done), map.Remap(HotkeyAction.FastForward, KeyY, GameKeys));
        Assert.True(map.Is(HotkeyAction.FastForward, KeyY));
        Assert.False(map.Is(HotkeyAction.FastForward, PlayerShortcuts.ScancodeTab));
        Assert.Equal("Y", map.KeyName(HotkeyAction.FastForward));

        // The freed key can go to another action.
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.Rewind, PlayerShortcuts.ScancodeTab, GameKeys).Outcome);
        Assert.True(map.Is(HotkeyAction.Rewind, PlayerShortcuts.ScancodeTab));
    }

    [Fact]
    public void TakenRefusedNamingHolder()
    {
        var map = new HotkeyMap();
        var result = map.Remap(HotkeyAction.Rewind, KeyP, GameKeys);
        Assert.Equal(new RemapResult(RemapOutcome.TakenBy, HotkeyAction.HudRail), result);
        Assert.True(map.Is(HotkeyAction.Rewind, PlayerShortcuts.ScancodeR));
    }

    [Fact]
    public void DefaultGameKeyRefused()
    {
        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.GameKey, map.Remap(HotkeyAction.Rewind, PlayerShortcuts.ScancodeZ, GameKeys).Outcome);
        Assert.Equal(RemapOutcome.GameKey, map.Remap(HotkeyAction.Rewind, PlayerShortcuts.ScancodeBackspace, GameKeys).Outcome);
        Assert.Equal(RemapOutcome.GameKey, map.Remap(HotkeyAction.Rewind, 4, GameKeys).Outcome); // A (GBA/DS L)
        Assert.Equal(RemapOutcome.GameKey, map.Remap(HotkeyAction.Rewind, 23, GameKeys).Outcome); // T (3DS d-pad)
        Assert.True(map.Is(HotkeyAction.Rewind, PlayerShortcuts.ScancodeR));
    }

    [Fact]
    public void OneHandedKeyRefused()
    {
        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.GameKey, map.Remap(HotkeyAction.Rewind, 7, GameKeys).Outcome); // D, left-hand d-pad
        Assert.Equal(RemapOutcome.GameKey, map.Remap(HotkeyAction.Rewind, 18, GameKeys).Outcome); // O, right-hand A
        Assert.Equal(RemapOutcome.GameKey, map.Remap(HotkeyAction.Rewind, 24, GameKeys).Outcome); // U, right-hand B
    }

    [Fact]
    public void OwnDefaultAllowed()
    {
        var map = new HotkeyMap();
        Assert.Contains(PlayerShortcuts.ScancodeC, GameKeys);
        Assert.Contains(PlayerShortcuts.ScancodeN, GameKeys);
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.Clip, KeyY, GameKeys).Outcome);
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.Clip, PlayerShortcuts.ScancodeC, GameKeys).Outcome);
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.Snooze, PlayerShortcuts.ScancodeN, GameKeys).Outcome);
        Assert.True(map.IsDefault(HotkeyAction.Clip));

        // C stays a game key for every other action.
        Assert.Equal(RemapOutcome.GameKey, map.Remap(HotkeyAction.Rewind, PlayerShortcuts.ScancodeN, GameKeys).Outcome);
    }

    [Fact]
    public void ReservedRefused()
    {
        var map = new HotkeyMap();
        foreach (var sc in new[] { 41, 40, 79, 80, 81, 82, 58, 59, 60, 61, 63, 64, 65, 67, 47, 48 })
        {
            Assert.Equal(RemapOutcome.Reserved, map.Remap(HotkeyAction.Menu, sc, GameKeys).Outcome);
        }

        Assert.Equal("None", map.KeyName(HotkeyAction.Menu));
    }

    [Fact]
    public void ResetOne()
    {
        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.Macro, KeyY, GameKeys).Outcome);
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.FastForward, 74, GameKeys).Outcome); // Home
        map.Reset(HotkeyAction.Macro);
        Assert.True(map.Is(HotkeyAction.FastForward, 74));
        Assert.True(map.Is(HotkeyAction.Macro, PlayerShortcuts.ScancodeBackslash));
        Assert.True(map.Is(HotkeyAction.Macro, PlayerShortcuts.ScancodeNonUsBackslash));
        Assert.True(map.IsDefault(HotkeyAction.Macro));
    }

    [Fact]
    public void ResetAll()
    {
        var map = new HotkeyMap();
        map.Remap(HotkeyAction.FastForward, KeyY, GameKeys);
        map.Remap(HotkeyAction.Menu, 70, GameKeys); // Print Screen
        map.ResetAll();
        Assert.All(HotkeyMap.Actions, a => Assert.True(map.IsDefault(a)));
    }

    [Fact]
    public void KeyNamesRoundTrip()
    {
        var count = 0;
        foreach (var code in HotkeyKeys.Codes)
        {
            var sc = HotkeyKeys.FromCode(code);
            Assert.NotNull(sc);
            Assert.Equal(code, HotkeyKeys.CodeOf(sc!.Value));
            Assert.DoesNotContain("Key ", HotkeyKeys.Name(sc.Value), StringComparison.Ordinal);
            count++;
        }

        Assert.True(count >= 90, $"only {count} key codes");
        Assert.Equal(KeyP, HotkeyKeys.FromCode("P"));
        Assert.Null(HotkeyKeys.FromCode("NoSuchKey"));
        var map = new HotkeyMap();
        Assert.Equal("\\", map.KeyName(HotkeyAction.Macro));
        Assert.Equal("Tab", map.KeyName(HotkeyAction.FastForward));
        Assert.Equal("F12", map.KeyName(HotkeyAction.QuickReset));
    }

    [Fact]
    public void F12SharedByDefault()
    {
        var map = new HotkeyMap();
        Assert.True(map.Is(HotkeyAction.DsLayout, PlayerShortcuts.ScancodeF12));
        Assert.True(map.Is(HotkeyAction.QuickReset, PlayerShortcuts.ScancodeF12));
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.DsLayout, KeyY, GameKeys).Outcome);
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.DsLayout, PlayerShortcuts.ScancodeF12, GameKeys).Outcome);
        Assert.Equal(RemapOutcome.TakenBy, map.Remap(HotkeyAction.Rewind, PlayerShortcuts.ScancodeF12, GameKeys).Outcome);
    }

    [Fact]
    public void ScancodesMatchPlayerInput()
    {
        var sdl = Path.Combine(FindRoot(), "src", "Tallgrass.Player", "Sdl");
        var inputPath = Path.Combine(sdl, "PlayerInput.cs");
        var sdl3Path = Path.Combine(sdl, "Sdl3.cs");
        Assert.True(File.Exists(inputPath), $"missing {inputPath}");
        Assert.True(File.Exists(sdl3Path), $"missing {sdl3Path}");

        var constants = ConstantRegex().Matches(File.ReadAllText(sdl3Path))
            .ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        var input = File.ReadAllText(inputPath);
        var body = input[input.IndexOf("ScancodeOf(PlayerKey key)", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("_ =>", StringComparison.Ordinal)];
        var arms = ArmRegex().Matches(body);
        Assert.Equal(Enum.GetValues<PlayerKey>().Length, arms.Count);
        foreach (Match arm in arms)
        {
            var key = Enum.Parse<PlayerKey>(arm.Groups[1].Value);
            var value = arm.Groups[3].Success
                ? constants[arm.Groups[3].Value]
                : int.Parse(arm.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(value == PlayerKeyCodes.Scancode(key), $"{key}: Player {value}, Core {PlayerKeyCodes.Scancode(key)}");
        }

        Assert.Equal(HotkeyMap.ScancodeF5, constants["ScancodeF5"]);
        Assert.Equal(HotkeyMap.ScancodeF9, constants["ScancodeF9"]);
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    /// <summary>V200-23b section C: no remap can take a key that keeps the player able to leave the menu or the game.</summary>
    [Fact]
    public void FixedKeysRefusedForEveryAction()
    {
        int[] fixedKeys = [41, 40, 79, 80, 81, 82, 58, 59, 60, 61, 63, 64, 65, 67, 47, 48];
        foreach (var action in HotkeyMap.Actions)
        {
            var map = new HotkeyMap();
            foreach (var sc in fixedKeys)
            {
                Assert.True(RemapOutcome.Reserved == map.Remap(action, sc, GameKeys).Outcome, $"{action} took scancode {sc}");
            }

            Assert.True(map.IsDefault(action), $"{action} moved");
        }
    }

    /// <summary>V200-23b S1: a moved quick save keeps the quick slot (-1) and frees F5; the numbered slot keys stay.</summary>
    [Fact]
    public void QuickSaveRemapUsesQuickSlot()
    {
        const int keyHome = 74; // Home: O is a one-handed game key (OneHandedLayouts), so the plan's O is refused
        var defaults = new HotkeyMap();
        Assert.Equal((StateKeyKind.Save, SaveStateManager.QuickSlot), PlayerShortcuts.StateKey(HotkeyMap.ScancodeF5, defaults));
        Assert.Equal((StateKeyKind.Load, SaveStateManager.QuickSlot), PlayerShortcuts.StateKey(HotkeyMap.ScancodeF9, defaults));
        Assert.Null(PlayerShortcuts.StateKey(keyHome, defaults));

        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.QuickSave, keyHome, GameKeys).Outcome);
        Assert.Equal((StateKeyKind.Save, SaveStateManager.QuickSlot), PlayerShortcuts.StateKey(keyHome, map));
        Assert.Null(PlayerShortcuts.StateKey(HotkeyMap.ScancodeF5, map));
        Assert.Equal((StateKeyKind.Save, 1), PlayerShortcuts.StateKey(59, map)); // F2
        Assert.Equal((StateKeyKind.Load, 1), PlayerShortcuts.StateKey(64, map)); // F7
        Assert.Equal((StateKeyKind.Load, 3), PlayerShortcuts.StateKey(67, map)); // F10
        Assert.Equal((StateKeyKind.Load, SaveStateManager.QuickSlot), PlayerShortcuts.StateKey(HotkeyMap.ScancodeF9, map));
    }

    [GeneratedRegex(@"public const int (Scancode\w+) = (\d+);")]
    private static partial Regex ConstantRegex();

    [GeneratedRegex(@"PlayerKey\.(\w+) => (Sdl3\.(\w+)|(\d+))")]
    private static partial Regex ArmRegex();
}
