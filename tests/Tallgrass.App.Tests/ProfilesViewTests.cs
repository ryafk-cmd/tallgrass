using Avalonia.Controls;
using Avalonia.Headless;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.ProfilesViewSupport;
using static Tallgrass.App.Tests.LibraryCareViewSupport;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V114-7: the Profiles page (Tools) and the Home "Playing as" picker, on a scratch ProfileStore (profiles root plus its own
/// default library). Switching only saves the choice and asks for a restart; nothing changes while a game is open; delete asks once and
/// keeps a verified backup. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class ProfilesViewTests : HeadlessTestBase
{
    [Fact]
    public async Task TheProfilesPageStartsWithTheDefaultProfileInUse()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            var view = NewProfiles(store);

            Assert.Single(view.ProfileLines);
            Assert.Contains("(in use)", view.ProfileLines[0]);
            Assert.Contains("(default)", view.ProfileLines[0]);
            Assert.False(view.CanSwitch);
            Assert.False(view.CanDelete);
            Assert.False(view.RestartRowShown);
            Assert.False(File.Exists(store.FilePath));
            Assert.True(view.Focusables.Count >= 6);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AddRefusesAnEmptyOrRepeatedNameAndCreatesAGoodOne()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            var view = NewProfiles(store);

            view.SetNewName("  ");
            view.AddProfile();
            Assert.Single(view.ProfileLines);
            Assert.NotEqual("", view.StatusText);

            view.SetNewName("Sam");
            view.AddProfile();
            Assert.Equal(2, view.ProfileLines.Count);
            Assert.Contains(view.ProfileLines, l => l.StartsWith("Sam", StringComparison.Ordinal));

            view.SetNewName("sam");
            view.AddProfile();
            Assert.Equal(2, view.ProfileLines.Count);
            Assert.NotEqual("", view.StatusText);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RenameChangesTheNameAndKeepsTheChoice()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            var view = NewProfiles(store);
            view.SetNewName("Sam");
            view.AddProfile();
            var index = view.ProfileLines.ToList().FindIndex(l => l.StartsWith("Sam", StringComparison.Ordinal));

            view.Select(index);
            Assert.True(view.CanRename);
            view.SetRenameTo("Samantha");
            view.RenameChosen();

            Assert.Contains(view.ProfileLines, l => l.StartsWith("Samantha", StringComparison.Ordinal));
            Assert.DoesNotContain(view.ProfileLines, l => l.StartsWith("Sam ", StringComparison.Ordinal));
            Assert.Equal(index, view.ProfileLines.ToList().FindIndex(l => l.StartsWith("Samantha", StringComparison.Ordinal)));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SwitchSavesTheChoiceAndOffersARestartWithoutTouchingTheLibrary()
    {
        await Session.Dispatch(() =>
        {
            var (store, root) = NewProfileStore();
            var marker = Path.Combine(root, "Library", "marker.txt");
            var before = Sha(marker);
            var restarts = 0;
            var view = NewProfiles(store, null, () => restarts++);
            view.SetNewName("Sam");
            view.AddProfile();
            var sam = store.List().First(p => p.Name == "Sam");

            view.Select(view.ProfileLines.ToList().FindIndex(l => l.StartsWith("Sam", StringComparison.Ordinal)));
            Assert.True(view.CanSwitch);
            view.SwitchToChosen();

            Assert.Equal(sam.Id, store.ActiveId);
            Assert.True(view.RestartRowShown);
            Assert.True(view.RestartShown);
            Assert.Contains("estart", view.StatusText);
            Assert.Equal(before, Sha(marker));
            view.PressRestart();
            Assert.Equal(1, restarts);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SwitchIsRefusedWhileAGameIsOpen()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            var running = false;
            var view = NewProfiles(store, () => running);
            view.SetNewName("Sam");
            view.AddProfile();
            var defaultId = store.ActiveId;
            var fileBefore = Sha(store.FilePath);

            running = true;
            view.Select(view.ProfileLines.ToList().FindIndex(l => l.StartsWith("Sam", StringComparison.Ordinal)));
            view.SwitchToChosen();

            Assert.Equal(defaultId, store.ActiveId);
            Assert.Equal(fileBefore, Sha(store.FilePath));
            Assert.Contains("Close your games", view.StatusText);
            Assert.False(view.RestartRowShown);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DeleteIsOffForTheDefaultAndTheActiveProfileAndAsksOnceForTheRest()
    {
        await Session.Dispatch(async () =>
        {
            var (store, root) = NewProfileStore();
            var view = NewProfiles(store);
            view.SetNewName("Sam");
            view.AddProfile();
            var sam = store.List().First(p => p.Name == "Sam");

            view.Select(view.ProfileLines.ToList().FindIndex(l => l.Contains("(default)")));
            Assert.False(view.CanDelete);

            view.Select(view.ProfileLines.ToList().FindIndex(l => l.StartsWith("Sam", StringComparison.Ordinal)));
            Assert.True(view.CanDelete);
            view.AskDeleteNow();
            Assert.True(view.DeleteConfirming);
            Assert.Contains("Sam", view.DeleteConfirmText);
            Assert.Contains(store.DeleteBackupTarget(sam.Id), view.DeleteConfirmText);
            Assert.False(view.CanDelete);

            view.CancelDeleteNow();
            Assert.False(view.DeleteConfirming);
            Assert.Equal(2, view.ProfileLines.Count);

            Directory.CreateDirectory(sam.LibraryRoot);
            File.WriteAllText(Path.Combine(sam.LibraryRoot, "notes.txt"), "Sam's files");
            view.AskDeleteNow();
            await view.ConfirmDelete();

            Assert.Single(view.ProfileLines);
            Assert.True(Directory.Exists(store.DeleteBackupTarget(sam.Id)));
            Assert.False(Directory.Exists(sam.LibraryRoot));

            // the active profile cannot be deleted either
            view.SetNewName("Alex");
            view.AddProfile();
            view.Select(view.ProfileLines.ToList().FindIndex(l => l.StartsWith("Alex", StringComparison.Ordinal)));
            Assert.True(view.CanDelete);
            view.SwitchToChosen();
            Assert.Contains("(in use)", view.ProfileLines.First(l => l.StartsWith("Alex", StringComparison.Ordinal)));
            Assert.False(view.CanDelete);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DeleteIsOffForTheProfileTheAppIsRunningOnAfterASwitchAway()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            store.Create("Sam");
            var runningRoot = store.RootOf("sam"); // the app started on Sam; the person then switched back to Default
            var view = new ProfilesView(store, () => false, null, _ => { }, runningRoot);

            var line = view.ProfileLines.First(l => l.StartsWith("Sam", StringComparison.Ordinal));
            Assert.Contains("(running now)", line);
            view.Select(view.ProfileLines.ToList().IndexOf(line));
            Assert.False(view.CanDelete);
            view.AskDeleteNow();
            Assert.False(view.DeleteConfirming);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheProfilesPageIsReachableFromSettingsAndClearedOnLeaving()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { }) { ProfileStoreOverride = store };
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("library");
            var button = window.FindControl<Button>("SettingsProfilesButton")!;
            Assert.True(button.IsEffectivelyVisible);
            Assert.True(button.Focusable);
            Assert.Null(window.ProfilesPage);

            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.Profiles, window.CurrentPage);
            Assert.NotNull(window.ProfilesPage);
            Assert.Equal(AppPage.Settings, ShellNavigator.HubOf(AppPage.Profiles)); // V200-14 step 2.6: a Settings sub-page
            Assert.Equal("Back to Settings", window.FindControl<Button>("BackButton")!.Content);

            window.GoTo(AppPage.Settings);
            Assert.Null(window.ProfilesPage);
            window.Close();
        }, CancellationToken.None);
    }

    /// <summary>LF2-10 pack picture: the Profiles page with two profiles at 1100, Dark and Light, saved under test-results/visual (git-ignored).</summary>
    [Fact]
    public async Task TheProfilesPageIsDrawnWithTwoProfilesAt1100InBothLooks()
    {
        var outDir = QaOutDir();
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            Assert.True(store.Create("Sam").Ok);
            var (library, _, _) = Scratch();
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Classic, "1.7.0") with { Theme = theme });
                var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 800, ProfileStoreOverride = store };
                window.FreezeClockForTest("9:41 AM");
                window.Show();
                window.GoTo(AppPage.Profiles);
                Assert.NotNull(window.ProfilesPage);
                SaveQaFrame(window, Path.Combine(outDir, $"profiles-1100-{theme.ToString().ToLowerInvariant()}.png"));
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public void RestartWaitsForTheRealExitOfThisProcessInsteadOfAFixedDelay()
    {
        var args = MainWindow.RestartArguments(4242, @"C:\Apps\Tall'grass\Tallgrass.exe");
        Assert.Contains("Wait-Process -Id 4242", args);
        Assert.DoesNotContain("ping", args);
        Assert.Contains("Start-Process -FilePath 'C:\\Apps\\Tall''grass\\Tallgrass.exe'", args);
    }

    [Fact]
    public async Task HomeShowsNoPickerWithOneProfileAndSwitchesFromItWithTwo()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            var (library, _, _) = Scratch();
            var restarts = 0;
            var window = new MainWindow(library, _ => { }) { ProfileStoreOverride = store, RestartOverride = () => restarts++ };
            window.Show();
            window.RebuildHomeCardsForTest();
            Assert.Null(window.HomeProfilePicker);

            var sam = store.Create("Sam").Profile!;
            window.RebuildHomeCardsForTest();
            var picker = window.HomeProfilePicker;
            Assert.NotNull(picker);
            Assert.Equal(2, picker!.ItemCount);
            Assert.Equal(0, picker.SelectedIndex);

            picker.SelectedIndex = 1;
            Assert.Equal(sam.Id, store.ActiveId);

            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HomePickerRefusesWhileAGameIsOpen()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            store.Create("Sam");
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { }) { ProfileStoreOverride = store };
            window._gameRunningOverride = () => true;
            window.Show();
            window.RebuildHomeCardsForTest();
            var defaultId = store.ActiveId;

            window.HomeProfilePicker!.SelectedIndex = 1;

            Assert.Equal(defaultId, store.ActiveId);
            Assert.Equal(0, window.HomeProfilePicker!.SelectedIndex);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task DeleteRunsOffTheUiThreadWithABusyLineAndHoldsTheLibraryBusyUntilDone()
    {
        await Session.Dispatch(async () =>
        {
            var (store, _) = NewProfileStore();
            var busy = new List<bool>();
            var view = new ProfilesView(store, () => false, null, _ => { }, null, busy.Add);
            view.SetNewName("Sam");
            view.AddProfile();
            var sam = store.List().First(p => p.Name == "Sam");
            Directory.CreateDirectory(sam.LibraryRoot);
            File.WriteAllText(Path.Combine(sam.LibraryRoot, "notes.txt"), "Sam's files");
            view.Select(view.ProfileLines.ToList().FindIndex(l => l.StartsWith("Sam", StringComparison.Ordinal)));
            view.AskDeleteNow();

            var running = view.ConfirmDelete(); // runs up to its first await: the work itself is on a pool thread

            Assert.False(running.IsCompleted);
            Assert.Equal([true], busy);
            Assert.Contains("Deleting \"Sam\"", view.StatusText);
            Assert.False(view.CanSwitch);
            Assert.False(view.CanDelete);
            Assert.False(view.CanRename);
            view.SetNewName("Alex");
            view.AddProfile(); // refused while busy
            Assert.Equal(2, view.ProfileLines.Count);

            await running;

            Assert.Equal([true, false], busy);
            Assert.Single(view.ProfileLines);
            Assert.Contains("Deleted \"Sam\"", view.StatusText);
            Assert.True(Directory.Exists(store.DeleteBackupTarget(sam.Id)));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ADamagedProfilesFileIsSetAsideAndHomeSaysSoOnceAndKeepsSayingIt()
    {
        await Session.Dispatch(() =>
        {
            var (store, root) = NewProfileStore();
            File.WriteAllText(store.FilePath, "{ this is not json");
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { }) { ProfileStoreOverride = store };
            window.Show();

            window.RebuildHomeCardsForTest();
            Assert.Contains(window.HomeCardTexts, t => t.Contains("profiles list was damaged", StringComparison.Ordinal));
            Assert.True(File.Exists(store.FilePath + ".corrupt"));

            // the damaged file is gone now, but the note stays for this run
            window.RebuildHomeCardsForTest();
            Assert.Contains(window.HomeCardTexts, t => t.Contains("profiles list was damaged", StringComparison.Ordinal));
            Assert.Null(window.HomeProfilePicker);

            // an undamaged store shows no such line
            var (clean, _) = NewProfileStore();
            window.ProfileStoreOverride = clean;
            window.RebuildHomeCardsForTest();
            Assert.DoesNotContain(window.HomeCardTexts, t => t.Contains("damaged", StringComparison.Ordinal));
            window.Close();
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of ProfilesViewTests that other test classes also use (imported with using static).</summary>
internal static class ProfilesViewSupport
{
    internal static (ProfileStore Store, string Root) NewProfileStore()
    {
        var root = Directory.CreateTempSubdirectory("tg-profiles-").FullName;
        var library = Path.Combine(root, "Library");
        Directory.CreateDirectory(library);
        File.WriteAllText(Path.Combine(library, "marker.txt"), "default library");
        return (new ProfileStore(root, library), root);
    }

    internal static ProfilesView NewProfiles(ProfileStore store, Func<bool>? running = null, Action? restart = null) =>
        new(store, running ?? (() => false), restart, _ => { });
}
