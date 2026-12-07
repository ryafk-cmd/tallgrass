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

/// <summary>V200-7: a newer or damaged library file and the migration notice (split out of MainWindowTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class LibraryRecoveryTests : HeadlessTestBase
{
    [Fact]
    public async Task LibraryFromANewerVersionShowsAFriendlyMessageInsteadOfCrashing()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-newer-").FullName;
            File.WriteAllText(Path.Combine(dir, "library.json"), "{ \"schemaVersion\": 99, \"data\": [] }");
            var window = new MainWindow(dir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                Assert.Empty(window.Shelves);
                var status = window.FindControl<TextBlock>("StatusText")!;
                Assert.True(status.IsVisible);
                Assert.Contains("newer version of Tallgrass", status.Text);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task MigrationResultAndDiagnosticsTextAreShownAndCopyable()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var logs = Path.Combine(libraryDir, "logs");
            var log = new DiagnosticsLog(logs, "app");
            log.Info("hello from the test");
            CrashReporter.Write(logs, "app", new InvalidOperationException("forced"), "1.0.0-test");

            var migration = new MigrationResult(MigrationOutcome.Migrated, "backups", null);
            var window = new MainWindow(libraryDir, _ => { }, migration, logs);
            window.Show();
            try
            {
                var status = window.FindControl<TextBlock>("StatusText")!;
                Assert.Contains("upgraded", status.Text);

                var text = window.BuildDiagnostics();
                Assert.Contains("App version:", text);
                Assert.Contains("Library migration: Migrated", text);
                Assert.Contains("OS: ", text);
                Assert.Contains("InvalidOperationException: forced", text);
                Assert.Contains("hello from the test", text);
                Assert.NotNull(window.FindControl<Button>("CopyDiagnosticsButton"));
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DamagedLibraryFileOpensEmptyKeepsTheBadFileAndOffersTheBackup()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            LibraryBackup.Create(libraryDir, "1.0.0");
            var manifest = Path.Combine(libraryDir, "library.json");
            File.WriteAllBytes(manifest, []);

            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(libraryDir, "logs"));
            window.Show();
            try
            {
                Assert.Empty(window.Shelves);
                Assert.Contains("damaged", window.StatusMessage);
                Assert.Contains("library.json.corrupt", window.StatusMessage);
                Assert.True(File.Exists(manifest + ".corrupt"));
                Assert.True(window.RestoreOffered);

                window.RestoreLastBackup();

                Assert.Single(window.Shelves);
                Assert.False(window.RestoreOffered);
                Assert.Contains("Restored", window.StatusMessage);
                Assert.Single(window.CoverGrid!.CardViews);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DamagedLibraryFileWithNoBackupStartsEmptyAndDoesNotOfferRestore()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-corrupt-").FullName;
            File.WriteAllText(Path.Combine(dir, "library.json"), "{ nope");

            var window = new MainWindow(dir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                Assert.Empty(window.Shelves);
                Assert.False(window.RestoreOffered);
                Assert.Contains("No backup was found", window.StatusMessage);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }
}
