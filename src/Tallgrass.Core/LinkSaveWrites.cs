namespace Tallgrass.Core;

/// <summary>Task V16-7 (review L3): the link player writes each game's save in its own guarded call, so one side's write error (a
/// locked or full disk, a flush that throws) is recorded and never skips the other side's save or ends the session with a crash.
/// The player ends with a non-zero exit when <see cref="FailedSides"/> is not empty.</summary>
public sealed class LinkSaveWrites
{
    private readonly SortedSet<int> _failed = [];

    /// <summary>The sides (0 or 1) whose save write has failed at least once.</summary>
    public IReadOnlyCollection<int> FailedSides => _failed;

    public bool HasFailed(int side) => _failed.Contains(side);

    /// <summary>Runs one side's write. Returns the error text the first time that side fails (for the report), else null.</summary>
    public string? Try(int side, Action write)
    {
        ArgumentNullException.ThrowIfNull(write);
        try
        {
            write();
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return _failed.Add(side) ? ex.Message : null;
        }
    }
}
