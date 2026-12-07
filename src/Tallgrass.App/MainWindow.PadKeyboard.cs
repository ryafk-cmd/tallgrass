using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V133-2: the on-screen keyboard. A on a focused text box opens <see cref="PadKeyboardView"/> over the window when the setting is on
/// (TV mode turns it on by itself). While it is open it owns the pad: D-pad chooses a key, A types, Y deletes, the shoulders flip Shift, B closes.
/// The running logic is <see cref="PadKeyboardController"/>; the Note and Cheat dialogs run their own (<see cref="DialogPad"/>, task V133-2b).</summary>
public partial class MainWindow
{
    private PadKeyboardController? _padKeys;

    private PadKeyboardController PadKeys => _padKeys ??= new PadKeyboardController(PadKeyboardHost, RaiseFromPad);

    internal bool IsPadKeyboardOpen => _padKeys?.IsOpen == true;

    internal PadKeyboardView? PadKeyboard => _padKeys?.View;

    /// <summary>Opens the keyboard for <paramref name="box"/>. False when the setting is off, the box is read-only or the TV screen is showing.</summary>
    internal bool OpenPadKeyboard(TextBox box)
    {
        if (IsPadKeyboardOpen)
        {
            return true;
        }

        return ReadPrefs().OnScreenKeyboardOn() && _tvView is null && PadKeys.Open(box);
    }

    /// <summary>Task V133-2b: lets the controller work a dialog this window is about to show (the window itself stops polling while it is inactive).</summary>
    internal DialogPad? AttachDialogPad(Window dialog) => _gamepad is { } pad
        ? DialogPad.Attach(dialog, pad, () => ReadPrefs().OnScreenKeyboardOn(), cue => Cue(cue, fromPad: true))
        : null;

    /// <summary>Closes the keyboard and puts focus back in the box, caret where it was.</summary>
    internal void ClosePadKeyboard() => _padKeys?.Close();

    private bool PadKeyboardApply(NavAction action) => _padKeys?.Apply(action) == true;

    private bool PadKeyboardKey(KeyEventArgs e) => _padKeys?.Key(e) == true;

    private static UiCue PadKeyboardCue(NavAction action) => PadKeyboardController.CueFor(action);
}
