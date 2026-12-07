using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-5b: the app works with the keyboard alone, and the page fade follows the animations setting.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowKeyboardTests : HeadlessTestBase
{
    [Fact]
    public async Task CtrlDigitsJumpToHubsAndEscapeGoesBackFromASubPage()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();

            window.KeyPressQwerty(PhysicalKey.Digit4, RawInputModifiers.Control);
            Assert.True(window.FindControl<Panel>("SettingsPanel")!.IsVisible);
            window.KeyPressQwerty(PhysicalKey.Digit2, RawInputModifiers.Control);
            Assert.True(window.FindControl<StackPanel>("CollectionPanel")!.IsVisible);
            // V200-14 step 2.7: Ctrl+3 is Settings (the Tools page is gone); Ctrl+4 stays an alias of Settings in 2.0.
            window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.Control);
            Assert.Equal(AppPage.Settings, window.CurrentPage);
            Assert.Null(window.FindControl<StackPanel>("ToolsPanel"));
            window.KeyPressQwerty(PhysicalKey.Digit2, RawInputModifiers.Control);
            window.KeyPressQwerty(PhysicalKey.Digit4, RawInputModifiers.Control);
            Assert.Equal(AppPage.Settings, window.CurrentPage);
            window.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.Control);
            Assert.True(window.FindControl<StackPanel>("ShelvesPanel")!.IsVisible);

            window.GoTo(AppPage.EventGallery); // V200-14 step 2.5: the Vault is a tab now, not a sub-page
            Assert.True(window.FindControl<StackPanel>("EventGalleryPanel")!.IsVisible);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.True(window.FindControl<StackPanel>("CollectionPanel")!.IsVisible);
            Assert.False(window.FindControl<StackPanel>("EventGalleryPanel")!.IsVisible);

            // Esc on a hub page does nothing.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.True(window.FindControl<StackPanel>("CollectionPanel")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TabMovesFocusAlongTheHubBar()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            var first = window.FindControl<ToggleButton>("NavPlayButton")!;
            first.Focus();
            Assert.Same(first, window.FocusManager!.GetFocusedElement());
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            var next = window.FocusManager!.GetFocusedElement();
            Assert.NotNull(next);
            Assert.NotSame(first, next);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PageFadeStartsTransparentOnlyWhenAnimationsAreOn()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            var host = window.FindControl<StackPanel>("PageHost")!;
            try
            {
                var before = PageFade.Started;
                PageFade.Enabled = true;
                window.GoTo(AppPage.Settings);
                Assert.Equal(before + 1, PageFade.Started);
                Assert.Contains("fading", host.Classes);

                PageFade.Enabled = false;
                window.GoTo(AppPage.Pokemon);
                Assert.Equal(before + 1, PageFade.Started);
                Assert.DoesNotContain("fading", host.Classes);
            }
            finally
            {
                PageFade.Enabled = false;
            }

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
