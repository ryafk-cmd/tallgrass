using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Tasks V133-2 and V133-2b: opens, drives and closes one <see cref="PadKeyboardView"/> inside a host panel. The main window and the
/// pad-driven dialogs each own one, so the keys behave the same everywhere: D-pad chooses a key, A types, Y deletes, the shoulders flip Shift,
/// B closes. The owner decides whether the keyboard may open (setting, TV screen); this class only runs it.</summary>
internal sealed class PadKeyboardController
{
    private readonly Panel _host;
    private readonly Action<InputElement, KeyEventArgs> _raise;
    private readonly bool _compact;
    private TextBox? _target;

    /// <param name="host">The panel the plate is shown in; the controller shows and hides it.</param>
    /// <param name="raise">Raises a key on a box the way the pad does (the owner marks it as pad-made).</param>
    /// <param name="compact">True in a dialog: the plate fills the host's width instead of the 640 px bottom-centre plate.</param>
    internal PadKeyboardController(Panel host, Action<InputElement, KeyEventArgs> raise, bool compact = false)
    {
        _host = host;
        _raise = raise;
        _compact = compact;
    }

    internal bool IsOpen => View is not null;

    internal PadKeyboardView? View { get; private set; }

    /// <summary>Opens the keyboard for <paramref name="box"/> (true when it is already open). False for a read-only or hidden box.</summary>
    internal bool Open(TextBox box)
    {
        if (View is not null)
        {
            return true;
        }

        if (box.IsReadOnly || !box.IsEffectivelyVisible)
        {
            return false;
        }

        _target = box;
        var view = new PadKeyboardView(box, args => _raise(box, args), Close);
        if (_compact)
        {
            view.Width = double.NaN;
            view.Margin = new Avalonia.Thickness(0);
            view.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        }

        View = view;
        _host.Children.Clear();
        _host.Children.Add(view);
        _host.IsVisible = true;
        box.BringIntoView();
        view.FocusFirstKey();
        return true;
    }

    /// <summary>Closes the keyboard and puts focus back in the box, caret where it was.</summary>
    internal void Close()
    {
        if (View is not { } view)
        {
            return;
        }

        var box = _target;
        View = null;
        _target = null;
        view.Release();
        _host.Children.Clear();
        _host.IsVisible = false;
        box?.Focus();
    }

    /// <summary>The controller while the keyboard is open. True when the action was the keyboard's (which is every action while it is open).</summary>
    internal bool Apply(NavAction action)
    {
        if (View is not { } view)
        {
            return false;
        }

        if (_target is not { IsEffectivelyVisible: true })
        {
            // The page changed under it (a profile was added, a hub switched): nothing left to type into.
            Close();
            return true;
        }

        switch (action)
        {
            case NavAction.Up:
                view.Step(-1, 0);
                break;
            case NavAction.Down:
                view.Step(1, 0);
                break;
            case NavAction.Left:
                view.Step(0, -1);
                break;
            case NavAction.Right:
                view.Step(0, 1);
                break;
            case NavAction.Accept:
                view.PressCurrent();
                break;
            case NavAction.Back:
                Close();
                break;
            case NavAction.Search:
                view.Backspace();
                break;
            case NavAction.PreviousHub or NavAction.NextHub:
                view.ToggleShift();
                break;
        }

        return true;
    }

    /// <summary>The physical keyboard while the keyboard is open: Esc closes it. Anything else reaches whichever control has focus.</summary>
    internal bool Key(KeyEventArgs e)
    {
        if (View is null || e.Key != Avalonia.Input.Key.Escape)
        {
            return false;
        }

        Close();
        return true;
    }

    internal static UiCue CueFor(NavAction action) => action switch
    {
        NavAction.Accept => UiCue.Accept,
        NavAction.Back => UiCue.Back,
        NavAction.PreviousHub or NavAction.NextHub => UiCue.Hub,
        _ => UiCue.Move,
    };
}
