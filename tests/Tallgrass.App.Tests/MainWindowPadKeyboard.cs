using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowGamepadSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowPadKeyboardSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V133-2: the on-screen keyboard. A on a text box opens it when the setting is on; the D-pad walks keys, A types, Y deletes, B closes.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowPadKeyboardTests : HeadlessTestBase
{
    private static (MainWindow Window, FakePad Pad, TextBox Box, AppPrefsStore Store) PadKeyboardWindow(bool? setting, bool tv = false)
    {
        var library = NewLibraryWithOneRedGame();
        var store = new AppPrefsStore(library);
        store.Save(AppPrefs.For(PlayStyle.Classic, "1.7.0") with { OnScreenKeyboard = setting, TvMode = tv });
        var window = new MainWindow(library, _ => { });
        window.Show();
        window.GoTo(AppPage.Home);
        var pad = new FakePad();
        window.StartGamepad(pad);
        var box = window.FindControl<TextBox>("SearchBox")!;
        box.Focus();
        return (window, pad, box, store);
    }

    [Fact]
    public async Task PadKeyboardOpensOnAWhenSettingIsOnAndNotWhenOff()
    {
        await Session.Dispatch(() =>
        {
            var off = PadKeyboardWindow(false);
            var ms = 0;
            Tap(off.Window, off.Pad, GamepadButton.South, ref ms);
            Assert.False(off.Window.IsPadKeyboardOpen);
            off.Window.Close();

            var on = PadKeyboardWindow(true);
            ms = 0;
            Tap(on.Window, on.Pad, GamepadButton.South, ref ms);
            Assert.True(on.Window.IsPadKeyboardOpen);
            Assert.True(on.Window.FindControl<Panel>("PadKeyboardHost")!.IsVisible);
            on.Window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PadKeyboardDefaultFollowsTvModeAndAnExplicitChoiceWins()
    {
        await Session.Dispatch(() =>
        {
            Assert.False(AppPrefs.For(PlayStyle.Classic, "1.7.0").OnScreenKeyboardOn());
            Assert.True((AppPrefs.For(PlayStyle.Classic, "1.7.0") with { TvMode = true }).OnScreenKeyboardOn());
            Assert.False((AppPrefs.For(PlayStyle.Classic, "1.7.0") with { TvMode = true, OnScreenKeyboard = false }).OnScreenKeyboardOn());

            var tv = PadKeyboardWindow(null, tv: true);
            tv.Window.CloseTv(); // TV mode starts on the TV screen; the keyboard is for the normal pages it leads to
            tv.Box.Focus();
            var ms = 0;
            Tap(tv.Window, tv.Pad, GamepadButton.South, ref ms);
            Assert.True(tv.Window.IsPadKeyboardOpen);
            tv.Window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PadKeyboardWalksTypesDeletesShiftsAndClosesWithFocusBack()
    {
        await Session.Dispatch(() =>
        {
            var (window, pad, box, _) = PadKeyboardWindow(true);
            var ms = 0;
            Tap(window, pad, GamepadButton.South, ref ms);
            var keys = window.PadKeyboard!;
            Assert.Equal("q", keys.CurrentValue);
            Assert.True(keys.Shifted); // empty box: capital first

            Tap(window, pad, GamepadButton.South, ref ms);
            Assert.Equal("Q", box.Text);
            Assert.False(keys.Shifted);

            Tap(window, pad, GamepadButton.DpadRight, ref ms);
            Assert.Equal("w", keys.CurrentValue);
            Tap(window, pad, GamepadButton.South, ref ms);
            Assert.Equal("Qw", box.Text);

            Tap(window, pad, GamepadButton.DpadLeft, ref ms);
            Tap(window, pad, GamepadButton.DpadLeft, ref ms);
            Assert.Equal("p", keys.CurrentValue); // wraps along the row

            Tap(window, pad, GamepadButton.North, ref ms); // Y = delete
            Assert.Equal("Q", box.Text);

            Tap(window, pad, GamepadButton.RightShoulder, ref ms);
            Assert.True(keys.Shifted);
            Tap(window, pad, GamepadButton.LeftShoulder, ref ms);
            Assert.False(keys.Shifted);

            // Down from the letter rows reaches the bottom row; B closes with focus back in the box.
            for (var i = 0; i < 3; i++)
            {
                Tap(window, pad, GamepadButton.DpadDown, ref ms);
            }

            Assert.True(keys.CurrentValue.Length > 1); // a bottom-row key: shift, space, back or done
            Tap(window, pad, GamepadButton.East, ref ms);
            Assert.False(window.IsPadKeyboardOpen);
            Assert.Same(box, window.FocusManager!.GetFocusedElement());
            Assert.Equal("Q", box.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PadKeyboardFirstKeyReplacesSelectionAndReleaseRestoresTheBox()
    {
        await Session.Dispatch(() =>
        {
            var (window, pad, box, _) = PadKeyboardWindow(true);
            box.Text = "Route 101";
            box.SelectionStart = 0;
            box.SelectionEnd = 5;
            var keptBefore = box.ClearSelectionOnLostFocus;
            var ms = 0;
            Tap(window, pad, GamepadButton.South, ref ms);
            Assert.False(box.ClearSelectionOnLostFocus);
            Assert.False(Avalonia.Input.InputMethod.GetIsInputMethodEnabled(box));

            Tap(window, pad, GamepadButton.South, ref ms);
            Assert.Equal("Q 101", box.Text);

            window.ClosePadKeyboard();
            Assert.Equal(keptBefore, box.ClearSelectionOnLostFocus);
            Assert.True(Avalonia.Input.InputMethod.GetIsInputMethodEnabled(box));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PadKeyboardSettingIsInControlsAndSavesAndEscCloses()
    {
        await Session.Dispatch(() =>
        {
            var (window, _, box, store) = PadKeyboardWindow(false);
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("controls");
            Assert.Contains("on-screen-keyboard", window.VisibleSettingIds);
            var check = window.FindControl<ToggleSwitch>("OnScreenKeyboardCheck")!;
            Assert.False(check.IsChecked);
            check.IsChecked = true;
            Assert.True(store.Read().OnScreenKeyboard);
            Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.All.Single(f => f.Id == "on-screen-keyboard").Kind);

            store.Choose(PlayStyle.Comfortable, "1.7.0");
            Assert.True(store.Read().OnScreenKeyboard);
            store.ResetToClassic();
            Assert.Null(store.Read().OnScreenKeyboard);

            store.Update(p => p with { OnScreenKeyboard = true });
            window.GoTo(AppPage.Home);
            box.Focus();
            Assert.True(window.OpenPadKeyboard(box));
            Assert.True(window.IsPadKeyboardOpen);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = window });
            Assert.False(window.IsPadKeyboardOpen);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

public sealed partial class MainWindowPadKeyboardTests
{
    private static readonly int[] PadKeyboardWidths = [1100, 1500];
    /// <summary>Renders the open keyboard over the Library search at 1100 and 1500 wide, Dark and Light. Saves PNGs to artifacts/V133-2/after
    /// when TALLGRASS_SHOTS=1 (headless render, not a real window); always checks the frame is not blank.</summary>
    [Fact]
    public async Task PadKeyboardDrawsOverTheLibrarySearchInBothThemesAndWidths()
    {
        var save = Environment.GetEnvironmentVariable("TALLGRASS_SHOTS") == "1";
        var outDir = Path.Combine(Path.GetDirectoryName(QaOutDir())!, "..", "artifacts", "V133-2", "after");
        if (save)
        {
            Directory.CreateDirectory(outDir);
        }

        await Session.Dispatch(() =>
        {
            foreach (var theme in PadKeyboardThemes)
            {
                foreach (var width in PadKeyboardWidths)
                {
                    var library = QaSampleLibrary(theme);
                    new AppPrefsStore(library).Update(p => p with { OnScreenKeyboard = true });
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = 800 };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    var box = window.FindControl<TextBox>("SearchBox")!;
                    box.Text = "Pokémon C";
                    box.Focus();
                    box.CaretIndex = box.Text.Length;
                    Assert.True(window.OpenPadKeyboard(box));
                    window.PadKeyboard!.Step(0, 3);
                    var name = $"pad-keyboard-{width}-{theme.ToString().ToLowerInvariant()}.png";
                    var size = SaveQaFrame(window, save ? Path.Combine(outDir, name) : Path.GetTempFileName());
                    Assert.True(size.Width >= width);
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowPadKeyboardTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowPadKeyboardSupport
{
    internal static readonly ThemeChoice[] PadKeyboardThemes = [ThemeChoice.Dark, ThemeChoice.Light];
}
