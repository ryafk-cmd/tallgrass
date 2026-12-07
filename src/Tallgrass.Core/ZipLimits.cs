namespace Tallgrass.Core;

/// <summary>Task V200-3: how much a zip may unpack to before Tallgrass refuses it. A zip header can claim any size and a small file can
/// inflate to gigabytes, so the copy itself counts the bytes instead of trusting the header. The game limit is the same number as the
/// patch target cap (<see cref="RomPatcher.MaxTargetLength"/>); a 3DS game is streamed to disk, not held in memory, so it gets more room.</summary>
public static class ZipLimits
{
    /// <summary>Most a game in a zip may unpack to when it is read into memory (1 GB; the biggest real DS dump is 512 MB).</summary>
    public const long MaxRomBytes = RomPatcher.MaxTargetLength;

    /// <summary>Most a 3DS game in a zip may unpack to on disk (8 GB; the biggest cartridge is 8 GB).</summary>
    public const long MaxThreeDsBytes = 8L << 30;

    /// <summary>Copies <paramref name="input"/> to <paramref name="output"/>, stopping with a plain sentence once more than
    /// <paramref name="limit"/> bytes have come out. <paramref name="onChunk"/> sees each chunk (for a running hash).</summary>
    public static long CopyBounded(Stream input, Stream output, long limit, string name, Action<byte[], int>? onChunk = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        var buffer = new byte[1 << 20];
        long total = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw TooLarge(name, limit);
            }

            onChunk?.Invoke(buffer, read);
            output.Write(buffer, 0, read);
        }

        return total;
    }

    /// <summary>Refuses a zip entry whose header already claims more than <paramref name="limit"/>, before anything is unpacked.</summary>
    public static void CheckClaimed(long claimedLength, long limit, string name)
    {
        if (claimedLength > limit)
        {
            throw TooLarge(name, limit);
        }
    }

    public static InvalidDataException TooLarge(string name, long limit) =>
        new($"{name} unpacks to more than {limit >> 20} MB, which is far larger than any real game, so Tallgrass refused it.");
}
