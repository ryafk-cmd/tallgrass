using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V144-4: the ball grid groups species by the ball stored on each Gen 3+ Pokemon, lists every ball the player's games
/// can hold (used or not), and leaves Game Boy Pokemon (no ball) and unreadable files out.</summary>
public sealed class BallTrackerTests
{
    [Fact]
    public void BallIdsAndNamesComeFromPkhex()
    {
        Assert.Equal((1, 2, 3, 4), ((int)Ball.Master, (int)Ball.Ultra, (int)Ball.Great, (int)Ball.Poke));
        Assert.Equal((12, 25, 26), ((int)Ball.Premier, (int)Ball.Dream, (int)Ball.Beast));
        Assert.Equal(26, BallTracker.LastBall);
        Assert.Equal([4, 3, 2, 1, 5, 6], BallTracker.Order(6));
    }

    [Fact]
    public void SpeciesAreGroupedByTheirBall()
    {
        var pool = new[]
        {
            Mon("a", new PK3(), 1, Ball.Poke), Mon("b", new PK3(), 1, Ball.Poke), Mon("c", new PK3(), 1, Ball.Great),
            Mon("d", new PK3(), 25, Ball.Premier),
        };

        var report = Build(pool);

        Assert.Equal(12, report.Balls.Count); // Gen 3 holds Master to Premier, nothing newer
        Assert.Equal(["Poké Ball", "Great Ball", "Ultra Ball", "Master Ball", "Safari Ball"], report.Balls.Take(5).Select(b => b.Name));
        Assert.Equal(2, report.Cell(1, (int)Ball.Poke));
        Assert.Equal(1, report.Cell(1, (int)Ball.Great));
        Assert.Equal(0, report.Cell(25, (int)Ball.Poke));
        var premier = Assert.Single(report.Balls.Single(b => b.Ball == (int)Ball.Premier).Species);
        Assert.Equal(("Pikachu", "d"), (premier.Name, Assert.Single(premier.Copies).Key));
        Assert.Equal(3, report.Used.Count());
        Assert.Equal(9, report.Unused.Count());
        Assert.Equal(3, report.Pairs);
        Assert.Equal(4, report.Compared);
    }

    [Fact]
    public void ANewerGameWidensTheGridToItsBalls()
    {
        var report = Build([Mon("a", new PK3(), 1, Ball.Poke), Mon("b", new PK7(), 793, Ball.Beast)]);

        Assert.Equal(26, report.Balls.Count);
        Assert.Equal("Beast Ball", report.Balls[^1].Name);
        Assert.Equal(1, report.Cell(793, (int)Ball.Beast));
    }

    [Fact]
    public void GameBoyPokemonHaveNoBallAndUnreadableOnesAreSkipped()
    {
        var gb = Mon("gb", new PK1(), 25, Ball.None);
        var unreadable = (new TeamPoolMon("x", new DexHolding(4, false, true, "Vault", 20)), (PKM?)null);
        var noBall = Mon("zero", new PK3(), 4, Ball.None);

        var report = BallTracker.Build([gb.Mon, unreadable.Item1, noBall.Mon], m => m == gb.Mon ? gb.Pk : m == noBall.Mon ? noBall.Pk : null);

        Assert.Empty(report.Used);
        Assert.Empty(report.Balls); // no Gen 3+ Pokemon read, so no ball row is drawn
        Assert.Equal((1, 1, 2), (report.Compared, report.NoBall, report.Skipped));
    }

    private static BallReport Build((TeamPoolMon Mon, PKM Pk)[] pool) =>
        BallTracker.Build(pool.Select(p => p.Mon), m => pool.Single(p => p.Mon == m).Pk);

    private static (TeamPoolMon Mon, PKM Pk) Mon(string key, PKM pk, int species, Ball ball)
    {
        pk.Species = (ushort)species;
        pk.CurrentLevel = 20;
        if (pk.Format >= 3)
        {
            pk.Ball = (byte)ball;
        }

        return (new TeamPoolMon(key, new DexHolding(species, false, true, "Test", 20)), pk);
    }
}
