namespace Tallgrass.Core;

/// <summary>What a game controller does inside the Tallgrass window (task V17-5c).</summary>
public enum NavAction
{
    Up,
    Down,
    Left,
    Right,
    Accept,
    Back,
    PreviousHub,
    NextHub,
    Search,

    /// <summary>X (West): a screen's second action (V200-17: "Use this folder" in the pad folder browser, the skipped-files report in Big
    /// Picture). Screens without one ignore it.</summary>
    Option,
}

/// <summary>Turns the held controller buttons, sampled every tick, into window actions: the D-pad (or a stick pushed past half, which the
/// source reports as D-pad buttons) repeats while held; A (South) accepts, B (East) goes back and the shoulders switch hub, each once per
/// press. Pure logic with the clock passed in, so a test drives it without a controller.</summary>
public sealed class GamepadNavigator
{
    private readonly TimeSpan _firstRepeat;
    private readonly TimeSpan _repeat;
    private readonly Dictionary<NavAction, TimeSpan> _nextFire = new();
    private readonly HashSet<GamepadButton> _previous = [];

    public GamepadNavigator(TimeSpan? firstRepeat = null, TimeSpan? repeat = null)
    {
        _firstRepeat = firstRepeat ?? TimeSpan.FromMilliseconds(400);
        _repeat = repeat ?? TimeSpan.FromMilliseconds(130);
    }

    public IReadOnlyList<NavAction> Update(IReadOnlySet<GamepadButton> held, TimeSpan now)
    {
        var actions = new List<NavAction>();
        Direction(GamepadButton.DpadUp, NavAction.Up, held, now, actions);
        Direction(GamepadButton.DpadDown, NavAction.Down, held, now, actions);
        Direction(GamepadButton.DpadLeft, NavAction.Left, held, now, actions);
        Direction(GamepadButton.DpadRight, NavAction.Right, held, now, actions);
        Edge(GamepadButton.South, NavAction.Accept, held, actions);
        Edge(GamepadButton.East, NavAction.Back, held, actions);
        Edge(GamepadButton.LeftShoulder, NavAction.PreviousHub, held, actions);
        Edge(GamepadButton.RightShoulder, NavAction.NextHub, held, actions);
        Edge(GamepadButton.North, NavAction.Search, held, actions);
        Edge(GamepadButton.West, NavAction.Option, held, actions);
        _previous.Clear();
        _previous.UnionWith(held);
        return actions;
    }

    private void Direction(GamepadButton button, NavAction action, IReadOnlySet<GamepadButton> held, TimeSpan now, List<NavAction> actions)
    {
        if (!held.Contains(button))
        {
            _nextFire.Remove(action);
            return;
        }

        if (!_nextFire.TryGetValue(action, out var due))
        {
            actions.Add(action);
            _nextFire[action] = now + _firstRepeat;
        }
        else if (now >= due)
        {
            actions.Add(action);
            _nextFire[action] = now + _repeat;
        }
    }

    private void Edge(GamepadButton button, NavAction action, IReadOnlySet<GamepadButton> held, List<NavAction> actions)
    {
        if (held.Contains(button) && !_previous.Contains(button))
        {
            actions.Add(action);
        }
    }
}
