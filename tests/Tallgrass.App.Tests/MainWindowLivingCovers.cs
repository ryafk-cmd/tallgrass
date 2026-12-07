using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V119-7: the Settings > Display switch for covers that follow the player's newest screenshot. Off by default, saved when ticked, in Core and Classic.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowLivingCoversTests : HeadlessTestBase
{
    [Fact]
    public async Task CoversFromScreenshotsSwitchIsOffByDefaultAndSavesWhenTicked()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.False(store.Read().LivingCovers);

            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            var toggle = window.FindControl<ToggleSwitch>("LivingCoversCheck")!;
            Assert.False(toggle.IsChecked);

            toggle.IsChecked = true;
            Assert.True(store.Read().LivingCovers);
            Assert.True(LivingCover.IsOn(library));

            toggle.IsChecked = false;
            Assert.False(store.Read().LivingCovers);
            Assert.False(LivingCover.IsOn(library));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
