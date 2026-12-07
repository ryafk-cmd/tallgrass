using Xunit;

namespace Tallgrass.Core.Tests;

public class UpdateCoordinatorTests
{
    private sealed class FakeSource : IUpdateSource
    {
        public bool IsInstalled { get; set; } = true;
        public AvailableUpdate? Next { get; set; }
        public Exception? CheckFails { get; set; }
        public Exception? DownloadFails { get; set; }
        public int Checks;
        public int Downloads;
        public List<string> Applied { get; } = [];
        public List<string> AppliedNow { get; } = [];

        public Task<AvailableUpdate?> CheckAsync(CancellationToken cancel)
        {
            Checks++;
            return CheckFails is null ? Task.FromResult(Next) : Task.FromException<AvailableUpdate?>(CheckFails);
        }

        public Task DownloadAsync(AvailableUpdate update, CancellationToken cancel)
        {
            Downloads++;
            return DownloadFails is null ? Task.CompletedTask : Task.FromException(DownloadFails);
        }

        public void ApplyAfterExit(AvailableUpdate update) => Applied.Add(update.Version);
        public void ApplyAndRestartNow(AvailableUpdate update) => AppliedNow.Add(update.Version);
    }

    [Fact]
    public async Task UpToDateStaysIdleAndDownloadsNothing()
    {
        var src = new FakeSource();
        var c = new UpdateCoordinator(src, () => false);
        await c.CheckAndDownloadAsync();
        Assert.Equal(UpdateState.Idle, c.State);
        Assert.Equal(0, src.Downloads);
        Assert.False(c.ApplyOnExit());
    }

    [Fact]
    public async Task NotInstalledNeverEvenChecks()
    {
        var src = new FakeSource { IsInstalled = false, Next = new AvailableUpdate("1.0.1") };
        var c = new UpdateCoordinator(src, () => false);
        await c.CheckAndDownloadAsync();
        Assert.Equal(0, src.Checks);
        Assert.Equal(UpdateState.Idle, c.State);
    }

    [Fact]
    public async Task NewerReleaseIsDownloadedThenAppliedOnExit()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.1") };
        var c = new UpdateCoordinator(src, () => false);
        var states = new List<UpdateState>();
        c.Changed += () => states.Add(c.State);
        await c.CheckAndDownloadAsync();
        Assert.Equal([UpdateState.Checking, UpdateState.Downloading, UpdateState.Ready], states);
        Assert.Equal("1.0.1", c.Update?.Version);
        Assert.True(c.ApplyOnExit());
        Assert.Equal(["1.0.1"], src.Applied);
    }

    [Fact]
    public async Task NeverAppliesWhileAPlayerIsRunning()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.1") };
        var playing = true;
        var c = new UpdateCoordinator(src, () => playing);
        await c.CheckAndDownloadAsync();
        Assert.False(c.ApplyOnExit());
        Assert.Empty(src.Applied);
        Assert.Equal(UpdateState.Ready, c.State);

        playing = false;
        Assert.True(c.ApplyOnExit());
        Assert.Single(src.Applied);
    }

    [Fact]
    public async Task FailedCheckIsSwallowedAndReported()
    {
        var src = new FakeSource { CheckFails = new IOException("feed folder missing") };
        var c = new UpdateCoordinator(src, () => false);
        await c.CheckAndDownloadAsync();
        Assert.Equal(UpdateState.Failed, c.State);
        Assert.Equal("feed folder missing", c.Error);
        Assert.False(c.ApplyOnExit());
    }

    [Fact]
    public async Task FailedDownloadNeverApplies()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.1"), DownloadFails = new InvalidDataException("bad hash") };
        var c = new UpdateCoordinator(src, () => false);
        await c.CheckAndDownloadAsync();
        Assert.Equal(UpdateState.Failed, c.State);
        Assert.False(c.ApplyOnExit());
        Assert.Empty(src.Applied);
    }

    [Fact]
    public async Task BackupRunsBeforeApply()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.1") };
        var order = new List<string>();
        var c = new UpdateCoordinator(src, () => false, u => order.Add("backup " + u.Version));
        await c.CheckAndDownloadAsync();
        Assert.True(c.ApplyOnExit());
        Assert.Equal(["backup 1.0.1"], order);
        Assert.Equal(["1.0.1"], src.Applied);
    }

    [Fact]
    public async Task FailedBackupBlocksTheUpdate()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.1") };
        var c = new UpdateCoordinator(src, () => false, _ => throw new IOException("disk full"));
        await c.CheckAndDownloadAsync();
        Assert.False(c.ApplyOnExit());
        Assert.Empty(src.Applied);
        Assert.Equal(UpdateState.Failed, c.State);
        Assert.Contains("disk full", c.Error);
    }

    [Fact]
    public async Task BackupIsSkippedWhileAPlayerRuns()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.1") };
        var backups = 0;
        var c = new UpdateCoordinator(src, () => true, _ => backups++);
        await c.CheckAndDownloadAsync();
        Assert.False(c.ApplyOnExit());
        Assert.Equal(0, backups);
    }

    [Fact]
    public async Task ReadyStateIsNotCheckedAgain()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.1") };
        var c = new UpdateCoordinator(src, () => false);
        await c.CheckAndDownloadAsync();
        await c.CheckAndDownloadAsync();
        Assert.Equal(1, src.Checks);
    }

    [Fact]
    public async Task FailedCheckCanBeRetried()
    {
        var src = new FakeSource { CheckFails = new IOException("offline") };
        var c = new UpdateCoordinator(src, () => false);
        await c.CheckAndDownloadAsync();
        src.CheckFails = null;
        src.Next = new AvailableUpdate("1.0.1");
        await c.CheckAndDownloadAsync();
        Assert.Equal(UpdateState.Ready, c.State);
        Assert.Null(c.Error);
    }

    [Fact]
    public void IsInstalledPassesThroughFromTheSource()
    {
        var src = new FakeSource { IsInstalled = false };
        var c = new UpdateCoordinator(src, () => false);
        Assert.False(c.IsInstalled);
    }

    [Fact]
    public async Task HasCheckedIsFalseUntilACheckActuallyRuns()
    {
        var src = new FakeSource();
        var c = new UpdateCoordinator(src, () => false);
        Assert.False(c.HasChecked);
        await c.CheckAndDownloadAsync();
        Assert.True(c.HasChecked);
    }

    [Fact]
    public async Task NotInstalledNeverSetsHasChecked()
    {
        var src = new FakeSource { IsInstalled = false };
        var c = new UpdateCoordinator(src, () => false);
        await c.CheckAndDownloadAsync();
        Assert.False(c.HasChecked);
    }

    [Fact]
    public async Task ApplyNowAppliesAndRestartsImmediatelyWhenReady()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.2") };
        var c = new UpdateCoordinator(src, () => false);
        await c.CheckAndDownloadAsync();
        Assert.Equal(ApplyNowResult.Applied, c.ApplyNow());
        Assert.Equal(["1.0.2"], src.AppliedNow);
        Assert.Empty(src.Applied);
    }

    [Fact]
    public void ApplyNowRefusesWhenNoUpdateIsReady()
    {
        var src = new FakeSource();
        var c = new UpdateCoordinator(src, () => false);
        Assert.Equal(ApplyNowResult.NoUpdateReady, c.ApplyNow());
        Assert.Empty(src.AppliedNow);
    }

    [Fact]
    public async Task ApplyNowRefusesWhileAPlayerIsRunning()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.2") };
        var c = new UpdateCoordinator(src, () => true);
        await c.CheckAndDownloadAsync();
        Assert.Equal(ApplyNowResult.PlayerRunning, c.ApplyNow());
        Assert.Empty(src.AppliedNow);
        Assert.Equal(UpdateState.Ready, c.State);
    }

    [Fact]
    public async Task ApplyNowBlockedByAFailedBackup()
    {
        var src = new FakeSource { Next = new AvailableUpdate("1.0.2") };
        var c = new UpdateCoordinator(src, () => false, _ => throw new IOException("disk full"));
        await c.CheckAndDownloadAsync();
        Assert.Equal(ApplyNowResult.BackupFailed, c.ApplyNow());
        Assert.Empty(src.AppliedNow);
        Assert.Equal(UpdateState.Failed, c.State);
        Assert.Contains("disk full", c.Error);
    }
}
