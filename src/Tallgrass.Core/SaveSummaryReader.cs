using System.Numerics;

namespace Tallgrass.Core;

/// <summary>What a library tile needs to show about a game's progress, read from its save file.</summary>
public sealed record SaveSummary(string TrainerName, int BadgeCount, int DexCaught, int DexSeen, TimeSpan PlayTime, bool ChecksumValid, int BadgeBits = 0, string? Place = null);

/// <summary>Reads a <see cref="SaveSummary"/> from a Gen 1-3 save via PKHeX.Core. Called after each session
/// (task goal: tiles update after each session) with whatever bytes the player process last flushed.</summary>
public static class SaveSummaryReader
{
    /// <summary>Auto-detects the save type from raw bytes. Null if PKHeX.Core doesn't recognize the file,
    /// or recognizes it as something outside Tallgrass's Gen 1-3 scope.</summary>
    public static SaveSummary? Read(byte[] data)
        => PKHeX.Core.SaveUtil.TryGetSaveFile(data, out var sav) ? Read(sav) : null;

    /// <summary>Task V13-5b: the summary of a library game's save for its own system. For 3DS the bytes come out of the
    /// .3dsave pack's main file (Gen 6-7 summaries are not mapped yet, so this is null there until the trainer tools).</summary>
    public static SaveSummary? ReadLibrarySave(GameSystem system, string romPath)
    {
        try
        {
            var data = system == GameSystem.Nintendo3DS
                ? ThreeDsSaveSync.ReadMainSave(ThreeDsSaveSync.PackPath(romPath))
                : File.Exists(LibrarySavePaths.BatterySavePath(romPath)) ? File.ReadAllBytes(LibrarySavePaths.BatterySavePath(romPath)) : null;
            return data is null ? null : Read(data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Reads a save PKHeX.Core has already loaded. Every generation declares Badges separately
    /// (no shared interface across generations) — reflected live against the restored PKHeX.Core.dll to
    /// find each one, not guessed: SAV1/SAV2/SAV3/SAV4 each expose Badges directly; SAV4HGSS overrides that
    /// with a wider Badges16 (Heart Gold/Soul Silver track Kanto's 8 badges *and* Johto's 8, so a
    /// plain Byte-sized Badges no longer fits — check the more specific SAV4HGSS case before the general
    /// SAV4 one, since it's also a SAV4 subclass and would otherwise match first); SAV5BW/SAV5B2W2 keep
    /// theirs on the Misc sub-block (Misc.Badges) instead of the save object itself. OT/SeenCount/
    /// CaughtCount/PlayedHours-Minutes-Seconds/ChecksumsValid are on the common SaveFile base throughout,
    /// so one Summarize mapping still covers every generation.</summary>
    public static SaveSummary? Read(PKHeX.Core.SaveFile? sav)
    {
        try
        {
            return sav switch
            {
                PKHeX.Core.SAV1 s => Summarize(s, s.Badges),
                PKHeX.Core.SAV2 s => Summarize(s, s.Badges),
                PKHeX.Core.SAV3 s => Summarize(s, s.Badges),
                PKHeX.Core.SAV4HGSS s => Summarize(s, (s.Badges16 & MilestoneRules.MainBadgeMask) | (s.Badges << 8)),   // Johto low byte, Kanto high byte
                PKHeX.Core.SAV4 s => Summarize(s, s.Badges),
                PKHeX.Core.SAV5BW s => Summarize(s, s.Misc.Badges),
                PKHeX.Core.SAV5B2W2 s => Summarize(s, s.Misc.Badges),
                _ => null,
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            // A save whose sector/checksum data isn't fully set up (a corrupted copy, or - proven in
            // testing - PKHeX.Core's own Gen 3 blank-save constructors) can throw deep inside its
            // sector-checksum code. A tile with no save data yet is a fine fallback; a crash isn't.
            return null;
        }
    }

    private static SaveSummary Summarize(PKHeX.Core.SaveFile sav, int badges) => new(
        sav.OT,
        BitOperations.PopCount((uint)badges),
        sav.CaughtCount,
        sav.SeenCount,
        new TimeSpan(sav.PlayedHours, sav.PlayedMinutes, sav.PlayedSeconds),
        sav.ChecksumsValid,
        badges,
        SavePlace.Read(sav));
}
