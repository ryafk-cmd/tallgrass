using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V115-S3: menu sounds and controller rumble, both off until switched on in Settings > Display.</summary>
public partial class MainWindow
{
    private IUiSoundSink? _uiSounds;
    internal bool _uiSoundsOn;
    internal bool _uiRumbleOn;
    private bool _cueFromPad;

    /// <summary>Where menu sounds go (the real SDL sink from App, a recorder in a test). Null means silent.</summary>
    internal void StartUiSounds(IUiSoundSink sink) => _uiSounds = sink;

    internal void SetUiFeedback(bool sounds, bool rumble)
    {
        _uiSoundsOn = sounds;
        _uiRumbleOn = rumble;
    }

    /// <summary>Answers a menu moment with a click and, from a controller, a short pulse. Silent unless the matching toggle is on (the pad timer and key events only fire for the active window).
    /// V200-17 (look rule 12): in Big Picture the focus tick and select sounds are on until the player turns Menu sounds off
    /// (<see cref="AppPrefs.BigPictureSoundsOn"/>); <paramref name="bigPicture"/> says the moment was Big Picture's even when it just closed it.</summary>
    private void Cue(UiCue cue, bool fromPad, bool bigPicture = false)
    {
        var sounds = bigPicture || _tvView is not null ? ReadPrefs().BigPictureSoundsOn() : _uiSoundsOn;
        if (!sounds && !_uiRumbleOn)
        {
            return;
        }

        if (sounds)
        {
            _uiSounds?.Play(cue);
        }

        if (_uiRumbleOn && fromPad && cue != UiCue.Move)
        {
            _gamepad?.Pulse(cue == UiCue.End ? 60 : 30);
        }
    }

    /// <summary>A real key press (not the controller's synthetic one) gets its cue: arrows and Tab move, Enter and Space accept, Esc is Back. Typing in a text box stays silent.</summary>
    private void CueForKey(KeyEventArgs e)
    {
        if (_cueFromPad || e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt)
            || FocusManager?.GetFocusedElement() is TextBox)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Up or Key.Down or Key.Left or Key.Right or Key.Tab:
                Cue(UiCue.Move, fromPad: false);
                break;
            case Key.Enter or Key.Return or Key.Space:
                Cue(UiCue.Accept, fromPad: false);
                break;
            case Key.Escape:
                Cue(UiCue.Back, fromPad: false);
                break;
        }
    }
}
