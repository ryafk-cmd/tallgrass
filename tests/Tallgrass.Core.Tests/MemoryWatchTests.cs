using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V136-2: the memory watch list (MemoryWatchStore, MemoryWatchSupport, MemoryWatcher).</summary>
public class MemoryWatchTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-watch-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Rom(string name)
    {
        var path = Path.Combine(root, name + ".gb");
        File.WriteAllBytes(path, [1, 2, 3, (byte)name[0]]);
        return path;
    }

    [Fact]
    public void WatchFolderIsInTheLibraryBackup()
    {
        Assert.Contains(MemoryWatchStore.FolderName, LibraryBackup.TallgrassDataFolders);
    }

    [Fact]
    public void ListRoundTripsInOrderAndPerGame()
    {
        var store = new MemoryWatchStore(root);
        var a = Rom("a");
        var b = Rom("b");
        store.Add(a, GameSystem.GameBoy, "  Money ", 0xD347, 2, WatchFormat.Number);
        var second = store.Add(a, GameSystem.GameBoy, "Badges", 0xD356, 1, WatchFormat.Hex);
        Assert.Equal(["Money", "Badges"], store.Read(a).Select(e => e.Label));
        Assert.Empty(store.Read(b));
        Assert.True(store.Rename(a, second.Id, "Badge bits"));
        Assert.Equal("Badge bits", store.Read(a)[1].Label);
        Assert.True(store.Remove(a, second.Id));
        Assert.Single(store.Read(a));
        Assert.False(store.Remove(a, second.Id));
        Assert.False(store.Rename(a, second.Id, "x"));
    }

    [Fact]
    public void AGameHoldsAtMostEightRows()
    {
        var store = new MemoryWatchStore(root);
        var rom = Rom("full");
        for (var i = 0; i < MemoryWatchStore.MaxEntries; i++)
        {
            store.Add(rom, GameSystem.GameBoy, "row " + i, (uint)(0xC000 + i), 1, WatchFormat.Hex);
        }

        var ex = Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.GameBoy, "ninth", 0xC100, 1, WatchFormat.Hex));
        Assert.Contains("up to 8", ex.Message, StringComparison.Ordinal);
        Assert.Equal(8, store.Read(rom).Count);
    }

    [Fact]
    public void ACorruptFileIsMovedAsideAndReadsAsEmpty()
    {
        var store = new MemoryWatchStore(root);
        var rom = Rom("bad");
        store.Add(rom, GameSystem.GameBoy, "Money", 0xD347, 2, WatchFormat.Number);
        File.WriteAllText(store.PathFor(rom), "{ not json");
        string? moved = null;
        Assert.Empty(store.Read(rom, p => moved = p));
        Assert.NotNull(moved);
        Assert.False(File.Exists(store.PathFor(rom)));
        store.Add(rom, GameSystem.GameBoy, "Again", 0xC000, 1, WatchFormat.Hex);
        Assert.Single(store.Read(rom));
    }

    [Theory]
    [InlineData(GameSystem.GameBoy, 0xFFFFu, 1, null)]
    [InlineData(GameSystem.GameBoyColor, 0xFFFFu, 2, "outside")]
    [InlineData(GameSystem.GameBoy, 0x10000u, 1, "outside")]
    [InlineData(GameSystem.GameBoyAdvance, 0x02000000u, 4, null)]
    [InlineData(GameSystem.GameBoyAdvance, 0x0203FFFDu, 4, "outside")]
    [InlineData(GameSystem.GameBoyAdvance, 0x03007FFCu, 4, null)]
    [InlineData(GameSystem.GameBoyAdvance, 0x04000000u, 1, "outside")]
    [InlineData(GameSystem.NintendoDS, 0x023FFFFCu, 4, null)]
    [InlineData(GameSystem.NintendoDS, 0x02400000u, 1, "outside")]
    [InlineData(GameSystem.GameBoy, 0xC000u, 3, "1, 2 or 4")]
    [InlineData(GameSystem.GameBoy, 0xC000u, 0, "1, 2 or 4")]
    [InlineData(GameSystem.Nintendo3DS, 0x08000000u, 4, "does not share")]
    [InlineData(GameSystem.Unknown, 0u, 1, "does not share")]
    public void AddressAndSizeAreChecked(GameSystem system, uint address, int size, string? expected)
    {
        var problem = MemoryWatchSupport.Problem(system, address, size, "Value", 0);
        if (expected is null)
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.Contains(expected, problem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ABadAddressIsRejectedAndNothingIsSaved()
    {
        var store = new MemoryWatchStore(root);
        var rom = Rom("badaddr");
        Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.GameBoy, "Nowhere", 0x123456, 1, WatchFormat.Hex));
        Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.GameBoy, "   ", 0xC000, 1, WatchFormat.Hex));
        Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.GameBoy, new string('x', 41), 0xC000, 1, WatchFormat.Hex));
        Assert.Throws<ArgumentException>(() => store.Add(rom, GameSystem.Nintendo3DS, "3DS", 0x08000000, 1, WatchFormat.Hex));
        Assert.Empty(store.Read(rom));
        Assert.False(File.Exists(store.PathFor(rom)));
    }

    private static WatchEntry Entry(uint address, int size, WatchFormat format) =>
        new() { Id = Guid.NewGuid(), Label = "v", Address = address, Size = size, Format = format };

    [Fact]
    public void ValuesAreLittleEndianAndFormattedByWidth()
    {
        var memory = new ByteArrayGameMemory(0xC000, [0x34, 0x12, 0xFF, 0xFF, 0x80, 0x00, 0x00, 0x00, 0xFF]);
        var watcher = new MemoryWatcher([
            Entry(0xC000, 2, WatchFormat.Hex),
            Entry(0xC000, 2, WatchFormat.Number),
            Entry(0xC002, 2, WatchFormat.PlusMinus),
            Entry(0xC004, 1, WatchFormat.PlusMinus),
            Entry(0xC005, 4, WatchFormat.Hex),
            Entry(0xC005, 4, WatchFormat.PlusMinus),
        ]);
        var read = watcher.Update(memory);
        Assert.Equal(["0x1234", "4660", "-1", "-128", "0xFF000000", "-16777216"], read.Select(r => r.Text));
    }

    [Fact]
    public void FirstReadIsABaselineThenAChangeFlagsAndDecays()
    {
        var bytes = new byte[] { 5 };
        var memory = new ByteArrayGameMemory(0xC000, bytes);
        var watcher = new MemoryWatcher([Entry(0xC000, 1, WatchFormat.Number)]);
        Assert.False(watcher.Update(memory)[0].Changed);
        Assert.False(watcher.Update(memory)[0].Changed);
        bytes[0] = 6;
        var changed = watcher.Update(memory)[0];
        Assert.True(changed.Changed);
        Assert.Equal(1.0, changed.Strength);
        var strengths = new List<double>();
        for (var i = 0; i < MemoryWatcher.DecayReads; i++)
        {
            strengths.Add(watcher.Update(memory)[0].Strength);
        }

        Assert.Equal(0.0, strengths[^1]);
        Assert.True(strengths.Zip(strengths.Skip(1)).All(p => p.First > p.Second));
        Assert.False(watcher.Update(memory)[0].Changed);
        bytes[0] = 7;
        Assert.True(watcher.Update(memory)[0].Changed);
    }

    [Fact]
    public void AnUnreadableRowShowsDashesAndComesBackAsANewBaseline()
    {
        var bytes = new byte[] { 1 };
        var watcher = new MemoryWatcher([Entry(0xC000, 1, WatchFormat.Hex)]);
        Assert.Equal("0x01", watcher.Update(new ByteArrayGameMemory(0xC000, bytes))[0].Text);
        var gone = watcher.Update(new ByteArrayGameMemory(0x0, bytes))[0];
        Assert.Null(gone.Value);
        Assert.Equal("--", gone.Text);
        Assert.False(gone.Changed);
        bytes[0] = 9;
        var back = watcher.Update(new ByteArrayGameMemory(0xC000, bytes))[0];
        Assert.Equal("0x09", back.Text);
        Assert.False(back.Changed);
    }

    [Fact]
    public void WatchingNeverWritesGameMemory()
    {
        var bytes = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();
        var before = (byte[])bytes.Clone();
        var memory = new ByteArrayGameMemory(0xC000, bytes);
        var watcher = new MemoryWatcher([Entry(0xC000, 4, WatchFormat.Hex), Entry(0xC010, 2, WatchFormat.PlusMinus), Entry(0xFFFF, 1, WatchFormat.Hex)]);
        for (var i = 0; i < 50; i++)
        {
            watcher.Update(memory);
        }

        Assert.Equal(before, bytes);
        var writer = typeof(IGameMemoryWriter);
        var parameterTypes = typeof(MemoryWatcher).GetMembers(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly)
            .SelectMany(m => m switch
            {
                System.Reflection.MethodBase mb => mb.GetParameters().Select(p => p.ParameterType),
                System.Reflection.FieldInfo f => [f.FieldType],
                System.Reflection.PropertyInfo p => [p.PropertyType],
                _ => [],
            });
        Assert.DoesNotContain(parameterTypes, t => writer.IsAssignableFrom(t));
    }

    [Theory]
    [InlineData("C0A4", true, 0xC0A4u)]
    [InlineData("0xC0A4", true, 0xC0A4u)]
    [InlineData("0Xc0a4", true, 0xC0A4u)]
    [InlineData("$C0A4", true, 0xC0A4u)]
    [InlineData(" 0x 02 02 4000 ", true, 0x02024000u)]
    [InlineData("", false, 0u)]
    [InlineData(null, false, 0u)]
    [InlineData("0x", false, 0u)]
    [InlineData("xyz", false, 0u)]
    [InlineData("123456789", false, 0u)]
    [InlineData("-1", false, 0u)]
    public void AddressesAreTypedInHex(string? text, bool ok, uint expected)
    {
        Assert.Equal(ok, MemoryWatchSupport.TryParseAddress(text, out var address));
        Assert.Equal(expected, address);
    }

    [Fact]
    public void AddressesAreShownFourDigitsUpToFFFFOtherwiseEight()
    {
        Assert.Equal("0xC0A4", MemoryWatchSupport.FormatAddress(0xC0A4));
        Assert.Equal("0x0010", MemoryWatchSupport.FormatAddress(0x10));
        Assert.Equal("0x02024000", MemoryWatchSupport.FormatAddress(0x02024000));
    }

    [Fact]
    public void ThePanelSaysWhyItHasNoRowsAndStaysQuietWhenItHasSome()
    {
        var entry = new WatchEntry { Id = Guid.NewGuid(), Label = "Money", Address = 0xD347, Size = 2 };
        Assert.Equal((MemoryWatchPanel.EmptyTitle, MemoryWatchPanel.EmptyHint), MemoryWatchPanel.Message([], null));
        Assert.Equal((MemoryWatchPanel.EmptyTitle, MemoryWatchPanel.EmptyHint), MemoryWatchPanel.Message([], []));
        Assert.Equal((MemoryWatchPanel.WaitingTitle, MemoryWatchPanel.WaitingHint), MemoryWatchPanel.Message([entry], null));
        Assert.Equal((MemoryWatchPanel.WaitingTitle, MemoryWatchPanel.WaitingHint),
            MemoryWatchPanel.Message([entry], [new WatchReading(entry, null, "--", false, 0)]));
        Assert.Null(MemoryWatchPanel.Message([entry], [new WatchReading(entry, 5, "5", false, 0)]));
    }
}
