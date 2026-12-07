using Avalonia.Input;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowGamepadSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-17 step 2: A in Big Picture launches the focused game once and fades the screen out (a cut under Reduce motion);
/// when the Player ends, Big Picture is back on the same row and cover; the focus tick and select sounds play in Big Picture until the
/// player turns Menu sounds off. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class BigPictureLaunchTests : HeadlessTestBase
{
    private sealed class CueRecorder : IUiSoundSink
    {
        public List<UiCue> Cues { get; } = [];

        public void Play(UiCue cue) => Cues.Add(cue);
    }

    private static void Key(MainWindow window, Key key) =>
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = window });

    [Fact]
    public async Task APlaysTheFocusedGameOnceAndTheGameEndingBringsBigPictureBackOnTheSameRowAndCover()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var launched = new List<LibraryEntry>();
            var window = new MainWindow(library, launched.Add);
            window.Show();
            window.OpenTv();
            var tv = window.Tv!;
            tv.StepConsole(1);
            tv.StepConsole(1);
            tv.Step(1);
            Assert.Equal("GBC", tv.CheckedPill);
            Assert.Equal(1, tv.Shelf.Index); // the second GBC cover: Crystal Legacy
            var entry = tv.Shelf.Selected!;
            Assert.False(tv.Launching);

            Key(window, Avalonia.Input.Key.Enter);
            Assert.Equal([entry.LibraryFileName], launched.Select(e => e.LibraryFileName));
            Assert.True(tv.Launching); // faded out while the game runs

            window.TvPlayerEnded(entry);
            var back = window.Tv!;
            Assert.True(window.IsTvOpen);
            Assert.NotSame(tv, back); // built again, so the play facts are fresh
            Assert.False(back.Launching);
            Assert.Equal("GBC", back.CheckedPill);
            Assert.Equal(entry.LibraryFileName, back.Shelf.Selected!.LibraryFileName);
            Assert.Single(launched); // the return never starts the game again

            window.TvPlayerEnded(entry);
            Assert.Same(back, window.Tv); // only once per launch

            // Big Picture left while the game runs: its end leaves the desktop alone.
            Key(window, Avalonia.Input.Key.Enter);
            Assert.Equal(2, launched.Count);
            Key(window, Avalonia.Input.Key.Escape);
            Assert.False(window.IsTvOpen);
            window.TvPlayerEnded(entry);
            Assert.False(window.IsTvOpen);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AFailedLaunchKeepsBigPictureShowing()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var window = new MainWindow(library, new GameLauncher(_ => throw new IOException("no player"), debounce: TimeSpan.Zero));
            window.Show();
            window.OpenTv();
            Key(window, Avalonia.Input.Key.Enter);
            Assert.True(window.IsTvOpen);
            Assert.False(window.Tv!.Launching);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheLaunchFadeIs200MsAndACutUnderReduceMotion()
    {
        await Session.Dispatch(() =>
        {
            var pageFade = PageFade.Enabled;
            PageFade.Enabled = true;
            try
            {
                var library = QaSampleLibrary(ThemeChoice.Dark);
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.OpenTv();
                var tv = window.Tv!;
                Assert.Equal(TimeSpan.FromMilliseconds(200), tv.LaunchFade);

                MainWindow.ApplyReduceMotion(true);
                Assert.Equal(TimeSpan.Zero, tv.LaunchFade);
                Key(window, Avalonia.Input.Key.Enter);
                Assert.True(tv.Launching);
                var root = (Avalonia.Controls.Control)((Avalonia.Controls.ThemeVariantScope)tv.Child!).Child!;
                Assert.Null(root.Transitions); // a cut: no transition, already transparent
                Assert.Equal(0, root.Opacity);
                window.Close();
            }
            finally
            {
                PageFade.Enabled = pageFade;
                MainWindow.ApplyReduceMotion(false);
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task BigPicturePlaysTheFocusTickAndSelectSoundsUntilMenuSoundsAreTurnedOff()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var store = new AppPrefsStore(library);
            var window = new MainWindow(library, _ => { });
            window.Show();
            var sounds = new CueRecorder();
            var pad = new FakePad();
            window.StartUiSounds(sounds);
            window.StartGamepad(pad);
            var ms = 0;
            Assert.False(store.Read().UiSounds); // the desktop switch is off by default

            window.OpenTv();
            Key(window, Avalonia.Input.Key.Right);
            Tap(window, pad, GamepadButton.DpadRight, ref ms);
            Key(window, Avalonia.Input.Key.Enter);
            Assert.Equal([UiCue.Move, UiCue.Move, UiCue.Accept], sounds.Cues);

            Tap(window, pad, GamepadButton.East, ref ms); // B leaves Big Picture; its Back sound is still Big Picture's
            Assert.False(window.IsTvOpen);
            Assert.Equal(UiCue.Back, sounds.Cues[^1]);

            sounds.Cues.Clear();
            Key(window, Avalonia.Input.Key.Tab); // the desktop stays silent
            Assert.Empty(sounds.Cues);

            store.Update(p => p with { UiSounds = false, UiSoundsChosen = true }); // the player turned Menu sounds off
            window.OpenTv();
            Key(window, Avalonia.Input.Key.Right);
            Tap(window, pad, GamepadButton.DpadRight, ref ms);
            Assert.Empty(sounds.Cues);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
