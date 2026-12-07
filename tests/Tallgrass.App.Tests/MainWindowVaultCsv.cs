using Avalonia.Headless;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowVaultEditorSupport;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V138-5: the Vault page's "Export list (CSV)" button (Comfort, shown with the editor, off in Classic).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowVaultCsvTests : HeadlessTestBase
{
    [Fact]
    public async Task TheExportCsvButtonIsOnlyThereWhenComfortFeaturesAreOn()
    {
        await Session.Dispatch(() =>
        {
            Assert.False(EditorFixture(editor: false).View.ExportButtonShown);
            Assert.True(EditorFixture().View.ExportButtonShown);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ExportingWritesTheFileAndTheStatusLineSaysWhere()
    {
        await Session.Dispatch(() =>
        {
            var (view, _, library) = EditorFixture();

            view.ExportCsv();

            var file = Assert.Single(Directory.GetFiles(CollectionExport.Folder(library), "*.csv"));
            Assert.Contains(Path.GetFileName(file), view.StatusText, StringComparison.Ordinal);
            Assert.DoesNotContain(library, view.StatusText, StringComparison.Ordinal);
            Assert.Contains("Exported 1 Pokémon", view.StatusText, StringComparison.Ordinal);
            Assert.Contains(VaultService.List(library).Single().SpeciesName + ",", File.ReadAllText(file), StringComparison.Ordinal);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ExportingAnEmptyVaultSaysSoOnTheStatusLine()
    {
        await Session.Dispatch(() =>
        {
            var (library, _, _) = Scratch();
            var view = NewEditorView(library);

            view.ExportCsv();

            Assert.Equal("The Vault is empty, so there is nothing to export.", view.StatusText);
            Assert.False(Directory.Exists(CollectionExport.Folder(library)));
        }, CancellationToken.None);
    }

    /// <summary>V138-5 pictures for the design check (Vault page with the button, and after an export); runs only when TALLGRASS_V138_5_PICS names the output folder.</summary>
    [Fact]
    public async Task VaultCsvPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V138_5_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var tag = theme.ToString().ToLowerInvariant();
                var (library, red, _) = Scratch();
                Assert.True(VaultService.Deposit(library, red, 0, 0, EditorNow, Gen1).Ok);
                new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Comfortable, "1.7.0") with { Theme = theme });
                foreach (var (width, height) in new[] { (1100, 900), (1500, 900) })
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.GoTo(AppPage.Vault);
                    SaveQaFrame(window, Path.Combine(outDir, $"vault-button-{width}-{tag}.png"));
                    window.VaultPage!.ExportCsv();
                    SaveQaFrame(window, Path.Combine(outDir, $"vault-exported-{width}-{tag}.png"));
                    window.Close();
                }
            }
        }, CancellationToken.None);
    }
}
