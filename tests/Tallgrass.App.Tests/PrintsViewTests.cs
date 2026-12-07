using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.PrintsViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V18-2: the Printed pictures page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class PrintsViewTests : HeadlessTestBase
{
    [Fact]
    public async Task ThePrintsPageListsPicturesAndDeletesOnlyAfterAsking()
    {
        await Session.Dispatch(() =>
        {
            var library = EmptyLibrary();
            new AppPrefsStore(library).SetExtra("game-boy-printer", true); // V200-6: Prints follow the Game Boy Printer Extra, off for a new library
            var opened = new List<string>();
            var window = new MainWindow(library, _ => { }) { OpenFolder = opened.Add };
            window.Show();

            window.GoTo(AppPage.Prints); // V200-14 step 2.7: opened from no game, its parent is Home
            Assert.Equal("Back to Home", window.FindControl<Button>("BackButton")!.Content);
            Assert.Equal(0, window.PrintsPage!.Count);
            Assert.Null(PrintsButton(window, "PrintsDeleteButton"));

            Click(PrintsButton(window, "PrintsOpenFolderButton")!);
            Assert.Equal([PrintsFolder.Path(library)], opened);

            Directory.CreateDirectory(PrintsFolder.Path(library));
            var png = Path.Combine(PrintsFolder.Path(library), "print-test.png");
            File.WriteAllBytes(png, PngWriter.Write(new byte[160 * 8 * 3], 160, 8));
            window.GoTo(AppPage.Home);
            window.GoTo(AppPage.Prints);
            Assert.Equal(1, window.PrintsPage!.Count);

            // Delete asks first; Keep it leaves the file; Yes removes it.
            Click(PrintsButton(window, "PrintsDeleteButton")!);
            Assert.True(File.Exists(png));
            Assert.NotNull(PrintsButton(window, "PrintsConfirmDeleteButton"));
            Click(PrintsButton(window, "PrintsKeepButton")!);
            Assert.True(File.Exists(png));
            Assert.Null(PrintsButton(window, "PrintsConfirmDeleteButton"));

            Click(PrintsButton(window, "PrintsDeleteButton")!);
            Click(PrintsButton(window, "PrintsConfirmDeleteButton")!);
            Assert.False(File.Exists(png));
            Assert.Equal(0, window.PrintsPage!.Count);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of PrintsViewTests that other test classes also use (imported with using static).</summary>
internal static class PrintsViewSupport
{
    internal static Button? PrintsButton(MainWindow window, string name) =>
        window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name && b.IsEffectivelyVisible);
}
