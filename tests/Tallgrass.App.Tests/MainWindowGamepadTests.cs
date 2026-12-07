using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowGamepadSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-5c: a controller works the app window (through a fake input source; the real SDL source is never started in tests).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowGamepadTests : HeadlessTestBase
{
    [Fact]
    public async Task ControllerMovesFocusOpensPagesGoesBackAndSwitchesHubs()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            var pad = new FakePad();
            window.StartGamepad(pad);
            var ms = 0;

            // D-pad: first press lands focus on the hub bar, the next moves it along.
            window.FindControl<ToggleButton>("NavPlayButton")!.Focus();
            var before = window.FocusManager!.GetFocusedElement();
            Tap(window, pad, GamepadButton.DpadRight, ref ms);
            var after = window.FocusManager!.GetFocusedElement();
            Assert.NotNull(after);
            Assert.NotSame(before, after);

            // A presses the focused hub button.
            window.FindControl<ToggleButton>("NavCollectionButton")!.Focus();
            Tap(window, pad, GamepadButton.South, ref ms);
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Assert.Null(window.FindControl<ToggleButton>("NavToolsButton")); // V200-14 step 2.7: three hubs

            // Shoulders switch hub (Home, Pokémon, Settings), wrapping around.
            Tap(window, pad, GamepadButton.RightShoulder, ref ms);
            Assert.Equal(AppPage.Settings, window.CurrentPage);
            Tap(window, pad, GamepadButton.RightShoulder, ref ms);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Tap(window, pad, GamepadButton.LeftShoulder, ref ms);
            Assert.Equal(AppPage.Settings, window.CurrentPage);
            Tap(window, pad, GamepadButton.LeftShoulder, ref ms);
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Tap(window, pad, GamepadButton.LeftShoulder, ref ms);
            Assert.Equal(AppPage.Home, window.CurrentPage);
            Tap(window, pad, GamepadButton.LeftShoulder, ref ms);
            Assert.Equal(AppPage.Settings, window.CurrentPage);

            // B goes back from a sub-page to its hub, and does nothing on a hub.
            window.GoTo(AppPage.EventGallery); // V200-14 step 2.5: the Vault is a tab now, not a sub-page
            Tap(window, pad, GamepadButton.East, ref ms);
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            Tap(window, pad, GamepadButton.East, ref ms);
            Assert.Equal(AppPage.Pokemon, window.CurrentPage);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowGamepadTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowGamepadSupport
{
    internal sealed class FakePad : IGamepadSource
    {
        public HashSet<GamepadButton> Held { get; } = [];

        public IReadOnlySet<GamepadButton> Poll() => Held;
    }

    internal static void Tap(MainWindow window, FakePad pad, GamepadButton button, ref int ms)
    {
        pad.Held.Add(button);
        window.GamepadTick(TimeSpan.FromMilliseconds(ms += 50));
        pad.Held.Clear();
        window.GamepadTick(TimeSpan.FromMilliseconds(ms += 50));
    }
}
