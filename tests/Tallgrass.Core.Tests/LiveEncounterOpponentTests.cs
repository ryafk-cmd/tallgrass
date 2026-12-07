using System.Buffers.Binary;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V163-2: the foe out now in wild and trainer battles (LiveEncounterSnapshot.Opponent). Memory is hand-built from the
/// pret layout in plans/V163-1.md, at the addresses each bundled map names; not read from a live trainer battle (UNVERIFIED).</summary>
public class LiveEncounterOpponentTests
{
    /// <summary>Game Boy WRAM (C000-FFFF) or GBA EWRAM + IWRAM, written by address.</summary>
    private sealed class Ram
    {
        private readonly byte[] _wram = new byte[0x4000];
        private readonly byte[] _ewram = new byte[0x40000];
        private readonly byte[] _iwram = new byte[0x8000];

        public void Write(uint address, ReadOnlySpan<byte> bytes) => bytes.CopyTo(address switch
        {
            >= 0x03000000 => _iwram.AsSpan((int)(address - 0x03000000)),
            >= 0x02000000 => _ewram.AsSpan((int)(address - 0x02000000)),
            _ => _wram.AsSpan((int)(address - 0xC000)),
        });

        public void Byte(LiveLocation at, int value) => Write(at.Address!.Value, [(byte)value]);

        public void U32(LiveLocation at, uint value)
        {
            var b = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(b, value);
            Write(at.Address!.Value, b);
        }

        public LiveEncounterSnapshot? Read(LiveMap map) => LiveEncounterReader.Read(
            map.Generation == 3
                ? new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, _ewram), new ByteArrayGameMemory(0x03000000, _iwram)])
                : new ByteArrayGameMemory(0xC000, _wram),
            map);
    }

    private static LiveMap Map(string id) => LiveMap.All.Single(m => m.Id == id);

    private static LiveEncounterMap Enc(string id) => Map(id).Encounter!;

    /// <summary>A battle struct: Gen 1 (species internal index, HP +1, level +0E, max HP +0F, Atk/Def/Spd/Special +11..+17) or
    /// Gen 2 (species national, level +0D, HP +10, max HP +12, Atk/Def/Spe/SpA/SpD +14..+1C); words big-endian.</summary>
    private static byte[] BattleStruct(int generation, byte species, int level, int hp, int maxHp, int atk, int def, int spa, int spd)
    {
        var s = new byte[0x20];
        void Word(int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(s.AsSpan(at), (ushort)v);
        s[0] = species;
        if (generation == 1)
        {
            Word(0x01, hp);
            s[0x0E] = (byte)level;
            Word(0x0F, maxHp);
            Word(0x11, atk);
            Word(0x13, def);
            Word(0x15, 30);
            Word(0x17, spa);
        }
        else
        {
            s[0x0D] = (byte)level;
            Word(0x10, hp);
            Word(0x12, maxHp);
            Word(0x14, atk);
            Word(0x16, def);
            Word(0x18, 30);
            Word(0x1A, spa);
            Word(0x1C, spd);
        }

        return s;
    }

    /// <summary>A trainer battle in a Game Boy game: the mode byte, the link byte (0 = no link) and the foe's battle struct.</summary>
    private static Ram GameBoy(string id, int mode, int link, byte[] foe)
    {
        var e = Enc(id);
        var ram = new Ram();
        ram.Byte(e.Battle!, mode);
        ram.Byte(e.Link!, link);
        ram.Write(e.EnemyMon!.Address!.Value, foe);
        return ram;
    }

    [Theory]
    [InlineData("pokered", 1, 0x22)]      // internal index 0x22 = Onix
    [InlineData("pokeyellow", 1, 0x22)]
    [InlineData("pokegold", 2, 95)]
    [InlineData("pokecrystal", 2, 95)]
    public void AGameBoyTrainerBattleReadsTheFoeOutNow(string id, int generation, int species)
    {
        var ram = GameBoy(id, 2, 0, BattleStruct(generation, (byte)species, 14, 30, 35, 22, 45, 16, 18));
        var snap = ram.Read(Map(id))!;

        Assert.True(snap.InBattle);
        Assert.False(snap.Wild);
        Assert.Null(snap.Foe);
        var foe = snap.Opponent!;
        Assert.Equal(95, foe.Species);
        Assert.Equal("Onix", foe.SpeciesName);
        Assert.Equal(14, foe.Level);
        var special = generation == 1 ? 16 : 18;
        Assert.Equal(new BattleStats(30, 35, 22, 45, 16, special, 0), foe.Stats);
    }

    /// <summary>V163-RL minor 2: the game writes wEnemyMon only when the trainer sends the first mon out, so for a moment it can
    /// still hold the last foe. The reader keeps nothing between reads: the next read after the write gives the new foe.</summary>
    [Theory]
    [InlineData("pokered", 1, 0x24, 0x22)]      // Pidgey (internal 0x24) left behind, then Onix
    [InlineData("pokegold", 2, 16, 95)]
    public void AStaleFoeAtTheStartOfATrainerBattleIsReplacedOnTheNextRead(string id, int generation, int stale, int fresh)
    {
        var ram = GameBoy(id, 2, 0, BattleStruct(generation, (byte)stale, 3, 12, 12, 8, 8, 8, 8));
        Assert.NotNull(ram.Read(Map(id))!.Opponent);

        ram.Write(Enc(id).EnemyMon!.Address!.Value, BattleStruct(generation, (byte)fresh, 14, 30, 35, 22, 45, 16, 18));

        var foe = ram.Read(Map(id))!.Opponent!;
        Assert.Equal("Onix", foe.SpeciesName);
        Assert.Equal(14, foe.Level);
    }

    [Theory]
    [InlineData("pokered", 1, 4)]
    [InlineData("pokeyellow", 1, 4)]
    [InlineData("pokegold", 2, 3)]
    [InlineData("pokecrystal", 2, 3)]
    public void AGameBoyLinkBattleGivesNoOpponent(string id, int generation, int link)
    {
        var species = generation == 1 ? 0x22 : 95;
        var snap = GameBoy(id, 2, link, BattleStruct(generation, (byte)species, 14, 30, 35, 22, 45, 16, 18)).Read(Map(id))!;

        Assert.True(snap.InBattle);
        Assert.Null(snap.Opponent);
    }

    [Theory]
    [InlineData(0, 35, 14)]     // fainted, between send-outs
    [InlineData(36, 35, 14)]    // HP above max
    [InlineData(30, 0, 14)]     // no max HP
    [InlineData(30, 35, 0)]     // level 0
    [InlineData(30, 35, 101)]   // level above 100
    public void AnUnbelievableGameBoyFoeGivesNoOpponent(int hp, int maxHp, int level)
    {
        var snap = GameBoy("pokecrystal", 2, 0, BattleStruct(2, 95, level, hp, maxHp, 22, 45, 16, 18)).Read(Map("pokecrystal"))!;

        Assert.Null(snap.Opponent);
    }

    [Fact]
    public void AGameBoySpeciesOutOfRangeGivesNoOpponent()
    {
        Assert.Null(GameBoy("pokecrystal", 2, 0, BattleStruct(2, 252, 14, 30, 35, 22, 45, 16, 18)).Read(Map("pokecrystal"))!.Opponent);
        Assert.Null(GameBoy("pokered", 2, 0, BattleStruct(1, 0, 14, 30, 35, 22, 45, 16, 18)).Read(Map("pokered"))!.Opponent);
    }

    [Theory]
    [InlineData("pokered", 1, 0x24)]      // internal index 0x24 = Pidgey
    [InlineData("pokecrystal", 2, 16)]
    public void AGameBoyWildBattleGivesTheSameFoeAsOpponent(string id, int generation, int species)
    {
        var e = Enc(id);
        var ram = GameBoy(id, 1, 0, BattleStruct(generation, (byte)species, 3, 12, 15, 8, 8, 7, 7));
        var snap = ram.Read(Map(id))!;

        Assert.True(snap.Wild);
        Assert.Equal(16, snap.Foe!.Species);
        Assert.Equal(snap.Foe.Species, snap.Opponent!.Species);
        Assert.Equal(new BattleStats(12, 15, 8, 8, 7, 7, 0), snap.Opponent.Stats);
        Assert.Equal(e.Species!.Address, e.EnemyMon!.Address);
    }

    [Fact]
    public void NoBattleGivesNoOpponent()
    {
        var snap = GameBoy("pokered", 0, 0, BattleStruct(1, 0x22, 14, 30, 35, 22, 45, 16, 18)).Read(Map("pokered"))!;

        Assert.False(snap.InBattle);
        Assert.Null(snap.Opponent);
    }

    private static byte[] Pk3(ushort species, int level, int hp = -1)
    {
        var pk = new PK3 { Species = species, PID = 7, TID16 = 1, SID16 = 2, CurrentLevel = (byte)level };
        pk.ResetPartyStats();
        if (hp >= 0)
        {
            pk.Stat_HPCurrent = hp;
        }

        pk.RefreshChecksum();
        return pk.PartyBytes(encrypted: true).ToArray();
    }

    /// <summary>A GBA battle: the main callback set to the battle loop, the type flags, the enemy party and gBattlerPartyIndexes.</summary>
    private static Ram Gba(string id, uint typeFlags, ushort[] indexes, params byte[][] party)
    {
        var e = Enc(id);
        var ram = new Ram();
        ram.U32(e.Callback2!, e.BattleCallback);
        ram.U32(e.TypeFlags!, typeFlags);
        for (var i = 0; i < party.Length; i++)
        {
            ram.Write(e.Foe!.Address!.Value + (uint)(i * 100), party[i]);
        }

        var raw = new byte[8];
        for (var i = 0; i < indexes.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(i * 2), indexes[i]);
        }

        ram.Write(e.PartyIndexes!.Address!.Value, raw);
        return ram;
    }

    [Theory]
    [InlineData("pokeemerald")]
    [InlineData("pokefirered")]
    [InlineData("pokeruby")]
    public void AGbaTrainerBattleReadsThePartySlotTheBattlerUses(string id)
    {
        // Second foe after a switch: battler 1 now uses party slot 2 (Geodude 74), slots 0 and 1 hold others.
        var snap = Gba(id, 8, [0, 2, 0, 0], Pk3(41, 10), Pk3(66, 11), Pk3(74, 12)).Read(Map(id))!;

        Assert.True(snap.InBattle);
        Assert.False(snap.Wild);
        Assert.Null(snap.Foe);
        Assert.Equal(74, snap.Opponent!.Species);
        Assert.Equal(12, snap.Opponent.Level);
        Assert.NotNull(snap.Opponent.Stats);
        Assert.Equal(snap.Opponent.Stats!.HpMax, snap.Opponent.Stats.HpCurrent);
    }

    [Theory]
    [InlineData("pokeemerald")]
    [InlineData("pokefirered")]
    [InlineData("pokeruby")]
    public void AGbaLinkBattleGivesNoOpponent(string id)
    {
        Assert.Null(Gba(id, 8 | 2, [0, 0, 0, 0], Pk3(74, 12)).Read(Map(id))!.Opponent);
    }

    [Fact]
    public void AGbaDoubleBattleFallsBackToTheRightFoeOnceTheLeftOneFaints()
    {
        var snap = Gba("pokeemerald", 8 | 1, [0, 0, 0, 1], Pk3(41, 10, hp: 0), Pk3(66, 11)).Read(Map("pokeemerald"))!;

        Assert.Equal(66, snap.Opponent!.Species);
    }

    // Task V180-2: gBattleTypeFlags bit 0 is a double battle (switch advice stays off there); bit 1 is a link battle, not a double.
    [Theory]
    [InlineData(8 | 1, true)]
    [InlineData(8, false)]
    [InlineData(8 | 2 | 4, false)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void AGbaBattleSaysWhetherItIsADoubleBattle(uint typeFlags, bool doubles)
    {
        var snap = Gba("pokeemerald", typeFlags, [0, 0, 0, 1], Pk3(41, 10), Pk3(66, 11)).Read(Map("pokeemerald"))!;

        Assert.True(snap.InBattle);
        Assert.Equal((typeFlags & 8) == 0, snap.Wild);
        Assert.Equal(doubles, snap.Doubles);
    }

    [Fact]
    public void NoGbaBattleIsNeverADoubleBattle()
    {
        var ram = Gba("pokefirered", 8 | 1, [0, 0, 0, 0], Pk3(41, 10));
        ram.U32(Enc("pokefirered").Callback2!, 0);

        Assert.False(ram.Read(Map("pokefirered"))!.Doubles);
    }

    [Theory]
    [InlineData("pokered", 1, 0x24)]
    [InlineData("pokecrystal", 2, 158)]
    public void AGameBoyBattleIsNeverADoubleBattle(string id, int generation, int species)
    {
        Assert.False(GameBoy(id, 2, 0, BattleStruct(generation, (byte)species, 5, 21, 21, 12, 12, 10, 11)).Read(Map(id))!.Doubles);
    }

    [Fact]
    public void AGbaSingleBattleWithAFaintedFoeGivesNoOpponent()
    {
        Assert.Null(Gba("pokeemerald", 8, [0, 0, 0, 1], Pk3(41, 10, hp: 0), Pk3(66, 11)).Read(Map("pokeemerald"))!.Opponent);
    }

    [Fact]
    public void AGbaPartyIndexAboveFiveGivesNoOpponent()
    {
        Assert.Null(Gba("pokeemerald", 8, [0, 6, 0, 0], Pk3(41, 10)).Read(Map("pokeemerald"))!.Opponent);
    }

    [Fact]
    public void AGbaSlotWithABadChecksumGivesNoOpponent()
    {
        var bad = Pk3(41, 10);
        bad[0x1C] ^= 0xFF;   // checksum word of the encrypted struct
        Assert.Null(Gba("pokeemerald", 8, [0, 0, 0, 0], bad).Read(Map("pokeemerald"))!.Opponent);
    }

    [Fact]
    public void AGbaWildBattleGivesTheSameFoeAsOpponent()
    {
        var snap = Gba("pokefirered", 0, [0, 0, 0, 0], Pk3(16, 3)).Read(Map("pokefirered"))!;

        Assert.True(snap.Wild);
        Assert.Equal(16, snap.Foe!.Species);
        Assert.Equal(snap.Foe.Species, snap.Opponent!.Species);
        Assert.Equal(snap.Foe.Stats, snap.Opponent.Stats);
    }

    /// <summary>The addresses of plans/V163-1.md, from the pret symbols fetched 29 Oct 2026, pinned so a map edit cannot drift.</summary>
    [Theory]
    [InlineData("pokered", 0xCFE5u, 0xD12Bu, 4)]
    [InlineData("pokeyellow", 0xCFE4u, 0xD12Au, 4)]
    [InlineData("pokegold", 0xD0EFu, 0xD042u, 3)]
    [InlineData("pokecrystal", 0xD206u, 0xC2DCu, 3)]
    public void GameBoyMapsNameThePretBattleStructAndLinkByte(string id, uint enemyMon, uint link, int linkValue)
    {
        var e = Enc(id);
        Assert.Equal(enemyMon, e.EnemyMon!.Address);
        Assert.Equal(link, e.Link!.Address);
        Assert.Equal(linkValue, e.LinkValue);
        Assert.Equal(2, Assert.Single(e.TrainerValues!));
    }

    [Theory]
    [InlineData("pokeemerald", 0x0202406Eu)]
    [InlineData("pokefirered", 0x02023BCEu)]
    [InlineData("pokeruby", 0x02024A6Au)]
    public void GbaMapsNameThePretBattlerPartyIndexes(string id, uint partyIndexes)
    {
        Assert.Equal(partyIndexes, Enc(id).PartyIndexes!.Address);
    }

    // Task V181-2: the player's party slot out now (plans/V181-1.md, each proved live after a real switch).
    [Theory]
    [InlineData("pokered", 1, 0x24)]
    [InlineData("pokeyellow", 1, 0x24)]
    [InlineData("pokegold", 2, 16)]
    [InlineData("pokecrystal", 2, 16)]
    public void AGameBoyBattleReadsThePlayersSlotOutNow(string id, int generation, int species)
    {
        var ram = GameBoy(id, 2, 0, BattleStruct(generation, (byte)species, 3, 12, 15, 8, 8, 7, 7));
        Assert.Equal(0, ram.Read(Map(id))!.PlayerSlot);

        ram.Byte(Enc(id).PlayerSlot!, 1);
        Assert.Equal(1, ram.Read(Map(id))!.PlayerSlot);

        ram.Byte(Enc(id).Battle!, 1);   // a wild battle reads it too
        Assert.Equal(1, ram.Read(Map(id))!.PlayerSlot);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(0xFF)]
    public void AGameBoySlotByteAboveFiveIsNoSlot(int value)
    {
        var ram = GameBoy("pokecrystal", 2, 0, BattleStruct(2, 16, 3, 12, 15, 8, 8, 7, 7));
        ram.Byte(Enc("pokecrystal").PlayerSlot!, value);

        Assert.Null(ram.Read(Map("pokecrystal"))!.PlayerSlot);
    }

    [Fact]
    public void NoBattleGivesNoPlayerSlot()
    {
        var ram = GameBoy("pokered", 0, 0, BattleStruct(1, 0x22, 14, 30, 35, 22, 45, 16, 18));
        ram.Byte(Enc("pokered").PlayerSlot!, 1);

        Assert.Null(ram.Read(Map("pokered"))!.PlayerSlot);
    }

    [Theory]
    [InlineData("pokeemerald", 8u)]
    [InlineData("pokefirered", 8u)]
    [InlineData("pokeruby", 0u)]
    public void AGbaBattleReadsThePlayersSlotFromBattlerZero(string id, uint typeFlags)
    {
        Assert.Equal(1, Gba(id, typeFlags, [1, 0, 0, 0], Pk3(41, 10)).Read(Map(id))!.PlayerSlot);
        Assert.Equal(0, Gba(id, typeFlags, [0, 1, 0, 0], Pk3(41, 10), Pk3(66, 11)).Read(Map(id))!.PlayerSlot);
        Assert.Null(Gba(id, typeFlags, [6, 0, 0, 0], Pk3(41, 10)).Read(Map(id))!.PlayerSlot);
    }

    [Fact]
    public void NoGbaBattleGivesNoPlayerSlot()
    {
        var ram = Gba("pokefirered", 8, [1, 0, 0, 0], Pk3(41, 10));
        ram.U32(Enc("pokefirered").Callback2!, 0);

        Assert.Null(ram.Read(Map("pokefirered"))!.PlayerSlot);
    }

    /// <summary>The addresses of plans/V181-1.md (pret symbols fetched 1 Nov 2026), pinned so a map edit cannot drift.</summary>
    [Theory]
    [InlineData("pokered", 0xCC2Fu)]
    [InlineData("pokeyellow", 0xCC2Fu)]
    [InlineData("pokegold", 0xCFC6u)]
    [InlineData("pokecrystal", 0xD0D4u)]
    public void GameBoyMapsNameThePretPlayerSlotByte(string id, uint address)
    {
        Assert.Equal(address, Enc(id).PlayerSlot!.Address);
    }
}
