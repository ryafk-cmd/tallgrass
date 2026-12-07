using System.Text.RegularExpressions;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>
/// Task V200-23b S1: the Player reads every remappable key from the hotkey map. A source read: only the keys that stay
/// fixed (plan V200-23 section C) may still go through PlayerShortcuts in the session's input code.
/// </summary>
public sealed partial class PlayerHotkeysSourceTests
{
    private static readonly HashSet<string> Fixed = new(StringComparer.Ordinal)
    {
        "OpensMenu", "MenuInputForKey", "MenuInputForPadButton", "HudTabStep", "StateKey",
        "PadOpensMenu", "PadIsFastForwardHold", "PadIsFastForwardToggle", "PadTogglesHudRail",
        "ScancodeReturn", "ButtonLeftStick", "ButtonRightStick", "ButtonGuide",
    };

    [Fact]
    public void OnlyFixedKeysLeftInPlayerInput()
    {
        var sdl = Path.Combine(FindRoot(), "src", "Tallgrass.Player", "Sdl");
        var input = Path.Combine(sdl, "PlaySession.Input.cs");
        Assert.True(File.Exists(input), $"missing {input}");
        var sessionFiles = Directory.GetFiles(sdl, "PlaySession*.cs");
        Assert.True(sessionFiles.Length >= 4, $"expected the PlaySession partial files in {sdl}");

        foreach (var file in sessionFiles)
        {
            foreach (Match m in MemberRegex().Matches(File.ReadAllText(file)))
            {
                Assert.True(Fixed.Contains(m.Groups[1].Value), $"{Path.GetFileName(file)} still reads PlayerShortcuts.{m.Groups[1].Value}; use the hotkey map");
            }
        }

        var text = File.ReadAllText(input);
        Assert.Contains("hotkeys.Is(HotkeyAction.Menu", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Sdl3.ScancodeF5", text, StringComparison.Ordinal); // quick save / load come from the map
        Assert.DoesNotContain("Sdl3.ScancodeF9", text, StringComparison.Ordinal);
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

    [GeneratedRegex(@"PlayerShortcuts\.(\w+)")]
    private static partial Regex MemberRegex();
}
