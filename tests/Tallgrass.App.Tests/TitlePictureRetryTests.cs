using Tallgrass.Core;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-8: look-alike covers get other capture moments, with a fake Player run (no process, no window).</summary>
public sealed class TitlePictureRetryTests : IDisposable
{
    private readonly string _library = Path.Combine(Path.GetTempPath(), "tg-coverretry-" + Guid.NewGuid().ToString("N"));

    public TitlePictureRetryTests() => Directory.CreateDirectory(Path.Combine(_library, "Covers"));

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

    private static byte[] Png(Func<int, int, byte> grey)
    {
        const int w = 160, h = 144;
        var rgb = new byte[w * h * 3];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                rgb[(y * w + x) * 3] = rgb[(y * w + x) * 3 + 1] = rgb[(y * w + x) * 3 + 2] = grey(x, y);
            }
        }

        return PngWriter.Write(rgb, w, h);
    }

    private static readonly byte[] Ramp = Png((x, _) => (byte)(255 * x / 160));
    private static readonly byte[] Checker = Png((x, y) => (byte)(((x / 18 + y / 18) % 2) * 255));
    private static readonly byte[] Blank = Png((_, _) => 0);

    private LibraryEntry Game(string name, int daysLater)
    {
        var entry = new LibraryEntry(GameSystem.GameBoyColor, name, "", "USA", 2, name + ".gbc", "sha" + name, DateTimeOffset.UnixEpoch.AddDays(daysLater), name + ".gbc");
        File.WriteAllBytes(Path.Combine(_library, entry.LibraryFileName), [1, 2, 3]);
        File.WriteAllBytes(TitlePictureCache.PathFor(_library, entry), Ramp);
        return entry;
    }

    private static Func<IReadOnlyList<string>, CancellationToken, Task<int>> Player(List<IReadOnlyList<string>> calls, Func<int, byte[]> picture) =>
        (args, _) =>
        {
            calls.Add(args);
            File.WriteAllBytes(args[2], picture(int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture)));
            return Task.FromResult(0);
        };

    [Fact]
    public async Task TheLaterImportGetsAnotherMomentAndKeepsItWhenItIsDistinct()
    {
        var first = Game("Crystal", 0);
        var second = Game("CrystalCopy", 1);
        var calls = new List<IReadOnlyList<string>>();
        var ready = new List<string>();
        // the title frame count of a GBC game is 3600; the first retry runs 60 % of it
        var runner = new TitlePictureRunner(_library, Player(calls, frames => frames == 2160 ? Checker : Blank), () => false);
        runner.PictureReady += e => ready.Add(e.Title);

        var left = await runner.RetryLookAlikesAsync([first, second], CancellationToken.None);

        Assert.Empty(left);
        Assert.Single(calls);
        Assert.Equal("2160", calls[0][3]);
        Assert.Equal(["CrystalCopy"], ready);
        Assert.Equal(Ramp, File.ReadAllBytes(TitlePictureCache.PathFor(_library, first)));
        Assert.Equal(Checker, File.ReadAllBytes(TitlePictureCache.PathFor(_library, second)));
        Assert.Equal(1, CoverMoments.Attempts(_library, second));
        Assert.False(File.Exists(CoverMoments.TryPath(_library, second)));
    }

    [Fact]
    public async Task BlankCapturesAreRejectedAndTheGameStopsAfterThreeTries()
    {
        var first = Game("Crystal", 0);
        var second = Game("CrystalCopy", 1);
        var calls = new List<IReadOnlyList<string>>();
        var runner = new TitlePictureRunner(_library, Player(calls, _ => Blank), () => false);

        var left = await runner.RetryLookAlikesAsync([first, second], CancellationToken.None);

        Assert.Single(left);
        Assert.Equal(["2160", "5040", "1260"], calls.Select(c => c[3]));
        Assert.Equal(Ramp, File.ReadAllBytes(TitlePictureCache.PathFor(_library, second)));
        Assert.Equal(3, CoverMoments.Attempts(_library, second));

        calls.Clear();
        await runner.RetryLookAlikesAsync([first, second], CancellationToken.None);
        Assert.Empty(calls); // its tries are used up: nothing is run again at the next start
    }

    [Fact]
    public async Task AHackIsRetriedBeforeAStockGameEvenWhenItWasImportedFirst()
    {
        var stock = Game("Crystal", 1);
        var hack = Game("CrystalHack", 0) with { IsHack = true };
        var calls = new List<IReadOnlyList<string>>();
        var runner = new TitlePictureRunner(_library, Player(calls, _ => Checker), () => false);

        await runner.RetryLookAlikesAsync([stock, hack], CancellationToken.None);

        Assert.Single(calls);
        Assert.EndsWith("CrystalHack.gbc", calls[0][1], StringComparison.Ordinal);
    }

    [Fact]
    public void LoserRulesAndUsableCaptures()
    {
        var a = Game("A", 0);
        var b = Game("B", 5);
        Assert.Equal("B", CoverMoments.Loser(a, b).Title);
        Assert.Equal("A", CoverMoments.Loser(a with { IsHack = true }, b).Title);
        Assert.False(CoverMoments.IsUsable(PngReader.Decode(Blank)!));
        Assert.True(CoverMoments.IsUsable(PngReader.Decode(Checker)!));
        Assert.Equal(60, CoverMoments.Frames(100, 3));
        Assert.Equal(3600, CoverMoments.Frames(3600, 0));
    }
}
