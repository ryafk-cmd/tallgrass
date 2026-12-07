using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>What a hero shows: the player's wide hero art (full-bleed), the player's cover (whole), a capture (whole, crisp at a
/// whole-number scale) or nothing (the system art card with the DS/3DS icon).</summary>
internal enum HeroArtKind
{
    None,
    Hero,
    Cover,
    Capture,
}

/// <summary>A decoded hero picture: <paramref name="Picture"/> (a bitmap, or the top screen of a DS/3DS resume picture),
/// its size in pixels, the small blurred copy for the hero fill and the page background, and the DS/3DS icon when there is no picture.</summary>
internal sealed record HeroPicture(HeroArtKind Kind, IImage? Picture, PixelSize Pixels, Bitmap? Blur, Bitmap? Icon, string Key)
{
    /// <summary>A capture small enough to be pixel art (every GB/GBC/GBA/DS/3DS screen): drawn nearest-neighbour at a whole-number scale.</summary>
    public bool PixelArt => Kind == HeroArtKind.Capture && Pixels.Width is > 0 and <= HeroArt.PixelArtWidth;

    /// <summary>V200-19 LF3 E3 (look rule 5): the blurred copy as a clear-or-tinted layer for the dark page ground (Core
    /// <see cref="ArtColour.GroundTint"/>): the art's hue without its brightness. Null when there is no blur.</summary>
    public Bitmap? Ground { get; init; }
}

/// <summary>Task V200-11 (plans/V200-11.md): finds and decodes a game's hero picture off the UI thread and makes its blurred copy once:
/// the picture downscaled to <see cref="BlurWidth"/> pixels wide and box-blurred (Core <see cref="BoxBlur"/>), about radius 60 on a
/// 1000-px hero. Results are cached by file version (least recently used, <see cref="Capacity"/>), so a page rebuilt or a game focused
/// again costs no decode. <see cref="UiThreadDecodes"/> counts decodes on the UI thread (stays 0; closes the V200-4 leftover).</summary>
internal static class HeroArt
{
    public const int BlurWidth = 40;
    public const int BlurRadius = 2;
    public const int PixelArtWidth = 512;
    public const int DecodeWidth = 1920;
    public const int Capacity = 32;

    private static readonly object Gate = new();
    private static readonly LinkedList<(string Key, HeroPicture Art)> Order = new();
    private static readonly Dictionary<string, LinkedListNode<(string Key, HeroPicture Art)>> Map = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, HeroPicture> LastByGame = new(StringComparer.OrdinalIgnoreCase);
    private static int _decodes;
    private static int _uiThreadDecodes;
    private static int _blurs;
    private static int _pending;

    public static int Decodes => Volatile.Read(ref _decodes);

    public static int UiThreadDecodes => Volatile.Read(ref _uiThreadDecodes);

    /// <summary>Blurred copies made (one per picture version; the cache keeps them).</summary>
    public static int Blurs => Volatile.Read(ref _blurs);

    /// <summary>Loads started and not yet finished (the QA pictures and tests wait for 0).</summary>
    public static int Pending => Volatile.Read(ref _pending);

    /// <summary>The last picture found for this game, with no file access (null before the first load): a page shows it at once and
    /// swaps when <see cref="LoadAsync"/> finds a newer one.</summary>
    public static HeroPicture? Last(string libraryRoot, LibraryEntry entry)
    {
        lock (Gate)
        {
            return LastByGame.TryGetValue(GameKey(libraryRoot, entry), out var art) ? art : null;
        }
    }

    /// <summary>Finds and decodes the picture on a worker thread; the continuation runs on the caller's context (the UI thread).</summary>
    public static async Task<HeroPicture> LoadAsync(string libraryRoot, LibraryEntry entry)
    {
        Interlocked.Increment(ref _pending);
        try
        {
            return await Task.Run(() => Resolve(libraryRoot, entry));
        }
        finally
        {
            Interlocked.Decrement(ref _pending);
        }
    }

    /// <summary>The hero picture in order: the player's hero art, the player's cover, the living cover, the resume frame, the title
    /// capture (captures only when <see cref="CoverMoments.IsUsable"/>), else nothing with the DS/3DS icon. Reads files: off the UI thread.</summary>
    public static HeroPicture Resolve(string libraryRoot, LibraryEntry entry)
    {
        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        var stacked = entry.System is GameSystem.NintendoDS or GameSystem.Nintendo3DS;
        var candidates = new List<(string? Path, HeroArtKind Kind)>
        {
            (CustomArt.HeroPathFor(libraryRoot, entry), HeroArtKind.Hero),
            (CustomCover.PathFor(libraryRoot, entry), HeroArtKind.Cover),
            (LivingCover.Showing(libraryRoot, entry), HeroArtKind.Capture),
            (JourneyCard.ResumeFramePath(romPath, entry.System, ContinueCard.PrinterOn(libraryRoot)), HeroArtKind.Capture),
            (TitlePictureCache.PathFor(libraryRoot, entry), HeroArtKind.Capture),
        };

        HeroPicture? found = null;
        foreach (var (path, kind) in candidates)
        {
            if (path is not null && FromFile(path, kind, stacked && kind == HeroArtKind.Capture) is { } art)
            {
                found = art;
                break;
            }
        }

        found ??= NoPicture(entry, romPath);
        lock (Gate)
        {
            LastByGame[GameKey(libraryRoot, entry)] = found;
        }

        return found;
    }

    /// <summary>Drops every cached picture (tests).</summary>
    internal static void Clear()
    {
        lock (Gate)
        {
            Order.Clear();
            Map.Clear();
            LastByGame.Clear();
        }
    }

    private static string GameKey(string libraryRoot, LibraryEntry entry) => libraryRoot + "|" + entry.LibraryFileName;

    private static HeroPicture NoPicture(LibraryEntry entry, string romPath)
    {
        var bytes = JourneyCard.NativeIcon(entry, romPath);
        var key = "none|" + entry.LibraryFileName + "|" + (bytes?.Length ?? 0);
        if (Get(key) is { } hit)
        {
            return hit;
        }

        var icon = bytes is null ? null : Decode(bytes, DecodeWidth);
        return Put(key, new HeroPicture(HeroArtKind.None, null, default, null, icon, key));
    }

    private static HeroPicture? FromFile(string path, HeroArtKind kind, bool topScreenIfStacked)
    {
        string key;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return null;
            }

            key = $"{kind}|{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }

        if (Get(key) is { } hit)
        {
            return hit.Kind == HeroArtKind.None ? null : hit;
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

        // A black, white or flat capture is never shown (V200-10); remembered as "nothing" so it is checked once per file version.
        if (kind == HeroArtKind.Capture && CoverBitmaps.IsBlank(bytes))
        {
            Put(key, new HeroPicture(HeroArtKind.None, null, default, null, null, key));
            return null;
        }

        if (Decode(bytes, DecodeWidth) is not { } bitmap)
        {
            return null;
        }

        var pixels = bitmap.PixelSize;
        IImage picture = bitmap;
        var rows = pixels.Height;
        if (topScreenIfStacked && pixels.Height > 1.1 * pixels.Width)
        {
            rows = pixels.Height / 2;
            picture = new CroppedBitmap(bitmap, new PixelRect(0, 0, pixels.Width, rows));
            pixels = new PixelSize(pixels.Width, rows);
        }

        var blur = MakeBlur(bitmap, (double)rows / bitmap.PixelSize.Height, out var ground);
        return Put(key, new HeroPicture(kind, picture, pixels, blur, null, key) { Ground = ground });
    }

    /// <summary>V200-19 LF3 E4 (look rules 1 and 4): how far the blurred fill's colours are pushed from grey (<see cref="ArtColour.Saturate"/>),
    /// so the box blur's averaging leaves the art's own colours, not a grey-olive plate.</summary>
    public const double BlurSaturation = 1.5;

    /// <summary>V200-19 LF3 E3 (look rule 5): the most a fully coloured pixel of the blur tints the dark page ground.</summary>
    public const double GroundTintStrength = 0.5;

    /// <summary>The blurred copy: <see cref="BlurWidth"/> pixels wide, the top <paramref name="share"/> of the picture, box-blurred, its
    /// colours lifted by <see cref="BlurSaturation"/>; <paramref name="ground"/> is its tint layer for the page ground. Null when the
    /// picture cannot be read back (the hero then shows its plain ground).</summary>
    internal static Bitmap? MakeBlur(Bitmap bitmap, double share, out Bitmap? ground)
    {
        ground = null;
        try
        {
            var fullRows = Math.Max(1, (int)Math.Round((double)BlurWidth * bitmap.PixelSize.Height / bitmap.PixelSize.Width));
            using var small = bitmap.CreateScaledBitmap(new PixelSize(BlurWidth, fullRows), BitmapInterpolationMode.HighQuality);
            var rows = Math.Clamp((int)Math.Round(fullRows * share), 1, fullRows);
            var stride = BlurWidth * 4;
            var buffer = new byte[stride * rows];
            var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                small.CopyPixels(new PixelRect(0, 0, BlurWidth, rows), handle.AddrOfPinnedObject(), buffer.Length, stride);
            }
            finally
            {
                handle.Free();
            }

            BoxBlur.Apply(buffer, BlurWidth, rows, BlurRadius);
            ArtColour.Saturate(buffer, BlurSaturation);
            var blurred = ToBitmap(buffer, rows, small.Format ?? PixelFormat.Bgra8888, small.AlphaFormat ?? AlphaFormat.Premul);
            ground = ToBitmap(ArtColour.GroundTint(buffer, GroundTintStrength), rows, small.Format ?? PixelFormat.Bgra8888, AlphaFormat.Premul);
            Interlocked.Increment(ref _blurs);
            return blurred;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Skia throws a bare Exception for a bitmap it cannot scale or read back: no blur then.
            return null;
        }
    }

    private static WriteableBitmap ToBitmap(byte[] buffer, int rows, PixelFormat format, AlphaFormat alpha)
    {
        var stride = BlurWidth * 4;
        var bitmap = new WriteableBitmap(new PixelSize(BlurWidth, rows), new Vector(96, 96), format, alpha);
        using var frame = bitmap.Lock();
        for (var y = 0; y < rows; y++)
        {
            Marshal.Copy(buffer, y * stride, frame.Address + (y * frame.RowBytes), stride);
        }

        return bitmap;
    }

    private static Bitmap? Decode(byte[] bytes, int maxWidth)
    {
        Interlocked.Increment(ref _decodes);
        if (Dispatcher.UIThread.CheckAccess())
        {
            Interlocked.Increment(ref _uiThreadDecodes);
        }

        try
        {
            using var stream = new MemoryStream(bytes);
            var wide = CoverBitmaps.PngWidth(bytes) is { } width ? width > maxWidth : bytes.Length > 1024 * 1024;
            return wide ? Bitmap.DecodeToWidth(stream, maxWidth, BitmapInterpolationMode.HighQuality) : new Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static HeroPicture? Get(string key)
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

    private static HeroPicture Put(string key, HeroPicture art)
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
                // Evicted pictures are dropped, not disposed: a hero may still be drawing one; the GC frees it after.
                Order.RemoveLast();
                Map.Remove(last.Value.Key);
            }

            return art;
        }
    }
}
