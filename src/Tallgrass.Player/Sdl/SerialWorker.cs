using System.Collections.Concurrent;

namespace Tallgrass.Player.Sdl;

/// <summary>Task V200-27c: runs small file writes (the journal tick, the dropped-frame log) one at a time, in order, on one
/// background thread, so a disk that stalls for seconds never stops the play loop (V200-27c pacing: an 11.4 s present gap was the
/// journal's flushed write). <see cref="Drain"/> runs whatever is queued and waits for it. A failed write (IO or access error) is
/// counted, never thrown. Save files never go through here: they stay on the play loop (backup before write, V200-27 B5).</summary>
internal sealed class SerialWorker : IDisposable
{
    private readonly BlockingCollection<Action> queue = [];
    private readonly Thread thread;
    private int failed;

    public SerialWorker(string name)
    {
        thread = new Thread(Run) { IsBackground = true, Name = name };
        thread.Start();
    }

    /// <summary>Writes that threw an IO or access error.</summary>
    public int Failed => Volatile.Read(ref failed);

    /// <summary>Queues <paramref name="write"/>; after <see cref="Drain"/> it runs at once on the caller's thread instead.</summary>
    public void Post(Action write)
    {
        if (!queue.IsAddingCompleted)
        {
            try
            {
                queue.Add(write);
                return;
            }
            catch (InvalidOperationException)
            {
                // drained meanwhile: fall through and run it here
            }
        }

        RunOne(write);
    }

    /// <summary>Runs everything queued and waits for it (call once, at session end, before the final writes).</summary>
    public void Drain()
    {
        queue.CompleteAdding();
        thread.Join();
    }

    public void Dispose()
    {
        if (!queue.IsAddingCompleted)
        {
            Drain();
        }

        queue.Dispose();
    }

    private void Run()
    {
        foreach (var write in queue.GetConsumingEnumerable())
        {
            RunOne(write);
        }
    }

    private void RunOne(Action write)
    {
        try
        {
            write();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Interlocked.Increment(ref failed);
        }
    }
}
