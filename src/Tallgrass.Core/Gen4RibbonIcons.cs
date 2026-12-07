namespace Tallgrass.Core;

/// <summary>V146-2b: the ribbon pictures of Pokemon Platinum read from the player's own ROM. They are 32x32 4 bpp NCGR files (entries
/// 72 to 119) of <c>graphic/pl_pst_gra.narc</c>, with one NCLR (entry 136) whose 16-colour rows tint the shared pictures (the contest
/// ranks of the five categories, Marine, Land and Sky). The picture and palette row of each ribbon come from pret/pokeplatinum's
/// ribbon table. Diamond, Pearl and HeartGold keep their pictures elsewhere and are not read yet: <see cref="Load"/> returns null
/// for them, and the card keeps its drawn glyph.</summary>
public sealed class Gen4RibbonIcons
{
    public const int Size = 32;

    private const string Archive = "graphic/pl_pst_gra.narc";
    private const int Files = 137, FirstIcon = 72, LastIcon = 119, PaletteFile = 136, IconBytes = 560;

    /// <summary>Contest categories in palette-row order.</summary>
    private static readonly string[] Contests = ["Cool", "Beauty", "Cute", "Smart", "Tough"];

    /// <summary>PKHeX ribbon id (flags) to (NARC entry, palette row).</summary>
    private static readonly Dictionary<string, (int Entry, int Row)> Flags = BuildFlags();

    private readonly byte[] _narc;
    private readonly byte[] _palette;

    private Gen4RibbonIcons(byte[] narc, byte[] palette)
    {
        _narc = narc;
        _palette = palette;
    }

    /// <summary>Every ribbon id that has a picture (a Hoenn contest id is the rank counter: its picture follows the rank).</summary>
    public static IEnumerable<string> Names => [.. Flags.Keys, .. Contests.Select(c => "RibbonCountG3" + c)];

    private static readonly List<string> Order = [.. Names.Order(StringComparer.Ordinal)];

    /// <summary>A ribbon and rank as one positive number (the picture machinery is keyed by an int), or 0 for a ribbon with no picture.</summary>
    public static int Key(string ribbon, int value = 1)
    {
        var at = Order.IndexOf(ribbon);
        return at < 0 ? 0 : (at + 1) * 8 + Math.Clamp(value, 0, 7);
    }

    /// <summary>The inverse of <see cref="Key"/>.</summary>
    public static (string Ribbon, int Value)? FromKey(int key) =>
        key >= 8 && key / 8 - 1 < Order.Count ? (Order[key / 8 - 1], key % 8) : null;

    /// <summary>The reader for a Platinum ROM, or null for any other game (or a ROM whose archive is not the expected shape).</summary>
    public static Gen4RibbonIcons? Load(byte[] rom)
    {
        if (rom.Length < 0x1000 || NdsItemIcons.FileByPath(rom, Archive) is not { } narc || NdsItemIcons.NarcCount(narc) != Files ||
            NdsItemIcons.NarcFile(narc, PaletteFile) is not { } nclr || NdsItemIcons.Block(nclr, "TTLP") is null)
        {
            return null;
        }

        for (var i = FirstIcon; i <= LastIcon; i++)
        {
            if (NdsItemIcons.NarcFile(narc, i) is not { Length: IconBytes } ncgr || NdsItemIcons.Block(ncgr, "RAHC") is null)
            {
                return null;
            }
        }

        return new Gen4RibbonIcons(narc, nclr);
    }

    /// <summary>The 32x32 RGBA picture of a ribbon, or null when Platinum has none for it. <paramref name="value"/> is the contest
    /// rank (1 to 4) of a Hoenn contest counter ("RibbonCountG3Cool"); other ribbons ignore it.</summary>
    public byte[]? Icon(string ribbon, int value = 1)
    {
        (int Entry, int Row) at;
        if (ribbon.StartsWith("RibbonCountG3", StringComparison.Ordinal) && Array.IndexOf(Contests, ribbon[13..]) is var c and >= 0)
        {
            if (value is < 1 or > 4)
            {
                return null;
            }

            at = (FirstIcon + value, c);
        }
        else if (!Flags.TryGetValue(ribbon, out at))
        {
            return null;
        }

        if (NdsItemIcons.NarcFile(_narc, at.Entry) is not { } ncgr || NdsItemIcons.Block(ncgr, "RAHC") is not { } chr ||
            NdsItemIcons.Block(_palette, "TTLP") is not { } ttlp)
        {
            return null;
        }

        var pixelAt = chr + 8 + (int)NdsItemIcons.U32(ncgr, chr + 28);
        var colourAt = ttlp + 8 + (int)NdsItemIcons.U32(_palette, ttlp + 20) + at.Row * 32;
        return pixelAt + Size * Size / 2 <= ncgr.Length && colourAt + 32 <= _palette.Length
            ? Gen3Sprites.ToRgba(ncgr, pixelAt, _palette, colourAt, Size, Size)
            : null;
    }

    private static Dictionary<string, (int, int)> BuildFlags()
    {
        var map = new Dictionary<string, (int, int)>
        {
            ["RibbonChampionG3"] = (72, 0), ["RibbonWinning"] = (78, 0), ["RibbonVictory"] = (77, 0), ["RibbonArtist"] = (79, 1),
            ["RibbonEffort"] = (80, 2), ["RibbonChampionBattle"] = (81, 1), ["RibbonChampionRegional"] = (81, 3),
            ["RibbonChampionNational"] = (81, 4), ["RibbonCountry"] = (82, 3), ["RibbonNational"] = (82, 4), ["RibbonEarth"] = (83, 0),
            ["RibbonWorld"] = (83, 1), ["RibbonChampionSinnoh"] = (88, 0),
            ["RibbonAbility"] = (93, 0), ["RibbonAbilityGreat"] = (94, 0), ["RibbonAbilityDouble"] = (95, 0), ["RibbonAbilityMulti"] = (96, 0),
            ["RibbonAbilityPair"] = (97, 0), ["RibbonAbilityWorld"] = (98, 0), ["RibbonAlert"] = (99, 2), ["RibbonShock"] = (100, 0),
            ["RibbonDowncast"] = (101, 1), ["RibbonCareless"] = (102, 2), ["RibbonRelax"] = (103, 3), ["RibbonSnooze"] = (104, 0),
            ["RibbonSmile"] = (105, 2), ["RibbonGorgeous"] = (106, 1), ["RibbonRoyal"] = (107, 3), ["RibbonGorgeousRoyal"] = (108, 0),
            ["RibbonFootprint"] = (109, 0), ["RibbonRecord"] = (110, 1), ["RibbonLegend"] = (112, 0),
            ["RibbonClassic"] = (118, 1), ["RibbonPremier"] = (119, 0),
        };
        string[] g3Ranks = ["", "Super", "Hyper", "Master"];
        string[] ranks = ["", "Great", "Ultra", "Master"];
        for (var c = 0; c < Contests.Length; c++)
        {
            for (var r = 0; r < ranks.Length; r++)
            {
                map["RibbonG4" + Contests[c] + ranks[r]] = (89 + r, c);
                map["RibbonG3" + Contests[c] + g3Ranks[r]] = (73 + r, c);
            }
        }

        return map;
    }
}
