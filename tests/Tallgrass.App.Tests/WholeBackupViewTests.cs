using System.Security.Cryptography;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V114-4: the "Back up everything" section of the Library care page on a scratch library and a separate scratch target.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class WholeBackupViewTests : HeadlessTestBase
{
    private static WholeBackupView NewBackupView(string library, string folder, Func<bool>? running = null) =>
        new(library, () => Task.FromResult<string?>(folder), running);

    private static string NewBackupTarget() => Directory.CreateTempSubdirectory("tallgrass-whole-target-").FullName;

    private static Dictionary<string, string> LibraryHashes(string library) =>
        Directory.EnumerateFiles(library, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(library, f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));

    [Fact]
    public async Task NothingRunsBeforeAButtonAndTheLibraryIsUntouched()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var before = LibraryHashes(library);
            var target = NewBackupTarget();

            var view = NewBackupView(library, target);

            Assert.False(view.CanBackUp);
            Assert.StartsWith("About ", view.SizeText, StringComparison.Ordinal);
            Assert.Contains("Choose a folder", view.BackupsEmptyText, StringComparison.Ordinal);
            Assert.False(view.CanRestore);
            Assert.False(view.IsBusy);
            Assert.Equal(before, LibraryHashes(library));
            Assert.Empty(Directory.EnumerateFileSystemEntries(target));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFolderInsideTheLibraryOrInACloudSyncFolderIsRefused()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var inside = NewBackupView(library, Path.Combine(library, "backup-here"));
            await inside.ChooseFolderAsync();
            Assert.False(inside.CanBackUp);
            Assert.NotEqual("", inside.StatusText);
            Assert.StartsWith("Not usable", inside.FolderText, StringComparison.Ordinal);

            var cloud = Path.Combine(NewBackupTarget(), "OneDrive", "Tallgrass");
            var view = NewBackupView(library, cloud);
            await view.ChooseFolderAsync();
            Assert.False(view.CanBackUp);
            Assert.Contains("cloud", view.StatusText, StringComparison.OrdinalIgnoreCase);
            Assert.False(Directory.Exists(cloud));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheBackupListAndRestoreStayHiddenUntilTheFolderHoldsABackup()
    {
        // V167-3 D2: no empty bordered list or greyed Restore button before there is anything to restore.
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var view = NewBackupView(library, NewBackupTarget());
            Assert.False(view.BackupListShown);

            await view.ChooseFolderAsync();
            Assert.False(view.BackupListShown);
            Assert.Contains("No Tallgrass backups", view.BackupsEmptyText, StringComparison.Ordinal);

            await view.BackUpAsync();
            Assert.True(view.BackupListShown);
            Assert.Equal("", view.BackupsEmptyText);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BackUpCopiesTheLibraryListsItAndVerifies()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            var before = LibraryHashes(library);
            var target = NewBackupTarget();
            var view = NewBackupView(library, target);

            await view.ChooseFolderAsync();
            Assert.True(view.CanBackUp);
            Assert.Equal(target, view.FolderText);
            Assert.Contains("No Tallgrass backups", view.BackupsEmptyText, StringComparison.Ordinal);

            await view.BackUpAsync();

            Assert.StartsWith("Backed up", view.StatusText, StringComparison.Ordinal);
            Assert.False(view.IsBusy);
            Assert.Single(view.BackupLines);
            Assert.Contains("no game files", view.BackupLines[0], StringComparison.Ordinal);
            var info = Assert.Single(WholeLibraryBackup.List(target));
            Assert.True(info.Complete);
            Assert.False(info.RomsIncluded);
            Assert.True(WholeLibraryBackup.Verify(info.Folder).Ok);
            Assert.Equal(before, LibraryHashes(library));
            Assert.DoesNotContain(Directory.EnumerateFiles(info.Folder, "*", SearchOption.AllDirectories), f => f.EndsWith(Path.GetFileName(red), StringComparison.Ordinal));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task IncludingGameFilesRaisesTheSizeAndPutsTheRomsIn()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            var target = NewBackupTarget();
            var view = NewBackupView(library, target);
            var without = view.SizeText;
            Assert.Contains("game files left out", without, StringComparison.Ordinal);

            view.IncludeGameFiles = true;

            Assert.NotEqual(without, view.SizeText);
            Assert.DoesNotContain("left out", view.SizeText, StringComparison.Ordinal);
            await view.ChooseFolderAsync();
            await view.BackUpAsync();

            var info = Assert.Single(WholeLibraryBackup.List(target));
            Assert.True(info.RomsIncluded);
            Assert.Contains("with game files", view.BackupLines[0], StringComparison.Ordinal);
            Assert.Contains(Directory.EnumerateFiles(info.Folder, "*", SearchOption.AllDirectories), f => f.EndsWith(Path.GetFileName(red), StringComparison.Ordinal));
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RestoreAsksFirstCancelChangesNothingAndConfirmPutsTheOldBytesBack()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            var save = LibrarySavePaths.BatterySavePath(red);
            var original = File.ReadAllBytes(save);
            var target = NewBackupTarget();
            var view = NewBackupView(library, target);
            await view.ChooseFolderAsync();
            await view.BackUpAsync();

            File.WriteAllBytes(save, [.. original.Select(x => (byte)(x ^ 0x5A))]);
            var changed = File.ReadAllBytes(save);
            Assert.False(view.CanRestore);
            view.SelectBackup(0);
            Assert.True(view.CanRestore);

            view.AskRestoreNow();
            Assert.True(view.RestoreConfirming);
            Assert.NotEqual("", view.RestoreConfirmText);
            Assert.False(view.CanRestore);

            view.CancelRestoreNow();
            Assert.False(view.RestoreConfirming);
            Assert.Equal(changed, File.ReadAllBytes(save));

            view.AskRestoreNow();
            await view.ConfirmRestoreAsync();

            Assert.Equal(original, File.ReadAllBytes(save));
            Assert.Contains("read them all back", view.RestoreStatusText, StringComparison.OrdinalIgnoreCase);
            Assert.False(view.RestoreConfirming);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task NothingIsBackedUpOrRestoredWhileAGameIsOpen()
    {
        await Session.Dispatch(async () =>
        {
            var (library, red, _) = Scratch();
            var target = NewBackupTarget();
            var open = false;
            var view = NewBackupView(library, target, () => open);
            await view.ChooseFolderAsync();
            await view.BackUpAsync();
            Assert.Single(view.BackupLines);

            open = true;
            var before = LibraryHashes(library);
            await view.BackUpAsync();
            Assert.Single(view.BackupLines);
            Assert.DoesNotContain("Backed up", view.StatusText, StringComparison.Ordinal);

            var save = LibrarySavePaths.BatterySavePath(red);
            File.WriteAllBytes(save, [.. File.ReadAllBytes(save).Select(x => (byte)(x ^ 1))]);
            before = LibraryHashes(library);
            view.SelectBackup(0);
            view.AskRestoreNow();
            await view.ConfirmRestoreAsync();

            Assert.Equal(before, LibraryHashes(library));
            Assert.DoesNotContain("read back", view.RestoreStatusText, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual("", view.RestoreStatusText);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheWholeBackupSectionIsOnTheLibraryCarePageAndGoneAfterLeaving()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            Assert.Null(window.WholeBackupPage);

            window.GoTo(AppPage.LibraryCare);
            Assert.NotNull(window.WholeBackupPage);

            window.GoTo(AppPage.Settings);
            Assert.Null(window.WholeBackupPage);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BackUpAndRestoreReportBusyToTheWindowThenRelease()
    {
        await Session.Dispatch(async () =>
        {
            var (library, _, _) = Scratch();
            var target = NewBackupTarget();
            var seen = new List<bool>();
            var view = new WholeBackupView(library, () => Task.FromResult<string?>(target), busyChanged: seen.Add);
            await view.ChooseFolderAsync();

            await view.BackUpAsync();

            Assert.Equal([true, false], seen);
            Assert.False(view.IsBusy);
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task WhileTheLibraryIsBusyThePageStaysPutPlayIsRefusedAndTheWindowWillNotClose()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var game = new LibraryImporter(library).ReadManifest()[0];
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.LibraryCare);

            window.LibraryBusy = true;
            window.GoTo(AppPage.Settings);
            Assert.Equal(AppPage.LibraryCare, window.CurrentPage);
            Assert.NotNull(window.WholeBackupPage);
            Assert.Contains("backed up or restored", window.StatusMessage, StringComparison.Ordinal);

            window.LaunchForTest(game);
            Assert.Contains("try again", window.StatusMessage, StringComparison.Ordinal);

            window.Close();
            Assert.True(window.IsVisible);

            window.LibraryBusy = false;
            window.GoTo(AppPage.Settings);
            Assert.Equal(AppPage.Settings, window.CurrentPage);
            window.Close();
        }, CancellationToken.None);
    }
}
