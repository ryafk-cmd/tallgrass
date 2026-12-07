using System.Globalization;
using System.Numerics;

namespace Tallgrass.Core;

/// <summary>Task V14-5: Tallgrass's own achievements. Ids are stored in the per-game JSON, so they never change.</summary>
public static class MilestoneIds
{
    public const string FirstBadge = "first-badge";
    public const string AllBadges = "all-badges";
    public const string EliteFour = "elite-four";
    public const string FirstShiny = "first-shiny";
    public const string FullParty = "full-party";
    public const string NuzlockeSurvived = "nuzlocke-survived";

    /// <summary>Every milestone in the order tiles and pages list them: (id, title, one-line meaning).</summary>
    public static readonly IReadOnlyList<(string Id, string Title, string Meaning)> All =
    [
        (FirstBadge, "First badge", "Won a gym badge."),
        (AllBadges, "All 8 badges", "Won all eight gym badges of the main region."),
        (EliteFour, "Hall of Fame", "Beat the Elite Four and entered the Hall of Fame."),
        (FirstShiny, "First shiny", "Owned a shiny Pokémon."),
        (FullParty, "Full party", "Had six Pokémon in the party."),
        (NuzlockeSurvived, "Nuzlocke survived", "Entered the Hall of Fame on a Nuzlocke run with no whiteout."),
    ];

    public static string TitleOf(string id) => All.FirstOrDefault(m => m.Id == id).Title ?? id;
}

/// <summary>What was seen about a game: null means "not known from this source", which never unlocks anything.</summary>
public sealed record MilestoneFacts(
    int? BadgeBits = null,
    int? PartyCount = null,
    bool? ShinyOwned = null,
    bool? EliteFourBeaten = null,
    bool? NuzlockeRunClean = null);

/// <summary>Turns facts into the milestones they prove. Pure; stored unlocks are never taken back (<see cref="MilestoneStore.Apply"/>).</summary>
public static class MilestoneRules
{
    /// <summary>The main region's eight badges live in the low byte in every generation (Gen 2 and HGSS keep Kanto's above it).</summary>
    public const int MainBadgeMask = 0xFF;

    public static IReadOnlyList<string> Evaluate(MilestoneFacts facts)
    {
        var ids = new List<string>();
        if (facts.BadgeBits is { } bits)
        {
            if (bits != 0)
            {
                ids.Add(MilestoneIds.FirstBadge);
            }

            if (BitOperations.PopCount((uint)(bits & MainBadgeMask)) == 8)
            {
                ids.Add(MilestoneIds.AllBadges);
            }
        }

        if (facts.EliteFourBeaten == true)
        {
            ids.Add(MilestoneIds.EliteFour);
        }

        if (facts.ShinyOwned == true)
        {
            ids.Add(MilestoneIds.FirstShiny);
        }

        if (facts.PartyCount == 6)
        {
            ids.Add(MilestoneIds.FullParty);
        }

        if (facts.EliteFourBeaten == true && facts.NuzlockeRunClean == true)
        {
            ids.Add(MilestoneIds.NuzlockeSurvived);
        }

        return ids;
    }

    /// <summary>Facts from a live read (Gen 1-3 only, where the reader exists). The Hall of Fame is not in the live map, so
    /// it comes from the save; a bare party count of 6 or a shiny member is enough here.</summary>
    public static MilestoneFacts FromLive(LiveSnapshot snapshot) => new(
        BadgeBits: snapshot.BadgeBits,
        PartyCount: snapshot.Party.Count(m => !m.Egg), // V132-7: an egg does not fill a party slot for the Full party milestone
        ShinyOwned: snapshot.Party.Any(m => m.Shiny && !m.Egg) ? true : null);

    /// <summary>Facts from a save PKHeX parsed. Unknown facts stay null: the Hall of Fame is only read where its location
    /// is known (Gen 1 Red/Blue/Yellow USA/Europe, Gen 2 Gold/Silver/Crystal, Gen 3 all).</summary>
    public static MilestoneFacts FromSave(PKHeX.Core.SaveFile? sav)
    {
        if (sav is null)
        {
            return new MilestoneFacts();
        }

        try
        {
            return new MilestoneFacts(
                BadgeBits: BadgeBitsOf(sav),
                PartyCount: sav.PartyCount,
                ShinyOwned: AnyShiny(sav),
                EliteFourBeaten: HallOfFame(sav));
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException)
        {
            return new MilestoneFacts();   // a half-formed save proves nothing
        }
    }

    internal static int? BadgeBitsOf(PKHeX.Core.SaveFile sav) => sav switch
    {
        PKHeX.Core.SAV1 s => s.Badges,
        PKHeX.Core.SAV2 s => s.Badges,
        PKHeX.Core.SAV3 s => s.Badges,
        PKHeX.Core.SAV4HGSS s => (s.Badges16 & MainBadgeMask) | (s.Badges << 8),   // Badges16 holds Johto (low byte), Badges holds Kanto (probed S602)
        PKHeX.Core.SAV4 s => s.Badges,
        PKHeX.Core.SAV5BW s => s.Misc.Badges,
        PKHeX.Core.SAV5B2W2 s => s.Misc.Badges,
        _ => null,
    };

    private static bool AnyShiny(PKHeX.Core.SaveFile sav)
    {
        foreach (var pk in sav.PartyData.Concat(sav.BoxData))
        {
            if (pk.Species == 0)
            {
                continue;
            }

            var shiny = pk switch
            {
                PKHeX.Core.PK1 p => ShinyRules.IsShinyDvs((byte)(p.DV16 >> 8), (byte)(p.DV16 & 0xFF)),
                PKHeX.Core.PK2 p => ShinyRules.IsShinyDvs((byte)(p.DV16 >> 8), (byte)(p.DV16 & 0xFF)),
                _ => pk.IsShiny,
            };
            if (shiny)
            {
                return true;
            }
        }

        return false;
    }

    // Flag numbers from pret (fetched 2026-10-01): pokeemerald FLAG_SYS_GAME_CLEAR = SYSTEM_FLAGS 0x860 + 4; pokeruby
    // SYSTEM_FLAGS 0x800 + 4; pokefirered SYS_FLAGS 0x800 + 0x2C; pokecrystal/pokegold EVENT_BEAT_ELITE_FOUR = 68.
    private const int EmeraldGameClear = 0x864;
    private const int RubySapphireGameClear = 0x804;
    private const int FrLgGameClear = 0x82C;
    private const int JohtoBeatEliteFour = 68;

    /// <summary>Gen 1 wNumHoFTeams (pokered d5a2, pokeyellow d5a1) in the save's main data: sPlayerName 0xA598 (11 bytes) then
    /// wPokedexOwned onwards, so the SRAM offset is 0x25A3 + (address - wPokedexOwned).</summary>
    private const int Gen1HallOfFameTeamsOffset = 0x284E;

    private static bool? HallOfFame(PKHeX.Core.SaveFile sav) => sav switch
    {
        PKHeX.Core.SAV1 { Japanese: false } s => s.Data[Gen1HallOfFameTeamsOffset] is > 0 and < 0xFF,
        PKHeX.Core.SAV2 s => s.GetEventFlag(JohtoBeatEliteFour),
        PKHeX.Core.SAV3 s => s.GetEventFlag(GameClearFlag(s)),
        _ => null,
    };

    private static int GameClearFlag(PKHeX.Core.SAV3 s) => s switch
    {
        PKHeX.Core.SAV3E => EmeraldGameClear,
        PKHeX.Core.SAV3FRLG => FrLgGameClear,
        _ => RubySapphireGameClear,
    };

    /// <summary>Test tooling (--live-test-save ... hof): sets the same marker <see cref="FromSave"/> reads, so a check can put a
    /// Hall of Fame into a real save without playing the league. False where no marker is known.</summary>
    public static bool MarkHallOfFame(PKHeX.Core.SaveFile sav)
    {
        switch (sav)
        {
            case PKHeX.Core.SAV1 { Japanese: false } s:
                s.Data[Gen1HallOfFameTeamsOffset] = 1;
                return true;
            case PKHeX.Core.SAV2 s:
                s.SetEventFlag(JohtoBeatEliteFour, true);
                return true;
            case PKHeX.Core.SAV3 s:
                s.SetEventFlag(GameClearFlag(s), true);
                return true;
            default:
                return false;
        }
    }
}

/// <summary>One unlock: which milestone, when, and where the proof came from ("save" or "live").</summary>
public sealed class MilestoneUnlock
{
    public string Id { get; set; } = "";
    public string UnlockedAt { get; set; } = "";
    public string Source { get; set; } = "";
}

/// <summary>A game's unlocked milestones. SaveStamp lets a library refresh skip re-parsing a save that has not changed.</summary>
public sealed class MilestoneState
{
    public string GameId { get; set; } = "";
    public List<MilestoneUnlock> Unlocked { get; set; } = [];
    public string SaveStamp { get; set; } = "";
}

/// <summary>Reads and writes each game's milestones as JSON under the library's milestones folder (never inside a save or
/// game memory). The folder sits in the library, so <see cref="LibraryBackup"/> copies it with the saves.</summary>
public sealed class MilestoneStore(string libraryRoot)
{
    public const string FolderName = "milestones";

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    /// <summary>The key for a game: its library file path below the library root, without extension, so two games with the same
    /// file name in different system folders never share a file. A ROM outside the library keys on its file name.</summary>
    public string KeyFor(string romPath)
    {
        var full = Path.GetFullPath(romPath);
        var root = Path.GetFullPath(libraryRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var relative = full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full[root.Length..] : Path.GetFileName(full);
        return Path.ChangeExtension(relative, null);
    }

    public string PathFor(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return Path.Combine(FolderPath, (safe.Length == 0 ? "game" : safe) + ".json");
    }

    public MilestoneState Read(string gameId, Action<string>? onQuarantined = null)
    {
        var path = PathFor(gameId);
        var state = File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<MilestoneState?>(path, null, onQuarantined) : null;
        return state ?? new MilestoneState { GameId = gameId };
    }

    public void Save(MilestoneState state)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(state.GameId), state);
    }

    /// <summary>Adds the ids not unlocked yet (oldest unlock date kept) and returns the new ones; nothing is ever removed.</summary>
    public static IReadOnlyList<string> Apply(MilestoneState state, IEnumerable<string> ids, DateTimeOffset now, string source)
    {
        var added = new List<string>();
        foreach (var id in ids)
        {
            if (state.Unlocked.Any(u => u.Id == id))
            {
                continue;
            }

            state.Unlocked.Add(new MilestoneUnlock { Id = id, UnlockedAt = now.ToString("o", CultureInfo.InvariantCulture), Source = source });
            added.Add(id);
        }

        return added;
    }
}

/// <summary>The library side: reads a game's save, evaluates the milestones and stores what is new. The caller (library
/// refresh) runs it once per tile; an unchanged save costs one file-stamp comparison.</summary>
public static class MilestoneService
{
    /// <summary>Evaluates the save next to <paramref name="romPath"/> and returns the game's milestones. Newly unlocked ones are saved.
    /// Gen 6-7 (3DS) and games with no save return what is already stored.</summary>
    public static MilestoneState Refresh(string libraryRoot, GameSystem system, string romPath, DateTimeOffset? now = null, Action<string>? log = null,
        Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null)
    {
        var store = new MilestoneStore(libraryRoot);
        var key = store.KeyFor(romPath);
        var state = store.Read(key, log);
        try
        {
            var savePath = LibrarySavePaths.BatterySavePath(romPath);
            if (system is GameSystem.Nintendo3DS || !File.Exists(savePath))
            {
                return state;
            }

            var info = new FileInfo(savePath);
            var nuzlocke = NuzlockeRunCleanState(libraryRoot, romPath);
            var stamp = string.Create(CultureInfo.InvariantCulture, $"{info.Length}:{info.LastWriteTimeUtc.Ticks}:{nuzlocke}");
            if (state.SaveStamp == stamp)
            {
                return state;
            }

            var bytes = File.ReadAllBytes(savePath);
            var facts = MilestoneRules.FromSave(loadSave is not null ? loadSave(bytes) : PKHeX.Core.SaveUtil.TryGetSaveFile(bytes, out var sav) ? sav : null);
            facts = facts with { NuzlockeRunClean = nuzlocke };
            var added = MilestoneStore.Apply(state, MilestoneRules.Evaluate(facts), now ?? DateTimeOffset.Now, "save");
            state.SaveStamp = stamp;
            store.Save(state);
            if (added.Count > 0)
            {
                log?.Invoke($"milestones: {string.Join(", ", added)} unlocked from the save");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"milestones: could not refresh ({ex.Message})");
        }

        return state;
    }

    /// <summary>True when a Nuzlocke run saved for this game has no whiteout and is not failed; null when no run exists.
    /// The run file is keyed "&lt;live map id&gt;-&lt;rom name&gt;" (PlaySession), so it is found by the ROM name.</summary>
    internal static bool? NuzlockeRunCleanState(string libraryRoot, string romPath)
    {
        var nuzlocke = new NuzlockeStore(libraryRoot);
        if (!Directory.Exists(nuzlocke.FolderPath))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(romPath);
        var suffix = "-" + new string([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]) + ".json";
        foreach (var file in Directory.EnumerateFiles(nuzlocke.FolderPath, "*" + suffix))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (nuzlocke.Read(id) is { } run)
            {
                return !run.Failed && run.Whiteouts == 0;
            }
        }

        return null;
    }
}

/// <summary>One line of a game's milestone list: Date is null while the milestone is still locked.</summary>
public sealed record MilestoneRow(string Id, string Title, string Meaning, DateTimeOffset? Date)
{
    public bool Unlocked => Date is not null;

    /// <summary>"Hall of Fame - 1 Oct 2026" or "Hall of Fame - locked".</summary>
    public string Line => Date is { } d ? $"{Title} - {d.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture)}" : $"{Title} - locked";
}

/// <summary>What the library tile and the game page show for a game's <see cref="MilestoneState"/>.</summary>
public static class MilestoneView
{
    /// <summary>Every milestone in catalogue order, unlocked ones with their unlock date (a date that cannot be read still counts as unlocked).</summary>
    public static IReadOnlyList<MilestoneRow> Rows(MilestoneState state) =>
    [
        .. MilestoneIds.All.Select(m =>
        {
            var unlock = state.Unlocked.FirstOrDefault(u => u.Id == m.Id);
            DateTimeOffset? date = unlock is null
                ? null
                : DateTimeOffset.TryParse(unlock.UnlockedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTimeOffset.MinValue;
            return new MilestoneRow(m.Id, m.Title, m.Meaning, date);
        }),
    ];

    /// <summary>"3 of 6 milestones", or null when the game has none yet (a tile shows nothing then).</summary>
    public static string? TileLine(MilestoneState state)
    {
        var count = MilestoneIds.All.Count(m => state.Unlocked.Any(u => u.Id == m.Id));
        return count == 0 ? null : $"{count} of {MilestoneIds.All.Count} milestones";
    }
}
