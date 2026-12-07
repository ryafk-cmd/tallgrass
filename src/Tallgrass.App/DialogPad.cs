using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V133-2b: a game controller works a dialog window (the Note and Cheat dialogs). The main window stops polling the pad while a
/// dialog is active, so the dialog polls it itself: D-pad moves focus, A presses (on a text box it opens the on-screen keyboard when that is on),
/// B closes an open keyboard or drop-down and otherwise cancels the dialog. Same <see cref="PadKeyboardController"/> as the main window.</summary>
internal sealed class DialogPad
{
    private const int PollMs = 30;

    private readonly Window _dialog;
    private readonly IGamepadSource _source;
    private readonly Func<bool> _keyboardOn;
    private readonly Action<UiCue> _cue;
    private readonly GamepadNavigator _navigator = new();
    private readonly PadKeyboardController _keys;
    private readonly DispatcherTimer _timer;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private bool _armed;

    private DialogPad(Window dialog, IGamepadSource source, Func<bool> keyboardOn, Action<UiCue>? cue)
    {
        _dialog = dialog;
        _source = source;
        _keyboardOn = keyboardOn;
        _cue = cue ?? (_ => { });
        var host = dialog.GetLogicalDescendants().OfType<Panel>().First(p => p.Name == DialogShell.KeyboardHostName);
        _keys = new PadKeyboardController(host, Raise, compact: true);
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(PollMs), DispatcherPriority.Input, (_, _) => CrashNet.Safe(() =>
        {
            if (_dialog.IsActive)
            {
                Tick(_clock.Elapsed);
            }
        }));
        dialog.Opened += (_, _) => _timer.Start();
        dialog.Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Lets the pad work <paramref name="dialog"/>. <paramref name="keyboardOn"/> is asked each time A lands on a text box;
    /// <paramref name="cue"/> answers a menu moment (click, pulse) the way the main window does.</summary>
    internal static DialogPad Attach(Window dialog, IGamepadSource source, Func<bool> keyboardOn, Action<UiCue>? cue = null) =>
        new(dialog, source, keyboardOn, cue);

    internal bool IsKeyboardOpen => _keys.IsOpen;

    internal PadKeyboardView? Keyboard => _keys.View;

    /// <summary>One poll of the controller; the timer calls it while the dialog is active, and so does a test with a fake source. A button
    /// still held from the press that opened the dialog is ignored until the pad has been let go once.</summary>
    internal void Tick(TimeSpan now)
    {
        var held = _source.Poll();
        if (!_armed)
        {
            _armed = held.Count == 0;
            return;
        }

        foreach (var action in _navigator.Update(held, now))
        {
            Apply(action);
        }
    }

    private void Apply(NavAction action)
    {
        if (_keys.Apply(action))
        {
            _cue(PadKeyboardController.CueFor(action));
            return;
        }

        switch (action)
        {
            case NavAction.Up:
                Move(Key.Up, NavigationDirection.Up);
                break;
            case NavAction.Down:
                Move(Key.Down, NavigationDirection.Down);
                break;
            case NavAction.Left:
                Move(Key.Left, NavigationDirection.Left);
                break;
            case NavAction.Right:
                Move(Key.Right, NavigationDirection.Right);
                break;
            case NavAction.Accept:
                Accept();
                break;
            case NavAction.Back:
                Back();
                break;
        }
    }

    /// <summary>The focused control; when nothing has focus yet, the first text box gets it and the press ends there.</summary>
    private InputElement? FocusedOrStart()
    {
        if (_dialog.FocusManager?.GetFocusedElement() is InputElement focused)
        {
            return focused;
        }

        (_dialog.GetLogicalDescendants().OfType<TextBox>().FirstOrDefault() as InputElement ?? _dialog)
            .Focus(NavigationMethod.Directional);
        return null;
    }

    private void Move(Key key, NavigationDirection direction)
    {
        if (FocusedOrStart() is not { } target)
        {
            return;
        }

        // A text box would use the arrow for its caret and a closed drop-down for its choice, and both would keep focus; so only an open
        // drop-down gets the arrow (A opens it, A picks, B closes) and everything else lets focus go.
        var handled = false;
        if (OpenDropDown(target) is not null)
        {
            var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = target };
            Raise(target, args);
            handled = args.Handled;
        }

        var moved = handled || _dialog.FocusManager?.TryMoveFocus(direction) == true;
        _cue(moved ? UiCue.Move : UiCue.End);
    }

    private void Accept()
    {
        if (FocusedOrStart() is not { } target)
        {
            return;
        }

        if (target is TextBox box)
        {
            if (_keyboardOn() && _keys.Open(box))
            {
                _cue(UiCue.Accept);
            }

            return;
        }

        if (target is ToggleButton or CheckBox or RadioButton)
        {
            Press(target, Key.Space, InputElement.KeyDownEvent);
            Press(target, Key.Space, InputElement.KeyUpEvent);
        }
        else
        {
            Press(target, Key.Enter, InputElement.KeyDownEvent);
        }

        _cue(UiCue.Accept);
    }

    private void Back()
    {
        if (_dialog.FocusManager?.GetFocusedElement() is InputElement focused && OpenDropDown(focused) is { } open)
        {
            open.IsDropDownOpen = false;
            open.Focus(NavigationMethod.Directional);
            _cue(UiCue.Back);
            return;
        }

        _cue(UiCue.Back);
        _dialog.Close(null);
    }

    /// <summary>The drop-down that is open around <paramref name="focused"/> (the box itself, or one of its list items), or null.</summary>
    private static ComboBox? OpenDropDown(InputElement focused) =>
        focused.GetSelfAndLogicalAncestors().OfType<ComboBox>().FirstOrDefault(c => c.IsDropDownOpen);

    private static void Press(InputElement target, Key key, RoutedEvent routedEvent) =>
        Raise(target, new KeyEventArgs { RoutedEvent = routedEvent, Key = key, Source = target });

    private static void Raise(InputElement target, KeyEventArgs args) => target.RaiseEvent(args);
}
