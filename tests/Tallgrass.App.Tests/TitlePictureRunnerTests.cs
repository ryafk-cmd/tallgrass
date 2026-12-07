using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-6c1: the background cover-picture queue, with a fake Player run (no process, no window).</summary>
public sealed class TitlePictureRunnerTests : IDisposable
{
    private readonly string _library = Path.Combine(Path.GetTempPath(), "tg-titlepic-" + Guid.NewGuid().ToString("N"));

    public TitlePictureRunnerTests() => Directory.CreateDirectory(_library);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_library, true);
        }
        catch (IOException)
        {
        }
    }

    private LibraryEntry Entry(string name, GameSystem system = GameSystem.GameBoy, string code = "", bool file = true)
    {
        var entry = new LibraryEntry(system, name, code, "USA", 1, name + ".gb", "sha" + name, DateTimeOffset.UnixEpoch, name + ".gb");
        if (file)
        {
            File.WriteAllBytes(Path.Combine(_library, entry.LibraryFileName), [1, 2, 3]);
        }

        return entry;
    }

    private static Func<IReadOnlyList<string>, CancellationToken, Task<int>> Fake(List<IReadOnlyList<string>> calls, int exit = 0, bool write = true) =>
        (args, _) =>
        {
            calls.Add(args);
            if (write)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(args[2])!);
                File.WriteAllBytes(args[2], [9]);
            }

            return Task.FromResult(exit);
        };

    [Fact]
    public async Task MakesPicturesOnlyForGamesThatNeedOne()
    {
        var red = Entry("Red");
        var blue = Entry("Blue");
        Directory.CreateDirectory(Path.Combine(_library, "Covers"));
        File.WriteAllBytes(TitlePictureCache.PathFor(_library, blue), [1]);
        var calls = new List<IReadOnlyList<string>>();
        var ready = new List<string>();
        var runner = new TitlePictureRunner(_library, Fake(calls), () => false);
        runner.PictureReady += e => ready.Add(e.Title);

        await runner.RunAsync([red, blue], false, CancellationToken.None);

        var call = Assert.Single(calls);
        Assert.Equal("--title-shot", call[0]);
        Assert.Equal(Path.Combine(_library, red.LibraryFileName), call[1]);
        Assert.Equal(TitlePictureCache.PathFor(_library, red), call[2]);
        Assert.Equal(["Red"], ready);
        Assert.Empty(runner.Failed);
    }

    [Fact]
    public async Task RefreshRedoesExistingPictures()
    {
        var red = Entry("Red");
        var calls = new List<IReadOnlyList<string>>();
        var runner = new TitlePictureRunner(_library, Fake(calls), () => false);
        await runner.RunAsync([red], false, CancellationToken.None);
        await runner.RunAsync([red], false, CancellationToken.None);
        Assert.Single(calls);

        await runner.RunAsync([red], true, CancellationToken.None);
        Assert.Equal(2, calls.Count);
    }

    [Fact]
    public async Task ThreeDsGamesAreSkipped()
    {
        var game = Entry("Sun", GameSystem.Nintendo3DS);
        var calls = new List<IReadOnlyList<string>>();
        await new TitlePictureRunner(_library, Fake(calls), () => false).RunAsync([game], false, CancellationToken.None);
        Assert.Empty(calls);
    }

    [Fact]
    public async Task MissingFileAndFailedRunsAreListedAndTheQueueGoesOn()
    {
        var gone = Entry("Gone", file: false);
        var bad = Entry("Bad");
        var good = Entry("Good");
        var calls = new List<IReadOnlyList<string>>();
        var runner = new TitlePictureRunner(_library, (args, ct) =>
            Fake(calls, exit: args[1].EndsWith("Bad.gb", StringComparison.Ordinal) ? 1 : 0)(args, ct), () => false);

        await runner.RunAsync([gone, bad, good], false, CancellationToken.None);

        Assert.Equal(["Gone", "Bad"], runner.Failed);
        Assert.Equal(2, calls.Count);
        Assert.True(TitlePictureCache.Exists(_library, good));
    }

    [Fact]
    public async Task AFailedRunLeavesAMarkerThatStopsRetriesUntilARefreshMakesThePicture()
    {
        var bad = Entry("Bad");
        var calls = new List<IReadOnlyList<string>>();
        await new TitlePictureRunner(_library, Fake(calls, exit: 1, write: false), () => false).RunAsync([bad], false, CancellationToken.None);
        Assert.True(TitlePictureCache.HasFailed(_library, bad));

        await new TitlePictureRunner(_library, Fake(calls), () => false).RunAsync([bad], false, CancellationToken.None);
        Assert.Single(calls); // the second start did not try again

        await new TitlePictureRunner(_library, Fake(calls), () => false).RunAsync([bad], true, CancellationToken.None);
        Assert.Equal(2, calls.Count);
        Assert.False(TitlePictureCache.HasFailed(_library, bad));
        Assert.True(TitlePictureCache.Exists(_library, bad));
    }

    [Fact]
    public async Task ARunKilledByTheCancelledTokenLeavesNoMarker()
    {
        var game = Entry("Game");
        using var cts = new CancellationTokenSource();
        var runner = new TitlePictureRunner(_library, (_, _) =>
        {
            cts.Cancel();
            return Task.FromResult(-1);
        }, () => false);

        await runner.RunAsync([game], false, cts.Token);

        Assert.False(TitlePictureCache.HasFailed(_library, game));
    }

    [Fact]
    public async Task ZeroExitWithNoPictureCountsAsFailed()
    {
        var red = Entry("Red");
        var runner = new TitlePictureRunner(_library, Fake([], write: false), () => false);
        await runner.RunAsync([red], false, CancellationToken.None);
        Assert.Equal(["Red"], runner.Failed);
    }

    [Fact]
    public async Task WaitsWhileAGameIsPlaying()
    {
        var red = Entry("Red");
        var calls = new List<IReadOnlyList<string>>();
        var polls = 0;
        var playing = true;
        var runner = new TitlePictureRunner(_library, Fake(calls), () => playing, (_, _) =>
        {
            polls++;
            if (polls == 3)
            {
                playing = false;
            }

            return Task.CompletedTask;
        });

        await runner.RunAsync([red], false, CancellationToken.None);

        Assert.Equal(3, polls);
        Assert.Single(calls);
    }

    [Fact]
    public async Task CancellingStopsTheQueue()
    {
        var a = Entry("A");
        var b = Entry("B");
        using var cts = new CancellationTokenSource();
        var calls = new List<IReadOnlyList<string>>();
        var fake = Fake(calls);
        var runner = new TitlePictureRunner(_library, async (args, ct) =>
        {
            var r = await fake(args, ct);
            await cts.CancelAsync();
            return r;
        }, () => false);

        await Assert.ThrowsAsync<OperationCanceledException>(() => runner.RunAsync([a, b], false, cts.Token));
        Assert.Single(calls);
    }

    [Fact]
    public void KillRunningWithNothingRunningDoesNothing() => TitlePictureRunner.KillRunning(); // V17-7c5 (L2): the close path is safe on an idle runner
}
