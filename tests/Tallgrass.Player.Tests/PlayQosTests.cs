using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>Task V200-21: the --qos / --display-sync switches and PlayQos apply/undo, through a fake API (no real OS calls).</summary>
public sealed class PlayQosTests
{
    [Theory]
    [InlineData("--play g.gba", false)]
    [InlineData("--play g.gba --qos off", false)]
    [InlineData("--play g.gba --qos on", true)]
    [InlineData("--pacing-bench g.gba --seconds 20 --qos on --display-sync off", true)]
    public void QosSwitchDefaultsToOff(string argLine, bool expected)
    {
        Assert.Equal(expected, PlaySwitches.ParseQos(argLine.Split(' ')));
    }

    [Theory]
    [InlineData("--play g.gba --qos")]
    [InlineData("--play g.gba --qos yes")]
    [InlineData("--play g.gba --display-sync")]
    [InlineData("--play g.gba --display-sync maybe")]
    public void BadSwitchValuesAreRefused(string argLine)
    {
        var e = Assert.Throws<ArgumentException>(() => PlaySwitches.ParseQos(argLine.Split(' ')));
        Assert.Contains("needs on or off", e.Message);
    }

    [Theory]
    [InlineData("--pacing-bench g.gba --display-sync on")]
    [InlineData("--play g.gba --qos on --display-sync on")]
    public void DisplaySyncOnIsRefusedUntilItIsBuilt(string argLine)
    {
        var e = Assert.Throws<ArgumentException>(() => PlaySwitches.ParseQos(argLine.Split(' ')));
        Assert.Equal(PlaySwitches.DisplaySyncNotBuilt, e.Message);
    }

    [Fact]
    public void ApplyThenDisposeUndoesEveryCallOnceInReverseOrder()
    {
        var api = new FakeApi();
        var qos = PlayQos.Apply(api);
        Assert.Equal(["begin timer", "throttling off", "raise thread"], api.Calls);
        Assert.Equal("play qos: on; timer 1 ms ok, power throttling off ok, loop thread above normal ok", qos.ReportLine);
        qos.Dispose();
        qos.Dispose();
        Assert.Equal(["begin timer", "throttling off", "raise thread", "restore thread", "restore throttling", "end timer"], api.Calls);
        Assert.Equal(0, api.Outstanding);
    }

    [Fact]
    public void FailedCallsAreSkippedReportedAndNeverUndone()
    {
        var api = new FakeApi { TimerFails = true, ThreadThrows = true };
        using (var qos = PlayQos.Apply(api))
        {
            Assert.False(qos.TimerPeriod);
            Assert.True(qos.PowerThrottlingOff);
            Assert.False(qos.ThreadPriorityRaised);
            Assert.Equal("timer 1 ms FAILED, power throttling off ok, loop thread above normal FAILED", qos.Summary);
        }

        Assert.DoesNotContain("end timer", api.Calls);
        Assert.DoesNotContain("restore thread", api.Calls);
        Assert.Contains("restore throttling", api.Calls);
        Assert.Equal(0, api.Outstanding);
    }

    private sealed class FakeApi : IPlayQosApi
    {
        public List<string> Calls { get; } = [];

        public bool TimerFails { get; init; }

        public bool ThreadThrows { get; init; }

        public int Outstanding { get; private set; }

        public bool BeginTimerPeriod()
        {
            Calls.Add("begin timer");
            Outstanding += TimerFails ? 0 : 1;
            return !TimerFails;
        }

        public void EndTimerPeriod()
        {
            Calls.Add("end timer");
            Outstanding--;
        }

        public bool OptOutOfPowerThrottling()
        {
            Calls.Add("throttling off");
            Outstanding++;
            return true;
        }

        public void RestorePowerThrottling()
        {
            Calls.Add("restore throttling");
            Outstanding--;
        }

        public bool RaiseThreadPriority()
        {
            Calls.Add("raise thread");
            if (ThreadThrows)
            {
                throw new ThreadStateException("test");
            }

            Outstanding++;
            return true;
        }

        public void RestoreThreadPriority()
        {
            Calls.Add("restore thread");
            Outstanding--;
        }
    }
}
