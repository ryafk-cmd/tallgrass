using System.Numerics;

namespace Tallgrass.Core;

/// <summary>One Pokemon on a Hall of Fame team.</summary>
public sealed record HallOfFameMon(int Species, int Level, string Nickname, bool Shiny);

/// <summary>One Hall of Fame entry: the team and the date the SAVE holds (Gen 6 only); <see cref="Date"/> stays null otherwise.</summary>
public sealed record HallOfFameTeam(int Number, IReadOnlyList<HallOfFameMon> Mons, DateOnly? Date);

/// <summary>What a save says about the Hall of Fame. <see cref="Entered"/> null means no reader knows (Gen 4, 5, 7 without a team);
/// <see cref="TeamsReadable"/> false with Entered true means "cleared, team not stored by the reader" (Gen 2). Teams are newest last.</summary>
public sealed record HallOfFameInfo(bool? Entered, bool TeamsReadable, IReadOnlyList<HallOfFameTeam> Teams)
{
    public static readonly HallOfFameInfo Unknown = new(null, false, []);
}

/// <summary>Task V111-2: the trainer card of one game, read from its save (all generations the app reads, 1-7).
/// Badge fields are null where the generation has no badge count (Gen 7 has trials). <see cref="SecretId"/> is null before Gen 3.</summary>
public sealed record TrainerCard(
    int Generation,
    string TrainerName,
    int TrainerId,
    int? SecretId,
    long Money,
    byte Gender,
    TimeSpan PlayTime,
    int? BadgeCount,
    int? BadgeMax,
    int DexCaught,
    int DexSeen,
    bool ChecksumValid,
    HallOfFameInfo HallOfFame);

/// <summary>A library game with its card; Card is null when the game has no save or the save is not readable.</summary>
public sealed record GameTrainerCard(LibraryEntry Entry, TrainerCard? Card);

/// <summary>Reads a <see cref="TrainerCard"/> from a loaded save. Reads only; nothing is written. Filled Hall of Fame walls are
/// UNVERIFIED: no save with a Hall of Fame exists on the build machine (knowledge/collection.md), so shape is proven on empty saves.</summary>
public static class TrainerCardReader
{
    private const int GenerationsMaxTeams = 50;

    /// <summary>The card of a library game from its own save (3DS through the .3dsave main file); null when there is none.</summary>
    public static TrainerCard? ReadLibrarySave(GameSystem system, string romPath)
    {
        try
        {
            var data = system == GameSystem.Nintendo3DS
                ? ThreeDsSaveSync.ReadMainSave(ThreeDsSaveSync.PackPath(romPath))
                : File.Exists(LibrarySavePaths.BatterySavePath(romPath)) ? File.ReadAllBytes(LibrarySavePaths.BatterySavePath(romPath)) : null;
            return data is not null && PKHeX.Core.SaveUtil.TryGetSaveFile(data, out var sav) ? Read(sav) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>One card per library game (null card where there is no readable save), in library order. When a game's save has no
    /// date for its Hall of Fame (Gen 1-3), the Journal's Hall of Fame milestone date is not folded in here: see <see cref="FirstSeenDate"/>.</summary>
    public static IReadOnlyList<GameTrainerCard> ReadLibrary(string libraryRoot, IReadOnlyList<LibraryEntry> library) =>
        [.. library.Select(e => new GameTrainerCard(e, ReadLibrarySave(e.System, Path.Combine(libraryRoot, e.LibraryFileName))))];

    /// <summary>When Tallgrass first saw this game's Hall of Fame (the stored milestone date), for games whose save holds no date. Null if never.</summary>
    public static DateTimeOffset? FirstSeenDate(string libraryRoot, string romPath)
    {
        var store = new MilestoneStore(libraryRoot);
        var state = store.Read(store.KeyFor(romPath));
        var row = MilestoneView.Rows(state).FirstOrDefault(r => r.Id == MilestoneIds.EliteFour);
        return row?.Date is { } d && d > DateTimeOffset.MinValue ? d : null;
    }

    /// <summary>The card of a save PKHeX.Core already loaded; null for a type the app does not read or a save too damaged to read.</summary>
    public static TrainerCard? Read(PKHeX.Core.SaveFile? sav)
    {
        if (sav is null)
            return null;
        try
        {
            var (badges, max) = BadgesOf(sav);
            return new TrainerCard(
                sav.Generation,
                sav.OT,
                (int)sav.DisplayTID,
                sav.Generation >= 3 ? (int)sav.DisplaySID : null,
                sav.Money,
                sav.Gender,
                new TimeSpan(sav.PlayedHours, sav.PlayedMinutes, sav.PlayedSeconds),
                badges is { } b ? BitOperations.PopCount((uint)b) : null,
                max,
                sav.CaughtCount,
                sav.SeenCount,
                sav.ChecksumsValid,
                HallOfFameOf(sav));
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or NullReferenceException or InvalidOperationException)
        {
            // Same fallback as SaveSummaryReader: a half-initialised or damaged save is "no card", never a crash.
            return null;
        }
    }

    private static (int? Bits, int? Max) BadgesOf(PKHeX.Core.SaveFile sav) => sav switch
    {
        PKHeX.Core.SAV1 s => (s.Badges, 8),
        PKHeX.Core.SAV2 s => (s.Badges, 16),
        PKHeX.Core.SAV3 s => (s.Badges, 8),
        PKHeX.Core.SAV4HGSS s => (MilestoneRules.BadgeBitsOf(s), 16),   // Johto + Kanto, same read as the summary and milestones
        PKHeX.Core.SAV4 s => (s.Badges, 8),
        PKHeX.Core.SAV5BW s => (s.Misc.Badges, 8),
        PKHeX.Core.SAV5B2W2 s => (s.Misc.Badges, 8),
        PKHeX.Core.SAV6 s => (s.Badges, 8),
        _ => (null, null),
    };

    private static HallOfFameInfo HallOfFameOf(PKHeX.Core.SaveFile sav)
    {
        try
        {
            return sav switch
            {
                PKHeX.Core.SAV1 s => Gen1(s),
                PKHeX.Core.SAV2 s => new HallOfFameInfo(s.GetEventFlag(68), false, []),
                PKHeX.Core.SAV3 s => Gen3(s),
                PKHeX.Core.SAV6XY s => Gen6(s.HallOfFame, s.Language),
                PKHeX.Core.SAV6AO s => Gen6(s.HallOfFame, s.Language),
                _ => HallOfFameInfo.Unknown,
            };
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or NullReferenceException or InvalidOperationException)
        {
            return HallOfFameInfo.Unknown;
        }
    }

    private static HallOfFameInfo Gen1(PKHeX.Core.SAV1 s)
    {
        var teams = new List<HallOfFameTeam>();
        var hof = s.HallOfFame;
        for (var t = 0; t < Math.Min((int)s.HallOfFameCount, GenerationsMaxTeams); t++)
        {
            var mons = new List<HallOfFameMon>();
            for (var m = 0; m < hof.GetTeamMemberCount(t); m++)
            {
                var pk = hof.GetEntity(t, m);
                mons.Add(new HallOfFameMon(pk.Species, pk.Level, pk.Nickname, false));
            }
            teams.Add(new HallOfFameTeam(t + 1, mons, null));
        }
        return new HallOfFameInfo(teams.Count > 0, true, teams);
    }

    private static HallOfFameInfo Gen3(PKHeX.Core.SAV3 s)
    {
        var teams = new List<HallOfFameTeam>();
        var n = 0;
        foreach (var entry in PKHeX.Core.HallFame3Entry.GetEntries(s))
        {
            n++;
            var mons = entry.Team.Where(p => p.Species != 0)
                .Select(p => new HallOfFameMon(p.Species, p.Level, p.Nickname, p.IsShiny)).ToList();
            if (mons.Count > 0)
                teams.Add(new HallOfFameTeam(n, mons, null));
        }
        return new HallOfFameInfo(teams.Count > 0, true, teams);
    }

    private static HallOfFameInfo Gen6(PKHeX.Core.HallOfFame6 hof, int language)
    {
        var teams = new List<HallOfFameTeam>();
        for (var i = 0; i < PKHeX.Core.HallOfFame6.Entries; i++)
        {
            var index = new PKHeX.Core.HallFame6Index(hof.GetEntry(i));
            if (!index.HasData)
                continue;
            var mons = new List<HallOfFameMon>();
            for (var m = 0; m < 6; m++)
            {
                var e = new PKHeX.Core.HallFame6Entity(hof.GetEntity(i, m), language);
                if (e.Species != 0)
                    mons.Add(new HallOfFameMon(e.Species, (int)e.Level, e.Nickname, e.IsShiny));
            }
            teams.Add(new HallOfFameTeam(i + 1, mons, ValidDate(index.Year, index.Month, index.Day)));
        }
        return new HallOfFameInfo(teams.Count > 0, true, teams);
    }

    /// <summary>The save's stored date, or null when it is not a real calendar date (an unset entry reads year 0).</summary>
    private static DateOnly? ValidDate(uint year, uint month, uint day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth((int)year, (int)month)
            ? new DateOnly((int)year, (int)month, (int)day)
            : null;
}
