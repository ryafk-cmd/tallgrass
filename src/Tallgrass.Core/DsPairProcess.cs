namespace Tallgrass.Core;

/// <summary>Task V118-3: the two game windows of a DS local wireless pair, seen by <see cref="LinkSession"/> as one link player.
/// It has exited when both windows have; its exit code is the first non-zero one (0 when both closed normally). When one window
/// stops on an error while the other still runs, the other is asked to close (it flushes its save) so the session ends as a crash
/// instead of waiting on a partner that has nobody left to talk to. Close, kill and dispose go to both.</summary>
public sealed class DsPairProcess(ILinkProcess a, ILinkProcess b) : ILinkProcess
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(200);
    private bool _partnerAsked;

    public bool HasExited => a.HasExited && b.HasExited;

    public int ExitCode => a.ExitCode != 0 ? a.ExitCode : b.ExitCode;

    public bool WaitForExit(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            CloseOrphan();
            if (HasExited)
            {
                return true;
            }

            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                return false;
            }

            // Wait on whichever window is still open, a short step at a time, so a crash on one side is noticed.
            var wait = left < Step ? left : Step;
            if (!a.HasExited)
            {
                a.WaitForExit(wait);
            }
            else
            {
                b.WaitForExit(wait);
            }
        }
    }

    /// <summary>True only when both windows got the request (or had already closed); false makes the session kill both.</summary>
    public bool RequestClose()
    {
        var first = a.HasExited || a.RequestClose();
        var second = b.HasExited || b.RequestClose();
        return first && second;
    }

    public void Kill()
    {
        a.Kill();
        b.Kill();
    }

    public void Dispose()
    {
        a.Dispose();
        b.Dispose();
    }

    private void CloseOrphan()
    {
        if (_partnerAsked)
        {
            return;
        }

        var (gone, open) = a.HasExited && !b.HasExited ? (a, b) : b.HasExited && !a.HasExited ? (b, a) : (null, null);
        if (gone is not null && open is not null && gone.ExitCode != 0)
        {
            _partnerAsked = true;
            if (!open.RequestClose())
            {
                open.Kill();
            }
        }
    }
}
