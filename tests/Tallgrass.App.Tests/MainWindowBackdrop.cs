using Avalonia.Controls;
using Avalonia.Media;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V125-1: the optional Windows 11 Mica ground. Off by default, one home in Settings > Display, kept by a play style, and
/// the solid Tallgrass ground stays whenever Windows has not granted Mica (this headless window never does).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBackdropTests : HeadlessTestBase
{
    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, true, false)]
    public void MicaIsWantedOnlyWhenAskedAndNeitherReduceMotionNorHighContrastIsOn(bool asked, bool reduceMotion, bool highContrast, bool expected) =>
        Assert.Equal(expected, WindowBackdrop.Wanted(asked, reduceMotion, highContrast));

    [Fact]
    public async Task BackdropSwitchIsInSettingsDisplayOffByDefaultAndKeepsTheSolidGroundWithoutMica()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            Assert.False(store.Read().MicaBackdrop);
            var window = new MainWindow(library, _ => { });
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            Assert.Contains("mica-backdrop", window.VisibleSettingIds);
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.All.Single(f => f.Id == "mica-backdrop").Kind);

            var check = window.FindControl<ToggleSwitch>("MicaBackdropCheck")!;
            Assert.False(check.IsChecked);
            Assert.NotEqual(Colors.Transparent, (window.Background as ISolidColorBrush)?.Color);

            check.IsChecked = true;
            Assert.True(store.Read().MicaBackdrop);
            // No Windows backdrop in a headless window: the ground and the page backdrop must stay as they were.
            Assert.Equal(WindowBackdrop.IsMica(window), !window.FindControl<Control>("Ambient")!.IsVisible);
            if (!WindowBackdrop.IsMica(window))
            {
                Assert.NotEqual(Colors.Transparent, (window.Background as ISolidColorBrush)?.Color);
            }

            // A play style or Reset to classic keeps it (a display setting like Reduce motion).
            store.ResetToClassic();
            Assert.True(store.Read().MicaBackdrop);
            store.Choose(PlayStyle.Comfortable, "1.7.0");
            Assert.True(store.Read().MicaBackdrop);

            check.IsChecked = false;
            Assert.False(store.Read().MicaBackdrop);
            Assert.True(window.FindControl<Control>("Ambient")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HighContrastNeverShowsTheAmbientWashEvenAfterTheMicaSync()
    {
        // V146-6 (LF round 24): the Mica sync set Ambient.IsVisible back to true, so High contrast pages showed the game's green wash.
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(QaSampleLibrary(ThemeChoice.HighContrast), _ => { });
            window.Show();
            var ambient = window.FindControl<AmbientBackdrop>("Ambient")!;
            Assert.False(ambient.IsVisible);

            ambient.UnderMica = true;
            ambient.UnderMica = false;
            Assert.False(ambient.IsVisible);

            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            var check = window.FindControl<ToggleSwitch>("MicaBackdropCheck")!;
            check.IsChecked = true;
            check.IsChecked = false;
            Assert.False(ambient.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
