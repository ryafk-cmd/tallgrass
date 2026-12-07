namespace Tallgrass.Core;

/// <summary>
/// Task V200-23a: hold two pad buttons together (Start + Select by default, SDL_GamepadButton values 6 and 4) to open the
/// pause menu, so a pad without a Guide button still reaches it. Fires once when both are held on one pad for
/// <c>hold</c> with no other button down on that pad; re-arms after either is released. Plain numbers, no SDL: the Player
/// feeds <see cref="Press"/> from its pad events and calls <see cref="Tick"/> once a frame.
/// </summary>
public sealed class PadChord(TimeSpan hold, Func<TimeSpan> clock, int first = 6, int second = 4)
{
    private readonly Dictionary<uint, HashSet<int>> held = [];
    private uint? chordPad;
    private TimeSpan since;
    private bool fired;

    /// <summary>One pad button went down or up (<paramref name="pad"/> is the SDL joystick instance id).</summary>
    public void Press(uint pad, int button, bool down)
    {
        if (!held.TryGetValue(pad, out var buttons))
        {
            buttons = [];
            held[pad] = buttons;
        }

        if (down)
        {
            buttons.Add(button);
        }
        else
        {
            buttons.Remove(button);
        }

        // V200-23b: the first pad to hold the chord times it; a second pad holding it too never re-arms it (that opened
        // then closed the menu). Fired stays set until no pad holds the chord.
        if (Exact(buttons))
        {
            if (chordPad is null)
            {
                chordPad = pad;
                since = clock();
            }
        }
        else if (chordPad == pad)
        {
            chordPad = held.Where(p => p.Key != pad && Exact(p.Value)).Select(p => (uint?)p.Key).FirstOrDefault();
            if (chordPad is null)
            {
                fired = false;
            }
            else if (!fired)
            {
                since = clock(); // the other pad's hold is timed from now
            }
        }
    }

    private bool Exact(HashSet<int> buttons) => buttons.Count == 2 && buttons.Contains(first) && buttons.Contains(second);

    /// <summary>True once, on the first call after the chord has been held for the hold time.</summary>
    public bool Tick()
    {
        if (chordPad is null || fired || clock() - since < hold)
        {
            return false;
        }

        fired = true;
        return true;
    }

    /// <summary>Forgets every held button (a pad was removed or the window lost focus, so key-ups may never arrive).</summary>
    public void Reset()
    {
        held.Clear();
        chordPad = null;
        fired = false;
    }
}
