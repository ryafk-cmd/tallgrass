using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.CoverCardViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: the update check and restart UI (split out of MainWindowTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class UpdateCheckTests : HeadlessTestBase
{
    // Task V1-14: a fake IUpdateSource so the update banner and buttons can be driven without Velopack or a real feed.
    private sealed class FakeUpdateSource : IUpdateSource
    {
        public bool IsInstalled { get; set; } = true;
        public AvailableUpdate? Next { get; set; }
        public bool AppliedAfterExit { get; private set; }
        public bool AppliedNow { get; private set; }

        public Task<AvailableUpdate?> CheckAsync(CancellationToken cancel) => Task.FromResult(Next);
        public Task DownloadAsync(AvailableUpdate update, CancellationToken cancel) => Task.CompletedTask;
        public void ApplyAfterExit(AvailableUpdate update) => AppliedAfterExit = true;
        public void ApplyAndRestartNow(AvailableUpdate update) => AppliedNow = true;
    }

    [Fact]
    public async Task WithNoUpdaterTheUpdateUiStaysHidden()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            try
            {
                Assert.Equal("", window.UpdateStatusMessage);
                Assert.False(window.RestartUpdateVisible);

                await window.CheckForUpdatesAsync();
                Assert.Contains("not available", window.StatusMessage);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CheckForUpdatesWithNothingNewShowsUpToDate()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var updater = new UpdateCoordinator(new FakeUpdateSource(), () => false);
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: null, updater: updater);
            window.Show();
            try
            {
                Assert.Equal("", window.UpdateStatusMessage);

                await window.CheckForUpdatesAsync();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs(); // V122-8: the banner refresh is posted to the UI thread (OnUpdaterChanged)

                Assert.Contains("Up to date", window.UpdateStatusMessage);
                Assert.False(window.RestartUpdateVisible);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CheckForUpdatesFindsOneAndOffersRestart()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var source = new FakeUpdateSource { Next = new AvailableUpdate("9.9.9") };
            var updater = new UpdateCoordinator(source, () => false);
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: null, updater: updater);
            window.Show();
            try
            {
                await window.CheckForUpdatesAsync();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs(); // V122-8: the banner refresh is posted to the UI thread (OnUpdaterChanged)

                Assert.Contains("9.9.9", window.UpdateStatusMessage);
                Assert.Contains("Restart to update", window.UpdateStatusMessage);
                Assert.True(window.RestartUpdateVisible);

                var result = window.RestartToUpdate();
                Assert.Equal(ApplyNowResult.Applied, result);
                Assert.True(source.AppliedNow);
                Assert.False(source.AppliedAfterExit);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RestartRefusedWhileAGameIsRunning()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var source = new FakeUpdateSource { Next = new AvailableUpdate("9.9.9") };
            var playerRunning = true;
            var updater = new UpdateCoordinator(source, () => playerRunning);
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: null, updater: updater);
            window.Show();
            try
            {
                await window.CheckForUpdatesAsync();

                var result = window.RestartToUpdate();

                Assert.Equal(ApplyNowResult.PlayerRunning, result);
                Assert.False(source.AppliedNow);
                Assert.Contains("running", window.StatusMessage);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DevCheckoutSaysUpdatesNeedTheInstalledApp()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var updater = new UpdateCoordinator(new FakeUpdateSource { IsInstalled = false }, () => false);
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: null, updater: updater);
            window.Show();
            try
            {
                await window.CheckForUpdatesAsync();

                Assert.Contains("Updates work in the installed app", window.UpdateStatusMessage);
                Assert.False(updater.HasChecked);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}
