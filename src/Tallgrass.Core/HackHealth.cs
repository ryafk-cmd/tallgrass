using System.Text;

namespace Tallgrass.Core;

/// <summary>How serious one hack-health finding is. Ok and Note never stop a game; Warning is "may not work as you expect";
/// Problem is "will not work as it is".</summary>
public enum HealthLevel
{
    Ok,
    Note,
    Warning,
    Problem,
}

/// <summary>One line of a hack-health report, in plain words. <see cref="Check"/> is the group: Header, Save, Clock, Base or Boot.</summary>
public sealed record HealthFinding(string Check, HealthLevel Level, string Text);

/// <summary>Task V126-1: what the checks found. Advice only: nothing here changes a ROM, a save or a setting.</summary>
public sealed record HackHealthReport(GameSystem System, string Title, IReadOnlyList<HealthFinding> Findings)
{
    public HealthLevel Worst => Findings.Count == 0 ? HealthLevel.Ok : Findings.Max(f => f.Level);

    /// <summary>"Looks fine" or "This hack needs attention", then the count of lines behind it.</summary>
    public string Verdict => Worst switch
    {
        HealthLevel.Ok => "Looks fine",
        HealthLevel.Note => "Looks fine, with notes",
        HealthLevel.Warning => "Worth a look before you play",
        _ => "This hack needs something before it will work",
    };

    public HackHealthReport With(IEnumerable<HealthFinding> more) => this with { Findings = [.. Findings, .. more] };

    public string ToText()
    {
        var sb = new StringBuilder().Append(Title).Append(": ").AppendLine(Verdict);
        foreach (var f in Findings)
        {
            sb.Append(f.Level switch { HealthLevel.Ok => "  ok       ", HealthLevel.Note => "  note     ", HealthLevel.Warning => "  warning  ", _ => "  PROBLEM  " })
                .Append(f.Check).Append(": ").AppendLine(f.Text);
        }

        return sb.ToString();
    }
}

/// <summary>Task V126-1 (idea 3 of reports/Feature ideas after v1.23.md): reads a Game Boy, Game Boy Color or Game Boy Advance hack
/// and says "looks fine" or "this hack needs X" in plain words. Four checks: the header, the save type, the clock chip and the base
/// game. Pure and read-only: it works on the ROM bytes it is given, never writes anywhere and never starts a game (the optional
/// boot check is <see cref="HackBootCheck"/>). DS and 3DS files get one note saying they are not checked, never a false "fine".</summary>
public static class HackHealth
{
    private static readonly int[] GbRamKilobytes = [0, 2, 8, 32, 128, 64];

    private static readonly (string Needle, string Name, string Text, long[] Sizes)[] SaveMarkers =
    [
        ("SRAM_V", "SRAM", "32 KB battery memory (SRAM)", [32768]),
        ("SRAM_F_V", "SRAM", "32 KB battery memory (SRAM)", [32768]),
        ("FLASH_V", "Flash", "64 KB flash memory", [65536]),
        ("FLASH512_V", "Flash", "64 KB flash memory", [65536]),
        ("FLASH1M_V", "Flash 1M", "128 KB flash memory", [131072]),
        ("EEPROM_V", "EEPROM", "EEPROM memory (512 bytes or 8 KB)", [512, 8192]),
    ];

    public static HackHealthReport Check(ReadOnlySpan<byte> rom, string fileName, HackCatalogue? catalogue = null, long? existingSaveLength = null)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var info = RomInfo.Identify(rom.Length > 0x200 ? rom[..0x200] : rom, fileName);
        var title = info.Title.Length > 0 ? info.Title : Path.GetFileNameWithoutExtension(fileName);
        var findings = new List<HealthFinding>();

        switch (info.System)
        {
            case GameSystem.GameBoyAdvance:
                GbaHeader(rom, findings);
                GbaSave(rom, existingSaveLength, findings);
                GbaClock(rom, findings);
                break;
            case GameSystem.GameBoy or GameSystem.GameBoyColor:
                GbHeader(rom, findings);
                GbCartridge(rom, existingSaveLength, findings);
                break;
            case GameSystem.NintendoDS or GameSystem.Nintendo3DS:
                findings.Add(new("Header", HealthLevel.Note, $"{info.System.DisplayName()} games are not checked yet; only Game Boy, Game Boy Color and Game Boy Advance hacks are."));
                break;
            default:
                findings.Add(new("Header", HealthLevel.Problem, "This is not a Game Boy, Game Boy Color or Game Boy Advance game file (the header is missing or damaged)."));
                break;
        }

        if (info.System is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance)
        {
            BaseGame(rom, info, catalogue ?? HackCatalogue.ForLibrary(LibraryPaths.DefaultRoot), findings);
        }

        return new HackHealthReport(info.System, title, findings);
    }

    /// <summary>Checks a ROM file (or the first ROM inside a .zip) and any save already beside it.</summary>
    public static HackHealthReport CheckFile(string path, HackCatalogue? catalogue = null)
    {
        var rom = RomInfo.ReadRom(path);
        if (rom is null)
        {
            return new HackHealthReport(GameSystem.Unknown, Path.GetFileNameWithoutExtension(path),
                [new("Header", HealthLevel.Problem, "There is no game file in this archive.")]);
        }

        long? saveLength = null;
        try
        {
            var sav = Path.ChangeExtension(path, ".sav");
            if (File.Exists(sav))
            {
                saveLength = new FileInfo(sav).Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // no save to compare is the safe answer
        }

        return Check(rom.Value.Bytes, rom.Value.Name, catalogue, saveLength);
    }

    private static void GbaHeader(ReadOnlySpan<byte> rom, List<HealthFinding> findings)
    {
        var problems = 0;
        if (rom.Length < 0xC0)
        {
            findings.Add(new("Header", HealthLevel.Problem, "The file is too short to hold a Game Boy Advance header."));
            return;
        }

        if (rom[0xB2] != 0x96)
        {
            problems++;
            findings.Add(new("Header", HealthLevel.Problem, "The header's fixed marker byte is wrong, so the game may be damaged."));
        }

        // Complement check (GBATEK): -(sum of bytes 0xA0..0xBC + 0x19), kept as one byte at 0xBD. The hardware refuses a wrong one;
        // mGBA does not, so a hack with a stale value still plays here but fails on a real console.
        var sum = 0x19;
        for (var i = 0xA0; i <= 0xBC; i++)
        {
            sum += rom[i];
        }

        var expected = (byte)(-sum & 0xFF);
        if (rom[0xBD] != expected)
        {
            problems++;
            findings.Add(new("Header", HealthLevel.Warning, $"The header checksum is {rom[0xBD]:X2} but should be {expected:X2}. It plays in Tallgrass but would be refused by a real console."));
        }

        if (rom[3] != 0xEA)
        {
            problems++;
            findings.Add(new("Header", HealthLevel.Warning, "The first instruction is not the usual jump into the game, so the start-up code may be damaged."));
        }

        if (rom.Length > 32 * 1024 * 1024)
        {
            problems++;
            findings.Add(new("Header", HealthLevel.Problem, $"The file is {rom.Length / 1048576} MB; a Game Boy Advance game cannot be bigger than 32 MB."));
        }
        else if (!IsPowerOfTwo(rom.Length))
        {
            findings.Add(new("Header", HealthLevel.Note, $"The size ({rom.Length / 1048576.0:0.##} MB) is not a power of two. Most hacks are padded to one; it usually plays anyway."));
        }

        if (problems == 0)
        {
            findings.Add(new("Header", HealthLevel.Ok, $"The header and size ({rom.Length / 1048576} MB) are in order."));
        }
    }

    private static void GbHeader(ReadOnlySpan<byte> rom, List<HealthFinding> findings)
    {
        var problems = 0;
        if (rom.Length < 0x150)
        {
            findings.Add(new("Header", HealthLevel.Problem, "The file is too short to hold a Game Boy header."));
            return;
        }

        var x = 0;
        for (var i = 0x134; i <= 0x14C; i++)
        {
            x = x - rom[i] - 1;
        }

        if ((byte)x != rom[0x14D])
        {
            problems++;
            findings.Add(new("Header", HealthLevel.Warning, $"The header checksum is {rom[0x14D]:X2} but should be {(byte)x:X2}. It plays in Tallgrass but a real console would refuse it."));
        }

        var sizeCode = rom[0x148];
        if (sizeCode <= 8)
        {
            var declared = 32 * 1024 << sizeCode;
            if (declared != rom.Length)
            {
                problems++;
                var level = rom.Length < declared ? HealthLevel.Problem : HealthLevel.Note;
                findings.Add(new("Header", level, rom.Length < declared
                    ? $"The header says {declared / 1024} KB but the file is only {rom.Length / 1024} KB, so the end of the game is missing."
                    : $"The header says {declared / 1024} KB but the file is {rom.Length / 1024} KB. The extra data is ignored."));
            }
        }
        else
        {
            problems++;
            findings.Add(new("Header", HealthLevel.Warning, $"The header's size code ({sizeCode:X2}) is not a standard one."));
        }

        if (problems == 0)
        {
            findings.Add(new("Header", HealthLevel.Ok, $"The header and size ({rom.Length / 1024} KB) are in order."));
        }
    }

    private static void GbCartridge(ReadOnlySpan<byte> rom, long? existingSaveLength, List<HealthFinding> findings)
    {
        if (rom.Length < 0x150)
        {
            return;
        }

        var type = rom[0x147];
        var ramCode = rom[0x149];
        var battery = type is 0x03 or 0x06 or 0x09 or 0x0D or 0x0F or 0x10 or 0x13 or 0x1B or 0x1E or 0x22 or 0xFF;
        var ramKb = ramCode < GbRamKilobytes.Length ? GbRamKilobytes[ramCode] : -1;
        var hasClock = type is 0x0F or 0x10;
        var mbc2 = type is 0x05 or 0x06;

        if (ramKb < 0)
        {
            findings.Add(new("Save", HealthLevel.Warning, $"The header's save-memory size code ({ramCode:X2}) is not a standard one."));
        }
        else if (battery && ramKb == 0 && !mbc2)
        {
            findings.Add(new("Save", HealthLevel.Warning, "The header says the cartridge keeps a save but gives it no memory, so saving may not work."));
        }
        else if (!battery && (ramKb > 0 || mbc2))
        {
            findings.Add(new("Save", HealthLevel.Warning, "The cartridge has memory but no battery in the header, so progress is lost when you quit."));
        }
        else if (!battery)
        {
            findings.Add(new("Save", HealthLevel.Warning, "The header says the cartridge cannot keep a save. A Pokémon hack normally can, so check this one does what its author says."));
        }
        else
        {
            findings.Add(new("Save", HealthLevel.Ok, mbc2 ? "Battery save (512 bytes) as the header says." : $"Battery save, {ramKb} KB, as the header says."));
            var expected = mbc2 ? 512L : ramKb * 1024L;
            if (existingSaveLength is { } len && len != expected && len != expected + 48)
            {
                findings.Add(new("Save", HealthLevel.Warning, $"The save file beside the game is {len} bytes but the header expects {expected}. It may be from a different game."));
            }
        }

        findings.Add(hasClock
            ? new("Clock", HealthLevel.Note, "This game has a real-time clock (day and night, daily events). Tallgrass keeps it running and saves it with the game; changing the clock later is up to you.")
            : new("Clock", HealthLevel.Ok, "No clock chip in the header, so the game needs no clock."));
    }

    private static void GbaSave(ReadOnlySpan<byte> rom, long? existingSaveLength, List<HealthFinding> findings)
    {
        var kinds = new List<(string Name, string Text, long[] Sizes)>();

        // The save library stamps a version string into every game that links it. "FLASH1M_V" is not a prefix of "FLASH_V", so each
        // name is looked for in full; "SRAM_F_V" is the fast-SRAM build of the same 32 KB save.
        foreach (var (needle, name, text, sizes) in SaveMarkers)
        {
            if (rom.IndexOf(Encoding.ASCII.GetBytes(needle)) >= 0)
            {
                kinds.Add((name, text, sizes));
            }
        }

        var distinct = kinds.Select(k => k.Name).Distinct().ToList();
        if (distinct.Count == 0)
        {
            findings.Add(new("Save", HealthLevel.Warning, "No save-memory marker found in the game. It may not be able to save, or it may use a method Tallgrass does not recognise: test a save before you play for hours."));
            return;
        }

        if (distinct.Count > 1)
        {
            findings.Add(new("Save", HealthLevel.Warning, $"The game names more than one kind of save memory ({string.Join(", ", distinct)}), so it is not clear which one it uses."));
            return;
        }

        var kind = kinds[0];
        findings.Add(new("Save", HealthLevel.Ok, $"Saves to {kind.Text}."));
        if (existingSaveLength is { } len && !kind.Sizes.Contains(len) && !kind.Sizes.Contains(len - 16))
        {
            findings.Add(new("Save", HealthLevel.Warning, $"The save file beside the game is {len} bytes, which is not a size {kind.Name} uses. It may be from a different game."));
        }
    }

    private static void GbaClock(ReadOnlySpan<byte> rom, List<HealthFinding> findings)
    {
        findings.Add(rom.IndexOf("SIIRTC_V"u8) >= 0
            ? new("Clock", HealthLevel.Note, "This game reads the Game Boy Advance clock chip (time of day, berries). Tallgrass gives it your PC's clock; the Game Boy Advance cannot keep a separate clock offset.")
            : new("Clock", HealthLevel.Ok, "No clock chip use found, so the game needs no clock."));
    }

    private static void BaseGame(ReadOnlySpan<byte> rom, RomInfo info, HackCatalogue catalogue, List<HealthFinding> findings)
    {
        var sha256 = Convert.ToHexString(global::System.Security.Cryptography.SHA256.HashData(rom));
        if (KnownDumps.Match(sha256) is { } dump)
        {
            findings.Add(new("Base", HealthLevel.Note, $"This is the unmodified official {dump.Title}, not a hack."));
            return;
        }

        var sha1 = RomHashes.Sha1Hex(rom);
        var known = catalogue.Records.FirstOrDefault(r => string.Equals(r.TargetSha1, sha1, StringComparison.OrdinalIgnoreCase));
        var family = HeaderFamily(info);
        if (known is not null)
        {
            findings.Add(new("Base", HealthLevel.Ok, $"This is {known.DisplayTitle}, built on {known.BaseGame.FriendlyName}."));
            return;
        }

        if (family is null)
        {
            findings.Add(new("Base", HealthLevel.Note, "The header does not name one of the Pokémon games, and this hack is not in Tallgrass's list. It may be a fan game built on something else."));
            return;
        }

        findings.Add(new("Base", HealthLevel.Note, $"Not in Tallgrass's list of known hacks. The header says it is built on Pokémon {family}."));
    }

    /// <summary>The Pokémon game a header names, or null. Hacks nearly always keep the base game's header.</summary>
    internal static string? HeaderFamily(RomInfo info)
    {
        if (info.System == GameSystem.GameBoyAdvance)
        {
            return info.GameCode.Length < 3 ? null : info.GameCode[..3] switch
            {
                "BPR" => "FireRed",
                "BPG" => "LeafGreen",
                "BPE" => "Emerald",
                "AXV" => "Ruby",
                "AXP" => "Sapphire",
                _ => null,
            };
        }

        var t = info.Title.ToUpperInvariant();
        return t switch
        {
            _ when t.StartsWith("POKEMON RED", StringComparison.Ordinal) => "Red",
            _ when t.StartsWith("POKEMON BLUE", StringComparison.Ordinal) => "Blue",
            _ when t.StartsWith("POKEMON YELLOW", StringComparison.Ordinal) => "Yellow",
            _ when t.StartsWith("POKEMON_YEL", StringComparison.Ordinal) => "Yellow",
            _ when t.StartsWith("POKEMON GOLD", StringComparison.Ordinal) => "Gold",
            _ when t.StartsWith("POKEMON_GLD", StringComparison.Ordinal) => "Gold",
            _ when t.StartsWith("POKEMON SILVER", StringComparison.Ordinal) => "Silver",
            _ when t.StartsWith("POKEMON_SLV", StringComparison.Ordinal) => "Silver",
            _ when t.StartsWith("PM_CRYSTAL", StringComparison.Ordinal) => "Crystal",
            _ when t.StartsWith("POKEMON CRYSTAL", StringComparison.Ordinal) => "Crystal",
            _ => null,
        };
    }

    private static bool IsPowerOfTwo(long n) => n > 0 && (n & (n - 1)) == 0;
}
