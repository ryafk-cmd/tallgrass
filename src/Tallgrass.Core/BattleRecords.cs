using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V148-3: one Battle Frontier record row: a facility in one mode and level, with its best and current win streak.</summary>
public sealed record BattleRecordLine(string Facility, string Mode, string Level, int Best, int Current, string CurrentLabel = "now");

/// <summary>The symbols one facility has given (Silver for a first Frontier Brain win, Gold for the rematch).</summary>
public sealed record BattleSymbols(string Facility, bool Silver, bool Gold);

/// <summary>What the Game page's Battle records card shows. <see cref="Lines"/> null means no list and <see cref="Message"/> says why.</summary>
public sealed record BattleRecordsCard(IReadOnlyList<BattleRecordLine>? Lines, IReadOnlyList<BattleSymbols> Symbols, bool HasPass, string Message, DateTimeOffset SavedAt);

/// <summary>
/// Task V148-3: Battle Frontier streaks and symbols from an Emerald save. Offsets and flag numbers were checked against pret/pokeemerald
/// and PKHeX.Core (plans/V148-3.md): every streak is a u16 in SaveBlock2 (towerWinStreaks 0xCE0, towerRecordWinStreaks 0xCF0 ... pyramid 0xE1E),
/// every symbol a system flag (SYSTEM_FLAGS 0x860 + 0x64 ...). Only Emerald has a Frontier; Gen 2 keeps no best Tower streak in its save, so it
/// is not read. Read-only; never writes.
/// </summary>
public static class BattleRecords
{
    private static readonly string[] Names = ["Battle Tower", "Battle Dome", "Battle Palace", "Battle Arena", "Battle Factory", "Battle Pike", "Battle Pyramid"];
    private static readonly string[] ModeNames = ["Singles", "Doubles", "Multi", "Link multi"];

    /// <summary>Arena, Pike and Pyramid have one mode, so no mode name; the others name theirs.</summary>
    private static string ModeName(BattleFrontierFacility3 f, int mode) => f switch
    {
        BattleFrontierFacility3.Arena or BattleFrontierFacility3.Pike or BattleFrontierFacility3.Pyramid => "",
        _ => ModeNames[mode],
    };

    /// <summary>Every non-empty record in the save (a mode and level with a best or current streak of 0 was never played), symbols and the Pass.</summary>
    public static (IReadOnlyList<BattleRecordLine> Lines, IReadOnlyList<BattleSymbols> Symbols, bool HasPass) Read(SAV3E sav)
    {
        var frontier = sav.SmallBlock.BattleFrontier;
        var lines = new List<BattleRecordLine>();
        var symbols = new List<BattleSymbols>();
        foreach (var facility in Enum.GetValues<BattleFrontierFacility3>())
        {
            var stats = BattleFrontier3.GetValidStats(facility);
            for (var mode = 0; mode < BattleFrontier3.GetModeCount(facility); mode++)
            {
                foreach (var level in new[] { BattleFrontierRecordType3.Level50, BattleFrontierRecordType3.OpenLevel })
                {
                    var best = stats.Contains(BattleFrontierStatType3.RecordStreak)
                        ? frontier.GetStat(facility, (BattleFrontierBattleMode3)mode, level, BattleFrontierStatType3.RecordStreak) : 0;
                    var current = stats.Contains(BattleFrontierStatType3.CurrentStreak)
                        ? frontier.GetStat(facility, (BattleFrontierBattleMode3)mode, level, BattleFrontierStatType3.CurrentStreak) : 0;
                    if (best > 0 || current > 0)
                    {
                        lines.Add(new(Names[(int)facility], ModeName(facility, mode), level == BattleFrontierRecordType3.Level50 ? "Level 50" : "Open level", best, current));
                    }
                }
            }

            var silver = sav.GetEventFlag(BattleFrontier3.GetSymbolSilverFlagIndex(facility));
            var gold = sav.GetEventFlag(BattleFrontier3.GetSymbolGoldFlagIndex(facility));
            if (silver || gold)
            {
                symbols.Add(new(Names[(int)facility], silver, gold));
            }
        }

        return (lines, symbols, sav.GetEventFlag(BattleFrontier3.FrontierPassFlagIndex));
    }

    /// <summary>Where Platinum's Battle Frontier block starts in the general save block (V149-5, plans/V149-5.md: pret/pokeplatinum save table,
    /// Chatot cry at 0x64EC + 0x3EC). Stat i is a little-endian u16 at this offset + 2 * i.</summary>
    internal const int PlatinumFrontierOffset = 0x68D8;

    private static int FrontierStat(SAV4Pt sav, int index) => BitConverter.ToUInt16(sav.General.Slice(PlatinumFrontierOffset + 2 * index, 2));

    /// <summary>
    /// Task V149-5: Platinum's Battle Frontier streaks (Tower, Factory, Castle, Arcade). Stat indices are from pret/pokeplatinum's
    /// BattleFrontierStatsIndex; the offset is cross-checked against a real save (all zero when fresh) but a value the game wrote is UNVERIFIED.
    /// Gen 4 keeps the latest streak, not a live one, so the second number is labelled "last". The Hall is left out: the game keeps no best
    /// streak for it. Symbols (prints) are not read: their flags are not pinned down. HeartGold and SoulSilver are UNVERIFIED (pret has no stat layout).
    /// </summary>
    public static IReadOnlyList<BattleRecordLine> Read(SAV4Pt sav)
    {
        var lines = new List<BattleRecordLine>();
        void Add(string facility, string mode, string level, int record, int latest)
        {
            if (record > 0 || latest > 0)
            {
                lines.Add(new(facility, mode, level, record, latest, "last"));
            }
        }

        string[] modes = ["Singles", "Doubles", "Multi", "Link multi", "Wi-Fi"];
        for (var i = 0; i < 5; i++)
        {
            Add("Battle Tower", modes[i], "", FrontierStat(sav, 2 * i), FrontierStat(sav, 2 * i + 1));
        }

        for (var group = 0; group < 6; group++)
        {
            Add("Battle Factory", modes[group / 2], group % 2 == 0 ? "Level 50" : "Open level", FrontierStat(sav, 10 + 4 * group), FrontierStat(sav, 11 + 4 * group));
        }

        for (var mode = 0; mode < 3; mode++)
        {
            Add("Battle Castle", modes[mode], "", FrontierStat(sav, 70 + 8 * mode), FrontierStat(sav, 71 + 8 * mode));
            Add("Battle Arcade", modes[mode], "", FrontierStat(sav, 94 + 2 * mode), FrontierStat(sav, 95 + 2 * mode));
        }

        return lines;
    }

    /// <summary>Is the card offered for this game: an unmodified Emerald or Platinum (the games with a Battle Frontier whose save we read).</summary>
    public static bool AppliesTo(LibraryEntry entry) => DexPlanner.VersionOf(entry) is GameVersion.E or GameVersion.Pt;

    /// <summary>What the Game page card shows for one game: its newest save's records, or one plain sentence saying why there are none.</summary>
    public static BattleRecordsCard ForGame(string title, string romPath, Func<byte[], SaveFile?>? loadSave = null)
    {
        var none = (string why) => new BattleRecordsCard(null, [], false, why, DateTimeOffset.MinValue);
        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (!File.Exists(savePath))
        {
            return none($"{title} has no save yet. Play it and save in the game first.");
        }

        try
        {
            var bytes = File.ReadAllBytes(savePath);
            var sav = loadSave is not null ? loadSave(bytes) : SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null;
            if (sav is null)
            {
                return none("The save could not be read.");
            }

            if (sav is SAV4Pt platinum)
            {
                return new BattleRecordsCard(Read(platinum), [], false, "", new DateTimeOffset(File.GetLastWriteTimeUtc(savePath), TimeSpan.Zero));
            }

            if (sav is not SAV3E emerald)
            {
                return none("This save is not an Emerald or Platinum save, so there is no Battle Frontier to read.");
            }

            var (lines, symbols, pass) = Read(emerald);
            return new BattleRecordsCard(lines, symbols, pass, "", new DateTimeOffset(File.GetLastWriteTimeUtc(savePath), TimeSpan.Zero));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return none($"The save could not be opened ({ex.Message}).");
        }
    }

    /// <summary>One plain line for a record row, e.g. "Battle Tower · Singles · Level 50: best 21, now 3".</summary>
    public static string Describe(BattleRecordLine line)
    {
        var where = string.Join(" · ", new[] { line.Facility, line.Mode, line.Level }.Where(p => p.Length > 0));
        return $"{where}: best {line.Best}" + (line.Current > 0 ? $", {line.CurrentLabel} {line.Current}" : "");
    }

    /// <summary>One plain line for a facility's symbols, e.g. "Battle Tower: Silver and Gold symbols".</summary>
    public static string Describe(BattleSymbols s) =>
        $"{s.Facility}: " + (s.Silver && s.Gold ? "Silver and Gold symbols" : s.Gold ? "Gold symbol" : "Silver symbol");
}
