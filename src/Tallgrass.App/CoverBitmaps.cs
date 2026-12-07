using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>What a cover card shows, decoded and ready: the kind, the picture, its 16-pixel backdrop copy and the share of its height to show.</summary>
internal sealed record CoverArt(CoverPicture Kind, Bitmap? Picture, Bitmap? Backdrop, double VisibleHeight);

/// <summary>Task V200-4 (audit 02-codebase.md s4 and s7 item 3): finds and decodes a library cover off the UI thread, at most
/// <see cref="DecodeWidth"/> pixels wide (the widest tile at 200 % scale; smaller pictures, such as every title capture, stay at their own
/// pixels so pixel art is not resampled), and keeps the last <see cref="Capacity"/> results in a least-recently-used cache keyed by file,
/// size and write time, so a rebuilt grid or a card scrolled back into view does not decode again. Cached bitmaps are shared between
/// cards and never disposed by a card. <see cref="UiThreadDecodes"/> counts decodes that ran on the UI thread (should stay 0; the proof test
/// reads it).</summary>
internal static class CoverBitmaps
{
    public const int DecodeWidth = (int)(CoverTilePanel.MaxTileWidth * 2);
    public const int Capacity = 256;

    private static readonly object Gate = new();
    private static readonly LinkedList<(string Key, CoverArt Art)> Order = new();
    private static readonly Dictionary<string, LinkedListNode<(string Key, CoverArt Art)>> Map = new(StringComparer.OrdinalIgnoreCase);
    private static int _decodes;
    private static int _uiThreadDecodes;

    public static int Decodes => Volatile.Read(ref _decodes);

    public static int UiThreadDecodes => Volatile.Read(ref _uiThreadDecodes);

    internal static int Cached
    {
        get
        {
            lock (Gate)
            {
                return Map.Count;
            }
        }
    }

    /// <summary>The card's picture in the order the card has always used: chosen cover (custom, living or title capture), else the resume
    /// frame, else a DS or 3DS banner icon, else the accent wash. Reads and decodes files: call it off the UI thread.</summary>
    public static CoverArt Resolve(string libraryRoot, LibraryEntry entry)
    {
        // V200-10: the player's own cover is shown whole on its blurred copy; a capture (title, living cover or resume frame) goes in
        // the designed cover's window, and only when it is not a black, white or flat frame; no usable capture: the designed cover alone.
        // The 32 px DS/3DS icon is no longer blown up into a cover.
        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        if (CustomCover.Exists(libraryRoot, entry) && FromFile(CustomCover.PathFor(libraryRoot, entry), withBackdrop: true, checkBlank: false) is { Picture: not null } own)
        {
            return own with { Kind = CoverPicture.Custom };
        }

        var capture = LivingCover.Showing(libraryRoot, entry) ?? TitlePictureCache.PathFor(libraryRoot, entry);
        if (FromFile(capture, withBackdrop: true, checkBlank: true) is { Picture: not null } title)
        {
            return title with { Kind = CoverPicture.Title };
        }

        if (JourneyCard.ResumeFramePath(romPath, entry.System, ContinueCard.PrinterOn(libraryRoot)) is { } resumePath
            && FromFile(resumePath, withBackdrop: true, checkBlank: true) is { Picture: { } resume } art)
        {
            // A DS or 3DS resume picture holds both screens stacked: show the top one.
            var stacked = entry.System is GameSystem.NintendoDS or GameSystem.Nintendo3DS && resume.PixelSize.Height > 1.1 * resume.PixelSize.Width;
            return art with { Kind = CoverPicture.Resume, VisibleHeight = stacked ? 0.5 : 1 };
        }

        return new CoverArt(CoverPicture.Designed, null, null, 1);
    }

    /// <summary>Captures found black, white or flat (<see cref="CoverMoments.IsUsable"/>) and so never shown, for tests.</summary>
    public static int BlankRejected => Volatile.Read(ref _blankRejected);

    private static int _blankRejected;

    /// <summary>Drops every cached picture (tests).</summary>
    internal static void Clear()
    {
        lock (Gate)
        {
            Order.Clear();
            Map.Clear();
        }
    }

    private static CoverArt? FromFile(string path, bool withBackdrop, bool checkBlank)
    {
        string key;
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            key = "file|" + Stamp(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }

        if (Get(key) is { } hit)
        {
            return hit;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (checkBlank && IsBlank(bytes))
        {
            // V200-10: remembered as "nothing" under the same key, so a black capture is checked once per file version.
            Interlocked.Increment(ref _blankRejected);
            return Put(key, new CoverArt(CoverPicture.Designed, null, null, 1));
        }

        if (Decode(bytes) is not { } bitmap)
        {
            return null;
        }

        Bitmap? backdrop = null;
        if (withBackdrop)
        {
            try
            {
                var rows = Math.Max(1, (int)Math.Round(16.0 * bitmap.PixelSize.Height / bitmap.PixelSize.Width));
                backdrop = bitmap.CreateScaledBitmap(new PixelSize(16, rows), BitmapInterpolationMode.HighQuality);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                backdrop = null;
            }
        }

        return Put(key, new CoverArt(CoverPicture.Title, bitmap, backdrop, 1));
    }

    /// <summary>True for a PNG capture that shows nothing (black, white or one flat colour). Not a PNG Tallgrass reads: not blank (Avalonia decides).</summary>
    internal static bool IsBlank(byte[] bytes)
    {
        try
        {
            return PngWidth(bytes) is not null && PngReader.Decode(bytes) is { } image && !CoverMoments.IsUsable(image);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static string Stamp(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}" : info.FullName + "|none";
    }

    /// <summary>Decodes a PNG (or any picture Avalonia reads) no wider than <see cref="DecodeWidth"/>.</summary>
    internal static Bitmap? Decode(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            return null;
        }

        Interlocked.Increment(ref _decodes);
        if (Dispatcher.UIThread.CheckAccess())
        {
            Interlocked.Increment(ref _uiThreadDecodes);
        }

        try
        {
            using var stream = new MemoryStream(bytes);
            var wide = PngWidth(bytes) is { } width ? width > DecodeWidth : bytes.Length > 512 * 1024;
            return wide ? Bitmap.DecodeToWidth(stream, DecodeWidth, BitmapInterpolationMode.HighQuality) : new Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The width in a PNG's IHDR chunk, or null when the bytes are not a PNG.</summary>
    internal static int? PngWidth(byte[] bytes) =>
        bytes.Length >= 24 && bytes[0] == 0x89 && bytes[1] == (byte)'P' && bytes[2] == (byte)'N' && bytes[3] == (byte)'G'
            ? (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19]
            : null;

    private static CoverArt? Get(string key)
    {
        lock (Gate)
        {
            if (!Map.TryGetValue(key, out var node))
            {
                return null;
            }

            Order.Remove(node);
            Order.AddFirst(node);
            return node.Value.Art;
        }
    }

    private static CoverArt Put(string key, CoverArt art)
    {
        lock (Gate)
        {
            if (Map.TryGetValue(key, out var old))
            {
                Order.Remove(old);
            }

            Map[key] = Order.AddFirst((key, art));
            while (Map.Count > Capacity && Order.Last is { } last)
            {
                // Evicted pictures are only dropped, not disposed: a card may still be drawing one; the GC frees it after.
                Order.RemoveLast();
                Map.Remove(last.Value.Key);
            }

            return art;
        }
    }
}
