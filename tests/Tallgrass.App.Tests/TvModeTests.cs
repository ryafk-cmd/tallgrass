using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowGamepadSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-4g3: the TV mode setting opens the TV screen over the window and a controller drives it. Runs on the shared headless session
///.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class TvModeTests : HeadlessTestBase
{
    [Fact]
    public async Task TvModeIsOffByDefaultAndTheSettingOpensAndClosesTheTvScreen()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            var store = new AppPrefsStore(library);

            Assert.False(store.Read().TvMode);
            Assert.False(window.IsTvOpen);
            window.GoTo(AppPage.Settings);
            var check = window.FindControl<ToggleSwitch>("TvModeCheck")!;
            Assert.False(check.IsChecked);

            check.IsChecked = true;
            Assert.True(store.Read().TvMode);
            Assert.True(window.IsTvOpen);
            Assert.False(window.FindControl<DockPanel>("MainRoot")!.IsVisible);
            Assert.True(window.FindControl<ContentControl>("TvHost")!.IsVisible);
            Assert.Equal(1, window.Tv!.CardCount);

            check.IsChecked = false;
            Assert.False(store.Read().TvMode);
            Assert.False(window.IsTvOpen);
            Assert.Equal(AppPage.Settings, window.CurrentPage); // the switch closes it and stays on Settings
            Assert.True(window.FindControl<DockPanel>("MainRoot")!.IsVisible);
            Assert.False(window.FindControl<ContentControl>("TvHost")!.IsVisible);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ControllerAndKeysDriveTheTvScreenAndBLeavesIt()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            var pad = new FakePad();
            window.StartGamepad(pad);
            var ms = 0;

            // With the setting off F11 does nothing; the pad works the normal window.
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F11 });
            Assert.False(window.IsTvOpen);

            window.GoTo(AppPage.Pokemon);
            window.OpenTv();
            Assert.True(window.IsTvOpen);
            var page = window.CurrentPage;

            // V200-17: Up/Down and the shoulders move between the rows, Left/Right in a row; never the window's focus or hub.
            Tap(window, pad, GamepadButton.DpadDown, ref ms);
            Assert.Equal("GB", window.Tv!.CheckedPill); // Down: All -> the first console with games
            Tap(window, pad, GamepadButton.DpadUp, ref ms);
            Assert.Equal("All", window.Tv!.CheckedPill);
            Tap(window, pad, GamepadButton.DpadRight, ref ms);
            Tap(window, pad, GamepadButton.RightShoulder, ref ms);
            Assert.Equal(page, window.CurrentPage);
            Assert.True(window.IsTvOpen);
            Assert.Equal("GB", window.Tv!.CheckedPill); // RB: All -> the first console with games
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Up });
            Assert.Equal("All", window.Tv!.CheckedPill); // the arrow keys do the same
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down });
            Assert.Equal("GB", window.Tv!.CheckedPill);

            // B leaves the TV screen and puts the window back.
            Tap(window, pad, GamepadButton.East, ref ms);
            Assert.False(window.IsTvOpen);
            Assert.True(window.FindControl<DockPanel>("MainRoot")!.IsVisible);
            Assert.Equal(AppPage.Home, window.CurrentPage); // V200-14 step 2.7: Back from TV lands on Home

            // F11 opens it when the setting is on, and Esc or F11 closes it.
            new AppPrefsStore(library).SetTvMode(true);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F11 });
            Assert.True(window.IsTvOpen);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Assert.False(window.IsTvOpen);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>A fake controller that reports itself as connected (the plain FakePad reports none, so it never triggers the offer).</summary>
    private sealed class ConnectedPad : IGamepadSource
    {
        public HashSet<GamepadButton> Held { get; } = [];

        public bool Connected { get; set; } = true;

        public IReadOnlySet<GamepadButton> Poll() => Held;

        public int PadCount => Connected ? 1 : 0;

        public IReadOnlyList<string> PadNames => Connected ? ["Xbox Controller"] : [];
    }

    private static void Tick(MainWindow window, ConnectedPad pad, ref int ms, GamepadButton? press = null)
    {
        if (press is { } button) pad.Held.Add(button);
        window.GamepadTick(TimeSpan.FromMilliseconds(ms += 50));
        pad.Held.Clear();
        window.GamepadTick(TimeSpan.FromMilliseconds(ms += 50));
    }

    /// <summary>V200-17 (06-experience.md change 6): the first time a controller is found, the toast offers Big Picture once; Start opens
    /// it. No pad, or TV mode already on: no offer; offered once means never again, even after a restart.</summary>
    [Fact]
    public async Task AFoundControllerIsOfferedBigPictureOnceAndStartOpensIt()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            var pad = new ConnectedPad { Connected = false };
            window.StartGamepad(pad);
            var ms = 0;

            Tick(window, pad, ref ms);
            Assert.False(window.BigPictureOfferShowing); // no controller, no offer

            pad.Connected = true;
            Tick(window, pad, ref ms);
            Assert.True(window.BigPictureOfferShowing);
            Assert.Equal(MainWindow.BigPictureOfferText, window.FindControl<TextBlock>("StatusText")!.Text);
            Assert.True(new AppPrefsStore(library).Read().BigPictureOffered);
            Assert.False(window.IsTvOpen);

            Tick(window, pad, ref ms, GamepadButton.Start);
            Assert.True(window.IsTvOpen);
            Assert.False(window.BigPictureOfferShowing);
            Assert.False(new AppPrefsStore(library).Read().TvMode); // a one-off visit: the setting is the player's to change
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            window.Close();

            // Offered once: a new window (a restart) with the pad still in never offers again.
            var again = new MainWindow(library, _ => { });
            again.Show();
            var pad2 = new ConnectedPad();
            again.StartGamepad(pad2);
            Tick(again, pad2, ref ms);
            Assert.False(again.BigPictureOfferShowing);
            again.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheOfferIsSkippedWithTvModeOnAndItsButtonOpensBigPictureAndGoesWithTheToast()
    {
        await Session.Dispatch(() =>
        {
            var tvOn = NewLibraryWithOneRedGame();
            new AppPrefsStore(tvOn).SetTvMode(true);
            var window = new MainWindow(tvOn, _ => { });
            window.Show();
            window.CloseTv();
            var pad = new ConnectedPad();
            window.StartGamepad(pad);
            var ms = 0;
            Tick(window, pad, ref ms);
            Assert.False(window.BigPictureOfferShowing); // TV mode is already on: nothing to offer
            window.Close();

            var library = NewLibraryWithOneRedGame();
            var plain = new MainWindow(library, _ => { });
            plain.Show();
            plain.OfferBigPicture();
            Assert.True(plain.BigPictureOfferShowing);
            plain.ShowStatus("Saved.");
            Assert.False(plain.BigPictureOfferShowing); // another message replaces the line: the button goes with it

            plain.OfferBigPicture();
            var button = plain.FindControl<Button>("BigPictureOfferButton")!;
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(plain.IsTvOpen);
            Assert.False(plain.BigPictureOfferShowing);
            plain.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V200-17 step 4 picture: the pad offer toast at 1920x1080, Dark and Light (headless: a real window needs a real controller
    /// for the offer). Saves PNGs to artifacts/V200-17/final/headless only when TALLGRASS_SHOTS=1; otherwise it just draws them.</summary>
    [Fact]
    public async Task TheOfferToastDrawsAtTenEightyInBothThemes()
    {
        var save = Environment.GetEnvironmentVariable("TALLGRASS_SHOTS") == "1";
        var outDir = Path.Combine(Path.GetDirectoryName(MainWindowQaPicturesSupport.QaOutDir())!, "..", "artifacts", "V200-17", "final", "headless");
        if (save)
        {
            Directory.CreateDirectory(outDir);
        }

        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var window = new MainWindow(MainWindowQaPicturesSupport.QaSampleLibrary(theme), _ => { }) { Width = 1920, Height = 1080 };
                window.FreezeClockForTest("9:41 AM");
                window.Show();
                Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                window.OfferBigPicture();
                Assert.True(window.BigPictureOfferShowing);
                var path = save ? Path.Combine(outDir, $"offer-toast-1920-{theme.ToString().ToLowerInvariant()}.png") : Path.GetTempFileName();
                var size = MainWindowQaPicturesSupport.SaveQaFrame(window, path);
                Assert.Equal((1920, 1080), (size.Width, size.Height));
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BigPictureLaunchPassesFullscreenAndDesktopLaunchDoesNot()
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var desktopLaunches = 0;
            List<IReadOnlyList<string>> argsLaunches = [];
            var launcher = new GameLauncher(
                _ => { desktopLaunches++; return () => false; },
                debounce: TimeSpan.Zero)
            {
                StartWithArgs = (_, extra) => { argsLaunches.Add(extra); return () => false; },
            };

            var window = new MainWindow(library, launcher);
            window.Show();

            // Desktop launch stays windowed (no --fullscreen)
            window.LaunchForTest(entry);
            Assert.Equal(1, desktopLaunches);
            Assert.Empty(argsLaunches);

            // Big Picture launch passes --fullscreen
            window.OpenTv();
            Assert.True(window.IsTvOpen);
            window.Tv!.PlaySelected();
            Assert.Equal(1, desktopLaunches);
            var passed = Assert.Single(argsLaunches);
            Assert.Contains("--fullscreen", passed);

            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
