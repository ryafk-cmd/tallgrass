using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V152-3: stats at Lv 50 and 100 on the reference card, checked against cases worked by hand and against PKHeX's own stat calculation
/// for every generation (plans/V152-3.md).</summary>
public class LevelStatsTests
{
    private const int Chansey = 113, Mewtwo = 150, Tyranitar = 248, Blissey = 242, Shedinja = 292, Garchomp = 445, Hydreigon = 635, Sylveon = 700, Mimikyu = 778;

    private static LevelStatRow Row(LevelStatsCard card, string label) => card.Rows.Single(r => r.Label == label);

    [Fact]
    public void BlisseyAtLevelOneHundredHasTheKnownHpExtremes()
    {
        var hp = Row(LevelStats.Card(3, Blissey)!, "HP");

        Assert.Equal(new StatRange(620, 714), hp.Level100);
        Assert.Equal(new StatRange(315, 362), hp.Level50);
    }

    [Fact]
    public void GarchompAttackAppliesTheNatureToBothEnds()
    {
        var atk = Row(LevelStats.Card(4, Garchomp)!, "Attack");

        Assert.Equal(new StatRange(238, 394), atk.Level100);
        Assert.Equal(new StatRange(121, 200), atk.Level50);
    }

    [Fact]
    public void ShedinjasHpIsOneAtEveryLevelInEveryModernGeneration()
    {
        foreach (var generation in new[] { 3, 4, 5, 6, 7 })
        {
            var hp = Row(LevelStats.Card(generation, Shedinja)!, "HP");
            Assert.Equal(new StatRange(1, 1), hp.Level50);
            Assert.Equal(new StatRange(1, 1), hp.Level100);
        }
    }

    [Fact]
    public void TheCatalogueListsLevelStatsAsAComfortOnTheGamePage()
    {
        var feature = FeatureCatalogue.Find("reference-level-stats");

        Assert.NotNull(feature);
        Assert.Equal(FeatureHome.GamePage, feature.Home);
        Assert.Equal(FeatureKind.Comfort, feature.Kind);
    }

    [Fact]
    public void GenerationOneHasFiveStatsOneSpecialAndNoNature()
    {
        var card = LevelStats.Card(1, Chansey)!;

        Assert.True(card.UsesDvs);
        Assert.Equal(["HP", "Attack", "Defense", "Speed", "Special"], card.Rows.Select(r => r.Label));
        Assert.Equal(new StatRange(610, 703), Row(card, "HP").Level100);
        Assert.False(LevelStats.Card(3, Chansey)!.UsesDvs);
    }

    [Fact]
    public void AMissingSpeciesGivesNoCard()
    {
        Assert.Null(LevelStats.Card(1, 152));
        Assert.Null(LevelStats.Card(3, 0));
        Assert.Null(LevelStats.Card(8, 1));
    }

    // PKHeX's own numbers: the same Pokemon built at the extremes and run through ResetPartyStats.

    private static PKM Built(int generation, int species, int level, bool high, int nature)
    {
        PKM pk = generation switch
        {
            1 => new PK1 { Species = (ushort)species },
            2 => new PK2 { Species = (ushort)species },
            3 => new PK3 { Species = (ushort)species, Version = GameVersion.E },
            4 => new PK4 { Species = (ushort)species, Version = GameVersion.Pt },
            5 => new PK5 { Species = (ushort)species, Version = GameVersion.B2 },
            6 => new PK6 { Species = (ushort)species, Version = GameVersion.AS },
            _ => new PK7 { Species = (ushort)species, Version = GameVersion.US },
        };
        pk.CurrentLevel = (byte)level;
        var iv = high ? pk.MaxIV : 0;
        pk.IV_HP = iv;
        pk.IV_ATK = iv;
        pk.IV_DEF = iv;
        pk.IV_SPA = iv;
        pk.IV_SPD = iv;
        pk.IV_SPE = iv;
        if (generation <= 2)
        {
            var statExp = high ? 65535 : 0;
            pk.EV_HP = statExp;
            pk.EV_ATK = statExp;
            pk.EV_DEF = statExp;
            pk.EV_SPA = statExp;
            pk.EV_SPD = statExp;
            pk.EV_SPE = statExp;
        }
        else
        {
            var ev = high ? 252 : 0;
            pk.EV_HP = ev;
            pk.EV_ATK = ev;
            pk.EV_DEF = ev;
            pk.EV_SPA = ev;
            pk.EV_SPD = ev;
            pk.EV_SPE = ev;
            pk.SetPIDNature((Nature)nature);
            pk.Nature = (Nature)nature;
        }

        pk.ResetPartyStats();
        return pk;
    }

    /// <summary>A nature that raises (or lowers) the stat at <paramref name="role"/> (0 Attack .. 4 Sp. Def): the nature number is up x 5 + down.</summary>
    private static int NatureFor(int role, bool raise) => raise ? role * 5 + (role + 1) % 5 : (role + 1) % 5 * 5 + role;

    private static int Read(PKM pk, string label) => label switch
    {
        "HP" => pk.Stat_HPMax,
        "Attack" => pk.Stat_ATK,
        "Defense" => pk.Stat_DEF,
        "Speed" => pk.Stat_SPE,
        "Sp. Atk" or "Special" => pk.Stat_SPA,
        _ => pk.Stat_SPD,
    };

    public static TheoryData<int, int> Cases => new()
    {
        { 1, Chansey }, { 1, Mewtwo }, { 2, Tyranitar }, { 2, Chansey }, { 3, Blissey }, { 3, Shedinja },
        { 4, Garchomp }, { 5, Hydreigon }, { 6, Sylveon }, { 7, Mimikyu },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryStatMatchesPkhexAtBothEndsAndBothLevels(int generation, int species)
    {
        var card = LevelStats.Card(generation, species)!;
        var roles = new Dictionary<string, int> { ["Attack"] = 0, ["Defense"] = 1, ["Speed"] = 2, ["Sp. Atk"] = 3, ["Sp. Def"] = 4 };
        foreach (var row in card.Rows)
        {
            foreach (var (level, range) in new[] { (50, row.Level50), (100, row.Level100) })
            {
                var lowNature = 0;
                var highNature = 0;
                if (generation >= 3 && roles.TryGetValue(row.Label, out var role))
                {
                    lowNature = NatureFor(role, raise: false);
                    highNature = NatureFor(role, raise: true);
                }

                Assert.Equal(Read(Built(generation, species, level, high: false, lowNature), row.Label), range.Low);
                Assert.Equal(Read(Built(generation, species, level, high: true, highNature), row.Label), range.High);
            }
        }
    }
}
