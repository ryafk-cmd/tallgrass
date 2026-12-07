using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-2: the UI-thread crash net. A throw inside a click handler (through <c>CrashNet.SafeAsync</c>) or on the
/// dispatcher (through the <c>UnhandledException</c> hook) writes a crash file, shows "Something went wrong. Your save is safe."
/// and leaves the main window open. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class CrashNetTests : HeadlessTestBase
{
    /// <summary>An update source that throws when asked whether this is an installed copy, once armed: the Check for updates click
    /// handler (OnCheckUpdatesClick, one of the async void handlers) reaches it before its first await.</summary>
    private sealed class ExplodingUpdateSource : IUpdateSource
    {
        public bool Armed { get; set; }
        public bool IsInstalled => Armed ? throw new InvalidOperationException("boom-click") : true;
        public Task<AvailableUpdate?> CheckAsync(CancellationToken cancel) => Task.FromResult<AvailableUpdate?>(null);
        public Task DownloadAsync(AvailableUpdate update, CancellationToken cancel) => Task.CompletedTask;
        public void ApplyAfterExit(AvailableUpdate update) { }
        public void ApplyAndRestartNow(AvailableUpdate update) { }
    }

    private static string NewCrashFolder() => Path.Combine(Path.GetTempPath(), "tallgrass-crashnet-" + Guid.NewGuid().ToString("N"));

    private static string NoticeMessage(Window notice) =>
        notice.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "CrashNoticeMessage").Text!;

    [Fact]
    public async Task AClickHandlerThatThrowsLeavesTheWindowOpenAndWritesACrashFile()
    {
        await Session.Dispatch(() =>
        {
            var folder = NewCrashFolder();
            CrashNet.Folder = folder;
            var source = new ExplodingUpdateSource();
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { }, updater: new UpdateCoordinator(source, () => false));
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            try
            {
                source.Armed = true;
                window.FindControl<Button>("CheckUpdatesButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); // throws inside OnCheckUpdatesClick
                Dispatcher.UIThread.RunJobs();

                Assert.False(closed);
                Assert.True(window.IsVisible);
                var crash = Assert.Single(Directory.EnumerateFiles(folder, "crash-*.txt"));
                Assert.Contains("boom-click", File.ReadAllText(crash), StringComparison.Ordinal);
                var notice = Assert.IsType<CrashNoticeWindow>(CrashNet.Notice);
                Assert.Equal(CrashNet.Message, NoticeMessage(notice));
                // The player reads "Something went wrong" (heading), then "Your save is safe." and the crash file on its own line.
                var lines = notice.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Assert.Contains(CrashNoticeWindow.HeadingText, lines);
                Assert.StartsWith("Your save is safe.", CrashNet.Message, StringComparison.Ordinal);
                Assert.Equal(crash, notice.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "CrashNoticeFile").Text);
                notice.Close();
                Assert.Null(CrashNet.Notice);
            }
            finally
            {
                source.Armed = false;
                CrashNet.Notice?.Close();
                window.Close();
                CrashNet.Folder = LogPaths.DefaultFolder;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnExceptionOnTheUiThreadIsCaughtByTheDispatcherHookAndTheWindowSurvives()
    {
        await Session.Dispatch(() =>
        {
            var folder = NewCrashFolder();
            CrashNet.Folder = folder;
            CrashNet.Install();
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            try
            {
                Dispatcher.UIThread.Post(() => throw new InvalidOperationException("boom-dispatcher"));
                Dispatcher.UIThread.RunJobs();

                Assert.True(window.IsVisible);
                var crash = Assert.Single(Directory.EnumerateFiles(folder, "crash-*.txt"));
                Assert.Contains("boom-dispatcher", File.ReadAllText(crash), StringComparison.Ordinal);
                Assert.Equal(CrashNet.Message, NoticeMessage(CrashNet.Notice!));

                // A second error while the notice is open writes a file but does not stack a second window.
                var first = CrashNet.Notice;
                Dispatcher.UIThread.Post(() => throw new InvalidOperationException("boom-again"));
                Dispatcher.UIThread.RunJobs();
                Assert.Same(first, CrashNet.Notice);
            }
            finally
            {
                CrashNet.Uninstall();
                CrashNet.Notice?.Close();
                window.Close();
                CrashNet.Folder = LogPaths.DefaultFolder;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheRealWindowTestThrowIsOffWithoutTheFlagAndShowsTheNoticeWithIt()
    {
        await Session.Dispatch(() =>
        {
            var folder = NewCrashFolder();
            CrashNet.Folder = folder;
            CrashNet.Install();
            var plain = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            Assert.False(CrashNet.ArmTestThrow(plain, null, TimeSpan.Zero));
            Assert.False(CrashNet.ArmTestThrow(plain, "0", TimeSpan.Zero));
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            try
            {
                Assert.True(CrashNet.ArmTestThrow(window, "1", TimeSpan.Zero));
                window.Show();
                Dispatcher.UIThread.RunJobs();

                Assert.True(window.IsVisible);
                var crash = Assert.Single(Directory.EnumerateFiles(folder, "crash-*.txt"));
                Assert.Contains(CrashNet.TestThrowText, File.ReadAllText(crash), StringComparison.Ordinal);
                Assert.IsType<CrashNoticeWindow>(CrashNet.Notice);
            }
            finally
            {
                CrashNet.Uninstall();
                CrashNet.Notice?.Close();
                window.Close();
                plain.Close();
                CrashNet.Folder = LogPaths.DefaultFolder;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AThrowingSafeTickWritesACrashFileAndOpensOneNoticeWithoutEscaping()
    {
        await Session.Dispatch(() =>
        {
            var folder = NewCrashFolder();
            CrashNet.Folder = folder;
            try
            {
                CrashNet.Safe(() => throw new InvalidOperationException("boom-timer"));
                var first = Assert.IsType<CrashNoticeWindow>(CrashNet.Notice);
                Assert.Equal(CrashNet.Message, NoticeMessage(first));

                // A second throwing tick returns the fallback without escaping or stacking a second notice window.
                var result = CrashNet.Safe(() => throw new InvalidOperationException("boom-timer-again"), fallback: false);
                Assert.False(result);
                Assert.Same(first, CrashNet.Notice);

                var files = Directory.EnumerateFiles(folder, "crash-*.txt").ToList();
                Assert.NotEmpty(files);
                Assert.Contains(files, f => File.ReadAllText(f).Contains("boom-timer", StringComparison.Ordinal));
            }
            finally
            {
                CrashNet.Notice?.Close();
                CrashNet.Folder = LogPaths.DefaultFolder;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ReportFromABackgroundThreadWritesACrashFileAndMarshalsTheNoticeToTheUiThread()
    {
        await Session.Dispatch(async () =>
        {
            var folder = NewCrashFolder();
            CrashNet.Folder = folder;
            try
            {
                var uiThreadId = Environment.CurrentManagedThreadId;
                var bgThreadId = 0;
                var bgHasAccess = true;
                await Task.Run(() =>
                {
                    bgThreadId = Environment.CurrentManagedThreadId;
                    bgHasAccess = Dispatcher.UIThread.CheckAccess();
                    CrashNet.Report(new InvalidOperationException("boom-background"));
                });

                Assert.NotEqual(uiThreadId, bgThreadId);
                Assert.False(bgHasAccess);

                Dispatcher.UIThread.RunJobs();
                var crash = Assert.Single(Directory.EnumerateFiles(folder, "crash-*.txt"));
                Assert.Contains("boom-background", File.ReadAllText(crash), StringComparison.Ordinal);
                var notice = Assert.IsType<CrashNoticeWindow>(CrashNet.Notice);
                Assert.Equal(CrashNet.Message, NoticeMessage(notice));
            }
            finally
            {
                CrashNet.Notice?.Close();
                CrashNet.Folder = LogPaths.DefaultFolder;
            }

            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public void TheAppInstallsTheNetAndNoClickHandlerIsAnUnguardedAsyncVoid()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln"))) dir = dir.Parent;
        var src = Path.Combine(dir!.FullName, "src", "Tallgrass.App");

        Assert.Contains("CrashNet.Install()", File.ReadAllText(Path.Combine(src, "App.axaml.cs")), StringComparison.Ordinal);
        var declaration = new System.Text.RegularExpressions.Regex(@"\basync\s+void\s+\w+\s*\(");
        var offenders = Directory.EnumerateFiles(src, "MainWindow*.cs").Where(f => declaration.IsMatch(File.ReadAllText(f))).ToList();
        Assert.Empty(offenders);

        var rawAsyncHandler = new System.Text.RegularExpressions.Regex(@"\+=\s*async\s*\(");
        var rawOffenders = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => rawAsyncHandler.IsMatch(File.ReadAllText(f)))
            .ToList();
        Assert.Empty(rawOffenders);
    }
}
