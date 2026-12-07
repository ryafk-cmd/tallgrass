namespace Tallgrass.Core;

/// <summary>What the updater knows about a newer release (task V1-6).</summary>
public sealed record AvailableUpdate(string Version);

/// <summary>Where updates come from. The App wraps Velopack's UpdateManager in this; tests use a fake. Keeping the
/// interface here means the "when is it safe to apply" rules are plain, tested logic with no native dependency.</summary>
public interface IUpdateSource
{
    /// <summary>False when the app is not an installed copy (a dev build, a test run): nothing to update.</summary>
    bool IsInstalled { get; }

    /// <summary>Returns the newest release newer than the running one, or null when up to date.</summary>
    Task<AvailableUpdate?> CheckAsync(CancellationToken cancel);

    /// <summary>Downloads the release into the local package cache; does not touch the running install.</summary>
    Task DownloadAsync(AvailableUpdate update, CancellationToken cancel);

    /// <summary>Queues the downloaded release to be applied after this process exits. Returns immediately.</summary>
    void ApplyAfterExit(AvailableUpdate update);

    /// <summary>Task V1-14: applies the downloaded release and restarts the app right now. Exits this process; does
    /// not return in a real install.</summary>
    void ApplyAndRestartNow(AvailableUpdate update);
}

/// <summary>What <see cref="UpdateCoordinator.ApplyNow"/> did (task V1-14: the user-triggered "Restart to update").</summary>
public enum ApplyNowResult
{
    Applied,
    NoUpdateReady,
    PlayerRunning,
    BackupFailed,
}

public enum UpdateState
{
    Idle,
    Checking,
    Downloading,
    Ready,
    Failed,
}

/// <summary>Runs the check -> background download -> apply-on-exit flow. Rules from the v1 brief: check on launch,
/// download in the background, apply on restart, never mid-game. "Never mid-game" is enforced by
/// <see cref="ApplyOnExit"/>: it refuses while any player is running, because replacing the install under a
/// running game would break it and could lose unsaved progress.</summary>
public sealed class UpdateCoordinator
{
    private readonly IUpdateSource _source;
    private readonly Func<bool> _isPlayerRunning;

    private readonly Action<AvailableUpdate>? _beforeApply;

    /// <param name="beforeApply">Task V1-7: runs right before an update is queued (the app backs up saves, states and
    /// manifests here). If it throws, the update is NOT applied: an update that cannot be made safe waits.</param>
    public UpdateCoordinator(IUpdateSource source, Func<bool> isPlayerRunning, Action<AvailableUpdate>? beforeApply = null)
    {
        _source = source;
        _isPlayerRunning = isPlayerRunning;
        _beforeApply = beforeApply;
    }

    public UpdateState State { get; private set; } = UpdateState.Idle;

    /// <summary>The release that is downloaded and waiting for a restart (State == Ready), else the one found.</summary>
    public AvailableUpdate? Update { get; private set; }

    public string? Error { get; private set; }

    /// <summary>False for a dev checkout or test run: nothing to check or update. Task V1-14's "Check for updates"
    /// button uses this to show "Updates work in the installed app" instead of trying and failing.</summary>
    public bool IsInstalled => _source.IsInstalled;

    /// <summary>True once a real check has started, even if it is still running or failed. Distinguishes "never
    /// checked yet" (nothing to show) from "checked, nothing found" (State == Idle, show "Up to date").</summary>
    public bool HasChecked { get; private set; }

    /// <summary>Raised on every state change; may fire on a background thread.</summary>
    public event Action? Changed;

    /// <summary>Checks for an update and, if one exists, downloads it. Never throws: a dead feed, a missing
    /// folder or a corrupt package ends in State == Failed with the message in <see cref="Error"/>, and the app
    /// carries on unchanged.</summary>
    public async Task CheckAndDownloadAsync(CancellationToken cancel = default)
    {
        if (!_source.IsInstalled || State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Ready)
        {
            return;
        }

        try
        {
            Error = null;
            HasChecked = true;
            Set(UpdateState.Checking);
            var found = await _source.CheckAsync(cancel).ConfigureAwait(false);
            if (found is null)
            {
                Set(UpdateState.Idle);
                return;
            }

            Update = found;
            Set(UpdateState.Downloading);
            await _source.DownloadAsync(found, cancel).ConfigureAwait(false);
            Set(UpdateState.Ready);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Error = ex.Message;
            Set(UpdateState.Failed);
        }
    }

    /// <summary>Call when the app is closing. Queues the downloaded update to apply after exit, unless no update is
    /// ready or a player is running. Returns whether it was queued.</summary>
    public bool ApplyOnExit()
    {
        if (State != UpdateState.Ready || Update is null || _isPlayerRunning() || !TryBackup())
        {
            return false;
        }

        _source.ApplyAfterExit(Update);
        return true;
    }

    /// <summary>Task V1-14: the user pressed "Restart to update". Unlike <see cref="ApplyOnExit"/> this applies and
    /// restarts immediately rather than waiting for the app to close on its own.</summary>
    public ApplyNowResult ApplyNow()
    {
        if (State != UpdateState.Ready || Update is null)
        {
            return ApplyNowResult.NoUpdateReady;
        }

        if (_isPlayerRunning())
        {
            return ApplyNowResult.PlayerRunning;
        }

        if (!TryBackup())
        {
            return ApplyNowResult.BackupFailed;
        }

        _source.ApplyAndRestartNow(Update);
        return ApplyNowResult.Applied;
    }

    private bool TryBackup()
    {
        try
        {
            _beforeApply?.Invoke(Update!);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error = "backup before update failed: " + ex.Message;
            Set(UpdateState.Failed);
            return false;
        }
    }

    private void Set(UpdateState state)
    {
        State = state;
        Changed?.Invoke();
    }
}
