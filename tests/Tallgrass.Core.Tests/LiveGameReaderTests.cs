using System.Buffers.Binary;
using System.Security.Cryptography;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-1a: the live game reader's data files, decoding against synthetic game memory, and proof that
/// nothing on the read path can write game memory. The real-game check is tools/win/v14-1a-check.ps1.</summary>
public class LiveGameReaderTests
{
    [Theory]
    [InlineData(GameSystem.GameBoy, "POKEMON RED", "", "pokered")]
    [InlineData(GameSystem.GameBoy, "POKEMON BLUE", "", "pokered")]
    [InlineData(GameSystem.GameBoyColor, "POKEMON YEL", "", "pokeyellow")]
    [InlineData(GameSystem.GameBoyColor, "POKEMON_GLD", "", "pokegold")]
    [InlineData(GameSystem.GameBoyColor, "POKEMON_SLV", "", "pokegold")]
    [InlineData(GameSystem.GameBoyColor, "PM_CRYSTAL", "", "pokecrystal")]
    [InlineData(GameSystem.GameBoyAdvance, "POKEMON EMER", "BPEE", "pokeemerald")]
    [InlineData(GameSystem.GameBoyAdvance, "POKEMON RUBY", "AXVE", "pokeruby")]
    [InlineData(GameSystem.GameBoyAdvance, "POKEMON SAPP", "AXPE", "pokeruby")]
    [InlineData(GameSystem.GameBoyAdvance, "POKEMON FIRE", "BPRE", "pokefirered")]
    [InlineData(GameSystem.GameBoyAdvance, "POKEMON LEAF", "BPGE", "pokefirered")]
    [InlineData(GameSystem.NintendoDS, "POKEMON PL", "CPUE", "pokeplatinum")]
    public void BundledMapsMatchTheirGames(GameSystem system, string title, string code, string expected)
    {
        Assert.Equal(expected, LiveMap.For(new RomInfo(system, title, code, "x"))?.Id);
    }

    [Theory]
    [InlineData(GameSystem.GameBoyAdvance, "POKEMON RUBY", "AXVD")]  // German Ruby: no pret build, not covered
    [InlineData(GameSystem.GameBoyAdvance, "POKEMON EMER", "BPEP")] // Europe build: pokeemerald.sym is the USA one
    [InlineData(GameSystem.NintendoDS, "POKEMON PL", "CPUP")]      // Platinum Europe: its own ARM9 binary, not dumped
    [InlineData(GameSystem.NintendoDS, "POKEMON HG", "IPKE")]
    public void GamesWithoutAMapGetNone(GameSystem system, string title, string code)
    {
        Assert.Null(LiveMap.For(new RomInfo(system, title, code, "x")));
    }

    [Fact]
    public void EveryBundledMapNamesItsSourceAndASanePartyStruct()
    {
        Assert.Equal(["pokecrystal", "pokeemerald", "pokefirered", "pokegold", "pokeplatinum", "pokered", "pokeruby", "pokeyellow"], LiveMap.All.Select(m => m.Id).Order().ToArray());
        foreach (var map in LiveMap.All)
        {
            Assert.Equal(map.Generation switch { 1 => 44, 2 => 48, 3 => 100, _ => 236 }, map.PartyMonSize);
            Assert.Equal(map.Id == "pokeruby" ? 0 : map.Generation switch { 3 => 2, 4 => 1, _ => 0 }, map.BlockPointers.Length); // Ruby/Sapphire keep the save blocks at fixed addresses
            Assert.Equal(map.Generation == 4 ? 2 : 1, map.MapNumberSize);
        }
    }

    [Fact]
    public void Gen4FollowsThePlatinumPointerAndReadsAWideZoneId()
    {
        // Task V14-1b: 0x02101D2C holds a pointer; the save's general block sits at +0xCFF4 (party count 0x9C, party
        // 0xA0, money 0x7C, badges 0x82, zone id u16 0x1280 inside it), as measured on a real Platinum RAM dump.
        var map = LiveMap.All.Single(m => m.Id == "pokeplatinum");
        var ram = new byte[0x400000];
        const uint pointer = 0x02271134;
        var general = (int)(pointer - 0x02000000) + 0xCFF4;
        BinaryPrimitives.WriteUInt32LittleEndian(ram.AsSpan(0x101D2C), pointer);
        ram[general + 0x9C] = 2;
        var turtwig = Mon(new PK4 { PID = 0x10203040, Language = 2 }, 387, 15, [33, 110, 71, 75]);
        turtwig.PartyBytes(encrypted: true).CopyTo(ram, general + 0xA0);
        Mon(new PK4 { PID = 0x10203041, Language = 2 }, 396, 7, [33, 45]).PartyBytes(encrypted: true).CopyTo(ram, general + 0xA0 + 236);
        BinaryPrimitives.WriteUInt32LittleEndian(ram.AsSpan(general + 0x7C), 12345);
        ram[general + 0x82] = 0b0000_0101;
        BinaryPrimitives.WriteUInt16LittleEndian(ram.AsSpan(general + 0x1280), 415);

        var snap = LiveGameReader.Read(new ByteArrayGameMemory(0x02000000, ram), map)!;

        Assert.Equal(2, snap.Party.Count);
        Assert.Equal((387, "Turtwig", 15), (snap.Party[0].Species, snap.Party[0].SpeciesName, snap.Party[0].Level));
        Assert.Equal((turtwig.Stat_HPMax - 2, turtwig.Stat_HPMax), (snap.Party[0].Hp, snap.Party[0].MaxHp));
        Assert.Equal(["Tackle", "Withdraw", "Absorb", "Razor Leaf"], snap.Party[0].MoveNames);
        Assert.Equal((396, "Starly"), (snap.Party[1].Species, snap.Party[1].SpeciesName));
        Assert.Equal(12345, snap.Money);
        Assert.Equal((0b101, 2), (snap.BadgeBits, snap.BadgeCount));
        Assert.Equal((0, 415), (snap.MapGroup, snap.MapNumber));
    }

    [Fact]
    public void Gen4GivesNoSnapshotWhileThePointerIsUnsetOrOutsideMainRam()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokeplatinum");
        var ram = new byte[0x400000];
        Assert.Null(LiveGameReader.Read(new ByteArrayGameMemory(0x02000000, ram), map)); // title screen: pointer 0
        BinaryPrimitives.WriteUInt32LittleEndian(ram.AsSpan(0x101D2C), 0x023FF000); // block runs past the 4 MiB
        Assert.Null(LiveGameReader.Read(new ByteArrayGameMemory(0x02000000, ram), map));
    }

    [Fact]
    public void Gen1PartyMoneyBadgesAndMapAreReadFromWram()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokered");
        var wram = new byte[0x2000];
        var mons = new[] { Mon(new PK1(), 4, 12, [10, 45, 52]), Mon(new PK1(), 25, 5, [84]) };
        wram[0xD163 - 0xC000] = 2;
        for (var i = 0; i < mons.Length; i++)
        {
            mons[i].PartyBytes().CopyTo(wram, 0xD16B - 0xC000 + (i * 44));
        }

        wram[0xD347 - 0xC000] = 0x01;
        wram[0xD348 - 0xC000] = 0x23;
        wram[0xD349 - 0xC000] = 0x45; // BCD 012345
        wram[0xD356 - 0xC000] = 0b1000_0101;
        wram[0xD35E - 0xC000] = 38;

        var snap = LiveGameReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!;

        Assert.Equal(2, snap.Party.Count);
        Assert.Equal((4, "Charmander", 12), (snap.Party[0].Species, snap.Party[0].SpeciesName, snap.Party[0].Level));
        Assert.Equal(mons[0].Stat_HPMax - 2, snap.Party[0].Hp);
        Assert.Equal(mons[0].Stat_HPMax, snap.Party[0].MaxHp);
        Assert.Equal(["Scratch", "Growl", "Ember"], snap.Party[0].MoveNames);
        Assert.Equal(25, snap.Party[1].Species);
        Assert.Equal(12345, snap.Money);
        Assert.Equal((0b1000_0101, 3), (snap.BadgeBits, snap.BadgeCount));
        Assert.Equal((0, 38), (snap.MapGroup, snap.MapNumber));
    }

    [Fact]
    public void Gen2ReadsBigEndianMoneyAndBothBadgeBytes()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokecrystal");
        var wram = new byte[0x2000];
        wram[0xDCD7 - 0xC000] = 1;
        Mon(new PK2(), 155, 14, [33, 43]).PartyBytes().CopyTo(wram, 0xDCDF - 0xC000);
        wram[0xD84E - 0xC000] = 0x00;
        wram[0xD84F - 0xC000] = 0x30;
        wram[0xD850 - 0xC000] = 0x39; // 0x003039 = 12345
        wram[0xD857 - 0xC000] = 0x07; // Johto: 3 badges
        wram[0xD858 - 0xC000] = 0x01; // Kanto: Boulder
        wram[0xDCB5 - 0xC000] = 24;
        wram[0xDCB6 - 0xC000] = 7;

        var snap = LiveGameReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!;

        Assert.Equal((155, 14), (snap.Party[0].Species, snap.Party[0].Level));
        Assert.Equal(12345, snap.Money);
        Assert.Equal((0x0107, 4), (snap.BadgeBits, snap.BadgeCount));
        Assert.Equal((24, 7), (snap.MapGroup, snap.MapNumber));
    }

    [Fact]
    public void Gen3FollowsSaveBlockPointersDecryptsMoneyAndReadsBadgeFlags()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokeemerald");
        var ewram = new byte[0x40000];
        var iwram = new byte[0x8000];
        const uint block1 = 0x02025A00, block2 = 0x02024A54, key = 0xA1B2C3D4;
        BinaryPrimitives.WriteUInt32LittleEndian(iwram.AsSpan(0x5D8C), block1);
        BinaryPrimitives.WriteUInt32LittleEndian(iwram.AsSpan(0x5D90), block2);
        ewram[0x244E9] = 1;
        var pk = Mon(new PK3 { PID = 0x10203040, Language = 2 }, 252, 15, [1, 43, 71, 98]);
        pk.PartyBytes(encrypted: true).CopyTo(ewram, 0x244EC);
        BinaryPrimitives.WriteUInt32LittleEndian(ewram.AsSpan((int)(block2 - 0x02000000) + 0xAC), key);
        BinaryPrimitives.WriteUInt32LittleEndian(ewram.AsSpan((int)(block1 - 0x02000000) + 0x490), 12345u ^ key);
        var flags = (int)(block1 - 0x02000000) + 0x1270;
        foreach (var badge in new[] { 0, 1, 3 })
        {
            var flag = 0x867 + badge;
            ewram[flags + (flag / 8)] |= (byte)(1 << (flag % 8));
        }

        ewram[(int)(block1 - 0x02000000) + 4] = 1;
        ewram[(int)(block1 - 0x02000000) + 5] = 0;
        var memory = new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, ewram), new ByteArrayGameMemory(0x03000000, iwram)]);

        var snap = LiveGameReader.Read(memory, map)!;

        Assert.Equal((252, "Treecko", 15), (snap.Party[0].Species, snap.Party[0].SpeciesName, snap.Party[0].Level));
        Assert.Equal(["Pound", "Leer", "Absorb", "Quick Attack"], snap.Party[0].MoveNames);
        Assert.Equal(12345, snap.Money);
        Assert.Equal((0b1011, 3), (snap.BadgeBits, snap.BadgeCount));
        Assert.Equal((1, 0), (snap.MapGroup, snap.MapNumber));
    }

    [Fact]
    public void RubySapphireReadFixedAddressSaveBlocksWithPlainMoney()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokeruby");
        var ewram = new byte[0x40000];
        var iwram = new byte[0x8000];
        const int block1 = 0x02025734 - 0x02000000;
        iwram[0x4350] = 1;
        var pk = Mon(new PK3 { PID = 0x10203040, Language = 2 }, 255, 12, [10, 52, 0, 0]);
        pk.PartyBytes(encrypted: true).CopyTo(iwram, 0x4360);
        BinaryPrimitives.WriteUInt32LittleEndian(ewram.AsSpan(block1 + 0x490), 54321u);
        foreach (var badge in new[] { 2, 4 })
        {
            var flag = 0x807 + badge;
            ewram[block1 + 0x1220 + (flag / 8)] |= (byte)(1 << (flag % 8));
        }

        ewram[block1 + 4] = 0;
        ewram[block1 + 5] = 9;
        var memory = new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, ewram), new ByteArrayGameMemory(0x03000000, iwram)]);

        var snap = LiveGameReader.Read(memory, map)!;

        Assert.Equal((255, 12), (snap.Party[0].Species, snap.Party[0].Level));
        Assert.Equal(54321, snap.Money);
        Assert.Equal((0b10100, 2), (snap.BadgeBits, snap.BadgeCount));
        Assert.Equal((0, 9), (snap.MapGroup, snap.MapNumber));
    }

    [Fact]
    public void FireRedLeafGreenUseTheirOwnFlagBaseAndMoneyOffset()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokefirered");
        var ewram = new byte[0x40000];
        var iwram = new byte[0x8000];
        const uint block1 = 0x0202552C, block2 = 0x02024588, key = 0x0BADF00D;
        BinaryPrimitives.WriteUInt32LittleEndian(iwram.AsSpan(0x5008), block1);
        BinaryPrimitives.WriteUInt32LittleEndian(iwram.AsSpan(0x500C), block2);
        ewram[0x24029] = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(ewram.AsSpan((int)(block2 - 0x02000000) + 0xF20), key);
        BinaryPrimitives.WriteUInt32LittleEndian(ewram.AsSpan((int)(block1 - 0x02000000) + 0x290), 777u ^ key);
        var flag = 0x820 + 7;
        ewram[(int)(block1 - 0x02000000) + 0xEE0 + (flag / 8)] |= (byte)(1 << (flag % 8));
        ewram[(int)(block1 - 0x02000000) + 4] = 3;
        ewram[(int)(block1 - 0x02000000) + 5] = 1;
        var memory = new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, ewram), new ByteArrayGameMemory(0x03000000, iwram)]);

        var snap = LiveGameReader.Read(memory, map)!;

        Assert.Empty(snap.Party);
        Assert.Equal(777, snap.Money);
        Assert.Equal((0x80, 1), (snap.BadgeBits, snap.BadgeCount));
        Assert.Equal((3, 1), (snap.MapGroup, snap.MapNumber));
    }

    [Fact]
    public void NoSnapshotBeforeTheGameHasSaneData()
    {
        var red = LiveMap.All.Single(m => m.Id == "pokered");
        var wram = new byte[0x2000];
        wram[0xD163 - 0xC000] = 0xFF; // uninitialised party count
        Assert.Null(LiveGameReader.Read(new ByteArrayGameMemory(0xC000, wram), red));

        var emerald = LiveMap.All.Single(m => m.Id == "pokeemerald");
        var noBlocks = new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, new byte[0x40000]), new ByteArrayGameMemory(0x03000000, new byte[0x8000])]);
        Assert.Null(LiveGameReader.Read(noBlocks, emerald)); // save block pointers still 0 (title screen)
        Assert.Null(LiveGameReader.Read(new ByteArrayGameMemory(0xC000, new byte[16]), red)); // range not mapped
    }

    [Fact]
    public void ReadingNeverChangesGameMemory()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokered");
        var wram = new byte[0x2000];
        RandomNumberGenerator.Fill(wram);
        wram[0xD163 - 0xC000] = 6;
        var before = SHA256.HashData(wram);

        var snap = LiveGameReader.Read(new ByteArrayGameMemory(0xC000, wram), map);
        Assert.NotNull(snap);
        snap.Party[0].Moves.AsSpan().Clear(); // mutating what came back must not reach memory either

        Assert.Equal(before, SHA256.HashData(wram));
    }

    [Fact]
    public void TheMemoryInterfaceHasNoWritePath()
    {
        var methods = typeof(IReadOnlyGameMemory).GetMethods();
        var only = Assert.Single(methods);
        Assert.Equal(nameof(IReadOnlyGameMemory.TryRead), only.Name);
        Assert.Equal([typeof(uint), typeof(Span<byte>)], only.GetParameters().Select(p => p.ParameterType).ToArray());
        Assert.Empty(typeof(IReadOnlyGameMemory).GetProperties());
    }

    [Fact]
    public void ThePlayersMemoryViewOnlyReadsCoreMemory()
    {
        // The Player's implementation over the core's real memory: its only access is a ReadOnlySpan copied out.
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Tallgrass.sln")))
        {
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("repo root");
        }

        var view = File.ReadAllText(Path.Combine(root, "src", "Tallgrass.Player", "Libretro", "LibretroGameMemory.cs"));
        Assert.Contains("new ReadOnlySpan<byte>(", view, StringComparison.Ordinal);
        foreach (var banned in new[] { "Marshal.", "new Span<byte>(", "SetMemory", "SetSaveRam", "Unserialize", "NativeMemory" })
        {
            Assert.DoesNotContain(banned, view, StringComparison.Ordinal);
        }

        foreach (var core in new[] { "LiveGameReader.cs", "LiveMap.cs", "LiveGameMemory.cs" })
        {
            var text = File.ReadAllText(Path.Combine(root, "src", "Tallgrass.Core", core));
            Assert.DoesNotContain("Marshal.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("unsafe", text, StringComparison.Ordinal);
        }
    }

    private static T Mon<T>(T pk, ushort species, byte level, ushort[] moves) where T : PKM
    {
        pk.Species = species;
        pk.CurrentLevel = level;
        pk.SetMoves(moves);
        pk.ResetPartyStats();
        pk.Stat_HPCurrent = pk.Stat_HPMax - 2;
        if (pk is PK3 or PK4)
        {
            pk.RefreshChecksum();
        }

        return pk;
    }
}

internal static class PartyBytesExtensions
{
    /// <summary>The party struct exactly as the game keeps it in RAM (Gen 3: encrypted). A GB PKM's own Data is
    /// that struct; its WriteDecryptedDataParty adds a one-entry list wrapper (count, species list, names) instead.</summary>
    public static byte[] PartyBytes(this PKM pk, bool encrypted = false)
    {
        if (!encrypted)
        {
            return pk.Data.ToArray(); // 44 bytes (PK1) / 48 (PK2); SIZE_PARTY counts the list wrapper too
        }

        var bytes = new byte[pk.SIZE_PARTY];
        pk.WriteEncryptedDataParty(bytes);
        return bytes;
    }
}
