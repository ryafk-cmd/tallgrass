using System.Buffers.Binary;

namespace Tallgrass.Core;

/// <summary>
/// Task V19-2: one game's comfort switches (run anywhere, instant text). Stored per game in game-settings/&lt;id&gt;.json beside the
/// clock offset, never inside a save; both default to off.
/// </summary>
public sealed record ComfortSwitches(
    bool InstantText = false,
    bool RunAnywhere = false,
    bool SkipIntro = false,
    bool FastBars = false,
    bool NoBattleAnimations = false)
{
    public bool Any => InstantText || RunAnywhere || SkipIntro || FastBars || NoBattleAnimations;
}

/// <summary>What one <see cref="ComfortRuntime.Apply"/> call changed in the running game's RAM.</summary>
public readonly record struct ComfortChange(bool RunningAllowed, int PrintersSped, bool IntroSkipped = false, bool AnimationsOff = false, int BarsJumped = 0)
{
    public bool Any => RunningAllowed || PrintersSped > 0 || IntroSkipped || AnimationsOff || BarsJumped > 0;
}

/// <summary>
/// Task V19-2: the comfort switches' one place of work. Each frame the Player calls <see cref="Apply"/>; it changes bytes in the
/// emulated system's RAM only (the work-RAM copy of the map header, and the on-screen text printers), never the ROM file and never a
/// save: nothing here can reach a file. A switch that is off writes nothing at all. Only a game whose map has a comfort block
/// (<see cref="LiveMap.Comfort"/>, from its pret symbols) is touched, and the caller offers it only for an unmodified dump (a ROM
/// hack may move these addresses).
/// </summary>
public static class ComfortRuntime
{
    /// <summary>Whether the comfort switches can work for this game: a bundled map with a comfort block and an official dump
    /// (a hack, even one built on Emerald, may have moved the RAM it needs).</summary>
    public static bool Supports(LibraryEntry entry) => !entry.IsHack && SupportsDump(entry.Sha256) && SupportingMap(entry.GameCode) is not null;

    /// <summary>True for a dump whose hash is a known official one (a patched or hacked ROM never matches).</summary>
    public static bool SupportsDump(string sha256) => KnownDumps.Match(sha256) is not null;

    public static LiveMap? SupportingMap(string gameCode) =>
        gameCode.Length == 0 ? null : LiveMap.All.FirstOrDefault(m => m.Comfort is not null && m.GameCodes.Contains(gameCode, StringComparer.OrdinalIgnoreCase));

    /// <summary>Applies the switches that are on. Instant text: every active text printer's per-character delay is cleared, so a
    /// message prints as fast as the game can draw it (the speed of holding A). Run anywhere: the current map's allowRunning bit is set,
    /// so the player runs indoors too. Cheap when nothing needs changing: one 1,152-byte read and a one-byte read.</summary>
    public static ComfortChange Apply(IReadOnlyGameMemory read, IGameMemoryWriter write, LiveComfortMap map, ComfortSwitches switches)
    {
        var running = false;
        var sped = 0;
        if (switches.RunAnywhere)
        {
            Span<byte> flags = stackalloc byte[1];
            if (read.TryRead(map.AllowRunning, flags) && (flags[0] & map.AllowRunningMask) == 0)
            {
                flags[0] |= map.AllowRunningMask;
                running = write.TryWrite(map.AllowRunning, flags);
            }
        }

        if (switches.InstantText)
        {
            var block = new byte[map.PrinterCount * map.PrinterStride];
            if (read.TryRead(map.Printers, block))
            {
                for (var i = 0; i < map.PrinterCount; i++)
                {
                    var at = i * map.PrinterStride;
                    if (block[at + map.ActiveOffset] == 0 || (block[at + map.TextSpeedOffset] == 0 && block[at + map.DelayCounterOffset] == 0))
                    {
                        continue;
                    }

                    var address = map.Printers + (uint)at;
                    ReadOnlySpan<byte> zero = [0];
                    var a = write.TryWrite(address + (uint)map.TextSpeedOffset, zero);
                    var b = write.TryWrite(address + (uint)map.DelayCounterOffset, zero);
                    if (a && b)
                    {
                        sped++;
                    }
                }
            }
        }

        var introSkipped = false;
        if (switches.SkipIntro && map.Intro is { } intro && ReadU32(read, intro.Callback2) == intro.IntroCallback)
        {
            // The game's own path: a key press during the intro switches to the end-of-intro callback.
            introSkipped = WriteU32(write, intro.Callback2, intro.EndIntroCallback);
        }

        var animationsOff = false;
        var bars = 0;
        if ((switches.NoBattleAnimations || switches.FastBars) && map.Battle is { } battle && InSoloBattle(read, battle))
        {
            if (switches.NoBattleAnimations)
            {
                animationsOff = SetNoAnimations(read, write, battle);
            }

            if (switches.FastBars)
            {
                bars = JumpBars(read, write, battle);
            }
        }

        return new ComfortChange(running, sped, introSkipped, animationsOff, bars);
    }

    private static uint? ReadU32(IReadOnlyGameMemory read, uint address)
    {
        Span<byte> four = stackalloc byte[4];
        return read.TryRead(address, four) ? BinaryPrimitives.ReadUInt32LittleEndian(four) : null;
    }

    private static bool WriteU32(IGameMemoryWriter write, uint address, uint value)
    {
        Span<byte> four = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(four, value);
        return write.TryWrite(address, four);
    }

    /// <summary>A battle is on (the main callback is the battle's) and it is not a link battle, whose two games must stay in step.</summary>
    private static bool InSoloBattle(IReadOnlyGameMemory read, LiveComfortBattle b) =>
        ReadU32(read, b.Callback2) == b.BattleCallback && ReadU32(read, b.TypeFlags) is { } flags && (flags & b.LinkMask) == 0;

    /// <summary>The game clears the no-animations bit at the start of each battle and sets it from the player's own option, so it is
    /// set again whenever it is found clear.</summary>
    private static bool SetNoAnimations(IReadOnlyGameMemory read, IGameMemoryWriter write, LiveComfortBattle b) =>
        ReadU32(read, b.HitMarker) is { } marker && (marker & b.NoAnimationsMask) == 0 && WriteU32(write, b.HitMarker, marker | b.NoAnimationsMask);

    /// <summary>Moves every bar that is animating straight to the value it is heading for (old minus received, kept inside 0..max).
    /// A bar whose current value is above its maximum is in the game's fixed-point (value times 256) mode for small maximums.</summary>
    private static int JumpBars(IReadOnlyGameMemory read, IGameMemoryWriter write, LiveComfortBattle b)
    {
        if (ReadU32(read, b.SpritesDataPointer) is not { } data || data == 0 || ReadU32(read, data + (uint)b.BarsPointerOffset) is not { } bars || bars == 0)
        {
            return 0;
        }

        var block = new byte[b.BarCount * b.BarStride];
        if (!read.TryRead(bars, block))
        {
            return 0;
        }

        var jumped = 0;
        for (var i = 0; i < b.BarCount; i++)
        {
            var at = i * b.BarStride;
            var max = BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(at + b.MaxOffset));
            var old = BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(at + b.OldOffset));
            var received = BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(at + b.ReceivedOffset));
            var current = BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(at + b.CurrentOffset));
            if (max <= 0 || current is -32768 or 0)
            {
                continue;   // not started yet, or finished
            }

            var target = (int)Math.Clamp((long)old - received, 0, max);
            var wanted = current > max ? target << 8 : target;
            if (wanted == current)
            {
                continue;
            }

            if (WriteU32(write, bars + (uint)at + (uint)b.CurrentOffset, (uint)wanted))
            {
                jumped++;
            }
        }

        return jumped;
    }
}
