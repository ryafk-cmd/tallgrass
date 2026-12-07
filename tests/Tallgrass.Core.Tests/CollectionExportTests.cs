using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-4e3: the Collection's Export and Open in PKHeX actions, on a Red save built through the importer's real layout.</summary>
public sealed class CollectionExportTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 3, 22, 0, 0, TimeSpan.FromHours(10));

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-export-").FullName;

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

    private LivingDexInput RedWithCharmanderAndAVaultPikachu()
    {
        var red = VaultTests.Import(root, "POKEMON RED");
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };
        foreach (var (species, level, slot, party) in new[] { ((ushort)4, (byte)12, 0, true), ((ushort)25, (byte)7, 0, false) })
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
            if (party)
            {
                sav.SetPartySlotAtIndex(pk, slot);
            }
            else
            {
                sav.SetBoxSlotAtIndex(pk, 0, slot);
            }
        }

        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(red), sav.Write().ToArray());
        Assert.True(VaultService.Deposit(Library, red, 0, 0, T0, Gen1).Ok);
        var games = LivingDexService.Games(Library, new LibraryImporter(Library).ReadManifest());
        return LivingDexService.Load(Library, games, Gen1);
    }

    [Fact]
    public void ExportWritesAFileThatPkhexReadsBackAsTheSameSpecies()
    {
        var input = RedWithCharmanderAndAVaultPikachu();
        var charmander = input.Holdings.Single(h => h.Species == 4);

        var result = CollectionExport.Export(Library, charmander);

        Assert.True(result.Ok, result.Message);
        Assert.StartsWith(CollectionExport.Folder(Library), result.File);
        Assert.EndsWith(".pk1", result.File);
        var pk = FileUtil.GetSupportedFile(result.File!) as PKM;
        Assert.NotNull(pk);
        Assert.Equal(4, pk.Species);
        Assert.Equal(12, pk.CurrentLevel);
    }

    [Fact]
    public void ExportCopiesAVaultPokemonAndLeavesTheVaultAlone()
    {
        var input = RedWithCharmanderAndAVaultPikachu();
        var pikachu = input.Holdings.Single(h => h.Species == 25);
        var vaultFolder = new VaultStore(Library).FolderPath;
        var before = Directory.EnumerateFiles(vaultFolder).Select(f => (f, File.ReadAllBytes(f).Length)).ToList();

        var result = CollectionExport.Export(Library, pikachu);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(25, ((PKM)FileUtil.GetSupportedFile(result.File!)!).Species);
        Assert.Equal(before, Directory.EnumerateFiles(vaultFolder).Select(f => (f, File.ReadAllBytes(f).Length)).ToList());
    }

    [Fact]
    public void ASecondExportOfTheSamePokemonGetsANumberedName()
    {
        var charmander = RedWithCharmanderAndAVaultPikachu().Holdings.Single(h => h.Species == 4);

        var first = CollectionExport.Export(Library, charmander);
        var second = CollectionExport.Export(Library, charmander);

        Assert.True(first.Ok && second.Ok);
        Assert.NotEqual(first.File, second.File);
        Assert.Contains("(2)", Path.GetFileName(second.File));
        Assert.Equal(2, Directory.GetFiles(CollectionExport.Folder(Library)).Length);
    }

    [Fact]
    public void ExportSaysWhatIsWrongWhenThePokemonCannotBeRead()
    {
        var result = CollectionExport.Export(Library, new DexHolding(4, false, true, "Red"));

        Assert.False(result.Ok);
        Assert.Contains("cannot be exported", result.Message);
    }

    [Fact]
    public void OpenInPkhexWithoutAPathSaysHowAndWritesNothing()
    {
        var charmander = RedWithCharmanderAndAVaultPikachu().Holdings.Single(h => h.Species == 4);

        var result = CollectionExport.OpenInPkhex(Library, charmander, "");

        Assert.False(result.Ok);
        Assert.Equal(CollectionExport.NeedsPathMessage, result.Message);
        Assert.False(Directory.Exists(CollectionExport.Folder(Library)));
    }

    [Fact]
    public void OpenInPkhexExportsThenHandsTheFileToPkhex()
    {
        var charmander = RedWithCharmanderAndAVaultPikachu().Holdings.Single(h => h.Species == 4);
        var fakeExe = Path.Combine(root, "PKHeX.exe");
        File.WriteAllText(fakeExe, "not a program");
        (string Exe, string File)? started = null;

        var result = CollectionExport.OpenInPkhex(Library, charmander, fakeExe, (exe, file) => started = (exe, file));

        Assert.True(result.Ok, result.Message);
        Assert.Equal(fakeExe, started?.Exe);
        Assert.Equal(result.File, started?.File);
        Assert.True(File.Exists(result.File));
    }

    [Fact]
    public void ThePkhexPathSurvivesResetToClassic()
    {
        var store = new AppPrefsStore(Library);
        Directory.CreateDirectory(Library);

        store.SetPkhexPath("\"C:\\Tools\\PKHeX.exe\" ");
        var after = store.ResetToClassic();

        Assert.Equal("C:\\Tools\\PKHeX.exe", after.PkhexPath);
        Assert.Equal("C:\\Tools\\PKHeX.exe", store.Read().PkhexPath);
    }
}
