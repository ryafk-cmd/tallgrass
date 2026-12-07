using System.Globalization;
using System.Text.Json;
using PKHeX.Core;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player;

/// <summary>
/// Task V14-1a verification: the live:&lt;name&gt; script step (what the live game reader sees at that frame), plus
/// two check verbs. --live-test-save turns a real in-game save into one with a known party, money and badges (PKHeX);
/// --live-compare checks a live dump against PKHeX's read of the save pulled at the same frame.
/// </summary>
internal static class LiveCheck
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The live reader's view of the running game as JSON (snapshot, or why there is none).</summary>
    public static string Dump(LibretroCore core, RomInfo rom)
    {
        var memory = LibretroGameMemory.For(core, rom.System);
        var regions = memory.Regions.Select(r => $"{r.Start:X}+{r.Length:X}").ToArray();
        if (LiveMap.For(rom) is not { } map)
        {
            return JsonSerializer.Serialize(new { error = $"no live map for {rom.System} '{rom.Title}' {rom.GameCode}", regions }, Json);
        }

        var snapshot = LiveGameReader.Read(memory, map);
        return snapshot is null
            ? JsonSerializer.Serialize(new { error = "no sane game data yet (title screen or intro?)", map = map.Id, comfort = ComfortView(memory, map), regions }, Json)
            : JsonSerializer.Serialize(new { snapshot, encounter = LiveEncounterReader.Read(memory, map), position = Position(memory, map), comfort = ComfortView(memory, map), regions }, Json);
    }

    /// <summary>Task V19-2 check aid: the raw bytes behind the comfort switches (gMapHeader, its allowRunning byte, the active text
    /// printers' speed and delay), so a real run can confirm the offsets in Data/live/*.json, or null for a game without a comfort map.</summary>
    private static object? ComfortView(LibretroGameMemory memory, LiveMap map)
    {
        if (map.Comfort is not { } c)
        {
            return null;
        }

        var header = new byte[0x1C];
        var headerOk = memory.TryRead(c.AllowRunning - 0x1A, header);
        var flag = new byte[1];
        var flagOk = memory.TryRead(c.AllowRunning, flag);
        var block = new byte[c.PrinterCount * c.PrinterStride];
        var printers = new List<string>();
        if (memory.TryRead(c.Printers, block))
        {
            for (var i = 0; i < c.PrinterCount; i++)
            {
                var at = i * c.PrinterStride;
                if (block[at + c.ActiveOffset] != 0)
                {
                    printers.Add($"#{i} active={block[at + c.ActiveOffset]} textSpeed={block[at + c.TextSpeedOffset]} delay={block[at + c.DelayCounterOffset]}");
                }
            }
        }

        string? callback2 = null, hitMarker = null;
        var bars = new List<string>();
        if (c.Battle is { } b)
        {
            var word = new byte[4];
            callback2 = memory.TryRead(b.Callback2, word) ? $"{System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(word):X8}" : null;
            hitMarker = memory.TryRead(b.HitMarker, word) ? $"{System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(word):X8}" : null;
            if (memory.TryRead(b.SpritesDataPointer, word) && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(word) is var sprites and not 0
                && memory.TryRead(sprites + (uint)b.BarsPointerOffset, word) && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(word) is var barBase and not 0)
            {
                var record = new byte[b.BarStride];
                for (var i = 0; i < b.BarCount; i++)
                {
                    if (memory.TryRead(barBase + (uint)(i * b.BarStride), record))
                    {
                        bars.Add($"#{i} max={BitConverter.ToInt32(record, b.MaxOffset)} old={BitConverter.ToInt32(record, b.OldOffset)} recv={BitConverter.ToInt32(record, b.ReceivedOffset)} curr={BitConverter.ToInt32(record, b.CurrentOffset)}");
                    }
                }
            }
        }

        return new
        {
            callback2,
            hitMarker,
            bars,
            header = headerOk ? Convert.ToHexString(header) : null,
            allowRunningByte = flagOk ? flag[0] : (int?)null,
            runningAllowed = flagOk && (flag[0] & c.AllowRunningMask) != 0,
            activePrinters = printers,
        };
    }

    /// <summary>Task V14-4a check aid: the player's x,y tile (Gen 3: SaveBlock1 pos; Red wXCoord/wYCoord d362/d361; Crystal dcb8/dcb7), or null.</summary>
    private static int[]? Position(Tallgrass.Player.Libretro.LibretroGameMemory memory, LiveMap map)
    {
        var buffer = new byte[4];
        switch (map.Id)
        {
            case "pokered" or "pokeyellow":
                return memory.TryRead(0xD361, buffer.AsSpan(0, 2)) ? [buffer[1], buffer[0]] : null;
            case "pokecrystal":
                return memory.TryRead(0xDCB7, buffer.AsSpan(0, 2)) ? [buffer[1], buffer[0]] : null;
        }

        if (map.Generation == 3 && map.BlockPointers.Length > 0 && memory.TryRead(map.BlockPointers[0], buffer) && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buffer) is var block and not 0 && memory.TryRead(block, buffer))
        {
            return [System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(buffer.AsSpan(0, 2)), System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(buffer.AsSpan(2, 2))];
        }

        return null;
    }

    /// <summary>Task V14-1b: a copy of the core's RETRO_MEMORY_SYSTEM_RAM (DS: the 4 MiB main RAM), for the ram:&lt;name&gt;
    /// script step that finds a game's RAM layout. Copied out; the core's memory is never written.</summary>
    public static byte[] SystemRamCopy(LibretroCore core)
    {
        var (host, size) = core.SystemRam();
        var copy = new byte[size];
        if (host != 0)
        {
            System.Runtime.InteropServices.Marshal.Copy(host, copy, 0, size);
        }

        return copy;
    }

    /// <summary>--live-test-save &lt;real .sav&gt; &lt;out .sav&gt; [party size 1-3] [faint] [badge bit mask] [shiny] [hof] (hof = the Hall of Fame marker V14-5 reads): the same save with a fixed (up to) three-Pokémon party (Nuzlocke checks: one mon, or the first at 0 HP; shiny: the lead is shiny, V14-4a), money and
    /// badges, so a live read has real values to match. The base must be a real in-game save (the game refuses
    /// a blank one), e.g. the one tools/spike-b-input.txt or tools/spike-emerald-input.txt produces.</summary>
    public static int MakeTestSave(string basePath, string outPath, int partySize = 3, bool faintFirst = false, int? badgeBits = null, bool shinyLead = false, bool hallOfFame = false)
    {
        if (!SaveUtil.TryGetSaveFile(File.ReadAllBytes(basePath), out var sav))
        {
            Console.WriteLine("not a save PKHeX can read: " + basePath);
            return 1;
        }

        (ushort Species, byte Level, ushort[] Moves)[] team = sav.Generation switch
        {
            1 => [(4, 12, [10, 45, 52]), (16, 8, [33, 28]), (25, 5, [84, 45])],
            2 => [(155, 14, [33, 43, 108, 52]), (161, 6, [10, 111]), (175, 5, [45, 204])],
            3 => [(252, 15, [1, 43, 71, 98]), (263, 7, [33, 45]), (280, 6, [45, 93])],
            _ => [(387, 15, [33, 110, 71, 75]), (396, 7, [33, 45]), (403, 6, [33, 43])],
        };
        for (var i = 0; i < Math.Clamp(partySize, 1, team.Length); i++)
        {
            var pk = sav.BlankPKM;
            pk.Species = team[i].Species;
            pk.CurrentLevel = team[i].Level;
            pk.SetMoves(team[i].Moves);
            pk.HealPP();
            if (pk is PK3 pk3)
            {
                pk3.PID = 0x10203040u + (uint)i;
                pk3.Language = (int)LanguageID.English;
                pk3.Version = sav.Version;
                pk3.MetLevel = team[i].Level;
            }
            else if (pk is PK4 pk4)
            {
                pk4.PID = 0x10203040u + (uint)i;
                pk4.Language = (int)LanguageID.English;
                pk4.Version = sav.Version;
                pk4.MetLevel = team[i].Level;
                pk4.Ball = 4;
            }

            pk.OriginalTrainerName = sav.OT;
            pk.TID16 = sav.TID16;
            pk.SID16 = sav.SID16;
            pk.ClearNickname();
            if (shinyLead && i == 0)
            {
                MakeShiny(pk);
            }

            // Task V167-2 picture aid: TALLGRASS_TEST_HELD_ITEM="270" (a PKHeX item id, Life Orb) is the lead's held item, and every member
            // gets its species' first ability as a caught one has (a blank PKM holds ability 0). Unset, the saves stay as before.
            if (sav.Generation >= 3 && int.TryParse(Environment.GetEnvironmentVariable("TALLGRASS_TEST_HELD_ITEM"), NumberStyles.None, CultureInfo.InvariantCulture, out var heldItem))
            {
                if (i == 0)
                {
                    pk.HeldItem = heldItem;
                }

                pk.RefreshAbility(0);
            }

            pk.ResetPartyStats();
            pk.Stat_HPCurrent = faintFirst && i == 0 ? 0 : Math.Max(1, pk.Stat_HPMax - (3 * (i + 1)));
            sav.SetPartySlotAtIndex(pk, i);
        }

        sav.Money = 12345;
        switch (sav)
        {
            case SAV1 s1:
                s1.Badges = badgeBits ?? 0b0000_0111;
                break;
            case SAV2 s2:
                s2.Badges = badgeBits ?? 0x0107;
                break;
            case SAV3 s3:
                s3.Badges = badgeBits ?? 0b0000_1011;

                // Task V19-2 check aid: TALLGRASS_TEST_FLAGS="2191,2192" sets those event flags (Emerald flags start at SaveBlock1 +0x1270).
                foreach (var text in (Environment.GetEnvironmentVariable("TALLGRASS_TEST_FLAGS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var flag = int.Parse(text, CultureInfo.InvariantCulture);
                    s3.Large[0x1270 + (flag >> 3)] |= (byte)(1 << (flag & 7));
                }

                break;
            case SAV4 s4:
                s4.Badges = (byte)(badgeBits ?? 0b0000_0101);

                // Task V112-5 check aid: TALLGRASS_TEST_LOCATION="map,x,z" moves the Platinum CONTINUE location (general block
                // +0x1280: map id, warp id -1, x, z; the bedroom is 415,4,6). The game places the player from the saved player
                // object instead (+0x2878 start x,y,z and +0x287E x,y,z as s16; the fixture's only saved object), and keeps the
                // old map's saved objects, so the new map has no NPCs until the player walks through a warp.
                // Platinum only: the offsets are not known for DP/HGSS.
                if (Environment.GetEnvironmentVariable("TALLGRASS_TEST_LOCATION") is { Length: > 0 } where && s4 is SAV4Pt)
                {
                    var parts = where.Split(',').Select(t => int.Parse(t, CultureInfo.InvariantCulture)).ToArray();
                    var general = s4.General;
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(general[0x1280..], parts[0]);
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(general[0x1284..], -1);
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(general[0x1288..], parts[1]);
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(general[0x128C..], parts[2]);
                    foreach (var at in new[] { 0x2878, 0x287E })
                    {
                        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(general[at..], (short)parts[1]);
                        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(general[(at + 4)..], (short)parts[2]);
                    }

                    Console.WriteLine($"location: map {parts[0]} x {parts[1]} z {parts[2]}");
                }

                break;
        }

        if (hallOfFame && !Tallgrass.Core.MilestoneRules.MarkHallOfFame(sav))
        {
            Console.WriteLine("no Hall of Fame marker is known for this save type");
            return 1;
        }

        File.WriteAllBytes(outPath, sav.Write().ToArray());
        Console.WriteLine($"wrote {outPath}: Gen {sav.Generation} {sav.Version}, party {sav.PartyCount}, money {sav.Money}");
        return 0;
    }

    /// <summary>Task V14-4a: the test lead gets shiny DVs (Gen 1-2: Atk 15, Def/Spd/Spc 10) or a shiny PID (Gen 3+: halves xor to TID xor SID).</summary>
    private static void MakeShiny(PKM pk)
    {
        switch (pk)
        {
            case PK1:
                pk.Data[0x1B] = 0xFA;
                pk.Data[0x1C] = 0xAA;
                break;
            case PK2:
                pk.Data[0x15] = 0xFA;
                pk.Data[0x16] = 0xAA;
                break;
            case PK3 pk3:
                pk3.PID = (uint)((pk3.TID16 ^ pk3.SID16) << 16);
                break;
            case PK4 pk4:
                pk4.PID = (uint)((pk4.TID16 ^ pk4.SID16) << 16);
                break;
        }
    }

    /// <summary>--live-compare &lt;name.live.json&gt; &lt;name.sav&gt; &lt;report.txt&gt;: PASS when party (species, level, HP, max HP,
    /// moves), badges, money and map from the live read equal PKHeX's read of the save from the same frame.</summary>
    public static int Compare(string livePath, string savPath, string reportPath)
    {
        var lines = new List<string> { $"live-compare {Path.GetFileName(livePath)} vs {Path.GetFileName(savPath)} {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}" };
        var failures = 0;
        void Check(string what, object live, object save)
        {
            var same = Equals(live.ToString(), save.ToString());
            failures += same ? 0 : 1;
            lines.Add($"{(same ? "ok  " : "DIFF")} {what}: live={live} save={save}");
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(livePath));
        if (!doc.RootElement.TryGetProperty("snapshot", out var snapEl))
        {
            lines.Add("FAIL: live dump has no snapshot: " + doc.RootElement.GetRawText());
            return Finish(lines, reportPath, 1);
        }

        var live = snapEl.Deserialize<LiveSnapshot>()!;
        if (!SaveUtil.TryGetSaveFile(File.ReadAllBytes(savPath), out var sav))
        {
            lines.Add("FAIL: PKHeX cannot read " + savPath);
            return Finish(lines, reportPath, 1);
        }

        lines.Add($"save: Gen {sav.Generation} {sav.Version}, OT {sav.OT}, checksums valid {sav.ChecksumsValid}");
        Check("party count", live.Party.Count, sav.PartyCount);
        for (var i = 0; i < Math.Min(live.Party.Count, sav.PartyCount); i++)
        {
            var pk = sav.GetPartySlotAtIndex(i);
            var m = live.Party[i];
            int[] moves = [.. new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }.Where(x => x != 0).Select(x => (int)x)];
            Check($"slot {i + 1} species", $"{m.Species} {m.SpeciesName}", $"{pk.Species} {GameInfo.Strings.specieslist[pk.Species]}");
            Check($"slot {i + 1} level", m.Level, pk.Stat_Level);
            Check($"slot {i + 1} HP", $"{m.Hp}/{m.MaxHp}", $"{pk.Stat_HPCurrent}/{pk.Stat_HPMax}");
            Check($"slot {i + 1} moves", string.Join(" ", m.MoveNames), string.Join(" ", moves.Select(x => GameInfo.Strings.movelist[x])));
        }

        var (badges, group, number) = sav switch
        {
            SAV1 s => (s.Badges, 0, (int)s.Data[0x260A]),                       // sMainData 0x25A3 + (wCurMap - wMainDataStart)
            SAV2 s => s.Version == GameVersion.C
                ? (s.Badges, (int)s.Data[0x2843], (int)s.Data[0x2844])     // Crystal: sCurMapData 0x2833 + (wMapGroup - wCurMapData)
                : (s.Badges, (int)s.Data[0x2868], (int)s.Data[0x2869]),    // Gold/Silver: sCurMapData 0x2856 + 0x12
            SAV3 s => (s.Badges, (int)s.Large[4], (int)s.Large[5]),             // SaveBlock1 location.mapGroup / mapNum
            SAV4 s => (s.Badges, 0, (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(s.General[0x1280..])), // Pt current zone id
            _ => (-1, -1, -1),
        };
        Check("badges", $"0x{live.BadgeBits:X}", $"0x{badges:X}");
        Check("money", live.Money, sav.Money);
        Check("map", $"{live.MapGroup}.{live.MapNumber}", $"{group}.{number}");
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"RESULT {(failures == 0 ? "PASS" : $"FAIL ({failures} differences)")}"));
        return Finish(lines, reportPath, failures == 0 ? 0 : 1);
    }

    private static int Finish(List<string> lines, string reportPath, int code)
    {
        var text = string.Join('\n', lines) + "\n";
        File.WriteAllText(reportPath, text);
        Console.Write(text);
        return code;
    }
}
