using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowUiFeedbackSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-S4: the idle screensaver. Off by default; once the chosen idle time passes it shows the player's captures, any input ends it
/// (and is swallowed), and it never starts over a running game, an open dialog or an empty Screenshots folder.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowScreensaverTests : HeadlessTestBase
{
    private static void AddCapture(string library, string game, int second)
    {
        var folder = ScreenshotsFolder.Path(library);
        Directory.CreateDirectory(folder);
        var rgb = new byte[8 * 8 * 3];
        Array.Fill(rgb, (byte)(40 + second * 10));
        File.WriteAllBytes(Path.Combine(folder, ScreenshotsFolder.FileName(game, new DateTime(2026, 10, 3, 21, 5, second))), PngWriter.Write(rgb, 8, 8));
    }

    [Fact]
    public async Task ScreensaverShowsCapturesAfterTheIdleTimeAndAnyInputEndsIt()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            AddCapture(library, "Pokemon Red", 1);
            AddCapture(library, "Pokemon Gold", 2);
            var store = new AppPrefsStore(library);
            store.SetExtra("screensaver", true); // V200-6: the screensaver row shows only while its Extra is on
            var window = new MainWindow(library, _ => { });
            window.Show();
            var pad = new RumblePad();
            window.StartGamepad(pad);
            var t0 = DateTimeOffset.Now;
            Assert.Equal(0, store.Read().ScreensaverMinutes);

            // Off by default: a long idle time shows nothing.
            window.ScreensaverTick(t0.AddHours(3));
            Assert.False(window.IsScreensaverOpen);

            // Chosen in Settings: saved, and not shown before the time is up.
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            Assert.Contains("screensaver", window.VisibleSettingIds);
            var combo = window.FindControl<ComboBox>("ScreensaverCombo")!;
            Assert.Equal(["Off", "5 minutes", "10 minutes", "20 minutes"], combo.Items.Cast<string>().ToList());
            combo.SelectedIndex = 1;
            Assert.Equal(5, store.Read().ScreensaverMinutes);
            var now = DateTimeOffset.Now;
            window.ScreensaverTick(now.AddMinutes(4));
            Assert.False(window.IsScreensaverOpen);

            // Idle time up: a capture shows with its game name; slides change after the slide time.
            window.ScreensaverTick(now.AddMinutes(5).AddSeconds(1));
            Assert.True(window.IsScreensaverOpen);
            var first = window.ScreensaverCaptionForTest;
            Assert.True(first is "Pokemon Red" or "Pokemon Gold");
            window.ScreensaverTick(now.AddMinutes(5).AddSeconds(2));
            Assert.Equal(first, window.ScreensaverCaptionForTest);
            window.ScreensaverTick(now.AddMinutes(5).AddSeconds(2 + Screensaver.SlideSeconds));
            Assert.NotEqual(first, window.ScreensaverCaptionForTest);

            // A key press ends it and does nothing else (the Settings page is still the page).
            var key = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down, Source = window };
            window.RaiseEvent(key);
            Assert.False(window.IsScreensaverOpen);
            Assert.True(key.Handled);

            // The idle clock restarted: not again straight away; a controller button ends the next one.
            window.ScreensaverTick(DateTimeOffset.Now.AddMinutes(1));
            Assert.False(window.IsScreensaverOpen);
            window.ScreensaverTick(DateTimeOffset.Now.AddMinutes(5).AddSeconds(5));
            Assert.True(window.IsScreensaverOpen);
            pad.Held.Add(GamepadButton.South);
            window.GamepadTick(TimeSpan.FromMilliseconds(100));
            pad.Held.Clear();
            Assert.False(window.IsScreensaverOpen);

            // Off again closes nothing new and shows nothing.
            combo.SelectedIndex = 0;
            Assert.Equal(0, store.Read().ScreensaverMinutes);
            window.ScreensaverTick(DateTimeOffset.Now.AddHours(1));
            Assert.False(window.IsScreensaverOpen);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ScreensaverWaitsForAGameAndStaysAwayWithNoCaptures()
    {
        await Session.Dispatch(() =>
        {
            var empty = QaSampleLibrary(ThemeChoice.Dark);
            new AppPrefsStore(empty).SetScreensaverMinutes(5);
            var window = new MainWindow(empty, _ => { });
            window.Show();
            window.ScreensaverTick(DateTimeOffset.Now.AddHours(1));
            Assert.False(window.IsScreensaverOpen); // nothing in the Screenshots folder
            window.Close();

            var library = QaSampleLibrary(ThemeChoice.Dark);
            AddCapture(library, "Pokemon Red", 1);
            new AppPrefsStore(library).SetScreensaverMinutes(5);
            var running = true;
            var busy = new MainWindow(library, _ => { }) { _gameRunningOverride = () => running };
            busy.Show();
            busy.ScreensaverTick(DateTimeOffset.Now.AddMinutes(30));
            Assert.False(busy.IsScreensaverOpen); // a game is running
            running = false;
            busy.ScreensaverTick(DateTimeOffset.Now.AddMinutes(31));
            Assert.False(busy.IsScreensaverOpen); // the game just ended: the idle clock restarted at the last check
            busy.ScreensaverTick(DateTimeOffset.Now.AddMinutes(36));
            Assert.True(busy.IsScreensaverOpen);
            busy.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Writes the real-window pictures the V115-S4 rubric is scored from: the Settings row and the overlay, Dark and Light.</summary>
    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task ScreensaverPicturesAreWritten()
    {
        var outDir = Directory.CreateDirectory(Path.Combine(QaOutDir(), "..", "..", "artifacts", "V115-S4")).FullName;
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                var name = theme.ToString().ToLowerInvariant();
                var library = QaSampleLibrary(theme);
                var folder = ScreenshotsFolder.Path(library);
                Directory.CreateDirectory(folder);
                const int w = 480, h = 432; // a Game Boy frame at 3x
                var rgb = new byte[w * h * 3];
                for (var y = 0; y < h; y++)
                {
                    for (var x = 0; x < w; x++)
                    {
                        var i = (y * w + x) * 3;
                        rgb[i] = (byte)(60 + x * 120 / w);
                        rgb[i + 1] = (byte)(120 + y * 100 / h);
                        rgb[i + 2] = (byte)(90 + (x + y) % 40);
                    }
                }

                File.WriteAllBytes(Path.Combine(folder, ScreenshotsFolder.FileName("Pokemon Crystal Version", new DateTime(2026, 10, 3, 21, 5, 1))), PngWriter.Write(rgb, w, h));
                new AppPrefsStore(library).SetScreensaverMinutes(5);
                var window = new MainWindow(library, _ => { }) { Width = 1100, Height = 720 };
                window.UseVersionForTest("1.7.0");
                window.FreezeClockForTest("9:41 AM");
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("display");
                SaveQaFrame(window, Path.Combine(outDir, $"after-settings-display-1100-{name}.png"));
                window.FindControl<Border>("ScreensaverRow")!.BringIntoView();
                SaveQaFrame(window, Path.Combine(outDir, $"after-settings-saver-row-1100-{name}.png"));
                window.ScreensaverTick(DateTimeOffset.Now.AddMinutes(6));
                Assert.True(window.IsScreensaverOpen);
                SaveQaFrame(window, Path.Combine(outDir, $"after-saver-1100-{name}.png"));
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ScreensaverIsAComfortSettingThatClassicLeavesOff()
    {
        await Task.CompletedTask;
        Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.All.Single(f => f.Id == "screensaver").Kind);
        Assert.Equal(0, new AppPrefs().ScreensaverMinutes);
        var library = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-saver-").FullName, "library");
        var store = new AppPrefsStore(library);
        store.SetScreensaverMinutes(10);
        Assert.Equal(10, store.Read().ScreensaverMinutes);
        store.SetScreensaverMinutes(1); // not an offered time
        Assert.Equal(0, store.Read().ScreensaverMinutes);
        store.SetScreensaverMinutes(20);
        store.ResetToClassic();
        Assert.Equal(0, store.Read().ScreensaverMinutes);
        store.SetScreensaverMinutes(20);
        store.Choose(PlayStyle.Comfortable, "1.15.0");
        Assert.Equal(20, store.Read().ScreensaverMinutes);
        store.Choose(PlayStyle.Classic, "1.15.0");
        Assert.Equal(0, store.Read().ScreensaverMinutes);
    }
}
