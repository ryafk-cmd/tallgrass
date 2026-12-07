using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V17-5c: a game controller works the app window. D-pad or stick moves focus, A presses, B goes Back, the shoulders switch hub.</summary>
public partial class MainWindow
{
    internal IGamepadSource? _gamepad;
    private readonly GamepadNavigator _navigator = new();
    private DispatcherTimer? _gamepadTimer;
    private readonly System.Diagnostics.Stopwatch _gamepadClock = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>The controller poll period (a timer, not an animation duration).</summary>
    private const int GamepadPollMs = 30;

    private static readonly AppPage[] HubOrder = [AppPage.Home, AppPage.Pokemon, AppPage.Settings]; // V200-14 step 2.7: three hubs, LB/RB wrap

    /// <summary>Starts polling the controller about 33 times a second, only while this window is the active one (a running game owns the pad then).</summary>
    internal void StartGamepad(IGamepadSource source)
    {
        _gamepad = source;
        _gamepadTimer?.Stop();
        _gamepadTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(GamepadPollMs), DispatcherPriority.Input, (_, _) => CrashNet.Safe(() =>
        {
            if (IsActive)
            {
                GamepadTick(_gamepadClock.Elapsed);
            }
        }));
        _gamepadTimer.Start();
        Closed += (_, _) => _gamepadTimer?.Stop();
    }

    /// <summary>One poll of the controller; the timer calls it, and so does a test with a fake source.</summary>
    internal void GamepadTick(TimeSpan now)
    {
        if (_gamepad is null)
        {
            return;
        }

        var held = _gamepad.Poll();
        FirstRun?.RefreshPads(_gamepad.PadNames); // V200-16: the first run's controller check follows plugging in and out
        var wasSaver = held.Count > 0 && NoteInput(DateTimeOffset.Now);
        if (!wasSaver && BigPictureOfferPoll(_gamepad, held))
        {
            return; // V200-17: Start took the Big Picture offer
        }

        foreach (var action in _navigator.Update(held, now))
        {
            // The button that ends the screensaver does nothing else.
            if (!wasSaver)
            {
                Apply(action);
            }
        }
    }

    private void Apply(NavAction action)
    {
        if (PadKeyboardApply(action))
        {
            Cue(PadKeyboardCue(action), fromPad: true);
            return;
        }

        if (QuickJumpApply(action))
        {
            Cue(action switch
            {
                NavAction.Accept => UiCue.Accept,
                NavAction.Back => UiCue.Back,
                NavAction.PreviousHub or NavAction.NextHub => UiCue.Hub,
                _ => UiCue.Move,
            }, fromPad: true);
            return;
        }

        if (action == NavAction.Search)
        {
            return;
        }

        if (TvApply(action))
        {
            Cue(action switch
            {
                NavAction.Accept or NavAction.Option => UiCue.Accept,
                NavAction.Back => UiCue.Back,
                NavAction.PreviousHub or NavAction.NextHub => UiCue.Hub,
                _ => UiCue.Move,
            }, fromPad: true, bigPicture: true); // B may have just closed Big Picture: its Back sound still follows Big Picture's rule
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
                // V200-23b: B first cancels a shortcut waiting for its key (a pad has no Esc).
                Cue(SettingsPage.Shortcuts.CancelWaiting() || TryGoBack() ? UiCue.Back : UiCue.End, fromPad: true);
                break;
            case NavAction.PreviousHub:
                StepHub(-1);
                Cue(UiCue.Hub, fromPad: true);
                break;
            case NavAction.NextHub:
                StepHub(1);
                Cue(UiCue.Hub, fromPad: true);
                break;
        }
    }

    private void StepHub(int by)
    {
        var at = Array.IndexOf(HubOrder, ShellNavigator.HubOf(_page));
        Navigate(HubOrder[(at + by + HubOrder.Length) % HubOrder.Length]);
    }

    /// <summary>The focused control, or the Play button when nothing has focus yet (the first press only lands focus).</summary>
    private InputElement? FocusedOrStart()
    {
        if (FocusManager?.GetFocusedElement() is InputElement focused)
        {
            return focused;
        }

        NavPlayButton.Focus(NavigationMethod.Directional);
        return null;
    }

    private void Move(Key key, NavigationDirection direction)
    {
        if (FocusedOrStart() is not { } target)
        {
            return;
        }

        // A list, grid or drop-down may use the arrow itself; only an unhandled arrow moves focus to the next control.
        var args = new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = key, Source = target };
        RaiseFromPad(target, args);
        var moved = args.Handled || FocusManager?.TryMoveFocus(direction) == true;
        Cue(moved ? UiCue.Move : UiCue.End, fromPad: true);
    }

    /// <summary>Raises the controller's synthetic key; the window's key-cue handler must not answer it a second time.</summary>
    private void RaiseFromPad(InputElement target, KeyEventArgs args)
    {
        _cueFromPad = true;
        try
        {
            target.RaiseEvent(args);
        }
        finally
        {
            _cueFromPad = false;
        }
    }

    private void Accept()
    {
        if (FocusedOrStart() is not { } target)
        {
            return;
        }

        if (target is TextBox box && OpenPadKeyboard(box))
        {
            Cue(UiCue.Accept, fromPad: true);
            return;
        }

        if (target is ToggleButton or CheckBox or RadioButton)
        {
            Press(target, Key.Space, KeyDownEvent);
            Press(target, Key.Space, KeyUpEvent);
        }
        else
        {
            Press(target, Key.Enter, KeyDownEvent);
        }

        Cue(UiCue.Accept, fromPad: true);
    }

    private void Press(InputElement target, Key key, RoutedEvent routedEvent) =>
        RaiseFromPad(target, new KeyEventArgs { RoutedEvent = routedEvent, Key = key, Source = target });
}
