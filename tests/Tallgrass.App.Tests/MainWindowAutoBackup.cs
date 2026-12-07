using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V135-1: the automatic local library backup row in Settings > Library. V200-24: on by default (every 3 days); the choices
/// are saved; a folder that is refused (inside the library, or a cloud-sync folder) is never saved; Library care shows the last backup line.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowAutoBackupTests : HeadlessTestBase
{
    /// <summary>V200-24 (A5): on by default, every 3 days, for every player (the test host's Off switch is lifted for this test): the start-up
    /// run makes the first backup, Settings shows "Every 3 days" and the last-backup line, Library care shows the line.</summary>
    [Fact]
    public async Task AutoBackupIsOnEveryThreeDaysByDefaultForEveryPlayer()
    {
        await Session.Dispatch(() =>
        {
            MainWindow.AutoBackupDefaultOn = true;
            try
            {
                var library = QaSampleLibrary(ThemeChoice.Dark);
                var store = new AppPrefsStore(library);
                store.Choose(PlayStyle.Classic, "");
                Assert.Equal((3, 3, false), (store.Read().AutoBackupDays, store.Read().AutoBackupKeep, store.Read().AutoBackupChosen));
                var classic = new MainWindow(library, _ => { });
                classic.Show();
                WaitForStartUpBackup(classic);
                classic.GoTo(AppPage.Settings);
                classic.OpenSettingsSectionForTest("library");
                // V200-6: auto-backup is always on offer, so Classic gets the row like everyone else and no "Classic keeps this off" hint.
                Assert.Contains("auto-backup", classic.VisibleSettingIds);
                Assert.True(classic.FindControl<ComboBox>("AutoBackupDaysCombo")!.IsEnabled);
                Assert.Equal("Every 3 days", classic.FindControl<ComboBox>("AutoBackupDaysCombo")!.SelectedItem);
                Assert.StartsWith("Last automatic backup:", classic.FindControl<TextBlock>("AutoBackupStatusText")!.Text);
                Assert.Single(WholeLibraryBackup.List(ScheduledBackup.FolderFor(store.Read(), library)));
                classic.Close();

                store.Choose(PlayStyle.Comfortable, "");
                var comfort = new MainWindow(library, _ => { });
                comfort.Show();
                WaitForStartUpBackup(comfort);
                comfort.GoTo(AppPage.Settings);
                comfort.OpenSettingsSectionForTest("library");
                Assert.Contains("auto-backup", comfort.VisibleSettingIds);
                Assert.Equal(2, comfort.FindControl<ComboBox>("AutoBackupDaysCombo")!.SelectedIndex);
                Assert.Equal(["Off", "Every day", "Every 3 days", "Every week"], comfort.FindControl<ComboBox>("AutoBackupDaysCombo")!.Items.Cast<string>().ToList());
                comfort.GoTo(AppPage.LibraryCare);
                Assert.StartsWith("Last automatic backup:", comfort.AutoBackupCareLineForTest);
                comfort.Close();
                Assert.Single(WholeLibraryBackup.List(ScheduledBackup.FolderFor(store.Read(), library))); // not due again the same day
            }
            finally
            {
                MainWindow.AutoBackupDefaultOn = false;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>The start-up backup runs off the UI thread; wait for it (it needs no UI thread to finish), then run its posted refresh.</summary>
    private static void WaitForStartUpBackup(MainWindow window)
    {
        var until = DateTime.UtcNow.AddSeconds(60);
        while (window.AutoBackupRunningForTest && DateTime.UtcNow < until)
        {
            Thread.Sleep(20);
        }

        Assert.False(window.AutoBackupRunningForTest);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task AutoBackupChoicesAreSavedAndARefusedFolderIsNot()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            store.Choose(PlayStyle.Comfortable, "");
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("library");

            window.FindControl<ComboBox>("AutoBackupDaysCombo")!.SelectedIndex = 1;
            window.FindControl<ComboBox>("AutoBackupKeepCombo")!.SelectedIndex = 2;
            var saved = store.Read();
            Assert.Equal(1, saved.AutoBackupDays);
            Assert.Equal(5, saved.AutoBackupKeep);
            Assert.Equal("Folder: the \"Automatic backups\" folder next to your library.", window.FindControl<TextBlock>("AutoBackupFolderText")!.Text);
            Assert.Equal("No automatic backup yet.", window.FindControl<TextBlock>("AutoBackupStatusText")!.Text);
            Assert.False(window.FindControl<Button>("AutoBackupDefaultButton")!.IsEnabled);

            // A folder inside the library is refused with the reason and not saved.
            window.WholeBackupFolderPicker = () => Task.FromResult<string?>(Path.Combine(library, "inside"));
            window.FindControl<Button>("AutoBackupChooseButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("outside the Tallgrass library", window.FindControl<TextBlock>("AutoBackupStatusText")!.Text);
            Assert.Equal("", store.Read().AutoBackupFolder);

            // A cloud-sync folder is refused too.
            var cloud = Path.Combine(Path.GetTempPath(), "tallgrass-qa-cloud", "OneDrive", "backups");
            window.WholeBackupFolderPicker = () => Task.FromResult<string?>(cloud);
            window.FindControl<Button>("AutoBackupChooseButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("cloud-sync", window.FindControl<TextBlock>("AutoBackupStatusText")!.Text);
            Assert.Equal("", store.Read().AutoBackupFolder);

            // A good folder is saved, and "Use default folder" goes back.
            var good = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-qa-bk-").FullName, "mine");
            window.WholeBackupFolderPicker = () => Task.FromResult<string?>(good);
            window.FindControl<Button>("AutoBackupChooseButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(good, store.Read().AutoBackupFolder);
            Assert.Equal("Folder: " + good, window.FindControl<TextBlock>("AutoBackupFolderText")!.Text);
            Assert.True(window.FindControl<Button>("AutoBackupDefaultButton")!.IsEnabled);
            window.FindControl<Button>("AutoBackupDefaultButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("", store.Read().AutoBackupFolder);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Review follow-up 4: a library in a cloud-sync folder (so the default backup folder is refused) shows the "Automatic backup:"
    /// refusal once, not at every start; Settings > Library keeps saying it. The refusal itself is unchanged (backups stay local).</summary>
    [Fact]
    public async Task ACloudSyncLibraryShowsTheBackupRefusalOnceAndSettingsKeepsIt()
    {
        await Session.Dispatch(() =>
        {
            var library = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-qa-").FullName, "Dropbox", "library");
            Directory.CreateDirectory(library);
            var store = new AppPrefsStore(library);
            store.Choose(PlayStyle.Comfortable, "");
            store.SetAutoBackupDays(3);

            var first = new MainWindow(library, _ => { });
            first.Show();
            WaitForStartUpBackup(first);
            Assert.StartsWith("Automatic backup:", first.FindControl<TextBlock>("StatusText")!.Text);
            Assert.Contains("cloud-sync", first.FindControl<TextBlock>("StatusText")!.Text);
            first.Close();

            var again = new MainWindow(library, _ => { });
            again.Show();
            WaitForStartUpBackup(again);
            Assert.DoesNotContain("Automatic backup:", again.FindControl<TextBlock>("StatusText")!.Text ?? "", StringComparison.Ordinal);
            again.GoTo(AppPage.Settings);
            again.OpenSettingsSectionForTest("library");
            var line = again.FindControl<TextBlock>("AutoBackupStatusText")!;
            Assert.True(line.IsVisible);
            Assert.StartsWith("Automatic backup:", line.Text);
            Assert.Contains("cloud-sync", line.Text);
            again.Close();
            Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(library)!, "*backup*"));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClosingTheWindowMakesTheDueBackupAndLibraryCareShowsTheLine()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var folder = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-qa-bk-").FullName, "auto");
            var store = new AppPrefsStore(library);
            store.Choose(PlayStyle.Comfortable, "");
            store.SetAutoBackupFolder(folder);
            var window = new MainWindow(library, _ => { });
            window.Show();
            store.SetAutoBackupDays(1); // switched on while the app is open: the start-up run saw it off
            window.AutoBackupNow = () => new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);
            Assert.Null(ScheduledBackup.LastBackup(folder));
            window.Close();
            Assert.NotNull(ScheduledBackup.LastBackup(folder));

            // Next launch, same day: nothing more is due; the Library care page shows the line.
            var again = new MainWindow(library, _ => { });
            again.Show();
            again.GoTo(AppPage.LibraryCare);
            Assert.StartsWith("Last automatic backup:", again.AutoBackupCareLineForTest);
            again.Close();
            Assert.Single(WholeLibraryBackup.List(folder));
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
