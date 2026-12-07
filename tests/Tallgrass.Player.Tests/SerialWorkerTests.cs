using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-27c: the play loop's background writer keeps order, never blocks the poster, and counts failures.</summary>
public class SerialWorkerTests
{
    [Fact]
    public void RunsInOrderOffTheCallersThreadAndDrainWaits()
    {
        var seen = new List<int>();
        var threads = new HashSet<int>();
        using var gate = new ManualResetEventSlim(false);
        using var w = new SerialWorker("test");
        w.Post(() => gate.Wait(TimeSpan.FromSeconds(10)));
        for (var i = 0; i < 50; i++)
        {
            var n = i;
            w.Post(() =>
            {
                lock (seen)
                {
                    seen.Add(n);
                    threads.Add(Environment.CurrentManagedThreadId);
                }
            });
        }

        lock (seen)
        {
            Assert.Empty(seen); // the first write is still blocked, so Post returned without waiting
        }

        gate.Set();
        w.Drain();
        Assert.Equal(Enumerable.Range(0, 50), seen);
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, threads);
    }

    [Fact]
    public void PlayLoopPostsTheJournalTickAndDropLogButNeverASave()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Tallgrass.Player", "Sdl", "PlaySession.cs"));
        Assert.Contains("writes.Post(() => openJournal.Tick(now));", text, StringComparison.Ordinal);
        Assert.Contains("writes.Post(() => dropLog.Record(dropFrame, dropCount, dropAt));", text, StringComparison.Ordinal);
        Assert.DoesNotContain("journal?.Tick(", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\n                        dropLog.Record(", text, StringComparison.Ordinal);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(text, @"writes\.Post\(")); // only these two: saves stay on the loop
    }

    [Fact]
    public void CountsIoFailuresAndRunsLatePostsInline()
    {
        using var w = new SerialWorker("test");
        w.Post(() => throw new IOException("disk"));
        w.Post(() => throw new UnauthorizedAccessException("locked"));
        w.Drain();
        Assert.Equal(2, w.Failed);
        var ran = false;
        w.Post(() => ran = true);
        Assert.True(ran);
    }
}
