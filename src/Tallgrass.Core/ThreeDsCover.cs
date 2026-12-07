using System.Collections.Concurrent;

namespace Tallgrass.Core;

/// <summary>Task V13-5a: the library tile's cover for a 3DS game, its own 48x48 SMDH icon upscaled with a border. Reading the
/// SMDH out of a zipped dump means decompressing ~6 MB, so the icon is read once per file (keyed on length + write time).</summary>
public static class ThreeDsCover
{
    private static readonly ConcurrentDictionary<string, byte[]?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>PNG bytes of the cover, or null when the file has no readable icon (a missing, unreadable or non-3DS file never throws).</summary>
    public static byte[]? TryComposePng(string path) =>
        IconRgb(path) is { } icon ? IconCoverCompositor.ComposeToPng(icon, SmdhInfo.LargeIconSize, SmdhInfo.LargeIconSize) : null;

    /// <summary>Task LF2-3: the SMDH large icon at its native 48x48, no upscale and no border, as PNG bytes; null like
    /// <see cref="TryComposePng"/>.</summary>
    public static byte[]? TryIconPng(string path) =>
        IconRgb(path) is { } icon ? PngWriter.Write(icon, SmdhInfo.LargeIconSize, SmdhInfo.LargeIconSize) : null;

    private static byte[]? IconRgb(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return null;
            }

            var key = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
            return Cache.GetOrAdd(key, _ => SmdhInfo.ReadLargeIconRgb(ThreeDsTitle.LocateSmdh(path)));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
