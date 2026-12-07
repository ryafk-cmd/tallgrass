using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>How far a planted berry has grown. The game has five stages; <see cref="Berries"/> means ripe to pick.</summary>
public enum BerryStage
{
    Planted = 1,
    Sprouted = 2,
    Taller = 3,
    Flowering = 4,
    Berries = 5,
}

/// <summary>Task V137-1: one planted berry, as the save holds it. <see cref="MinutesUntilRipe"/> is 0 when it is ripe; for a ripe tree
/// <see cref="MinutesUntilReset"/> is how long the berries stay on it before it drops back to a sprout. Both count from the moment the game
/// last updated its trees (the save), so add the real time since the save was written: <see cref="ReadyAt"/> does that.</summary>
public sealed record PlantedBerry(int TreeId, string Berry, BerryStage Stage, int MinutesUntilRipe, int MinutesUntilReset)
{
    public bool Ripe => Stage == BerryStage.Berries;

    /// <summary>When the tree is ripe, given when the save file was written (null when already ripe at the save).</summary>
    public DateTimeOffset? ReadyAt(DateTimeOffset savedAt) => Ripe ? null : savedAt.AddMinutes(MinutesUntilRipe);
}

/// <summary>Why a save gave no berry list.</summary>
public enum BerryTimersStatus
{
    /// <summary>The save was read; <see cref="BerryTimersResult.Berries"/> is the full list (maybe empty).</summary>
    Read,

    /// <summary>This game has no planted berries to time (Gold, Silver, Crystal: the trees there are fixed and regrow daily).</summary>
    NoPlanting,

    /// <summary>A game Tallgrass does not read berries from yet. Never a guess.</summary>
    NotCovered,

    /// <summary>The save is a game we cover but its clock or a tree could not be trusted (see <see cref="BerryTimersResult.Note"/>).</summary>
    CantTell,
}

/// <summary>The berry list for one save. <see cref="Skipped"/> counts trees that exist but could not be timed (unknown berry, growth paused).</summary>
public sealed record BerryTimersResult(BerryTimersStatus Status, string Note, IReadOnlyList<PlantedBerry> Berries, int Skipped);

/// <summary>Task V137-2: the Game page card's data. <see cref="Berries"/> null means no list; <see cref="Message"/> then says why (or, with a list, notes skipped trees).</summary>
public sealed record BerryTimersCard(IReadOnlyList<PlantedBerry>? Berries, string Message, DateTimeOffset SavedAt, int Skipped);

/// <summary>
/// Task V137-1: lists planted berries and when each is ripe, from a save. Covers Ruby, Sapphire and Emerald (plans/V137-1.md): their
/// SaveBlock1 holds 128 six-byte trees (pret berry.c) and SaveBlock2 the time the game last updated them. Every other game says why not.
/// Read-only; never writes. The growth table is Data/berry-growth.json (hours per stage, from the pret decompilations).
/// </summary>
public static class BerryTimers
{
    private const int TreeCount = 128;
    private const int TreeSize = 6;
    private const int RubyTreesOffset = 0x1608;
    private const int EmeraldTreesOffset = 0x169C;
    private const int LastUpdateOffset = 0xA0;     // SaveBlock2: struct Time {s16 days, s8 hours, s8 minutes, s8 seconds}
    private const int StagesBeforeRipe = 4;        // planted, sprouted, taller, flowering
    private const int RipeFactor = 4;              // berries stay on the tree 4 stage-durations (berry.c)

    private static readonly Lazy<Dictionary<int, (string Name, int Hours)>> Table = new(Load);

    /// <summary>The list for one loaded save.</summary>
    public static BerryTimersResult Read(SaveFile sav)
    {
        switch (sav)
        {
            case SAV3RS rs:
                return ReadGen3(rs.Large, rs.Small, RubyTreesOffset);
            case SAV3E e:
                return ReadGen3(e.Large, e.Small, EmeraldTreesOffset);
            case SAV3FRLG:
                return new(BerryTimersStatus.NotCovered, "FireRed and LeafGreen are not read yet.", [], 0);
            case SAV2:
                return new(BerryTimersStatus.NoPlanting, "Gold, Silver and Crystal have no planted berries: their trees are fixed and regrow each day.", [], 0);
            default:
                return new(BerryTimersStatus.NotCovered, $"Berry timers are not read for generation {sav.Generation} yet.", [], 0);
        }
    }

    /// <summary>Minutes from "now" until the tree is ripe, given how long ago the save was written; 0 once ripe.</summary>
    public static int MinutesLeft(PlantedBerry berry, TimeSpan sinceSave) =>
        berry.Ripe ? 0 : Math.Max(0, berry.MinutesUntilRipe - (int)Math.Max(0, sinceSave.TotalMinutes));

    /// <summary>Task V137-2: what the Game page's Berry timers card shows for one game: the berry list read from its newest save, or (when
    /// <see cref="BerryTimersCard.Berries"/> is null) one plain sentence saying why there is none. <c>SavedAt</c> is the save file's write time.</summary>
    public static BerryTimersCard ForGame(string title, GameSystem system, string romPath, Func<byte[], SaveFile?>? loadSave = null, bool isHack = false)
    {
        var none = (string why) => new BerryTimersCard(null, why, DateTimeOffset.MinValue, 0);
        if (system is GameSystem.Nintendo3DS)
        {
            return none("Tallgrass cannot read 3DS saves yet, so there are no berry timers to show.");
        }

        // A ROM hack keeps its base game's save layout but may change berries and growth, so a time would be a guess.
        if (isHack)
        {
            return none($"{title} is a ROM hack, and Tallgrass does not know how its berries grow, so there are no timers to show.");
        }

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

            var result = Read(sav);
            return result.Status == BerryTimersStatus.Read
                ? new BerryTimersCard(result.Berries, result.Note, new DateTimeOffset(File.GetLastWriteTimeUtc(savePath), TimeSpan.Zero), result.Skipped)
                : none(result.Note);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return none($"The save could not be opened ({ex.Message}).");
        }
    }

    /// <summary>One plain line for a planted berry, given how long ago its save was written: when it will be ripe, or that it is ripe.</summary>
    public static string Describe(PlantedBerry berry, TimeSpan sinceSave)
    {
        var elapsed = (int)Math.Max(0, sinceSave.TotalMinutes);
        if (berry.Ripe)
        {
            return elapsed > berry.MinutesUntilReset
                ? "Was ripe in the save; it may have dropped back to a sprout since"
                : "Ripe now, ready to pick";
        }

        var left = MinutesLeft(berry, sinceSave);
        return left == 0 ? "Ripe by now (counted from the save); if left long it may have dropped back" : $"Ripe in {Duration(left)}";
    }

    /// <summary>Whole minutes as "45 min", "3 h 20 min" or "2 days 4 h".</summary>
    public static string Duration(int minutes)
    {
        if (minutes < 60)
        {
            return $"{Math.Max(1, minutes)} min";
        }

        if (minutes < 24 * 60)
        {
            var m = minutes % 60;
            return m == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {m} min";
        }

        var days = minutes / (24 * 60);
        var h = minutes % (24 * 60) / 60;
        return $"{days} {(days == 1 ? "day" : "days")}" + (h == 0 ? "" : $" {h} h");
    }

    /// <summary>Growth hours per stage for a berry id (1 = Cheri), or null when the table does not know it.</summary>
    public static int? StageHours(int berryId) => Table.Value.TryGetValue(berryId, out var b) ? b.Hours : null;

    private static BerryTimersResult ReadGen3(ReadOnlySpan<byte> large, ReadOnlySpan<byte> small, int treesOffset)
    {
        if (large.Length < treesOffset + TreeCount * TreeSize || small.Length < LastUpdateOffset + 5)
        {
            return new(BerryTimersStatus.CantTell, "The save is too short to hold its berry trees.", [], 0);
        }

        var berries = new List<PlantedBerry>();
        var skipped = 0;
        var any = false;
        for (var i = 0; i < TreeCount; i++)
        {
            var t = large.Slice(treesOffset + i * TreeSize, TreeSize);
            var id = t[0];
            var stage = t[1] & 0x7F;
            var stopGrowth = (t[1] & 0x80) != 0;
            var minutes = t[2] | (t[3] << 8);
            if (id == 0 || stage == 0)
            {
                continue;
            }

            any = true;
            if (stopGrowth || stage > (int)BerryStage.Berries || !Table.Value.TryGetValue(id, out var info))
            {
                skipped++;     // paused until the player sees it, an out-of-range stage, or Enigma / unknown id: no guess
                continue;
            }

            var step = info.Hours * 60;
            var ripe = stage == (int)BerryStage.Berries;
            var untilRipe = ripe ? 0 : minutes + (StagesBeforeRipe - stage) * step;
            var untilReset = ripe ? minutes : 0;
            if (minutes > (ripe ? step * RipeFactor : step))
            {
                skipped++;     // more time left than the stage can last: the tree record is not sane
                continue;
            }

            berries.Add(new PlantedBerry(i, info.Name, (BerryStage)stage, untilRipe, untilReset));
        }

        if (any && !ClockLooksSet(small))
        {
            return new(BerryTimersStatus.CantTell, "The save holds berries but no sign the game clock was ever set, so their times can't be told.", [], 0);
        }

        var note = skipped > 0 ? $"{skipped} tree(s) could not be timed." : "";
        return new(BerryTimersStatus.Read, note, berries, skipped);
    }

    /// <summary>The game stamps the time it last updated its trees; an all-zero stamp (or an impossible one) means no clock was running.</summary>
    private static bool ClockLooksSet(ReadOnlySpan<byte> small)
    {
        var s = small.Slice(LastUpdateOffset, 5);
        var days = (short)(s[0] | (s[1] << 8));
        sbyte hours = (sbyte)s[2], minutes = (sbyte)s[3], seconds = (sbyte)s[4];
        var inRange = days >= 0 && hours is >= 0 and < 24 && minutes is >= 0 and < 60 && seconds is >= 0 and < 60;
        return inRange && (days != 0 || hours != 0 || minutes != 0 || seconds != 0);
    }

    private static Dictionary<int, (string Name, int Hours)> Load()
    {
        var asm = typeof(BerryTimers).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(".berry-growth.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var doc = JsonDocument.Parse(new StreamReader(stream).ReadToEnd());
        return doc.RootElement.GetProperty("berries").EnumerateArray()
            .ToDictionary(b => b.GetProperty("id").GetInt32(), b => (b.GetProperty("name").GetString()!, b.GetProperty("hours").GetInt32()));
    }
}
