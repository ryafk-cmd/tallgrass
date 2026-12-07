using System.Buffers.Binary;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One party Pokémon as the running game holds it right now.</summary>
public sealed record LivePartyMon(int Species, string SpeciesName, int Level, int Hp, int MaxHp, int[] Moves, string[] MoveNames, bool Shiny = false, BattleStats? Stats = null, LiveTraining? Training = null, bool Egg = false, int EggCycles = 0, int Exp = 0);

/// <summary>What the live game reader saw in one read (task V14-1a). Badges is the raw bit set (Gen 2: Johto
/// bits 0-7, Kanto bits 8-15); MapGroup is 0 for Gen 1, which has map numbers only.</summary>
public sealed record LiveSnapshot(string GameId, IReadOnlyList<LivePartyMon> Party, int BadgeBits, int BadgeCount, long Money, int MapGroup, int MapNumber);

/// <summary>
/// Task V14-1a: reads party, badges, money and map from a running Gen 1-3 game (V14-1b: and DS Platinum) through a LiveMap and an
/// <see cref="IReadOnlyGameMemory"/>. Read-only: every access is a copy out of game memory into a local buffer,
/// and party structs are decoded by PKHeX.Core (PK1/PK2/PK3) from those copies, never in place.
/// Returns null while the game has no sane data yet (title screen, intro, a save block not yet allocated).
/// </summary>
public static class LiveGameReader
{
    private const int MaxParty = 6;

    public static LiveSnapshot? Read(IReadOnlyGameMemory memory, LiveMap map)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(map);
        var blocks = new uint[map.BlockPointers.Length];
        for (var i = 0; i < blocks.Length; i++)
        {
            if (ReadBytes(memory, map.BlockPointers[i], 4) is not { } ptr || (blocks[i] = BinaryPrimitives.ReadUInt32LittleEndian(ptr)) == 0)
            {
                return null;
            }
        }

        if (ReadAt(memory, map.PartyCount, blocks, 1) is not { } countByte || countByte[0] > MaxParty)
        {
            return null;
        }

        var gen2Eggs = map.Generation == 2 ? Gen2EggFlags(memory, map, blocks, countByte[0]) : [];
        var party = new List<LivePartyMon>();
        for (var i = 0; i < countByte[0]; i++)
        {
            var at = map.PartyMons with { Address = map.PartyMons.Address + (uint)(i * map.PartyMonSize), Offset = map.PartyMons.Offset + (uint)(i * map.PartyMonSize) };
            if (ReadAt(memory, at, blocks, map.PartyMonSize) is not { } raw)
            {
                return null;
            }

            party.Add(Decode(map.Generation, raw, i < gen2Eggs.Length && gen2Eggs[i]));
        }

        if (ReadMoney(memory, map.Money, blocks) is not { } money
            || ReadBits(memory, map.Badges, blocks) is not { } badgeBits
            || ReadAt(memory, map.MapNumber, blocks, map.MapNumberSize) is not { } mapNumber)
        {
            return null;
        }

        var mapGroup = 0;
        if (map.MapGroup is { } g)
        {
            if (ReadAt(memory, g, blocks, 1) is not { } groupByte)
            {
                return null;
            }

            mapGroup = groupByte[0];
        }

        var mapId = mapNumber.Length == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(mapNumber) : mapNumber[0];
        return new LiveSnapshot(map.Id, party, badgeBits, System.Numerics.BitOperations.PopCount((uint)badgeBits), money, mapGroup, mapId);
    }

    /// <summary>Decodes one party struct (Gen 1: 44 bytes, Gen 2: 48, Gen 3: 100 encrypted, Gen 4: 236 encrypted) with PKHeX.Core.</summary>
    public static LivePartyMon Decode(int generation, byte[] raw, bool gen2Egg = false)
    {
        PKM pk = generation switch
        {
            1 => new PK1(raw),
            2 => new PK2(raw),
            3 => new PK3(raw),
            4 => new PK4(raw),
            _ => throw new ArgumentOutOfRangeException(nameof(generation), generation, "live reader covers Gen 1-4"),
        };
        var egg = generation == 2 ? gen2Egg : generation >= 3 && pk.IsEgg;
        int[] moves = [pk.Move1, pk.Move2, pk.Move3, pk.Move4];
        moves = [.. moves.Where(m => m != 0)];
        var strings = GameInfo.Strings;
        return new LivePartyMon(
            pk.Species,
            pk.Species < strings.specieslist.Length ? strings.specieslist[pk.Species] : "#" + pk.Species,
            pk.Stat_Level,
            pk.Stat_HPCurrent,
            pk.Stat_HPMax,
            moves,
            [.. moves.Select(m => m < strings.movelist.Length ? strings.movelist[m] : "#" + m)],
            IsShiny(generation, raw),
            StatsOf(pk),
            TrainingHelperPanelModel.Read(pk, generation),
            egg,
            egg ? pk.OriginalTrainerFriendship : 0,
            (int)pk.EXP);
    }

    /// <summary>Task V132-3: Gen 2 marks an egg in the party species list (0xFD), which sits right after the party count; the struct itself holds the real species.</summary>
    private static bool[] Gen2EggFlags(IReadOnlyGameMemory memory, LiveMap map, uint[] blocks, int count)
    {
        if (count == 0 || ReadAt(memory, map.PartyCount with { Address = map.PartyCount.Address + 1, Offset = map.PartyCount.Offset + 1 }, blocks, count) is not { } list)
        {
            return [];
        }

        return [.. list.Select(b => b == 0xFD)];
    }

    /// <summary>Task V19-4: the stats the struct holds (battle stats, HP current and max). Null when the struct has none yet (a zero max HP).</summary>
    public static BattleStats? StatsOf(PKM pk) =>
        pk.Stat_HPMax <= 0 ? null : new BattleStats(pk.Stat_HPCurrent, pk.Stat_HPMax, pk.Stat_ATK, pk.Stat_DEF, pk.Stat_SPA, pk.Stat_SPD, pk.Stat_SPE);

    /// <summary>Task V14-4a: shiny by the generation's rule (Gen 1-2 DVs at struct offset 0x1B / 0x15; Gen 3-4 PID, TID and SID).</summary>
    private static bool IsShiny(int generation, byte[] raw) => generation switch
    {
        1 => ShinyRules.IsShinyDvs(raw[0x1B], raw[0x1C]),
        2 => ShinyRules.IsShinyDvs(raw[0x15], raw[0x16]),
        3 => new PK3(raw) is var pk3 && ShinyRules.IsShinyPid(pk3.PID, pk3.TID16, pk3.SID16),
        4 => new PK4(raw) is var pk4 && ShinyRules.IsShinyPid(pk4.PID, pk4.TID16, pk4.SID16),
        _ => false,
    };

    private static long? ReadMoney(IReadOnlyGameMemory memory, LiveMoney money, uint[] blocks)
    {
        if (ReadAt(memory, money.At, blocks, money.Size) is not { } raw)
        {
            return null;
        }

        if (money.Xor is { } xorAt)
        {
            if (ReadAt(memory, xorAt, blocks, money.Size) is not { } key)
            {
                return null;
            }

            for (var i = 0; i < raw.Length; i++)
            {
                raw[i] ^= key[i];
            }
        }

        long value = 0;
        switch (money.Encoding)
        {
            case "bcd":
                foreach (var b in raw)
                {
                    value = (value * 100) + ((b >> 4) * 10) + (b & 0xF);
                }

                break;
            case "big":
                foreach (var b in raw)
                {
                    value = (value << 8) | b;
                }

                break;
            case "little":
                for (var i = raw.Length - 1; i >= 0; i--)
                {
                    value = (value << 8) | raw[i];
                }

                break;
            default:
                throw new InvalidDataException("unknown money encoding: " + money.Encoding);
        }

        return value;
    }

    private static int? ReadBits(IReadOnlyGameMemory memory, LiveBits bits, uint[] blocks)
    {
        var firstByte = (uint)(bits.FirstBit / 8);
        var lastByte = (uint)((bits.FirstBit + bits.Count - 1) / 8);
        var at = bits.At with { Address = bits.At.Address + firstByte, Offset = bits.At.Offset + firstByte };
        if (ReadAt(memory, at, blocks, (int)(lastByte - firstByte + 1)) is not { } raw)
        {
            return null;
        }

        var result = 0;
        for (var n = 0; n < bits.Count; n++)
        {
            var bit = (bits.FirstBit % 8) + n;
            if ((raw[bit / 8] & (1 << (bit % 8))) != 0)
            {
                result |= 1 << n;
            }
        }

        return result;
    }

    private static byte[]? ReadAt(IReadOnlyGameMemory memory, LiveLocation at, uint[] blocks, int length)
    {
        if (at.Address is { } address)
        {
            return ReadBytes(memory, address, length);
        }

        return at.Block >= 1 && at.Block <= blocks.Length ? ReadBytes(memory, blocks[at.Block - 1] + at.Offset, length) : null;
    }

    private static byte[]? ReadBytes(IReadOnlyGameMemory memory, uint address, int length)
    {
        var buffer = new byte[length];
        return memory.TryRead(address, buffer) ? buffer : null;
    }
}
