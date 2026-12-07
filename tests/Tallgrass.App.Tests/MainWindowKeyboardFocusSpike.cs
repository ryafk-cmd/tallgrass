using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V133-1: spike for the on-screen keyboard. Can a pad-driven popup type into an Avalonia 12 TextBox without losing focus, caret or selection?</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowKeyboardFocusSpikeTests : HeadlessTestBase
{
    private static void TypeInto(TextBox box, string text) =>
        box.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text, Source = box });

    private static void KeyInto(TextBox box, Key key) =>
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = box });

    [Fact]
    public async Task TextBoxTakesPadTextWhileKeepingFocusCaretAndSelection()
    {
        await Session.Dispatch(() =>
        {
            var box = new TextBox { Text = "Hello world", MaxLength = 14 };
            var key = new Button { Content = "A", Focusable = false };
            var window = new Window { Content = new StackPanel { Children = { box, key } } };
            window.Show();
            box.Focus();
            Assert.Same(box, window.FocusManager!.GetFocusedElement());

            // IME off while the keyboard is up, so Windows' own text panel does not open over ours.
            InputMethod.SetIsInputMethodEnabled(box, false);
            Assert.False(InputMethod.GetIsInputMethodEnabled(box));

            // Route 1 (virtual cursor): the box keeps focus and the keyboard raises the same events a physical keyboard would.
            box.SelectionStart = 6;
            box.SelectionEnd = 11; // "world"
            TypeInto(box, "T");
            Assert.Equal("Hello T", box.Text);
            Assert.Equal(7, box.CaretIndex);
            Assert.Equal(box.SelectionStart, box.SelectionEnd);

            KeyInto(box, Key.Back);
            Assert.Equal("Hello ", box.Text);
            Assert.Equal(6, box.CaretIndex);

            // Caret in the middle: text goes in at the caret, not at the end.
            box.CaretIndex = 2;
            TypeInto(box, "XY");
            Assert.Equal("HeXYllo ", box.Text);
            Assert.Equal(4, box.CaretIndex);

            // MaxLength is honoured by the real input path (a name box with a 14 character cap).
            box.CaretIndex = box.Text!.Length;
            TypeInto(box, "123456789");
            Assert.True(box.Text!.Length <= 14);

            Assert.Same(box, window.FocusManager!.GetFocusedElement());
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TextBoxKeepsCaretAndSelectionWhenAKeyboardPopupTakesFocusAndGivesItBack()
    {
        await Session.Dispatch(() =>
        {
            // Finding: by default a TextBox that loses focus drops its selection (SelectionEnd -> 0); the keyboard sets this to false.
            var box = new TextBox { Text = "Route 101", ClearSelectionOnLostFocus = false };
            var key = new Button { Content = "A" };
            var window = new Window { Content = new StackPanel { Children = { box, key } } };
            window.Show();
            box.Focus();
            box.SelectionStart = 0;
            box.SelectionEnd = 5; // "Route"

            // Route 2 (own focus): a popup key takes focus so the D-pad can walk the keys.
            key.Focus();
            Assert.Same(key, window.FocusManager!.GetFocusedElement());
            Assert.Equal("Route 101", box.Text);
            Assert.Equal(0, box.SelectionStart);
            Assert.Equal(5, box.SelectionEnd);

            // The key types into the box it was opened for, then returns focus.
            TypeInto(box, "Cave");
            Assert.Equal("Cave 101", box.Text);
            Assert.Equal(4, box.CaretIndex);
            box.Focus();
            Assert.Same(box, window.FocusManager!.GetFocusedElement());
            Assert.Equal(4, box.CaretIndex);
            Assert.Equal("Cave 101", box.Text);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TextBoxDropsItsSelectionOnLostFocusUnlessToldNotTo()
    {
        await Session.Dispatch(() =>
        {
            var box = new TextBox { Text = "Route 101" };
            var other = new Button();
            var window = new Window { Content = new StackPanel { Children = { box, other } } };
            window.Show();
            box.Focus();
            box.SelectionStart = 0;
            box.SelectionEnd = 5;
            other.Focus();
            Assert.Equal(box.SelectionStart, box.SelectionEnd);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PopupKeyWithoutFocusDoesNotStealFocusFromTheTextBox()
    {
        await Session.Dispatch(() =>
        {
            var box = new TextBox { Text = "ab" };
            var presses = 0;
            var key = new Button { Content = "c", Focusable = false };
            key.Click += (_, _) =>
            {
                presses++;
                TypeInto(box, "c");
            };
            var window = new Window { Content = new StackPanel { Children = { box, key } } };
            window.Show();
            box.Focus();
            box.CaretIndex = 2;

            key.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, presses);
            Assert.Equal("abc", box.Text);
            Assert.Same(box, window.FocusManager!.GetFocusedElement());
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
