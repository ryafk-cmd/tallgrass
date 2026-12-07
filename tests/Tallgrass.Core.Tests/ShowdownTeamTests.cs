using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-6: the party as Pokemon Showdown text (PKHeX.Core's exporter) and the plain messages when there is none.</summary>
public class ShowdownTeamTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-showdown-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    internal static SAV3E PartyOfTwo()
    {
        var sav = new SAV3E(false);
        var treecko = sav.BlankPKM;
        treecko.Species = 252;
        treecko.CurrentLevel = 15;
        treecko.SetMoves([1, 43, 71, 98]);
        treecko.Nickname = "Leafy";
        treecko.HeldItem = 197; // Lucky Egg
        treecko.EV_ATK = 252;
        treecko.EV_SPE = 252;
        treecko.IV_HP = 31;
        treecko.IV_ATK = 31;
        treecko.IV_DEF = 30;
        treecko.IV_SPA = 0;
        treecko.IV_SPD = 31;
        treecko.IV_SPE = 31;
        treecko.PID = 0x10203040;
        treecko.Language = (int)LanguageID.English;
        treecko.OriginalTrainerName = "AA";
        sav.SetPartySlotAtIndex(treecko, 0);
        var poochyena = sav.BlankPKM;
        poochyena.Species = 261;
        poochyena.CurrentLevel = 7;
        poochyena.SetMoves([33, 45]);
        poochyena.ClearNickname();
        poochyena.PID = 0x10203041;
        poochyena.Language = (int)LanguageID.English;
        poochyena.OriginalTrainerName = "AA";
        sav.SetPartySlotAtIndex(poochyena, 1);
        return sav;
    }

    [Fact]
    public void ExportHasOneBlockPerPartyMemberWithNicknameItemEvsIvsAndMoves()
    {
        var text = ShowdownTeam.FromSave(PartyOfTwo())!;
        var blocks = text.Trim().Split(Environment.NewLine + Environment.NewLine);
        Assert.Equal(2, blocks.Length);
        Assert.StartsWith("Leafy (Treecko)", blocks[0], StringComparison.Ordinal);
        Assert.Contains("@ Lucky Egg", blocks[0], StringComparison.Ordinal);
        Assert.Contains("Level: 15", blocks[0]);
        Assert.Contains("EVs: 252 Atk / 252 Spe", blocks[0]);
        Assert.Contains("IVs: 30 Def / 0 SpA", blocks[0]);
        Assert.Equal(4, blocks[0].Split('\n').Count(l => l.StartsWith("- ", StringComparison.Ordinal)));
        Assert.StartsWith("Poochyena", blocks[1], StringComparison.Ordinal);
        Assert.Equal(2, blocks[1].Split('\n').Count(l => l.StartsWith("- ", StringComparison.Ordinal)));
    }

    [Fact]
    public void EmptyPartyGivesNoText()
    {
        Assert.Null(ShowdownTeam.FromSave(new SAV3E(false)));
    }

    [Fact]
    public void GameWithoutASaveSaysSoAndA3DsGameSaysUnsupported()
    {
        var rom = Path.Combine(root, "emerald.gba");
        File.WriteAllBytes(rom, [0]);
        var none = ShowdownTeam.ForGame("Emerald", GameSystem.GameBoyAdvance, rom);
        Assert.Null(none.Text);
        Assert.Contains("no save yet", none.Message);
        Assert.Contains("3DS", ShowdownTeam.ForGame("Sun", GameSystem.Nintendo3DS, rom).Message);
    }

    [Fact]
    public void GameWithASaveReadsTheNewestSave()
    {
        // A blank Gen 3 save cannot be written by PKHeX, so the file round trip uses a Gen 1 save (named type, as MilestoneTests does).
        var rom = Path.Combine(root, "red.gb");
        File.WriteAllBytes(rom, [0]);
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        var charmander = sav.BlankPKM;
        charmander.Species = 4;
        charmander.CurrentLevel = 12;
        charmander.SetMoves([10, 45]);
        sav.SetPartySlotAtIndex(charmander, 0);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), sav.Write(BinaryExportSetting.None).ToArray());
        SaveFile? Load(byte[] bytes) => new SAV1(bytes, LanguageID.English, GameVersion.RD);
        var result = ShowdownTeam.ForGame("Red", GameSystem.GameBoy, rom, Load);
        Assert.NotNull(result.Text);
        Assert.Contains("Charmander", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Level: 12", result.Text, StringComparison.Ordinal);
        Assert.Contains("team copied", result.Message, StringComparison.Ordinal);

        var unreadable = ShowdownTeam.ForGame("Red", GameSystem.GameBoy, rom, _ => null);
        Assert.Null(unreadable.Text);
        Assert.Contains("could not be read", unreadable.Message);
    }
}
