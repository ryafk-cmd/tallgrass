using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Headless;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.LibraryCareViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V114-3: the Library care page (Tools) on the Vault tests' scratch library: two real Gen 1 saves, one of which gets a bad
/// checksum (byte 0x2800 flipped). Nothing may run before "Check my saves", the check never writes, a repair and a restore each ask once and
/// keep a copy in the save history, and neither runs while a game is open. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class LibraryCareViewTests : HeadlessTestBase
{
    private static void BreakChecksum(string romPath)
    {
        var save = LibrarySavePaths.BatterySavePath(romPath);
        var bytes = File.ReadAllBytes(save);
        bytes[0x2800] ^= 0x01;
        File.WriteAllBytes(save, bytes);
    }

    private static LibraryCareView NewCare(string library, Func<bool>? running = null) =>
        new(library, new LibraryImporter(library).ReadManifest(), running ?? (() => false), Gen1);

    private static int GameIndex(LibraryCareView view, string word) =>
        view.GameTitles.ToList().FindIndex(t => t.Contains(word, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public async Task NothingRunsOnTheLibraryCarePageUntilCheckIsPressed()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            BreakChecksum(red);
            var redBefore = Sha(LibrarySavePaths.BatterySavePath(red));
            var blueBefore = Sha(LibrarySavePaths.BatterySavePath(blue));

            var view = NewCare(library);

            Assert.Equal("Not checked yet.", view.CheckSummaryText);
            Assert.Empty(view.ResultLines);
            Assert.False(view.CanRepair);
            Assert.False(view.CanRestore);
            Assert.Equal(2, view.GameTitles.Count);
            Assert.Equal("Pick a game to see its backups.", view.BackupsEmptyText);
            Assert.Equal(redBefore, Sha(LibrarySavePaths.BatterySavePath(red)));
            Assert.Equal(blueBefore, Sha(LibrarySavePaths.BatterySavePath(blue)));
            Assert.False(Directory.Exists(LibrarySavePaths.HistoryFolder(red)));
            Assert.True(view.Focusables.Count >= 6);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CheckListsProblemsFirstAndChangesNoFile()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, blue) = Scratch();
            BreakChecksum(red);
            var redBefore = Sha(LibrarySavePaths.BatterySavePath(red));
            var blueBefore = Sha(LibrarySavePaths.BatterySavePath(blue));
            var view = NewCare(library);

            view.RunCheck();

            Assert.Equal(2, view.ResultLines.Count);
            Assert.Contains("RED", view.ResultLines[0], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Problem", view.ResultLines[0]);
            Assert.Contains("It can be repaired", view.ResultLines[0]);
            Assert.Contains("BLUE", view.ResultLines[1], StringComparison.OrdinalIgnoreCase);
            Assert.Contains("OK", view.ResultLines[1]);
            Assert.Contains("1 needs a look", view.CheckSummaryText);
            Assert.Contains("Nothing was changed", view.CheckSummaryText);
            Assert.Equal(redBefore, Sha(LibrarySavePaths.BatterySavePath(red)));
            Assert.Equal(blueBefore, Sha(LibrarySavePaths.BatterySavePath(blue)));
            Assert.False(Directory.Exists(LibrarySavePaths.HistoryFolder(red)));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ACleanLibraryReportsNoProblemsAndOffersNoRepair()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var view = NewCare(library);

            view.RunCheck();
            view.SelectResult(0);

            Assert.Contains("no problems found", view.CheckSummaryText);
            Assert.False(view.CanRepair);
            view.AskRepairNow();
            Assert.False(view.RepairConfirming);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RepairIsOffUntilARepairableRowIsPickedThenAsksOnceAndCancelChangesNothing()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            BreakChecksum(red);
            var before = Sha(LibrarySavePaths.BatterySavePath(red));
            var view = NewCare(library);
            view.RunCheck();
            Assert.False(view.CanRepair);

            view.SelectResult(0);
            Assert.True(view.CanRepair);
            view.AskRepairNow();

            Assert.True(view.RepairConfirming);
            Assert.Contains("RED", view.RepairConfirmText, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("copy of the save", view.RepairConfirmText);
            Assert.False(view.CanRepair);

            view.CancelRepairNow();

            Assert.False(view.RepairConfirming);
            Assert.True(view.CanRepair);
            Assert.Equal(before, Sha(LibrarySavePaths.BatterySavePath(red)));
            Assert.False(Directory.Exists(LibrarySavePaths.HistoryFolder(red)));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ConfirmRepairKeepsABackupFixesTheChecksumAndRechecksToOk()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            BreakChecksum(red);
            var broken = Sha(LibrarySavePaths.BatterySavePath(red));
            var view = NewCare(library);
            view.RunCheck();
            view.SelectResult(0);
            view.AskRepairNow();

            view.ConfirmRepair();

            Assert.False(view.RepairConfirming);
            Assert.NotEqual(broken, Sha(LibrarySavePaths.BatterySavePath(red)));
            var backups = new SaveHistory(LibrarySavePaths.HistoryFolder(red)).ListVersions();
            Assert.Single(backups);
            Assert.Equal(broken, backups[0].Sha256);
            Assert.All(view.ResultLines, l => Assert.Contains("OK", l));
            Assert.Contains("no problems found", view.CheckSummaryText);
            Assert.NotEqual("", view.RepairStatusText);
            Assert.False(view.CanRepair);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnOpenGameRefusesTheRepairAndLeavesTheFileAlone()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            BreakChecksum(red);
            var before = Sha(LibrarySavePaths.BatterySavePath(red));
            var view = NewCare(library, running: () => true);
            view.RunCheck();
            view.SelectResult(0);
            view.AskRepairNow();

            view.ConfirmRepair();

            Assert.Contains("Close the game", view.RepairStatusText);
            Assert.Equal(before, Sha(LibrarySavePaths.BatterySavePath(red)));
            Assert.Contains("Problem", view.ResultLines[0]);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BackupsListNewestFirstWithSizesAndSayWhenThereAreNone()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var history = new SaveHistory(LibrarySavePaths.HistoryFolder(red));
            var live = LibrarySavePaths.BatterySavePath(red);
            history.SnapshotSaveEnd(live);
            BreakChecksum(red);
            history.SnapshotSaveEnd(live);
            var view = NewCare(library);

            view.SelectGame(GameIndex(view, "BLUE"));
            Assert.Empty(view.BackupLines);
            Assert.Contains("no backups yet", view.BackupsEmptyText);
            Assert.False(view.CanRestore);

            view.SelectGame(GameIndex(view, "RED"));

            Assert.Equal(2, view.BackupLines.Count);
            Assert.Equal("", view.BackupsEmptyText);
            Assert.All(view.BackupLines, l => Assert.Contains("KB)", l));
            var versions = history.ListVersions();
            Assert.Equal(versions[0].Sha256, Sha(live)); // newest = the broken save
            Assert.False(view.CanRestore);
            view.SelectBackup(1);
            Assert.True(view.CanRestore);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RestoreAsksOnceThenPutsTheOldSaveBackAndKeepsTheCurrentOneAsABackup()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var history = new SaveHistory(LibrarySavePaths.HistoryFolder(red));
            var live = LibrarySavePaths.BatterySavePath(red);
            var original = Sha(live);
            history.SnapshotSaveEnd(live);
            BreakChecksum(red);
            var changed = Sha(live);
            var view = NewCare(library);
            view.SelectGame(GameIndex(view, "RED"));
            view.SelectBackup(0);
            Assert.Equal(original, history.ListVersions()[0].Sha256);

            view.AskRestoreNow();

            Assert.True(view.RestoreConfirming);
            Assert.Contains("RED", view.RestoreConfirmText, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("kept as a new backup", view.RestoreConfirmText);
            Assert.False(view.CanRestore);
            view.CancelRestoreNow();
            Assert.Equal(changed, Sha(live));
            Assert.Single(history.ListVersions());

            view.SelectBackup(0);
            view.AskRestoreNow();
            view.ConfirmRestore();

            Assert.False(view.RestoreConfirming);
            Assert.Equal(original, Sha(live));
            Assert.Contains("read back correctly", view.RestoreStatusText);
            Assert.Equal(2, view.BackupLines.Count);
            Assert.Contains(history.ListVersions(), v => v.Sha256 == changed);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AnOpenGameRefusesTheRestoreAndLeavesTheFileAlone()
    {
        await Session.Dispatch(() =>
        {
            var (library, red, _) = Scratch();
            var history = new SaveHistory(LibrarySavePaths.HistoryFolder(red));
            var live = LibrarySavePaths.BatterySavePath(red);
            history.SnapshotSaveEnd(live);
            BreakChecksum(red);
            var before = Sha(live);
            var view = NewCare(library, running: () => true);
            view.SelectGame(GameIndex(view, "RED"));
            view.SelectBackup(0);
            view.AskRestoreNow();

            view.ConfirmRestore();

            Assert.Contains("Close the game", view.RestoreStatusText);
            Assert.Equal(before, Sha(live));
            Assert.Single(history.ListVersions());
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SettingsLibraryAndSavesHasALibraryCareRowThatOpensThePageAndBackReturnsToIt()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("library");
            var button = window.FindControl<Button>("SettingsLibraryCareButton")!;
            Assert.True(button.IsEffectivelyVisible);
            Assert.True(button.Focusable);
            Assert.Null(window.LibraryCarePage);

            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(AppPage.LibraryCare, window.CurrentPage);
            Assert.NotNull(window.LibraryCarePage);
            Assert.Equal(AppPage.Settings, ShellNavigator.HubOf(AppPage.LibraryCare)); // V200-14 step 2.6: a Settings sub-page
            var back = window.FindControl<Button>("BackButton")!;
            Assert.Equal("Back to Settings", back.Content);

            back.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(AppPage.Settings, window.CurrentPage);
            Assert.True(window.FindControl<Border>("LibraryCareRow")!.IsEffectivelyVisible); // back on Library and saves
            Assert.Null(window.LibraryCarePage);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLibraryCarePageShowsAPortableNoteOnlyInPortableMode()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var plain = new MainWindow(library, _ => { });
            plain.Show();
            plain.GoTo(AppPage.LibraryCare);
            Assert.Equal("", plain.LibraryCarePage!.PortableText);
            plain.Close();

            var portable = new MainWindow(library, _ => { }) { PortableDataPathOverride = @"E:\Tallgrass\data" };
            portable.Show();
            portable.GoTo(AppPage.LibraryCare);
            Assert.StartsWith("Portable mode", portable.LibraryCarePage!.PortableText);
            Assert.Contains(@"E:\Tallgrass\data", portable.LibraryCarePage.PortableText);
            portable.Close();
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of LibraryCareViewTests that other test classes also use (imported with using static).</summary>
internal static class LibraryCareViewSupport
{
    internal static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
