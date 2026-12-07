using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowUiFeedbackSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-S3: menu sounds and controller rumble. Off by default; with the toggles on, each menu moment records its cue (a fake sink and a fake pad stand in for SDL).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowUiFeedbackTests : HeadlessTestBase
{
    private sealed class CueRecorder : IUiSoundSink
    {
        public List<UiCue> Cues { get; } = [];

        public void Play(UiCue cue) => Cues.Add(cue);
    }

    private static void TapPad(MainWindow window, RumblePad pad, GamepadButton button, ref int ms)
    {
        pad.Held.Add(button);
        window.GamepadTick(TimeSpan.FromMilliseconds(ms += 50));
        pad.Held.Clear();
        window.GamepadTick(TimeSpan.FromMilliseconds(ms += 50));
    }

    [Fact]
    public async Task MenuSoundsAndRumbleAreSilentByDefaultAndAnswerEveryMenuMomentWhenOn()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            store.SetExtra("ui-sounds", true); // V200-6: the menu-sounds row shows only while its Extra is on (the sound switch itself stays off)
            var window = new MainWindow(library, _ => { });
            window.Show();
            var pad = new RumblePad();
            var sounds = new CueRecorder();
            window.StartGamepad(pad);
            window.StartUiSounds(sounds);
            var ms = 0;
            Assert.False(store.Read().UiSounds);
            Assert.False(store.Read().UiRumble);

            // Off by default: pad, keys and hubs make no sound and no pulse.
            window.FindControl<ToggleButton>("NavPlayButton")!.Focus();
            TapPad(window, pad, GamepadButton.DpadRight, ref ms);
            TapPad(window, pad, GamepadButton.South, ref ms);
            TapPad(window, pad, GamepadButton.RightShoulder, ref ms);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Tab, Source = window });
            Assert.Empty(sounds.Cues);
            Assert.Empty(pad.Pulses);

            // Sounds on: one cue per moment, never two for the controller's own synthetic key.
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            Assert.Contains("ui-sounds", window.VisibleSettingIds);
            window.OpenSettingsSectionForTest("controls");
            Assert.Contains("ui-rumble", window.VisibleSettingIds);
            window.OpenSettingsSectionForTest("display");
            window.FindControl<ToggleSwitch>("UiSoundsCheck")!.IsChecked = true;
            Assert.True(store.Read().UiSounds);
            window.GoTo(AppPage.Home);
            sounds.Cues.Clear();

            window.FindControl<ToggleButton>("NavPlayButton")!.Focus();
            TapPad(window, pad, GamepadButton.DpadRight, ref ms);
            Assert.Equal([UiCue.Move], sounds.Cues);
            sounds.Cues.Clear();
            window.FindControl<ToggleButton>("NavSettingsButton")!.Focus();
            TapPad(window, pad, GamepadButton.South, ref ms);
            Assert.Equal([UiCue.Accept], sounds.Cues);
            sounds.Cues.Clear();
            TapPad(window, pad, GamepadButton.RightShoulder, ref ms);
            Assert.Equal([UiCue.Hub], sounds.Cues);
            sounds.Cues.Clear();
            window.GoTo(AppPage.EventGallery); // a sub-page (the Vault is a Pokémon tab since V200-14 step 2.5)
            TapPad(window, pad, GamepadButton.East, ref ms);
            Assert.Equal([UiCue.Back], sounds.Cues);
            sounds.Cues.Clear();
            TapPad(window, pad, GamepadButton.East, ref ms);
            Assert.Equal([UiCue.End], sounds.Cues);
            sounds.Cues.Clear();

            // A real key press cues too; typing in a text box stays silent.
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down, Source = window });
            Assert.Equal([UiCue.Move], sounds.Cues);
            sounds.Cues.Clear();
            Assert.Empty(pad.Pulses);

            // Rumble is its own toggle: pulses on accept, back, hub and end, none on a plain move.
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            window.FindControl<ToggleSwitch>("UiSoundsCheck")!.IsChecked = false;
            window.FindControl<ToggleSwitch>("UiRumbleCheck")!.IsChecked = true;
            Assert.True(store.Read().UiRumble);
            Assert.False(store.Read().UiSounds);
            window.GoTo(AppPage.Home);
            window.FindControl<ToggleButton>("NavPlayButton")!.Focus();
            TapPad(window, pad, GamepadButton.DpadRight, ref ms);
            Assert.Empty(pad.Pulses);
            TapPad(window, pad, GamepadButton.South, ref ms);
            TapPad(window, pad, GamepadButton.RightShoulder, ref ms);
            Assert.Equal(2, pad.Pulses.Count);
            Assert.Empty(sounds.Cues);

            // Comfortable keeps the player's own choice (V115 review S2); Classic switches both off.
            store.Update(p => p with { UiSounds = true });
            store.Choose(PlayStyle.Comfortable, "1.7.0");
            Assert.True(store.Read().UiSounds);
            Assert.True(store.Read().UiRumble);
            store.Choose(PlayStyle.Classic, "1.7.0");
            Assert.False(store.Read().UiSounds);
            Assert.False(store.Read().UiRumble);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task MenuSoundSettingsAreComfortFeaturesInTheDisplayGroup()
    {
        await Task.CompletedTask;
        foreach (var id in new[] { "ui-sounds", "ui-rumble" })
        {
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.All.Single(f => f.Id == id).Kind);
        }

        Assert.False(new AppPrefs().UiSounds);
        Assert.False(new AppPrefs().UiRumble);
    }

    [Theory]
    [InlineData("move")]
    [InlineData("accept")]
    [InlineData("back")]
    [InlineData("end")]
    [InlineData("hub")]
    public async Task EveryBundledMenuSoundIsReadableAs441kMono(string name)
    {
        await Session.Dispatch(() =>
        {
            using var file = AssetLoader.Open(new Uri($"avares://Tallgrass.App/Assets/Sounds/{name}.wav"));
            using var copy = new MemoryStream();
            file.CopyTo(copy);
            var samples = UiWav.ParseMono(copy.ToArray());
            Assert.NotNull(samples);
            Assert.InRange(samples!.Length, 200, UiWav.Rate);
            Assert.Contains(samples, s => s != 0);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowUiFeedbackTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowUiFeedbackSupport
{
    internal sealed class RumblePad : IGamepadSource
    {
        public HashSet<GamepadButton> Held { get; } = [];

        public List<int> Pulses { get; } = [];

        public IReadOnlySet<GamepadButton> Poll() => Held;

        public void Pulse(int milliseconds) => Pulses.Add(milliseconds);
    }
}
