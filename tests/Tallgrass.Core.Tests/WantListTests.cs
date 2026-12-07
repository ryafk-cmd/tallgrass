using System.Text;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V142-3: the want list file (round trip, bad input, unreadable file kept) and the have and want export (rows, text, files).</summary>
public sealed class WantListTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 15, 3, 0, 0, TimeSpan.FromHours(11));
    private static readonly int[] Both = [25, 151];
    private static readonly int[] OnlyMew = [151];
    private static readonly int[] OnlyCharmander = [4];
    private static readonly int[] OnlySquirtle = [7];

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-want-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void MissingFileIsAnEmptyList()
    {
        var list = WantList.Load(root);
        Assert.Empty(list.Species);
        Assert.False(list.Unreadable);
    }

    [Fact]
    public void ListRoundTripsSortedWithoutRepeats()
    {
        var list = WantList.Load(root);
        Assert.True(list.Add(151));
        Assert.True(list.Add(25));
        Assert.False(list.Add(25));
        Assert.False(list.Add(0));
        Assert.False(list.Add(650));
        list.Save(root);

        Assert.Equal("{\"version\":1,\"species\":[25,151]}", File.ReadAllText(WantList.PathFor(root)));
        var again = WantList.Load(root);
        Assert.Equal(Both, again.Species);
        Assert.True(again.Remove(25));
        again.Save(root);
        Assert.Equal(OnlyMew, WantList.Load(root).Species);
    }

    [Fact]
    public void OutOfRangeNumbersInAHandMadeFileAreDropped()
    {
        File.WriteAllText(WantList.PathFor(root), "{\"version\":1,\"species\":[0,4,4,9999,\"x\",1.5]}");
        Assert.Equal(OnlyCharmander, WantList.Load(root).Species);
    }

    [Fact]
    public void UnreadableFileStartsEmptyAndIsMovedAsideOnSave()
    {
        File.WriteAllText(WantList.PathFor(root), "not json");
        var logged = new List<string>();
        var list = WantList.Load(root, logged.Add);
        Assert.True(list.Unreadable);
        Assert.Empty(list.Species);
        Assert.Single(logged);

        list.Add(7);
        list.Save(root);
        Assert.Equal("not json", File.ReadAllText(WantList.PathFor(root) + ".unreadable"));
        Assert.Equal(OnlySquirtle, WantList.Load(root).Species);
    }

    private static DexScopeReport National()
    {
        var input = new LivingDexInput(
            [new DexHolding(25, false, true, "POKEMON RED"), new DexHolding(25, false, true, "Vault"), new DexHolding(4, false, true, "Vault")],
            [new DexCaught("POKEMON RED", new HashSet<int> { 1, 4, 25 })]);
        return LivingDex.National(LivingDex.Build(input));
    }

    [Fact]
    public void RowsListHeldSpeciesThenWantsWithState()
    {
        var want = WantList.Empty;
        want.Add(150);
        want.Add(1);
        want.Add(25);
        var rows = HaveWantExport.Rows(National(), want);

        Assert.Equal(
            [
                "Have,004,Charmander,Vault",
                "Have,025,Pikachu,\"POKEMON RED, Vault\"",
                "Want,001,Bulbasaur,\"caught, not held\"",
                "Want,025,Pikachu,\"held now (POKEMON RED, Vault)\"",
                "Want,150,Mewtwo,missing",
            ],
            rows.Select(r => string.Join(',', r.Select(CollectionCsv.Quote))));
    }

    [Fact]
    public void TextHasAHaveBlockAndAWantBlock()
    {
        var text = HaveWantExport.Text(HaveWantExport.Rows(National(), WantList.Empty), T0);
        Assert.Equal(
            "Have and want list, 15 Oct 2026\r\n\r\nHave (2)\r\n#004 Charmander (Vault)\r\n#025 Pikachu (POKEMON RED, Vault)\r\n\r\nWant (0)\r\n(none)\r\n",
            text);
    }

    [Fact]
    public void ExportWritesCsvAndTextBesideVaultCsvNeverOverwrites()
    {
        var want = WantList.Empty;
        want.Add(150);
        var first = HaveWantExport.Export(root, National(), want, T0);
        var second = HaveWantExport.Export(root, National(), want, T0);

        Assert.True(first.Ok, first.Message);
        var folder = CollectionExport.Folder(root);
        Assert.Equal(Path.Combine(folder, "Have and want 2026-10-15 0300.csv"), first.CsvFile);
        Assert.Equal(Path.Combine(folder, "Have and want 2026-10-15 0300.txt"), first.TextFile);
        Assert.Equal(Path.Combine(folder, "Have and want 2026-10-15 0300 (2).csv"), second.CsvFile);
        Assert.Contains("2 you have and 1 you want", first.Message, StringComparison.Ordinal);

        var bytes = File.ReadAllBytes(first.CsvFile!);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var csv = Encoding.UTF8.GetString(bytes[3..]);
        Assert.StartsWith("List,Number,Species,Notes\r\nHave,004,Charmander,Vault\r\n", csv, StringComparison.Ordinal);
        Assert.EndsWith("Want,150,Mewtwo,missing\r\n", csv, StringComparison.Ordinal);
        Assert.Contains("Want (1)\r\n#150 Mewtwo (missing)", File.ReadAllText(first.TextFile!), StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedTextWriteLeavesNoLoneCsv()
    {
        var want = WantList.Empty;
        want.Add(150);
        var folder = CollectionExport.Folder(root);
        // A directory squatting on the .txt name makes the second write fail after the .csv is down.
        Directory.CreateDirectory(Path.Combine(folder, "Have and want 2026-10-15 0300.txt"));

        var result = HaveWantExport.Export(root, National(), want, T0);

        Assert.False(result.Ok);
        Assert.False(File.Exists(Path.Combine(folder, "Have and want 2026-10-15 0300.csv")));
    }

    [Fact]
    public void NothingHeldNothingWantedWritesNoFile()
    {
        var empty = LivingDex.National(LivingDex.Build(new LivingDexInput([], [])));
        var result = HaveWantExport.Export(root, empty, WantList.Empty, T0);
        Assert.False(result.Ok);
        Assert.False(Directory.Exists(CollectionExport.Folder(root)));
    }
}
