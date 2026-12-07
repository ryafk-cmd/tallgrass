namespace Tallgrass.Core;

/// <summary>Task D1-9: opening the audio device can fail (no device, a busy or broken driver, a headless session).
/// That must never stop a game from running: the caller gets <c>null</c> and plays silent, and exactly one warning
/// goes to <paramref name="warn"/> (the player log). Any other failure is not audio's business and still throws.</summary>
public static class AudioFallback
{
    public static T? TryOpen<T>(Func<T> open, Action<string> warn)
        where T : class
    {
        try
        {
            return open();
        }
        catch (InvalidOperationException ex)
        {
            warn("audio unavailable, playing silent: " + ex.Message);
            return null;
        }
    }
}
