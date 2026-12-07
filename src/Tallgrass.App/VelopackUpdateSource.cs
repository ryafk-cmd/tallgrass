using System.Diagnostics;
using Tallgrass.Core;
using Velopack;

namespace Tallgrass.App;

/// <summary>Task V1-6: the real update source, Velopack's UpdateManager reading a release feed folder (or later a
/// GitHub Releases URL: only <see cref="DefaultFeed"/> changes). Kept thin; the rules live in UpdateCoordinator.</summary>
internal sealed class VelopackUpdateSource : IUpdateSource
{
    private readonly UpdateManager _manager;
    private UpdateInfo? _found;

    public VelopackUpdateSource(string feed) => _manager = new UpdateManager(feed);

    /// <summary>Feed folder: TALLGRASS_UPDATE_FEED if set (tests, Ryan's own override), else Documents\Tallgrass\releases.</summary>
    public static string DefaultFeed()
    {
        var env = Environment.GetEnvironmentVariable("TALLGRASS_UPDATE_FEED");
        return !string.IsNullOrWhiteSpace(env)
            ? env
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "Tallgrass", "releases");
    }

    /// <summary>True while a Tallgrass.Player from THIS install is alive: a game is being played, so no update may be
    /// applied. Players from other folders (Hack Studio, dev builds) are ignored (task OPS-3).</summary>
    public static bool IsPlayerRunning()
    {
        var players = Process.GetProcessesByName("Tallgrass.Player");
        try
        {
            var paths = players.Select(p =>
            {
                try
                {
                    return p.MainModule?.FileName;
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    return null; // exited meanwhile or access denied: PlayerProcessCheck treats unknown as "inside"
                }
            }).ToList();
            return PlayerProcessCheck.AnyInsideInstall(paths, AppContext.BaseDirectory);
        }
        finally
        {
            foreach (var p in players)
            {
                p.Dispose();
            }
        }
    }

    /// <summary>The running app's version without the git-sha suffix, e.g. 1.0.0-rc.1.</summary>
    public static string CurrentVersion =>
        (System.Reflection.Assembly.GetEntryAssembly()?
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "0.0.0")
        .Split('+')[0];

    /// <summary>Task V1-7: the before-apply hook. Backs up saves, states and manifests to Library\backups\&lt;running
    /// version&gt; (keeps the last 3). A library that does not exist yet has nothing to lose.</summary>
    public static void BackupLibrary(AvailableUpdate update)
    {
        var root = LibraryPaths.DefaultRoot;
        if (Directory.Exists(root))
        {
            LibraryBackup.Create(root, CurrentVersion);
        }
    }

    public bool IsInstalled => _manager.IsInstalled;

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancel)
    {
        _found = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        return _found is null ? null : new AvailableUpdate(_found.TargetFullRelease.Version.ToString());
    }

    public async Task DownloadAsync(AvailableUpdate update, CancellationToken cancel)
    {
        if (_found is null)
        {
            throw new InvalidOperationException("DownloadAsync called before CheckAsync found an update.");
        }

        await _manager.DownloadUpdatesAsync(_found, cancelToken: cancel).ConfigureAwait(false);
    }

    public void ApplyAfterExit(AvailableUpdate update)
    {
        if (_found is null)
        {
            return;
        }

        // Waits for this process to exit, swaps the install, does not relaunch: the next start is the user's.
        _manager.WaitExitThenApplyUpdates(_found.TargetFullRelease, silent: true, restart: false);
    }

    public void ApplyAndRestartNow(AvailableUpdate update)
    {
        if (_found is null)
        {
            return;
        }

        // Exits this process immediately, applies the update, and relaunches: task V1-14's "Restart to update" button.
        _manager.ApplyUpdatesAndRestart(_found.TargetFullRelease);
    }
}
