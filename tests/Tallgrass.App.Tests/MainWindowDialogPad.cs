using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowGamepadSupport;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowPadKeyboardSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V133-2b: a controller works the Note and Cheat dialogs. D-pad moves focus, A on a text box opens the on-screen keyboard (when it is
/// on), A on a button presses it, B closes the keyboard and then cancels the dialog.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowDialogPadTests : HeadlessTestBase
{
    private static void DialogTap(DialogPad dialogPad, FakePad pad, GamepadButton button, ref int ms)
    {
        pad.Held.Add(button);
        dialogPad.Tick(TimeSpan.FromMilliseconds(ms += 50));
        pad.Held.Clear();
        dialogPad.Tick(TimeSpan.FromMilliseconds(ms += 50));
    }

    /// <summary>Shows the dialog with a pad attached and armed (a first tick with nothing held); counts how often it closed.</summary>
    private static (DialogPad Pad, FakePad Source, Func<int> Closed) PadDialog(Window dialog, bool keyboardOn)
    {
        var source = new FakePad();
        var pad = DialogPad.Attach(dialog, source, () => keyboardOn);
        var closed = 0;
        dialog.Closed += (_, _) => closed++;
        dialog.Show();
        pad.Tick(TimeSpan.Zero);
        return (pad, source, () => closed);
    }

    [Fact]
    public async Task ThePadWalksTheNoteDialogTypesWithTheKeyboardAndSavesAndCancels()
    {
        await Session.Dispatch(() =>
        {
            var dialog = new NoteWindow(NoteKind.Note, null, []);
            var (pad, source, closed) = PadDialog(dialog, keyboardOn: true);
            var ms = 0;

            DialogTap(pad, source, GamepadButton.DpadDown, ref ms); // first press only lands focus on the text box
            Assert.Same(dialog.TextBox, dialog.FocusManager!.GetFocusedElement());
            DialogTap(pad, source, GamepadButton.South, ref ms);
            Assert.True(pad.IsKeyboardOpen);

            DialogTap(pad, source, GamepadButton.South, ref ms); // q, capital at the start of a note
            DialogTap(pad, source, GamepadButton.DpadRight, ref ms);
            DialogTap(pad, source, GamepadButton.South, ref ms);
            Assert.Equal("Qw", dialog.TextBox.Text);
            Assert.True(dialog.SaveButton.IsEnabled);

            DialogTap(pad, source, GamepadButton.East, ref ms); // closes the keyboard only
            Assert.False(pad.IsKeyboardOpen);
            Assert.Equal(0, closed());
            Assert.Same(dialog.TextBox, dialog.FocusManager!.GetFocusedElement());

            DialogTap(pad, source, GamepadButton.DpadDown, ref ms);
            Assert.Same(dialog.SaveButton, dialog.FocusManager!.GetFocusedElement());
            DialogTap(pad, source, GamepadButton.South, ref ms); // Save closes the dialog
            Assert.Equal(1, closed());

            var cancelled = new NoteWindow(NoteKind.Note, null, []);
            var second = PadDialog(cancelled, keyboardOn: true);
            ms = 0;
            DialogTap(second.Pad, second.Source, GamepadButton.East, ref ms); // B with no keyboard cancels
            Assert.Equal(1, second.Closed());
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePadReachesEveryFieldAndButtonOfTheCheatDialog()
    {
        await Session.Dispatch(() =>
        {
            var dialog = new CheatWindow(GameSystem.GameBoyAdvance, null);
            var (pad, source, closed) = PadDialog(dialog, keyboardOn: true);
            var ms = 0;

            DialogTap(pad, source, GamepadButton.DpadDown, ref ms);
            Assert.Same(dialog.NameBox, dialog.FocusManager!.GetFocusedElement());
            DialogTap(pad, source, GamepadButton.South, ref ms);
            DialogTap(pad, source, GamepadButton.South, ref ms);
            Assert.Equal("Q", dialog.NameBox.Text);
            DialogTap(pad, source, GamepadButton.East, ref ms);

            DialogTap(pad, source, GamepadButton.DpadDown, ref ms);
            Assert.Same(dialog.CodeBox, dialog.FocusManager!.GetFocusedElement());
            DialogTap(pad, source, GamepadButton.South, ref ms);
            Assert.True(pad.IsKeyboardOpen, "the multi-line code box opens the keyboard too");
            DialogTap(pad, source, GamepadButton.East, ref ms);

            DialogTap(pad, source, GamepadButton.DpadDown, ref ms);
            Assert.IsType<ComboBox>(dialog.FocusManager!.GetFocusedElement());
            DialogTap(pad, source, GamepadButton.South, ref ms); // A opens the list, B shuts it without closing the dialog
            var types = dialog.GetLogicalDescendants().OfType<ComboBox>().Single();
            Assert.True(types.IsDropDownOpen);
            DialogTap(pad, source, GamepadButton.East, ref ms);
            Assert.False(types.IsDropDownOpen);
            Assert.Equal(0, closed());
            DialogTap(pad, source, GamepadButton.DpadDown, ref ms);
            var onButton = dialog.FocusManager!.GetFocusedElement() as Button;
            Assert.True(onButton is not null || dialog.SaveButton.IsEnabled == false, "Down from the type list reaches a button (Save is off while the code is empty)");
            Assert.Equal("Cancel", onButton?.Content);
            DialogTap(pad, source, GamepadButton.South, ref ms);
            Assert.Equal(1, closed());
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheDialogKeyboardStaysShutWhenOffAndAHeldButtonFromOpeningIsIgnored()
    {
        await Session.Dispatch(() =>
        {
            var off = new NoteWindow(NoteKind.Note, null, []);
            var (pad, source, closed) = PadDialog(off, keyboardOn: false);
            var ms = 0;
            DialogTap(pad, source, GamepadButton.DpadDown, ref ms);
            DialogTap(pad, source, GamepadButton.South, ref ms);
            Assert.False(pad.IsKeyboardOpen);
            Assert.Equal(0, closed());
            off.Close();

            // The A press that opened the dialog is still down when it appears: it must not press anything.
            var held = new NoteWindow(NoteKind.Note, null, []);
            var source2 = new FakePad();
            source2.Held.Add(GamepadButton.East);
            var pad2 = DialogPad.Attach(held, source2, () => true);
            var shut = 0;
            held.Closed += (_, _) => shut++;
            held.Show();
            pad2.Tick(TimeSpan.FromMilliseconds(50));
            Assert.Equal(0, shut);
            source2.Held.Clear();
            pad2.Tick(TimeSpan.FromMilliseconds(100));
            DialogTap(pad2, source2, GamepadButton.East, ref ms);
            Assert.Equal(1, shut);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheMainWindowAttachesThePadToTheDialogsItShows()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            var early = new NoteWindow(NoteKind.Note, null, []);
            Assert.Null(window.AttachDialogPad(early)); // no controller started: nothing to attach
            window.StartGamepad(new FakePad());
            var dialog = new NoteWindow(NoteKind.Note, null, []);
            var attached = window.AttachDialogPad(dialog);
            Assert.NotNull(attached);
            dialog.Show();
            attached.Tick(TimeSpan.Zero);
            Assert.False(attached.IsKeyboardOpen);
            dialog.Close();
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Renders each dialog with the keyboard open, Dark and Light. Saves PNGs to artifacts/V133-2b/after when TALLGRASS_SHOTS=1
    /// (headless render, not a real window; the dialogs are a fixed 520 wide, so there is no 1100/1500 pair).</summary>
    [Fact]
    public async Task TheDialogKeyboardDrawsInBothDialogsAndThemes()
    {
        var save = Environment.GetEnvironmentVariable("TALLGRASS_SHOTS") == "1";
        var outDir = Path.Combine(Path.GetDirectoryName(QaOutDir())!, "..", "artifacts", "V133-2b", "after");
        if (save)
        {
            Directory.CreateDirectory(outDir);
        }

        await Session.Dispatch(() =>
        {
            foreach (var theme in PadKeyboardThemes)
            {
                Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                var suffix = theme.ToString().ToLowerInvariant();
                var note = new NoteWindow(NoteKind.Note, null, []);
                var cheat = new CheatWindow(GameSystem.GameBoyAdvance, null);
                foreach (var (dialog, name) in new (Window, string)[] { (note, "note"), (cheat, "cheat") })
                {
                    var (pad, source, _) = PadDialog(dialog, keyboardOn: true);
                    var ms = 0;
                    DialogTap(pad, source, GamepadButton.DpadDown, ref ms);
                    DialogTap(pad, source, GamepadButton.South, ref ms);
                    Assert.True(pad.IsKeyboardOpen);
                    pad.Keyboard!.Step(0, 3);
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    var size = SaveQaFrame(dialog, save ? Path.Combine(outDir, $"dialog-{name}-keyboard-{suffix}.png") : Path.GetTempFileName());
                    Assert.True(size.Width >= 480 && size.Height > 300);
                    // The theme's generic Button padding once beat the key style and clipped the letters (V133-2b).
                    Assert.All(pad.Keyboard!.GetVisualDescendants().OfType<Button>(), k => Assert.True(k.Padding.Left <= 8 && k.Bounds.Height >= 48));
                    dialog.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
