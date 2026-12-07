using System.Buffers.Binary;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>The Pokémon the player is facing right now.</summary>
public sealed record LiveFoe(int Species, string SpeciesName, int Level, bool Shiny, BattleStats? Stats = null);

/// <summary>One read of the battle state (task V14-4a). Foe is set only while a wild battle is on and its values are believable.
/// Opponent (task V163-2) is the foe out now in any wild or trainer battle that is not a link battle, with its stats, or null.
/// Doubles (task V180-2) is true while a Gen 3 double battle is on (gBattleTypeFlags bit 0); Gen 1-2 have none.
/// PlayerSlot (task V181-2) is the player's party slot out now (0-based; battler 0 in a Gen 3 double battle), or null outside a
/// battle, when the map has no address for it, or when the byte is not a party slot.</summary>
public sealed record LiveEncounterSnapshot(bool InBattle, bool Wild, LiveFoe? Foe, LiveFoe? Opponent = null, bool Doubles = false, int? PlayerSlot = null);

/// <summary>
/// Task V14-4a: reads "is a wild battle on, and what is the foe" from a running Gen 1-3 game through the map's
/// <see cref="LiveEncounterMap"/>. Read-only like <see cref="LiveGameReader"/>: copies bytes out of game memory and decodes the copies.
/// Returns null when the map has no encounter section or a needed address is not readable. Task V163-2 adds the opponent read
/// (plans/V163-1.md): addresses from pret symbols, not yet checked in a live trainer battle (UNVERIFIED).
/// </summary>
public static class LiveEncounterReader
{
    public static LiveEncounterSnapshot? Read(IReadOnlyGameMemory memory, LiveMap map)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(map);
        return map.Encounter switch
        {
            { Kind: "gb1" or "gb2" } e => ReadGameBoy(memory, map, e),
            { Kind: "gba" } e => ReadGba(memory, e),
            _ => null,
        };
    }

    private static LiveEncounterSnapshot? ReadGameBoy(IReadOnlyGameMemory memory, LiveMap map, LiveEncounterMap e)
    {
        if (Byte(memory, e.Battle) is not { } mode)
        {
            return null;
        }

        var inBattle = mode != 0 && mode != 0xFF;
        var wild = inBattle && e.WildValues.Contains(mode);
        var opponent = (wild || (inBattle && e.TrainerValues?.Contains(mode) == true)) && !GameBoyLink(memory, e)
            ? GameBoyOpponent(memory, map.Generation, e)
            : null;
        var playerSlot = inBattle && e.PlayerSlot is not null ? Slot(Byte(memory, e.PlayerSlot)) : null;
        if (!wild)
        {
            return new LiveEncounterSnapshot(inBattle, false, null, opponent, PlayerSlot: playerSlot);
        }

        var raw = new byte[2];
        if (Byte(memory, e.Species) is not { } speciesByte || Byte(memory, e.Level) is not { } level || !Read(memory, e.Dvs, raw))
        {
            return null;
        }

        var species = map.Generation == 1 ? NationalSpeciesGen1(speciesByte) : speciesByte;
        return new LiveEncounterSnapshot(true, true, Foe(map.Generation, species, level, ShinyRules.IsShinyDvs(raw[0], raw[1])), opponent, PlayerSlot: playerSlot);
    }

    /// <summary>Task V181-2: a party slot is 0 to 5; anything else (an unreadable byte, a value the game left from a menu) is no slot.</summary>
    private static int? Slot(int? value) => value is >= 0 and <= 5 ? value : null;

    /// <summary>A link battle (or a link byte that cannot be read) gives no opponent: the other player's team is not ours to show.</summary>
    private static bool GameBoyLink(IReadOnlyGameMemory memory, LiveEncounterMap e) =>
        e.Link is not null && Byte(memory, e.Link) is var link && (link is null || link == e.LinkValue);

    /// <summary>Task V163-2: the battle struct wEnemyMon (plans/V163-1.md offsets; big-endian words). Gen 1 keeps one Special for both
    /// special stats; both generations hold the stage-changed stats the game itself uses for damage.</summary>
    private static LiveFoe? GameBoyOpponent(IReadOnlyGameMemory memory, int generation, LiveEncounterMap e)
    {
        var gen1 = generation == 1;
        var raw = new byte[gen1 ? 0x19 : 0x1E];
        if (!Read(memory, e.EnemyMon, raw))
        {
            return null;
        }

        int Word(int at) => BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(at));
        if (gen1)
        {
            var special = Word(0x17);
            return Opponent(1, NationalSpeciesGen1(raw[0]), raw[0x0E], ShinyRules.IsShinyDvs(raw[0x0C], raw[0x0D]),
                new BattleStats(Word(0x01), Word(0x0F), Word(0x11), Word(0x13), special, special, 0));
        }

        // V173-2: Speed is not read here (Gyro Ball is a Gen 4+ move), so it stays 0.
        return Opponent(2, raw[0], raw[0x0D], ShinyRules.IsShinyDvs(raw[0x06], raw[0x07]),
            new BattleStats(Word(0x10), Word(0x12), Word(0x14), Word(0x16), Word(0x1A), Word(0x1C), 0));
    }

    private static LiveEncounterSnapshot? ReadGba(IReadOnlyGameMemory memory, LiveEncounterMap e)
    {
        var callback = new byte[4];
        var flags = new byte[4];
        if (!Read(memory, e.Callback2, callback) || !Read(memory, e.TypeFlags, flags) || e.Foe is null)
        {
            return null;
        }

        const uint battleTypeWallyTutorial = 0x2000;
        var typeFlags = BinaryPrimitives.ReadUInt32LittleEndian(flags);
        var inBattle = BinaryPrimitives.ReadUInt32LittleEndian(callback) == e.BattleCallback;
        var tutorial = (typeFlags & battleTypeWallyTutorial) != 0;
        var wild = inBattle && !tutorial && (typeFlags & 8) == 0;
        var doubles = inBattle && (typeFlags & 1) != 0;
        var opponent = inBattle && (typeFlags & 2) == 0 ? GbaOpponent(memory, e, doubles) : null;
        var index = new byte[2];
        var playerSlot = inBattle && e.PartyIndexes is not null && Read(memory, e.PartyIndexes, index)
            ? Slot(BinaryPrimitives.ReadUInt16LittleEndian(index))
            : null;
        if (!wild)
        {
            return new LiveEncounterSnapshot(inBattle, false, null, opponent, doubles, playerSlot);
        }

        var raw = new byte[100];
        if (!Read(memory, e.Foe, raw))
        {
            return null;
        }

        var pk = new PK3(raw);
        var foe = Foe(3, pk.Species, pk.Stat_Level, ShinyRules.IsShinyPid(pk.PID, pk.TID16, pk.SID16));
        return new LiveEncounterSnapshot(true, true, foe is null ? null : foe with { Stats = LiveGameReader.StatsOf(pk) }, opponent, doubles, playerSlot);
    }

    /// <summary>Task V163-2: the enemy party slot gBattlerPartyIndexes names for battler 1 (the left foe); in a double battle the right
    /// foe (battler 3) once the left one has fainted. A map without the indexes reads slot 0, as the wild read does.</summary>
    private static LiveFoe? GbaOpponent(IReadOnlyGameMemory memory, LiveEncounterMap e, bool doubles)
    {
        var indexes = new byte[8];
        if (e.PartyIndexes is not null && !Read(memory, e.PartyIndexes, indexes))
        {
            return null;
        }

        foreach (var battler in doubles ? new[] { 1, 3 } : [1])
        {
            var slot = BinaryPrimitives.ReadUInt16LittleEndian(indexes.AsSpan(battler * 2));
            var raw = new byte[100];
            if (slot > 5 || !Read(memory, e.Foe! with { Address = e.Foe!.Address + (uint)(slot * 100) }, raw))
            {
                return null;
            }

            var pk = new PK3(raw);
            if (pk.ChecksumValid
                && Opponent(3, pk.Species, pk.Stat_Level, ShinyRules.IsShinyPid(pk.PID, pk.TID16, pk.SID16), LiveGameReader.StatsOf(pk)) is { } foe)
            {
                return foe;
            }
        }

        return null;
    }

    /// <summary>The sanity rules of plans/V163-1.md: a believable species and level, a max HP, and a foe still standing (HP 0 is the
    /// moment between a faint and the next send-out).</summary>
    private static LiveFoe? Opponent(int generation, int species, int level, bool shiny, BattleStats? stats) =>
        stats is { HpMax: > 0, HpCurrent: > 0 } && stats.HpCurrent <= stats.HpMax && Foe(generation, species, level, shiny) is { } foe
            ? foe with { Stats = stats }
            : null;

    /// <summary>Gen 1 keeps its own internal species order; PKHeX's PK1 turns the first byte of a party struct into the national number.</summary>
    public static int NationalSpeciesGen1(byte internalIndex)
    {
        var raw = new byte[44];
        raw[0] = internalIndex;
        return new PK1(raw).Species;
    }

    private static LiveFoe? Foe(int generation, int species, int level, bool shiny)
    {
        var max = generation switch { 1 => 151, 2 => 251, _ => 386 };
        if (species < 1 || species > max || level < 1 || level > 100)
        {
            return null;
        }

        var strings = GameInfo.Strings;
        return new LiveFoe(species, species < strings.specieslist.Length ? strings.specieslist[species] : "#" + species, level, shiny);
    }

    private static byte? Byte(IReadOnlyGameMemory memory, LiveLocation? at)
    {
        var one = new byte[1];
        return Read(memory, at, one) ? one[0] : null;
    }

    private static bool Read(IReadOnlyGameMemory memory, LiveLocation? at, byte[] buffer) =>
        at?.Address is { } address && memory.TryRead(address, buffer);
}
