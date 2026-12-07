using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-10: stores the player's own picture (png, jpg, jpeg or webp, never downloaded) as a game's cover or hero art:
/// size-checked (<see cref="CustomArt.SizeProblem"/>), shrunk to <see cref="CustomArt.MaxCoverSide"/> or <see cref="CustomArt.MaxHeroSide"/>,
/// re-encoded as PNG and written atomically by <see cref="CustomCover"/>. <see cref="ImportMatched"/> does a whole folder or a drop of
/// files matched to games by name (<see cref="CustomArt.Match"/>).</summary>
internal static class CoverImport
{
    /// <summary>Stores one picture for one game. <paramref name="kind"/> null: hero or cover from the file's name and shape.
    /// Returns null when stored, else the plain reason it was not.</summary>
    public static string? ImportFile(string libraryRoot, LibraryEntry entry, string path, ArtKind? kind = null) =>
        ImportFile(libraryRoot, entry, path, kind, out _);

    public static string? ImportFile(string libraryRoot, LibraryEntry entry, string path, ArtKind? kind, out ArtKind stored)
    {
        stored = kind ?? ArtKind.Cover;
        if (!CustomArt.IsArtFile(path))
        {
            return "is not a PNG, JPG or WebP picture";
        }

        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return "could not be found";
            }

            if (info.Length > CustomArt.MaxFileBytes)
            {
                return CustomArt.SizeProblem(info.Length, CustomArt.MinSide, CustomArt.MinSide);
            }

            // V200-19 G4: the pixel size comes from the file's header before anything is decoded, so a small file that claims 30,000
            // pixels is refused without allocating its picture.
            using (var codec = SKCodec.Create(path))
            {
                if (codec is null)
                {
                    return "could not be read as a picture";
                }

                if (CustomArt.SizeProblem(info.Length, codec.Info.Width, codec.Info.Height) is { } early)
                {
                    return early;
                }
            }

            using var bitmap = new Bitmap(path);
            var (w, h) = (bitmap.PixelSize.Width, bitmap.PixelSize.Height);
            if (CustomArt.SizeProblem(info.Length, w, h) is { } problem)
            {
                return problem;
            }

            stored = kind ?? CustomArt.KindFor(path, w, h);
            var max = stored == ArtKind.Hero ? CustomArt.MaxHeroSide : CustomArt.MaxCoverSide;
            using var png = new MemoryStream();
            var longSide = Math.Max(w, h);
            if (longSide > max)
            {
                var scale = (double)max / longSide;
                using var small = bitmap.CreateScaledBitmap(new PixelSize(Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale))), BitmapInterpolationMode.HighQuality);
                small.Save(png, new PngBitmapEncoderOptions());
            }
            else
            {
                bitmap.Save(png, new PngBitmapEncoderOptions());
            }

            var ok = stored == ArtKind.Hero
                ? CustomCover.SaveHeroPng(libraryRoot, entry, png.ToArray())
                : CustomCover.SavePng(libraryRoot, entry, png.ToArray());
            return ok ? null : "could not be read as a picture";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return "could not be read as a picture";
        }
        catch (OutOfMemoryException)
        {
            // V200-19 G4: a picture within the limits that still does not fit in memory skips this file, never the app.
            return "is too large to open";
        }
    }

    /// <summary>The art files at the top level of a folder (no subfolders: a picked folder is the player's art folder, not their drive).</summary>
    public static IReadOnlyList<string> ArtFilesIn(string folder)
    {
        try
        {
            return [.. Directory.EnumerateFiles(folder).Where(CustomArt.IsArtFile).Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>Matches files to games by name and stores each match; the result counts covers, heroes, files no game matched and files
    /// refused, and lists the games that changed.</summary>
    public static ArtImportResult ImportMatched(string libraryRoot, IReadOnlyList<LibraryEntry> library, IEnumerable<string> files)
    {
        var matches = CustomArt.Match(files, library);
        int covers = 0, heroes = 0, refused = 0;
        var changed = new List<LibraryEntry>();
        foreach (var (file, entry) in matches.Matched)
        {
            if (ImportFile(libraryRoot, entry, file, null, out var kind) is not null)
            {
                refused++;
                continue;
            }

            if (kind == ArtKind.Hero)
            {
                heroes++;
            }
            else
            {
                covers++;
            }

            if (!changed.Contains(entry))
            {
                changed.Add(entry);
            }
        }

        return new ArtImportResult(covers, heroes, matches.Unmatched.Count, refused, changed);
    }

    /// <summary>The one status line after a folder or drop import.</summary>
    public static string Summary(ArtImportResult r)
    {
        if (r.Covers + r.Heroes == 0)
        {
            return r.Unmatched + r.Refused == 0
                ? "No pictures found (PNG, JPG or WebP)."
                : "No picture matched a game: name each file after its game, such as \"Emerald.png\" or \"Emerald_hero.png\".";
        }

        var parts = new List<string>();
        if (r.Covers > 0)
        {
            parts.Add(r.Covers == 1 ? "1 cover" : $"{r.Covers} covers");
        }

        if (r.Heroes > 0)
        {
            parts.Add(r.Heroes == 1 ? "1 hero picture" : $"{r.Heroes} hero pictures");
        }

        var tail = r.Unmatched > 0 ? $" {r.Unmatched} file{(r.Unmatched == 1 ? "" : "s")} matched no game." : "";
        tail += r.Refused > 0 ? $" {r.Refused} could not be used." : "";
        return $"Saved {string.Join(" and ", parts)}.{tail}";
    }
}

internal sealed record ArtImportResult(int Covers, int Heroes, int Unmatched, int Refused, IReadOnlyList<LibraryEntry> Changed);
