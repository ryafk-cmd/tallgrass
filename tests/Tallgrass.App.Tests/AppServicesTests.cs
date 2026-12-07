using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>V200-13 step 1.1: one <see cref="AppServices"/> per window; the window and the frame-check library builder read the prefs
/// store, log folder, migration result and updater from it instead of building their own or reading statics.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class AppServicesTests : HeadlessTestBase
{
    private static string NewRoot() => Path.Combine(Path.GetTempPath(), "tallgrass-services-" + Guid.NewGuid().ToString("N"), "library");

    [Fact]
    public void ForLibraryDefaultsToTheAppLogFolderAndThePrefsFileInTheLibrary()
    {
        var root = NewRoot();
        var services = AppServices.ForLibrary(root);

        Assert.Equal(root, services.LibraryRoot);
        Assert.Equal(LogPaths.DefaultFolder, services.LogFolder);
        Assert.Equal(Path.Combine(root, AppPrefsStore.FileName), services.Prefs.Store.Path);
        Assert.Same(AppDiagnostics.Log, services.Log);
        Assert.Null(services.Migration);
        Assert.Null(services.Updater);
    }

    [Fact]
    public async Task TheWindowKeepsTheServicesItWasGiven()
    {
        await Session.Dispatch(() =>
        {
            var root = NewRoot();
            Directory.CreateDirectory(root);
            try
            {
                var services = AppServices.ForLibrary(root, logFolder: Path.Combine(root, "logs"));
                var window = new MainWindow(services, new GameLauncher(_ => () => false, debounce: TimeSpan.Zero));
                Assert.Same(services, window.Services);
                window.Close();
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(root)!, recursive: true);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheTestOverloadBuildsServicesFromItsArguments()
    {
        await Session.Dispatch(() =>
        {
            var root = NewRoot();
            Directory.CreateDirectory(root);
            try
            {
                var logs = Path.Combine(root, "logs");
                var migration = new MigrationResult(MigrationOutcome.UpToDate, null, null);
                var window = new MainWindow(root, _ => { }, migration, logs);

                Assert.Equal(root, window.Services.LibraryRoot);
                Assert.Equal(logs, window.Services.LogFolder);
                Assert.Same(migration, window.Services.Migration);
                Assert.Null(window.Services.Updater);
                window.Close();
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(root)!, recursive: true);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public void TheFrameCheckLibraryWritesItsPrefsThroughTheServicesStore()
    {
        var root = NewRoot();
        try
        {
            FrameCheck.BuildLibrary(root, 2, reduceMotion: true);
            var prefs = AppServices.ForLibrary(root).Prefs.Current;
            Assert.Equal(ThemeChoice.Dark, prefs.Theme);
            Assert.True(prefs.ReduceMotion);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(root)!, recursive: true);
        }
    }
}
