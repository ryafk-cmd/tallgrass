using Tallgrass.Core;
using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-29c seam 3: the save-on-quit order and conditions, through a recording fake of the steps.</summary>
public sealed class PlaySessionSaveFlushTests
{
    private static readonly SaveVersion Snapshot = new("2026-11-16.sav", DateTimeOffset.UnixEpoch, "ab", 32768);

    /// <summary>Every step appends its name; the flushes return <paramref name="value"/>.</summary>
    private static SaveFlushSteps Recording(List<string> calls, bool value = true, Exception? throwIn = null, string? throwAt = null)
    {
        bool Flag(string name)
        {
            calls.Add(name);
            return name == throwAt ? throw throwIn! : value;
        }

        void Step(string name) => Flag(name);
        return new SaveFlushSteps
        {
            WaitLegacyDsChip = () => Step("wait-ds-chip"),
            SyncLegacyDs = () => Flag("battery:legacy-ds"),
            FlushMelonDs = () => Flag("battery:melonds"),
            FlushThreeDs = () => Flag("battery:3ds"),
            FlushBattery = () => Flag("battery"),
            NoteComfort = () => Step("comfort"),
            SaveSplits = () => Step("splits"),
            CheatsOff = () => Step("cheats-off"),
            StorePlayLimit = () => Step("play-limit"),
            EndJournal = () => Step("journal"),
            NoteClock = () => Step("clock"),
            FlushRtc = () => Flag("rtc"),
            SaveResumeState = () => Flag("resume-state"),
            SnapshotHistory = () => { Step("history"); return Snapshot; },
        };
    }

    private static readonly string[] AfterBattery = ["comfort", "splits", "cheats-off", "play-limit", "journal", "clock", "rtc", "resume-state", "history"];

    [Theory]
    [InlineData(GameSystem.GameBoy, "battery")]
    [InlineData(GameSystem.GameBoyColor, "battery")]
    [InlineData(GameSystem.GameBoyAdvance, "battery")]
    [InlineData(GameSystem.NintendoDS, "battery:melonds")]
    [InlineData(GameSystem.Nintendo3DS, "battery:3ds")]
    public void BatteryFirstThenRtcThenTheResumeStateThenHistory(GameSystem system, string battery)
    {
        var calls = new List<string>();
        var result = PlaySaveFlush.Run(Recording(calls), system, legacyDs: false, keepsResumeState: true);

        Assert.Equal(battery + "," + string.Join(",", AfterBattery), string.Join(",", calls));
        Assert.Equal(new SaveFlushResult(true, true, true, Snapshot), result);
    }

    [Fact]
    public void LegacyDsWaitsForTheChipThenSyncsTheMelonDsFile()
    {
        var calls = new List<string>();
        PlaySaveFlush.Run(Recording(calls), GameSystem.NintendoDS, legacyDs: true, keepsResumeState: true);

        Assert.Equal("wait-ds-chip,battery:legacy-ds," + string.Join(",", AfterBattery), string.Join(",", calls));
    }

    [Fact]
    public void ADsLinkSessionKeepsNoResumeStateAndStillSnapshotsHistory()
    {
        var calls = new List<string>();
        var result = PlaySaveFlush.Run(Recording(calls), GameSystem.NintendoDS, legacyDs: false, keepsResumeState: false);

        Assert.DoesNotContain("resume-state", calls);
        Assert.Equal("rtc,history", string.Join(",", calls.TakeLast(2)));
        Assert.False(result.AutoStateSaved);
        Assert.True(result.BatteryFlushed);
        Assert.True(result.RtcFlushed);
    }

    [Fact]
    public void TheResultCarriesEachStepsOwnAnswer()
    {
        var calls = new List<string>();
        var steps = Recording(calls, value: false);
        var result = PlaySaveFlush.Run(steps, GameSystem.GameBoyAdvance, legacyDs: false, keepsResumeState: true);

        Assert.Equal(new SaveFlushResult(false, false, false, Snapshot), result);
    }

    [Fact]
    public void AThrowingBatteryFlushStopsTheLaterSteps()
    {
        var calls = new List<string>();
        var steps = Recording(calls, throwIn: new IOException("disk gone"), throwAt: "battery");

        Assert.Throws<IOException>(() => PlaySaveFlush.Run(steps, GameSystem.GameBoy, legacyDs: false, keepsResumeState: true));
        Assert.Equal("battery", string.Join(",", calls));
    }
}
