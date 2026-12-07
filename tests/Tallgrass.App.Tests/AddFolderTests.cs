using System.Buffers.Binary;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-15 step 4: "Add folder" on Home and the empty library, the import's progress and Stop in the toast, and the
/// skipped-files report. Scratch temp folders of synthetic files only.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class AddFolderTests : HeadlessTestBase
{
    private static void WriteGb(string path, string title)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var h = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66;
        File.WriteAllBytes(path, h);
    }

    /// <summary>An NCSD whose NCCH has no NoCrypto or FixedKey flag: an encrypted-style dump (headers only).</summary>
    private static void WriteEncrypted3ds(string path)
    {
        var img = new byte[0x4200];
        "NCSD"u8.CopyTo(img.AsSpan(0x100));
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0x120), 0x20);
        "NCCH"u8.CopyTo(img.AsSpan(0x4100));
        File.WriteAllBytes(path, img);
    }

    private static string MixedFolder(string dir)
    {
        var source = Path.Combine(dir, "my games");
        WriteGb(Path.Combine(source, "red.gb"), "POKEMON RED");
        WriteGb(Path.Combine(source, "old", "blue.gb"), "POKEMON BLUE");
        File.WriteAllText(Path.Combine(source, "notes.txt"), "not a game"); // V200-19: counted, never opened or listed
        File.WriteAllBytes(Path.Combine(source, "pack.cia"), new byte[0x400]);
        WriteEncrypted3ds(Path.Combine(source, "old", "locked.3ds"));
        return source;
    }

    [Fact]
    public async Task AddFolderImportsAMixedFolderInOneStepAndReportsEverySkipWithItsReason()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-15-app-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            window.EndFirstRun(skipped: true); // V200-16: a new install opens on the first run; these tests are about Home's Add folder
            var source = MixedFolder(dir);
            var seen = new List<ImportProgress>();
            ImportSummary? shown = null;
            window.AddFolderPicker = () => Task.FromResult<string?>(source);
            window.ImportProgressSeen = seen.Add;
            window.ImportReportShower = s => shown = s;

            window.FindControl<Button>("AddFolderButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 200 && window.LastImport is null; i++)
            {
                await Task.Delay(25);
            }

            var summary = window.LastImport!;
            Assert.Equal(2, summary.Imported.Count);
            Assert.Equal(2, window.CoverGrid!.CardViews.Count);
            Assert.Contains(seen, p => p.Total == 4);
            Assert.False(window.Importing);
            Assert.False(window.FindControl<ProgressBar>("ImportProgressBar")!.IsVisible);
            Assert.False(window.FindControl<Button>("ImportStopButton")!.IsVisible);
            Assert.Contains("encrypted dump", window.StatusMessage, StringComparison.Ordinal);

            // "See skipped files" lists every skip, each under its own reason; V200-19 G3: the left-out notes file is named too
            // (never opened).
            var skipped = window.FindControl<Button>("ImportSkippedButton")!;
            Assert.True(skipped.IsEffectivelyVisible);
            skipped.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Same(summary, shown);
            var groups = ImportReportWindow.Groups(summary);
            Assert.Equal(3, groups.Count);
            Assert.Contains(groups, g => g.Reason == LibraryImportBatch.Reasons.Encrypted && g.Files.SequenceEqual(["locked.3ds"]));
            Assert.Contains(groups, g => g.Reason == LibraryImportBatch.Reasons.Cia && g.Files.SequenceEqual(["pack.cia"]));
            Assert.Contains(groups, g => g.Reason == LibraryImportBatch.Reasons.NotAGame && g.Count == 1 && g.Files.SequenceEqual(["notes.txt"]));
            Assert.Equal(1, summary.LeftOut);
            Assert.Equal("Added 2 games. 3 files were skipped:", ImportReportWindow.Lead(summary));

            // The real report window builds its list: the lead line and one block per reason.
            var report = new ImportReportWindow(summary);
            report.Show(window);
            var list = report.GetLogicalDescendants().OfType<StackPanel>().First(p => p.Name == "ImportReportList");
            Assert.Equal(4, list.Children.Count);
            report.Close();
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task StopShowsAsSoonAsAFolderSearchStartsAndGoesAtTheEnd()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-19-app-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            window.EndFirstRun(skipped: true);
            var source = MixedFolder(dir);

            var import = window.ImportPathsAsync([source]); // runs up to the search, which is on a worker thread
            Assert.True(window.FindControl<Button>("ImportStopButton")!.IsVisible);
            Assert.Equal("Looking for games in the folder...", window.StatusMessage);
            await import;

            Assert.False(window.FindControl<Button>("ImportStopButton")!.IsVisible);
            Assert.False(window.FindControl<ProgressBar>("ImportProgressBar")!.IsVisible);
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ASingleSkippedFileSaysItsReasonInTheStatusLineAndNeedsNoReport()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-15-app-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            window.EndFirstRun(skipped: true);
            var locked = Path.Combine(dir, "locked.3ds");
            WriteEncrypted3ds(locked);

            await window.ImportPathsAsync([locked]);

            Assert.Equal("locked.3ds was not added: an encrypted 3DS dump; Tallgrass plays decrypted dumps only.", window.StatusMessage);
            Assert.False(window.FindControl<Button>("ImportSkippedButton")!.IsVisible);
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>Renders the toast after a mixed-folder import and the skipped-files report, Dark and Light. Saves PNGs to
    /// artifacts/V200-15/headless when TALLGRASS_SHOTS=1 (headless render: a real window cannot be driven through the OS folder picker
    /// without taking focus).</summary>
    [Fact]
    public async Task TheImportToastAndTheSkippedFilesReportDrawInBothThemes()
    {
        var save = Environment.GetEnvironmentVariable("TALLGRASS_SHOTS") == "1";
        var outDir = Path.Combine(Path.GetDirectoryName(MainWindowQaPicturesSupport.QaOutDir())!, "..", "artifacts", "V200-15", "headless");
        if (save)
        {
            Directory.CreateDirectory(outDir);
        }

        await Session.Dispatch(async () =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                var suffix = theme.ToString().ToLowerInvariant();
                var dir = Directory.CreateTempSubdirectory("tallgrass-v200-15-shot-").FullName;
                var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs")) { Width = 1100, Height = 800 };
                window.Show();
                window.EndFirstRun(skipped: true);
                Ui.ApplyTheme(Avalonia.Application.Current!, theme); // the window applies the library's saved theme (Dark) as it opens
                await window.ImportPathsAsync([MixedFolder(dir)]);
                var home = MainWindowQaPicturesSupport.SaveQaFrame(window, save ? Path.Combine(outDir, $"import-toast-{suffix}.png") : Path.GetTempFileName());
                Assert.True(home.Width >= 1000);
                var report = new ImportReportWindow(window.LastImport!);
                report.Show(window);
                var size = MainWindowQaPicturesSupport.SaveQaFrame(report, save ? Path.Combine(outDir, $"import-report-{suffix}.png") : Path.GetTempFileName());
                Assert.True(size.Width >= 500 && size.Height >= 300);
                report.Close();
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 G3: a folder of mostly non-game files names every left-out file in the report (up to the cap), each group shows
    /// at most <see cref="ImportReportWindow.MaxNamesPerGroup"/> names and an "and N more" line, and the report button shows even when
    /// only one game was looked at.</summary>
    [Fact]
    public async Task TheSkippedFilesReportNamesLeftOutFilesAndStaysBounded()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-19-g-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            window.EndFirstRun(skipped: true);
            var source = Path.Combine(dir, "downloads");
            WriteGb(Path.Combine(source, "red.gb"), "POKEMON RED");
            const int notGames = LibraryImportBatch.MaxListedLeftOut + 20;
            for (var i = 0; i < notGames; i++)
            {
                File.WriteAllText(Path.Combine(source, $"file {i:D4}.txt"), "x");
            }

            await window.ImportPathsAsync([source]);

            var summary = window.LastImport!;
            Assert.Single(summary.Imported);
            Assert.Equal(notGames, summary.LeftOut);
            Assert.Equal(LibraryImportBatch.MaxListedLeftOut, summary.LeftOutFiles.Count);
            Assert.True(window.FindControl<Button>("ImportSkippedButton")!.IsVisible);
            var group = Assert.Single(ImportReportWindow.Groups(summary));
            Assert.Equal((LibraryImportBatch.Reasons.NotAGame, notGames), (group.Reason, group.Count));
            Assert.Equal("file 0000.txt", group.Files[0]);

            var report = new ImportReportWindow(summary);
            report.Show(window);
            var hints = report.GetLogicalDescendants().OfType<TextBlock>().ToList();
            Assert.Equal(ImportReportWindow.MaxNamesPerGroup, hints.Count(t => t.Text?.EndsWith(".txt", StringComparison.Ordinal) == true));
            Assert.Equal($"and {notGames - ImportReportWindow.MaxNamesPerGroup:N0} more", hints.Single(t => t.Name == "ImportReportMore").Text);
            Assert.True(report.Bounds.Height <= 520);
            report.Close();
            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    /// <summary>V200-19 G3 (V200-15 C1 = 2): after an Add folder with the All games row at the bottom of the window, the toast sits above
    /// the row, so Add folder and Add games stay visible and pressable.</summary>
    [Fact]
    public async Task TheImportToastNeverCoversAddFolderOrAddGames()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-19-g-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs")) { Width = 1100, Height = 800 };
            window.Show();
            window.EndFirstRun(skipped: true);
            window.AddFolderPicker = () => Task.FromResult<string?>(MixedFolder(dir));
            window.FindControl<Button>("AddFolderButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 200 && window.LastImport is null; i++)
            {
                await Task.Delay(25);
            }

            window.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var toast = window.FindControl<Border>("ToastHost")!;
            Assert.True(toast.IsVisible);
            Avalonia.Rect InWindow(Control c) => new(c.TranslatePoint(default, window)!.Value, c.Bounds.Size);
            var row = InWindow(window.FindControl<DockPanel>("AllGamesRow")!);
            Assert.True(row.Bottom > window.Bounds.Height - 300 && row.Y < window.Bounds.Height, $"the row is not at the bottom here: {row}"); // the case under test
            Assert.False(InWindow(toast).Intersects(InWindow(window.FindControl<Button>("AddFolderButton")!)), "the toast covers Add folder");
            Assert.False(InWindow(toast).Intersects(InWindow(window.FindControl<Button>("AddGamesButton")!)), "the toast covers Add games");

            Assert.True(InWindow(toast).Bottom <= row.Y);
            if (Environment.GetEnvironmentVariable("TALLGRASS_SHOTS") == "1")
            {
                // Headless pictures for plans/V200-19-fixes-2.md (a real window cannot drive the OS folder picker without focus).
                var outDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(MainWindowQaPicturesSupport.QaOutDir())!)!, "docs", "screens", "V200-19-g", "headless");
                Directory.CreateDirectory(outDir);
                MainWindowQaPicturesSupport.SaveQaFrame(window, Path.Combine(outDir, "import-toast-dark-1100.png"));
                var report = new ImportReportWindow(window.LastImport!);
                report.Show(window);
                MainWindowQaPicturesSupport.SaveQaFrame(report, Path.Combine(outDir, "import-report-dark.png"));
                report.Close();
            }

            window.Close();
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheEmptyLibraryOffersAddFolderBesideThePrimaryAddGames()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-v200-15-app-").FullName;
            var window = new MainWindow(Path.Combine(dir, "library"), _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            var panel = window.BuildEmptyLibraryPanel();
            var buttons = panel.GetLogicalDescendants().OfType<Button>().ToList();
            var add = Assert.Single(buttons, b => b.Name == "EmptyAddGamesButton");
            var folder = Assert.Single(buttons, b => b.Name == "EmptyAddFolderButton");
            Assert.Contains("primary", add.Classes);
            Assert.DoesNotContain("primary", folder.Classes);
            Assert.Same(add.Parent, folder.Parent);

            // Once each: the All games row's Add games and Add folder stay hidden above the empty panel.
            window.Show();
            Assert.False(window.FindControl<Button>("AddGamesButton")!.IsVisible);
            Assert.False(window.FindControl<Button>("AddFolderButton")!.IsVisible);

            // V200-19 LF D10: the panel sits in the middle of the page height, not at the top with ~280 px empty below.
            for (var height = 800.0; height <= 1000; height += 200)
            {
                window.Height = height;
                for (var i = 0; i < 3; i++)
                {
                    window.UpdateLayout();
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                }

                var scroll = window.FindControl<ScrollViewer>("PageScroll")!;
                var shown = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EmptyLibraryPanel");
                var top = shown.TranslatePoint(default, scroll)!.Value.Y;
                var below = scroll.Viewport.Height - (top + shown.Bounds.Height);
                Assert.True(Math.Abs(top - below) <= 8 + 8, $"at {height}: {top} above, {below} below");
                Assert.True(shown.Margin.Top % 4 == 0 && shown.Margin.Top > 16, $"margin {shown.Margin.Top}");
                Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, "the empty page does not scroll");
            }

            window.Close();
            return Task.FromResult(0);
        }, CancellationToken.None);
    }
}
