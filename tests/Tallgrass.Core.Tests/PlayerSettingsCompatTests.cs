using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>
/// Task V200-23b: a 2.0 player-settings.json (with the new Hotkeys and GameRumble keys) still reads in 1.95.1. That
/// build reads the file with VersionedJson.Read&lt;PlayerSettings&gt; (unchanged since c252004) into a record without the two
/// keys; <see cref="OldPlayerSettings"/> is a copy of that record's shape.
/// </summary>
public sealed class PlayerSettingsCompatTests : IDisposable
{
    private const int KeyY = 28;
    private readonly string root = Path.Combine(Path.GetTempPath(), "tg-compat-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void OlderReaderSkipsHotkeys()
    {
        var store = new PlayerSettingsStore(root);
        store.SaveBreakReminderMinutes(45);
        store.SaveRewind(true);
        var map = new HotkeyMap();
        Assert.Equal(RemapOutcome.Done, map.Remap(HotkeyAction.HudRail, KeyY, HotkeyMap.GameKeys()).Outcome);
        store.SaveHotkeys(map);
        store.SaveGameRumble(false);
        Assert.Contains("\"Hotkeys\"", File.ReadAllText(store.Path), StringComparison.Ordinal);
        Assert.Contains("\"GameRumble\"", File.ReadAllText(store.Path), StringComparison.Ordinal);

        var old = VersionedJson.Read(store.Path, new OldPlayerSettings());

        Assert.Equal(45, old.BreakReminderMinutes);
        Assert.True(old.Rewind);
        Assert.Equal(SoundSetting.DefaultPercent, old.Volume);
        Assert.True(File.Exists(store.Path)); // never moved aside
    }

    /// <summary>PlayerSettings as 1.95.1 (c252004) declares it: every property but Hotkeys and GameRumble.</summary>
    private sealed record OldPlayerSettings
    {
        public string Stereo3D { get; init; } = StereoSetting.Name(StereoMode.Off);
        public bool LivePanel { get; init; }
        public bool QuickReset { get; init; }
        public bool StreamOverlay { get; init; }
        public bool GameBoyPrinter { get; init; }
        public bool BattleHelper { get; init; }
        public bool SwitchAdvice { get; init; }
        public bool RouteHelper { get; init; }
        public int TrainingHelper { get; init; }
        public bool Splits { get; init; }
        public bool Rewind { get; init; }
        public bool SoulLinkPanel { get; init; }
        public int Volume { get; init; } = SoundSetting.DefaultPercent;
        public bool MuteInBackground { get; init; }
        public bool PauseInBackground { get; init; }
        public int BreakReminderMinutes { get; init; }
    }
}
