using System.Buffers.Binary;

namespace Tallgrass.Core;

/// <summary>
/// Task V14-6: moves a Game Boy Color game's real-time clock (Gold, Silver, Crystal and hacks on them) forward or back without
/// touching the PC clock. mGBA's MBC3 clock keeps the registers plus the unix time of the last latch and, on the next latch,
/// adds "now minus last latch" to the registers; subtracting the shift from that last-latch time therefore makes the game
/// see that much extra (or less) time pass, once. The same field sits in the .rtc register buffer (GBMBCRTCSaveBuffer,
/// 48 bytes: ten uint32 registers, then the uint64 unix time) and in the core's savestate (GBSerializedState, MBC state at 0x184).
/// Offsets read from libretro/mgba's memory.h and serialize.h (knowledge/libretro.md).
/// </summary>
public static class GameClock
{
    public const int RtcBufferLength = 48;
    private const int BufferUnixTime = 40;
    private const int StateLastLatch = 0x184;
    private const int StateLength = 0x11800;

    /// <summary>The .rtc buffer with the clock moved by <paramref name="shift"/>; anything not a 48-byte buffer comes back unchanged.</summary>
    public static byte[] ShiftBuffer(byte[] buffer, TimeSpan shift)
    {
        if (buffer.Length != RtcBufferLength || shift == TimeSpan.Zero)
        {
            return buffer;
        }

        var result = (byte[])buffer.Clone();
        Move(result.AsSpan(BufferUnixTime, 8), shift);
        return result;
    }

    /// <summary>A Game Boy savestate of an MBC3+RTC cartridge with the clock moved by <paramref name="shift"/>. Only call it when the
    /// core reports an RTC buffer: for other mappers the same bytes mean something else. A blob of another size comes back unchanged.</summary>
    public static byte[] ShiftState(byte[] state, TimeSpan shift)
    {
        if (state.Length < StateLength || shift == TimeSpan.Zero)
        {
            return state;
        }

        var result = (byte[])state.Clone();
        Move(result.AsSpan(StateLastLatch, 8), shift);
        return result;
    }

    /// <summary>The unix time stored in a .rtc buffer (the last latch), or null when it is not a 48-byte buffer.</summary>
    public static long? LastLatch(byte[] buffer) =>
        buffer.Length == RtcBufferLength ? (long)BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(BufferUnixTime, 8)) : null;

    /// <summary>The clock registers of a .rtc buffer as "days hh:mm:ss" (for reports), or null when it is not a 48-byte buffer.</summary>
    public static string? Describe(byte[] buffer)
    {
        if (buffer.Length != RtcBufferLength)
        {
            return null;
        }

        uint Reg(int i) => BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(i * 4, 4));
        var days = Reg(3) + ((Reg(4) & 1) << 8);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"day {days} {Reg(2):00}:{Reg(1):00}:{Reg(0):00}");
    }

    /// <summary>"+6h", "-1h30m", "0" for the settings text.</summary>
    public static string Format(int minutes)
    {
        if (minutes == 0)
        {
            return "0";
        }

        var abs = Math.Abs(minutes);
        var text = abs / 60 > 0 ? $"{abs / 60}h" : "";
        text += abs % 60 > 0 ? $"{abs % 60}m" : "";
        return (minutes < 0 ? "-" : "+") + text;
    }

    private static void Move(Span<byte> field, TimeSpan shift)
    {
        var latch = (long)BinaryPrimitives.ReadUInt64LittleEndian(field);
        BinaryPrimitives.WriteUInt64LittleEndian(field, (ulong)(latch - (long)shift.TotalSeconds));
    }
}
