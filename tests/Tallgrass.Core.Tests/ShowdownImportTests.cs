using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V146-3: Showdown text pasted into the Team builder, read back with PKHeX.Core's parser, checked per generation and
/// matched to owned Pokemon.</summary>
public class ShowdownImportTests
{
    private static string Normal(string s) => s.Replace("\r", "", StringComparison.Ordinal).Trim();

    [Fact]
    public void ExportedPartyReadsBackToTheSameText()
    {
        var text = ShowdownTeam.FromSave(ShowdownTeamTests.PartyOfTwo())!;
        var result = ShowdownImport.Read(text);
        Assert.Empty(result.Rejected);
        var blocks = Normal(text).Split("\n\n");
        Assert.Equal(blocks.Length, result.Sets.Count);
        for (var i = 0; i < blocks.Length; i++)
        {
            Assert.Equal(i + 1, result.Sets[i].Index);
            Assert.Equal(blocks[i], Normal(result.Sets[i].Set.Text));
        }

        Assert.Equal("Treecko", result.Sets[0].Name);
        Assert.Equal("Poochyena", result.Sets[1].Name);
    }

    [Fact]
    public void UnknownSpeciesAndUnreadableLinesAreRejectedWithAReason()
    {
        var result = ShowdownImport.Read("Notamon\n- Tackle\n\r\n\r\nPikachu\n- Flibbertigibbet\n\nPikachu @ Light Ball\n- Thunderbolt");
        Assert.Single(result.Sets);
        Assert.Equal(3, result.Sets[0].Index);
        Assert.Equal(2, result.Rejected.Count);
        Assert.Equal((1, "Notamon"), (result.Rejected[0].Index, result.Rejected[0].FirstLine));
        Assert.Contains("names no Pokémon", result.Rejected[0].Reason, StringComparison.Ordinal);
        Assert.Equal(2, result.Rejected[1].Index);
        Assert.StartsWith("could not read: ", result.Rejected[1].Reason, StringComparison.Ordinal);
        Assert.Contains("Flibbertigibbet", result.Rejected[1].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ASeventhSetIsLeftOut()
    {
        var text = string.Join("\n\n", Enumerable.Repeat("Pikachu\n- Thunder Shock", 7));
        var result = ShowdownImport.Read(text);
        Assert.Equal(ShowdownImport.MaxSets, result.Sets.Count);
        var seventh = Assert.Single(result.Rejected);
        Assert.Equal(7, seventh.Index);
        Assert.Contains("a team holds 6", seventh.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyPasteGivesNothing()
    {
        var result = ShowdownImport.Read("  \n\n ");
        Assert.Empty(result.Sets);
        Assert.Empty(result.Rejected);
        Assert.Empty(ShowdownImport.Read(null).Sets);
    }

    private static PKHeX.Core.ShowdownSet One(string text) => Assert.Single(ShowdownImport.Read(text).Sets).Set;

    [Fact]
    public void ALevelUpSetIsLegalInGen3()
    {
        var (legal, note) = ShowdownImport.Check(One("Treecko\nLevel: 15\n- Pound\n- Leer\n- Absorb\n- Quick Attack"), 3);
        Assert.True(legal, note);
        Assert.Equal("legal set for Gen 3", note);
    }

    [Fact]
    public void AMoveTheSpeciesCannotLearnIsNotLegal()
    {
        var (legal, note) = ShowdownImport.Check(One("Treecko\nLevel: 50\n- Pound\n- Flamethrower"), 3);
        Assert.False(legal);
        Assert.Equal("no Gen 3 Treecko can know Pound, Flamethrower together.", note);
    }

    [Fact]
    public void EvsOverFiveHundredTenAreNotLegal()
    {
        var (legal, note) = ShowdownImport.Check(One("Treecko\nEVs: 252 HP / 252 Atk / 252 Spe\n- Pound"), 3);
        Assert.False(legal);
        Assert.Contains("756", note, StringComparison.Ordinal);
    }

    [Fact]
    public void ALaterSpeciesMoveOrItemIsNotInAnEarlierGeneration()
    {
        Assert.Equal((false, "Turtwig is not in Gen 3 games."), ShowdownImport.Check(One("Turtwig\n- Tackle"), 3));
        Assert.Equal((false, "Pokémon hold no items in Gen 1."), ShowdownImport.Check(One("Pikachu @ Light Ball\n- Thunder Shock"), 1));
        Assert.False(ShowdownImport.Check(One("Pikachu\n- Iron Tail"), 1).Legal);
    }

    [Theory]
    [InlineData("Choice Scarf", 3)]
    [InlineData("Choice Scarf", 2)]
    [InlineData("Focus Sash", 3)]
    [InlineData("Life Orb", 3)]
    [InlineData("Expert Belt", 3)]
    [InlineData("Choice Specs", 3)]
    [InlineData("Eviolite", 4)]
    [InlineData("Assault Vest", 5)]
    [InlineData("Venusaurite", 5)]
    [InlineData("Light Clay", 3)]
    public void AnItemTheGameDoesNotHaveIsNotLegal(string item, int generation)
    {
        var (legal, note) = ShowdownImport.Check(One($"Pikachu @ {item}\n- Thunder Shock"), generation);
        Assert.False(legal, note);
        Assert.Contains("Gen " + generation, note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Light Ball", 2)]
    [InlineData("Light Ball", 3)]
    [InlineData("Choice Scarf", 4)]
    [InlineData("Light Ball", 5)]
    [InlineData("Light Ball", 6)]
    [InlineData("Light Ball", 7)]
    [InlineData("Choice Band", 3)]
    public void AnItemTheGameHasStaysLegal(string item, int generation)
    {
        var (legal, note) = ShowdownImport.Check(One($"Pikachu @ {item}\n- Thunder Shock"), generation);
        Assert.True(legal, note);
    }

    [Fact]
    public void LinesSplitTheSetIntoTitleDetailsAndMoves()
    {
        var (title, details, moves) = ShowdownImport.Lines(One("Leafy (Treecko) @ Lucky Egg\nLevel: 15\nEVs: 252 Atk / 252 Spe\nJolly Nature\n- Pound\n- Leer"));
        Assert.Equal("Leafy (Treecko) @ Lucky Egg", title);
        Assert.Contains("Level: 15", details, StringComparison.Ordinal);
        Assert.Contains("EVs: 252 Atk / 252 Spe", details, StringComparison.Ordinal);
        Assert.Contains("Jolly Nature", details, StringComparison.Ordinal);
        Assert.DoesNotContain("Pound", details, StringComparison.Ordinal);
        Assert.Equal("Pound, Leer", moves);
    }

    [Fact]
    public void MatchPicksTheSameShinyStateThenTheNearestLevelAndUsesEachOnce()
    {
        var pool = new[]
        {
            new TeamPoolMon("a", new DexHolding(252, true, true, "Emerald", 15)),
            new TeamPoolMon("b", new DexHolding(252, false, true, "Emerald", 40)),
            new TeamPoolMon("c", new DexHolding(252, false, true, "Vault", 14)),
        };
        var sets = ShowdownImport.Read("Treecko\nLevel: 15\n- Pound\n\nTreecko\nLevel: 15\n- Pound\n\nPikachu\n- Thunder Shock").Sets;
        var picks = ShowdownImport.Match(sets, pool);
        Assert.Equal(["c", "b", null], picks.Select(p => p?.Key));
    }
}
