using System.Diagnostics;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V17-6c1: makes the cover pictures in the background. For each game of the library that still has no title
/// picture (<see cref="TitlePictureCache.NeedsPicture"/>) it starts <c>Tallgrass.Player --title-shot &lt;game&gt; &lt;Covers\sha.png&gt;</c>,
/// one at a time and at low priority, and waits while a game is being played. A game whose run fails is skipped until the
/// next start. <see cref="PictureReady"/> is raised (on the worker thread) after each new picture.</summary>
internal sealed class TitlePictureRunner(
    string libraryRoot,
    Func<IReadOnlyList<string>, CancellationToken, Task<int>> runPlayer,
    Func<bool> isPlaying,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    private static readonly TimeSpan PlayingPoll = TimeSpan.FromSeconds(5);
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    public event Action<LibraryEntry>? PictureReady;

    /// <summary>Game names whose picture could not be made this run (a failed Player run, a missing file).</summary>
    public List<string> Failed { get; } = [];

    public async Task RunAsync(IEnumerable<LibraryEntry> entries, bool refresh, CancellationToken ct)
    {
        foreach (var entry in entries.Where(e => TitlePictureCache.NeedsPicture(libraryRoot, e, refresh)).ToList())
        {
            ct.ThrowIfCancellationRequested();
            while (isPlaying())
            {
                await _delay(PlayingPoll, ct).ConfigureAwait(false);
            }

            var game = Path.Combine(libraryRoot, entry.LibraryFileName);
            if (!File.Exists(game))
            {
                Failed.Add(entry.Title);
                continue;
            }

            var picture = TitlePictureCache.PathFor(libraryRoot, entry);
            var exit = await runPlayer(["--title-shot", game, picture], ct).ConfigureAwait(false);
            if (exit == 0 && File.Exists(picture) && DecodeOrNull(picture) is { } shot && !CoverMoments.IsUsable(shot))
            {
                // V200-10: a black, white or flat capture is not a cover: it is deleted and the game keeps its designed cover.
                TryDelete(picture);
            }

            if (exit == 0 && File.Exists(picture))
            {
                TitlePictureCache.ClearFailed(libraryRoot, entry);
                PictureReady?.Invoke(entry);
            }
            else
            {
                Failed.Add(entry.Title);
                if (!ct.IsCancellationRequested)
                {
                    TitlePictureCache.MarkFailed(libraryRoot, entry); // not for a run the app close killed
                }
            }
        }
    }

    /// <summary>V115-8: for each look-alike pair (<see cref="CoverLookAlike"/>) the later import, or the hack, gets up to
    /// <see cref="CoverMoments.MaxRetries"/> more captures at other moments (<see cref="CoverMoments.Frames"/>); a capture that is not
    /// blank and is no look-alike of any other cover replaces the game's picture (<see cref="PictureReady"/> is raised). The try count is
    /// kept per game so a game that has had its retries is left alone at the next start. Returns the pairs still alike afterwards.</summary>
    public async Task<IReadOnlyList<CoverLookAlike.Pair>> RetryLookAlikesAsync(IReadOnlyList<LibraryEntry> entries, CancellationToken ct)
    {
        var hashes = CoverLookAlike.Hashes(libraryRoot, entries).ToList();
        var losers = new List<LibraryEntry>();
        foreach (var (a, b) in AlikePairs(hashes))
        {
            var loser = CoverMoments.Loser(a, b);
            if (!losers.Any(l => l.Sha256 == loser.Sha256))
            {
                losers.Add(loser);
            }
        }

        foreach (var entry in losers)
        {
            var baseFrames = TitlePictureCache.FramesFor(entry.System, entry.GameCode);
            var game = Path.Combine(libraryRoot, entry.LibraryFileName);
            var tried = CoverMoments.Attempts(libraryRoot, entry);
            if (baseFrames is null || !File.Exists(game))
            {
                continue;
            }

            while (tried < CoverMoments.MaxRetries)
            {
                ct.ThrowIfCancellationRequested();
                while (isPlaying())
                {
                    await _delay(PlayingPoll, ct).ConfigureAwait(false);
                }

                tried++;
                var attempt = CoverMoments.TryPath(libraryRoot, entry);
                var exit = await runPlayer(["--title-shot", game, attempt, CoverMoments.Frames(baseFrames.Value, tried).ToString(System.Globalization.CultureInfo.InvariantCulture)], ct).ConfigureAwait(false);
                if (!ct.IsCancellationRequested)
                {
                    CoverMoments.RecordAttempts(libraryRoot, entry, tried);
                }

                var accepted = false;
                if (exit == 0 && File.Exists(attempt) && DecodeOrNull(attempt) is { } image && CoverMoments.IsUsable(image))
                {
                    var hash = CoverLookAlike.Hash(image);
                    accepted = !hashes.Any(h => h.Entry.Sha256 != entry.Sha256 && CoverLookAlike.Distance(h.Hash, hash) <= CoverLookAlike.MaxDistance);
                    if (accepted)
                    {
                        File.Move(attempt, TitlePictureCache.PathFor(libraryRoot, entry), overwrite: true);
                        var at = hashes.FindIndex(h => h.Entry.Sha256 == entry.Sha256);
                        hashes[at] = (entry, hash);
                        PictureReady?.Invoke(entry);
                    }
                }

                TryDelete(attempt);
                if (accepted)
                {
                    break;
                }
            }
        }

        var pairs = CoverLookAlike.Find([.. hashes.Select(h => new CoverLookAlike.Cover(h.Entry.Title + " [" + h.Entry.LibraryFileName + "]", h.Hash))]);
        return pairs;
    }

    private static IEnumerable<(LibraryEntry A, LibraryEntry B)> AlikePairs(List<(LibraryEntry Entry, ulong Hash)> hashes)
    {
        for (var i = 0; i < hashes.Count; i++)
        {
            for (var j = i + 1; j < hashes.Count; j++)
            {
                if (CoverLookAlike.Distance(hashes[i].Hash, hashes[j].Hash) <= CoverLookAlike.MaxDistance)
                {
                    yield return (hashes[i].Entry, hashes[j].Entry);
                }
            }
        }
    }

    private static PngReader.Image? DecodeOrNull(string path)
    {
        try
        {
            return PngReader.Decode(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The real Player run: below-normal priority, killed after <paramref name="timeout"/> (a DS title takes ~30 s).</summary>
    public static Func<IReadOnlyList<string>, CancellationToken, Task<int>> RealPlayer(string playerPath, TimeSpan timeout) =>
        async (args, ct) =>
        {
            if (!File.Exists(playerPath))
            {
                return -1;
            }

            var info = new ProcessStartInfo(playerPath) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args)
            {
                info.ArgumentList.Add(a);
            }

            using var process = Process.Start(info);
            if (process is null)
            {
                return -1;
            }

            var pid = process.Id;
            PlayerProcessCheck.MarkBackground(pid);
            Running[pid] = 0;
            try
            {
                try
                {
                    process.PriorityClass = ProcessPriorityClass.BelowNormal;
                }
                catch (InvalidOperationException)
                {
                }

                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(timeout);
                try
                {
                    await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                    return process.ExitCode;
                }
                catch (OperationCanceledException)
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        // it ended by itself just now
                    }

                    ct.ThrowIfCancellationRequested();
                    return -2;
                }
            }
            finally
            {
                Running.TryRemove(pid, out _);
                PlayerProcessCheck.UnmarkBackground(pid);
            }
        };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> Running = new();

    /// <summary>V17-7c5 (L2): kills every title-shot Player this process started, right now and on the calling thread, so closing the
    /// app never leaves an orphan that blocks an update; the Player's temp folder goes with it (best effort).</summary>
    public static void KillRunning()
    {
        foreach (var pid in Running.Keys.ToList())
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                process.Kill(entireProcessTree: true);
                process.WaitForExit(2000);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                // it ended by itself just now
            }

            try
            {
                Directory.Delete(TempScratch.ForRun("title-shot", pid), recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
