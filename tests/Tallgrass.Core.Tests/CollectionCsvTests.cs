using System.Text;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V138-5: the Vault list as a CSV file (columns, quoting, byte-order mark, blanks for what a format lacks, Exports folder).</summary>
public sealed class CollectionCsvTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 12, 20, 15, 0, TimeSpan.FromHours(10));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-csv-").FullName;

    private string Library => Path.Combine(root, "library");

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SaveFile? Gen1(byte[] bytes) => new SAV1(bytes, LanguageID.English, GameVersion.RD);

    // A Red save whose box 1 holds a Pikachu and a Charmander, both put in the Vault (a Gen 1 box closes its gap, so slot 0 twice).
    private void RedWithTwoInTheVault()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
        foreach (var (species, level, slot) in new[] { ((ushort)25, (byte)7, 0), ((ushort)4, (byte)12, 1) })
        {
            var pk = sav.BlankPKM;
            pk.Species = species;
            pk.CurrentLevel = level;
            pk.SetMoves([10]);
            pk.HealPP();
            pk.OriginalTrainerName = sav.OT;
            pk.TID16 = sav.TID16;
            pk.ClearNickname();
            pk.ResetPartyStats();
            sav.SetBoxSlotAtIndex(pk, 0, slot);
        }

        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), sav.Write().ToArray());
        var first = VaultService.Deposit(Library, red, 0, 0, T0, Gen1);
        Assert.True(first.Ok, first.Message);
        var second = VaultService.Deposit(Library, red, 0, 0, T0, Gen1);
        Assert.True(second.Ok, second.Message);
    }

    [Theory]
    [InlineData("Pikachu", "Pikachu")]
    [InlineData("A,B", "\"A,B\"")]
    [InlineData("Say \"hi\"", "\"Say \"\"hi\"\"\"")]
    [InlineData("two\nlines", "\"two\nlines\"")]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("-5", "'-5")]
    [InlineData("", "")]
    [InlineData("Poké", "Poké")]
    public void QuoteHandlesCommasQuotesLineBreaksAndFormulas(string text, string expected) =>
        Assert.Equal(expected, CollectionCsv.Quote(text));

    [Fact]
    public void BuildWritesTheHeaderAndOneCrLfLinePerRow()
    {
        var text = CollectionCsv.Build([["Pikachu", "7", "", "", "1/2/3/4/5/6", "", "No", "Ash, Jr", "Red", "a.pk1"]]);
        Assert.Equal("Species,Level,Nature,Ability,IVs,Ball,Shiny,OT,Game,Save\r\nPikachu,7,,,1/2/3/4/5/6,,No,\"Ash, Jr\",Red,a.pk1\r\n", text);
    }

    [Fact]
    public void ARowOfAGameBoyAdvancePokemonCarriesNatureAbilityBallAndIvs()
    {
        var pk = new PK3 { Species = 25, PID = 3, TID16 = 5000, OriginalTrainerName = "A,B", Ball = 4, IV_HP = 31, IV_ATK = 30, IV_DEF = 29, IV_SPA = 28, IV_SPD = 27, IV_SPE = 26 };
        pk.CurrentLevel = 5;

        var row = CollectionCsv.Row(pk, "Pokemon Ruby", "x.pk3");

        Assert.Equal("Pikachu", row[0]);
        Assert.Equal("5", row[1]);
        Assert.Equal("Adamant", row[2]);
        Assert.Equal("Static", row[3]);
        Assert.Equal("31/30/29/28/27/26", row[4]);
        Assert.Contains("Ball", row[5], StringComparison.Ordinal);
        Assert.Equal("No", row[6]);
        Assert.Equal(["A,B", "Pokemon Ruby", "x.pk3"], row[7..]);
    }

    [Fact]
    public void AGameBoyPokemonLeavesNatureAbilityAndBallBlank()
    {
        var pk = new PK1 { Species = 25 };
        var row = CollectionCsv.Row(pk, "Pokemon Red", "y.pk1");
        Assert.Equal("", row[2]);
        Assert.Equal("", row[3]);
        Assert.Equal("", row[5]);
    }

    [Fact]
    public void ExportVaultWritesABomFileInTheExportsFolderWithOneRowPerPokemon()
    {
        RedWithTwoInTheVault();
        var vaultFolder = new VaultStore(Library).FolderPath;
        var before = Directory.EnumerateFiles(vaultFolder).Select(f => (f, File.ReadAllBytes(f).Length)).ToList();

        var result = CollectionCsv.ExportVault(Library, T0);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(2, result.Rows);
        Assert.Equal(Path.Combine(CollectionExport.Folder(Library), "Vault 2026-10-12 2015.csv"), result.File);
        var bytes = File.ReadAllBytes(result.File!);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Species,Level,Nature,Ability,IVs,Ball,Shiny,OT,Game,Save", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.Contains(lines, l => l.StartsWith("Pikachu,7,,,", StringComparison.Ordinal) && l.Contains(",No,RED,", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Charmander,12,", StringComparison.Ordinal));
        Assert.Equal(before, Directory.EnumerateFiles(vaultFolder).Select(f => (f, File.ReadAllBytes(f).Length)).ToList());
    }

    [Fact]
    public void ASecondExportInTheSameMinuteGetsANumberedName()
    {
        RedWithTwoInTheVault();
        var first = CollectionCsv.ExportVault(Library, T0);
        var second = CollectionCsv.ExportVault(Library, T0);
        Assert.NotEqual(first.File, second.File);
        Assert.Contains("(2)", Path.GetFileName(second.File), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyVaultSaysSoAndWritesNothing()
    {
        var result = CollectionCsv.ExportVault(Library, T0);
        Assert.False(result.Ok);
        Assert.Contains("empty", result.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(CollectionExport.Folder(Library)));
    }

    [Fact]
    public void AMissingVaultFileStillGetsARowFromTheIndexWithBlanks()
    {
        RedWithTwoInTheVault();
        var store = new VaultStore(Library);
        var entry = store.ReadIndex().Entries.First();
        var rows = new List<string[]> { CollectionCsv.Row(entry) };
        Assert.Equal(entry.SpeciesName, rows[0][0]);
        Assert.Equal("", rows[0][2]);
        Assert.Equal(entry.FileName, rows[0][9]);
    }
}
