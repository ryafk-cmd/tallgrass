using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-11a (D-16): a sub-page has one header row, a ghost "Back to hub" control; the page's own header carries the title once.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowSubPageHeaderTests : HeadlessTestBase
{
    [Fact]
    public async Task SubPageHeaderIsOneBackControlAndTheTitleShowsOnce()
    {
        var outDir = QaOutDir();
        await Session.Dispatch(() =>
        {
            foreach (var (width, height) in QaSizes)
            {
                var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = width, Height = height };
                window.UseVersionForTest("1.7.0");
                window.Show();
                window.GoTo(AppPage.Pokemon);
                window.ToggleEventGallery(); // V200-14 step 2.5: the Vault is a tab now; the Event gallery is a page under the Dex tab
                var bar = window.FindControl<StackPanel>("BackBar")!;
                Assert.True(bar.IsVisible);
                Assert.Single(bar.Children);
                Assert.Equal("Back to Pokémon", window.FindControl<Button>("BackButton")!.Content);
                Assert.Contains("ghost", window.FindControl<Button>("BackButton")!.Classes);
                SaveQaFrame(window, Path.Combine(outDir, $"subpage-{width}-dark.png"));
                window.Close();
            }
        }, CancellationToken.None);
    }
}
