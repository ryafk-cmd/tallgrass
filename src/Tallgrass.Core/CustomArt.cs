using System.Globalization;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Task V200-10: the player's own art (never downloaded). Which files count as art, whether one is cover or hero art, and which
/// game a file belongs to by its name, for a folder the player picks or files dropped on the window. Stored beside the title capture:
/// <see cref="CustomCover.PathFor"/> for a cover, <see cref="HeroPathFor"/> for a hero.</summary>
public static class CustomArt
{
    /// <summary>Art files bigger than this are refused before they are read.</summary>
    public const long MaxFileBytes = 32L * 1024 * 1024;

    /// <summary>A picture must be at least this many pixels on its short side (smaller is an icon, not art) ...</summary>
    public const int MinSide = 64;

    /// <summary>... and at most this many on its long side.</summary>
    public const int MaxSide = 16384;

    /// <summary>Stored covers are shrunk to this long side; heroes to <see cref="MaxHeroSide"/>.</summary>
    public const int MaxCoverSide = 1280;

    public const int MaxHeroSide = 1920;

    /// <summary>A picture wider than this (width over height) is hero art even without a hero word in its name.</summary>
    public const double HeroAspect = 1.6;

    private static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".webp"];
    private static readonly string[] HeroWords = ["hero", "banner", "background", "bg", "wide"];
    private static readonly string[] CoverWords = ["cover", "grid", "boxart", "box", "poster", "art"];
    private static readonly string[] NoiseWords = ["pokemon", "version"];

    public static string HeroPathFor(string libraryRoot, LibraryEntry entry)
    {
        ArgumentException.ThrowIfNullOrEmpty(libraryRoot);
        ArgumentNullException.ThrowIfNull(entry);
        return Path.Combine(libraryRoot, "Covers", entry.Sha256 + ".hero.png");
    }

    public static bool HasHero(string libraryRoot, LibraryEntry entry) => File.Exists(HeroPathFor(libraryRoot, entry));

    /// <summary>True for a file name Tallgrass reads as art: png, jpg, jpeg or webp.</summary>
    public static bool IsArtFile(string path) =>
        Extensions.Contains(Path.GetExtension(path ?? "").ToLowerInvariant());

    /// <summary>Why a picture of this size cannot be art, or null when it can.</summary>
    public static string? SizeProblem(long bytes, int width, int height)
    {
        if (bytes > MaxFileBytes)
        {
            return "is larger than 32 MB";
        }

        if (Math.Min(width, height) < MinSide)
        {
            return $"is smaller than {MinSide} pixels";
        }

        return Math.Max(width, height) > MaxSide ? $"is larger than {MaxSide} pixels" : null;
    }

    /// <summary>Hero art when the name ends in a hero word or the picture is wider than <see cref="HeroAspect"/>; else cover art.</summary>
    public static ArtKind KindFor(string fileName, int width, int height)
    {
        var words = Words(Path.GetFileNameWithoutExtension(fileName ?? ""));
        if (words.Count > 0 && HeroWords.Contains(words[^1]))
        {
            return ArtKind.Hero;
        }

        if (words.Count > 0 && CoverWords.Contains(words[^1]))
        {
            return ArtKind.Cover;
        }

        return height > 0 && (double)width / height > HeroAspect ? ArtKind.Hero : ArtKind.Cover;
    }

    /// <summary>The name key a file or a game is matched on: accents folded, lower case, bracketed parts, "pokemon", "version" and a
    /// trailing hero or cover word dropped, letters and digits only ("Pokémon - FireRed Version (USA)_hero.png" -> "firered").</summary>
    public static string Key(string name)
    {
        var words = Words(Path.GetFileNameWithoutExtension(name ?? ""));
        if (words.Count > 1 && (HeroWords.Contains(words[^1]) || CoverWords.Contains(words[^1])))
        {
            words.RemoveAt(words.Count - 1);
        }

        return string.Concat(words.Where(w => !NoiseWords.Contains(w)));
    }

    /// <summary>Pairs each art file with the games whose title, source file name or library file name has the same <see cref="Key"/>,
    /// or whose SHA-256 is the file name. Files that match no game are returned in <see cref="ArtMatches.Unmatched"/>.</summary>
    public static ArtMatches Match(IEnumerable<string> files, IReadOnlyList<LibraryEntry> library)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(library);
        var byKey = new Dictionary<string, List<LibraryEntry>>(StringComparer.Ordinal);
        foreach (var entry in library)
        {
            foreach (var name in new[] { entry.Title, entry.SourceFileName, entry.LibraryFileName })
            {
                var key = Key(Path.GetFileName(name ?? ""));
                if (key.Length == 0)
                {
                    continue;
                }

                if (!byKey.TryGetValue(key, out var list))
                {
                    byKey[key] = list = [];
                }

                if (!list.Contains(entry))
                {
                    list.Add(entry);
                }
            }
        }

        var matched = new List<(string File, LibraryEntry Entry)>();
        var unmatched = new List<string>();
        foreach (var file in files.Where(IsArtFile))
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            var bySha = library.Where(e => string.Equals(e.Sha256, stem, StringComparison.OrdinalIgnoreCase)).ToList();
            var games = bySha.Count > 0 ? bySha : byKey.GetValueOrDefault(Key(Path.GetFileName(file))) ?? [];
            if (games.Count == 0)
            {
                unmatched.Add(file);
            }

            matched.AddRange(games.Select(g => (file, g)));
        }

        return new ArtMatches(matched, unmatched);
    }

    private static List<string> Words(string name)
    {
        var folded = new StringBuilder();
        var depth = 0;
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (c is '(' or '[')
            {
                depth++;
                folded.Append(' ');
                continue;
            }

            if (c is ')' or ']')
            {
                depth = Math.Max(0, depth - 1);
                folded.Append(' ');
                continue;
            }

            if (depth > 0 || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            folded.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return [.. folded.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }
}

public enum ArtKind
{
    Cover,
    Hero,
}

/// <summary>The result of <see cref="CustomArt.Match"/>: each (file, game) pair and the files no game matched.</summary>
public sealed record ArtMatches(IReadOnlyList<(string File, LibraryEntry Entry)> Matched, IReadOnlyList<string> Unmatched);
