using System.Text.Json.Nodes;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-23a: moved hotkeys and the game-rumble switch live in player-settings.json.</summary>
public sealed class HotkeyMapStoreTests : IDisposable
{
    private const int KeyY = 28;
    private const int Home = 74;
    private static readonly IReadOnlySet<int> GameKeys = HotkeyMap.GameKeys();

    private readonly string root = Path.Combine(Path.GetTempPath(), "tg-hotkeys-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private PlayerSettingsStore Store() => new(root);

    /// <summary>Writes a valid file through the store, then replaces data.Hotkeys by hand (as a player editing the file would).</summary>
    private void HandEdit(JsonNode? hotkeys)
    {
        Store().SaveBreakReminderMinutes(45);
        var path = Store().Path;
        var file = JsonNode.Parse(File.ReadAllText(path))!;
        file["data"]!["Hotkeys"] = hotkeys;
        File.WriteAllText(path, file.ToJsonString());
    }

    [Fact]
    public void RoundTrip()
    {
        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.FastForward, KeyY, GameKeys).Outcome);
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.Menu, Home, GameKeys).Outcome);
        Store().SaveHotkeys(map);
        Store().SaveGameRumble(false);

        var back = Store().ReadHotkeys(GameKeys);
        Assert.True(back.Is(HotkeyAction.FastForward, KeyY));
        Assert.True(back.Is(HotkeyAction.Menu, Home));
        Assert.True(back.IsDefault(HotkeyAction.Rewind));
        Assert.False(Store().ReadGameRumble());
        Assert.Contains("\"FastForward\": \"Y\"", File.ReadAllText(Store().Path), StringComparison.Ordinal);

        // Freed key reused by another action survives the replay.
        map.Remap(HotkeyAction.HudRail, PlayerShortcuts.ScancodeTab, GameKeys);
        Store().SaveHotkeys(map);
        Assert.True(Store().ReadHotkeys(GameKeys).Is(HotkeyAction.HudRail, PlayerShortcuts.ScancodeTab));
    }

    [Fact]
    public void OldFileGivesDefaults()
    {
        Directory.CreateDirectory(root);
        Store().SaveBreakReminderMinutes(45);
        var path = Store().Path;
        var file = JsonNode.Parse(File.ReadAllText(path))!;
        file["data"]!.AsObject().Remove("Hotkeys");
        file["data"]!.AsObject().Remove("GameRumble");
        File.WriteAllText(path, file.ToJsonString());

        var map = Store().ReadHotkeys(GameKeys);
        Assert.All(HotkeyMap.Actions, a => Assert.True(map.IsDefault(a)));
        Assert.True(Store().ReadGameRumble());
        Assert.True(new PlayerSettingsStore(Path.Combine(root, "none")).ReadGameRumble());
    }

    [Fact]
    public void UnknownActionOrBadKeyDropped()
    {
        HandEdit(new JsonObject { ["Teleport"] = "Y", ["Rewind"] = "NoSuchKey", ["Clip"] = "Y", ["1"] = "Home" });
        var map = Store().ReadHotkeys(GameKeys);
        Assert.True(map.IsDefault(HotkeyAction.Rewind));
        Assert.True(map.Is(HotkeyAction.Clip, KeyY));
        Assert.True(map.IsDefault(HotkeyAction.FastForward));
    }

    [Fact]
    public void WrongTypeKeepsOtherSettingsAndFile()
    {
        foreach (var bad in new JsonNode?[] { JsonValue.Create(5), new JsonObject { ["FastForward"] = 7 } })
        {
            HandEdit(bad);
            var map = Store().ReadHotkeys(GameKeys);
            Assert.All(HotkeyMap.Actions, a => Assert.True(map.IsDefault(a)));
            Assert.Equal(45, Store().ReadBreakReminderMinutes());
            Assert.True(File.Exists(Store().Path));
            Assert.Empty(Directory.GetFiles(root, "*.corrupt*"));
        }
    }

    [Fact]
    public void HandEditedReservedKeyDropped()
    {
        HandEdit(new JsonObject { ["Rewind"] = "Escape", ["Clip"] = "F1" });
        var map = Store().ReadHotkeys(GameKeys);
        Assert.True(map.IsDefault(HotkeyAction.Rewind));
        Assert.True(map.IsDefault(HotkeyAction.Clip));
    }

    [Fact]
    public void HandEditedGameKeyDropped()
    {
        HandEdit(new JsonObject { ["Rewind"] = "Z", ["Snooze"] = "N", ["Clip"] = "D" });
        var map = Store().ReadHotkeys(GameKeys);
        Assert.True(map.IsDefault(HotkeyAction.Rewind));
        Assert.True(map.IsDefault(HotkeyAction.Snooze)); // its own default is allowed
        Assert.True(map.IsDefault(HotkeyAction.Clip));
    }

    [Fact]
    public void HandEditedDuplicateKeepsFirst()
    {
        HandEdit(new JsonObject { ["Rewind"] = "Y", ["Clip"] = "Y" });
        var map = Store().ReadHotkeys(GameKeys);
        Assert.True(map.Is(HotkeyAction.Rewind, KeyY));
        Assert.True(map.IsDefault(HotkeyAction.Clip));

        // Taking a key an unmoved action still holds: the moved one goes back.
        HandEdit(new JsonObject { ["Rewind"] = "P" });
        map = Store().ReadHotkeys(GameKeys);
        Assert.True(map.IsDefault(HotkeyAction.Rewind));
        Assert.True(map.IsDefault(HotkeyAction.HudRail));
    }

    [Fact]
    public void ClearHelpersKeepsHotkeys()
    {
        var map = new HotkeyMap();
        map.Remap(HotkeyAction.FastForward, KeyY, GameKeys);
        Store().SaveHotkeys(map);
        Store().SaveGameRumble(false);
        Store().ClearHelpers();
        Assert.True(Store().ReadHotkeys(GameKeys).Is(HotkeyAction.FastForward, KeyY));
        Assert.False(Store().ReadGameRumble());
    }
}
