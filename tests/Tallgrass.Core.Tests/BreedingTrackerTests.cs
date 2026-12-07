using System.Text;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V143-4a: the breeding goal file (round trip, bad input, unreadable file kept) and the ranking (family match, Ditto,
/// order, what nobody has, Gen 1-2 skipped). Gen 3 natures come from PID % 25 (3 = Adamant, 5 = Bold).</summary>
public sealed class BreedingTrackerTests : IDisposable
{
    private const int Adamant = 3;
    private const int Bold = 5;

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-breed-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void MissingFileIsAnEmptyGoal()
    {
        var goal = BreedingGoal.Load(root);
        Assert.True(goal.IsEmpty);
        Assert.Equal(0, goal.Species);
        Assert.Equal(-1, goal.Nature);
        Assert.False(goal.Unreadable);
        Assert.Equal("Any species, any nature, no IVs set", goal.Text);
    }

    [Fact]
    public void GoalRoundTripsAndRejectsOutOfRangeValues()
    {
        var goal = BreedingGoal.Load(root);
        Assert.True(goal.SetSpecies(4));
        Assert.False(goal.SetSpecies(650));
        Assert.True(goal.SetNature(Adamant));
        Assert.False(goal.SetNature(25));
        Assert.True(goal.SetIv(0, 31));
        Assert.True(goal.SetIv(5, 30));
        Assert.False(goal.SetIv(1, 32));
        Assert.False(goal.SetIv(6, 31));
        goal.Save(root);

        Assert.Equal("{\"version\":1,\"species\":4,\"nature\":\"Adamant\",\"ivs\":[31,null,null,null,null,30]}",
            File.ReadAllText(BreedingGoal.PathFor(root), Encoding.UTF8));
        var back = BreedingGoal.Load(root);
        Assert.Equal(4, back.Species);
        Assert.Equal(Adamant, back.Nature);
        Assert.Equal([31, null, null, null, null, 30], back.Ivs);
        Assert.Equal("Charmander, Adamant, 31 HP / 30 Spe", back.Text);
        Assert.False(back.IsEmpty);
    }

    [Fact]
    public void ParseDropsBadValuesAndAcceptsLowerCaseNature()
    {
        var goal = BreedingGoal.Parse("{\"species\":999,\"nature\":\"jolly\",\"ivs\":[40,\"x\",31,-1,null,31,31]}");
        Assert.Equal(0, goal.Species);
        Assert.Equal("Jolly", BreedingGoal.NatureName(goal.Nature));
        Assert.Equal([null, null, 31, null, null, 31], goal.Ivs);
        Assert.Throws<FormatException>(() => BreedingGoal.Parse("[1,2]"));
    }

    [Fact]
    public void UnreadableFileIsMovedAsideOnSave()
    {
        var path = BreedingGoal.PathFor(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{not json");
        var logs = new List<string>();

        var goal = BreedingGoal.Load(root, logs.Add);
        Assert.True(goal.Unreadable);
        Assert.Single(logs);
        goal.SetIv(1, 31);
        goal.Save(root);

        Assert.Equal("{not json", File.ReadAllText(path + ".unreadable"));
        Assert.Equal([null, 31, null, null, null, null], BreedingGoal.Load(root).Ivs);
    }

    [Fact]
    public void GoalFolderIsBackedUp() => Assert.Contains(BreedingGoal.FolderName, LibraryBackup.TallgrassDataFolders);

    [Fact]
    public void FamilyGoesBackToTheFirstStageIncludingBabies()
    {
        Assert.Equal(4, BreedingTracker.FamilyOf(6));
        Assert.Equal(4, BreedingTracker.FamilyOf(4));
        Assert.Equal(172, BreedingTracker.FamilyOf(26));
        Assert.Equal(133, BreedingTracker.FamilyOf(196));
        Assert.Equal(132, BreedingTracker.FamilyOf(132));
    }

    [Fact]
    public void RankingPutsTheClosestFirstAndCountsFamilyAndDitto()
    {
        var goal = new BreedingGoal();
        goal.SetSpecies(4);
        goal.SetNature(Adamant);
        goal.SetIv(0, 31);
        goal.SetIv(1, 31);
        goal.SetIv(5, 31);

        var pool = new[]
        {
            Mon("a", 6, Bold, [31, 31, 0, 0, 0, 31]), // nature only
            Mon("b", 4, Adamant, [31, 31, 0, 0, 0, 31]), // meets it
            Mon("c", 132, Adamant, [20, 31, 0, 0, 0, 31]), // Ditto, HP 11 short
            Mon("d", 7, Adamant, [31, 31, 31, 31, 31, 31]), // Squirtle: other family
            Mon("e", 5, Adamant, [30, 31, 0, 0, 0, 31]), // HP 1 short
            Mon("f", 4, -1, [], gen1: true), // Gen 1: skipped
        };

        var ranking = BreedingTracker.Rank(goal, pool.Select(p => p.Mon), m => pool.Single(p => p.Mon == m).Pk);

        // a and e both miss one part; a is 0 IV points short (an Everstone fixes a nature), e is 1.
        Assert.Equal(["b", "a", "e", "c"], ranking.Candidates.Select(c => c.Mon.Key));
        Assert.True(ranking.Candidates[0].Meets);
        Assert.Equal(["Adamant nature (is Bold)"], ranking.Candidates[1].Missing);
        Assert.Equal(["HP 30, wants 31"], ranking.Candidates[2].Missing);
        Assert.Equal(1, ranking.Candidates[2].PointsShort);
        Assert.Equal("Adamant, 20/31/0/0/0/31", ranking.Candidates[3].Stats);
        Assert.Empty(ranking.NobodyHas);
        Assert.Equal(1, ranking.Skipped);
    }

    [Fact]
    public void NobodyHasNamesEachGoalPartNoPokemonCarries()
    {
        var goal = new BreedingGoal();
        goal.SetNature(Adamant);
        goal.SetIv(3, 31);
        goal.SetIv(4, 25);
        var pool = new[] { Mon("a", 25, Bold, [31, 31, 31, 30, 25, 31]), Mon("b", 1, Bold, [0, 0, 0, 0, 0, 0]) };

        var ranking = BreedingTracker.Rank(goal, pool.Select(p => p.Mon), m => pool.Single(p => p.Mon == m).Pk);

        Assert.Equal(2, ranking.Candidates.Count);
        Assert.Equal(["Adamant nature", "SpA 31+"], ranking.NobodyHas);
    }

    [Fact]
    public void UnreadablePokemonAreSkippedNotRanked()
    {
        var goal = new BreedingGoal();
        goal.SetIv(0, 31);
        var mon = new TeamPoolMon("x", new DexHolding(25, false, true, "Vault", 5));

        var ranking = BreedingTracker.Rank(goal, [mon], _ => null);

        Assert.Empty(ranking.Candidates);
        Assert.Equal(1, ranking.Skipped);
        Assert.Equal(["HP 31+"], ranking.NobodyHas);
    }

    private static (TeamPoolMon Mon, PKM Pk) Mon(string key, int species, int nature, int[] ivs, bool gen1 = false)
    {
        var mon = new TeamPoolMon(key, new DexHolding(species, false, true, "Test", 5));
        if (gen1)
        {
            return (mon, new PK1 { Species = (ushort)species });
        }

        var pk = new PK3 { Species = (ushort)species, PID = (uint)nature };
        pk.IV_HP = ivs[0];
        pk.IV_ATK = ivs[1];
        pk.IV_DEF = ivs[2];
        pk.IV_SPA = ivs[3];
        pk.IV_SPD = ivs[4];
        pk.IV_SPE = ivs[5];
        return (mon, pk);
    }
}
