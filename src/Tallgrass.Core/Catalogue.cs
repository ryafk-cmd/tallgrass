namespace Tallgrass.Core;

/// <summary>A mainline Gen 1-5 Pokémon release, as identification needs it: display title, region,
/// generation, and the header values a dump of it carries.</summary>
public sealed record CatalogueEntry(string Title, string Region, int Generation, GameSystem System, string[] GameCodes, string[] HeaderTitles);

/// <summary>Bundled catalogue of mainline Gen 1-5 releases, used to turn a raw <see cref="RomInfo"/>
/// header read into a known game. Not a No-Intro DAT (licence check still open in the brief): just enough
/// to label the games Tallgrass ships against, keyed on the same fields RomInfo.Identify already extracts
/// (GameCode for GBA/NDS, Title for GB/GBC, where the header carries one).</summary>
public static class Catalogue
{
    /// <summary>USA/Europe releases only (the brief's target market); Region marks which. GB/GBC header
    /// titles are unverified against a real cartridge dump (none in this cloud session, per CLOUD.md) —
    /// confirm against the real Red/Gold test-games headers on the next Windows run and correct here if off.
    /// Gen 4/5 (Nintendo DS) game codes are unverified against any real dump too — no DS test-games yet
    /// (see STATE.md Windows check W12) — but are well-established public retail data, the same class of
    /// fact GBA's Gen 3 codes are (not flagged as a Windows-check item there either).</summary>
    public static readonly IReadOnlyList<CatalogueEntry> Entries =
    [
        // Gen 1 - Game Boy (monochrome-only cart: CGB flag unset, 16-byte title field, no truncation).
        new("Pokémon Red Version", "USA/Europe", 1, GameSystem.GameBoy, [], ["POKEMON RED"]),
        new("Pokémon Blue Version", "USA/Europe", 1, GameSystem.GameBoy, [], ["POKEMON BLUE"]),
        new("Pokémon Yellow Version", "USA/Europe", 1, GameSystem.GameBoy, [], ["POKEMON YELLOW"]),

        // Gen 2 - Game Boy Color (CGB flag set: 11-byte title field forces the underscore abbreviations).
        new("Pokémon Gold Version", "USA/Europe", 2, GameSystem.GameBoyColor, [], ["POKEMON_GLD"]),
        new("Pokémon Silver Version", "USA/Europe", 2, GameSystem.GameBoyColor, [], ["POKEMON_SLV"]),
        new("Pokémon Crystal Version", "USA/Europe", 2, GameSystem.GameBoyColor, [], ["PM_CRYSTAL", "POKEMON_CRY"]),

        // Gen 3 - Game Boy Advance (4-char game code at header 0xAC; last letter is the destination: E=USA, P=Europe).
        new("Pokémon Ruby Version", "USA", 3, GameSystem.GameBoyAdvance, ["AXVE"], []),
        new("Pokémon Ruby Version", "Europe", 3, GameSystem.GameBoyAdvance, ["AXVP"], []),
        new("Pokémon Sapphire Version", "USA", 3, GameSystem.GameBoyAdvance, ["AXPE"], []),
        new("Pokémon Sapphire Version", "Europe", 3, GameSystem.GameBoyAdvance, ["AXPP"], []),
        new("Pokémon Emerald Version", "USA", 3, GameSystem.GameBoyAdvance, ["BPEE"], []),
        new("Pokémon Emerald Version", "Europe", 3, GameSystem.GameBoyAdvance, ["BPEP"], []),
        new("Pokémon FireRed Version", "USA", 3, GameSystem.GameBoyAdvance, ["BPRE"], []),
        new("Pokémon FireRed Version", "Europe", 3, GameSystem.GameBoyAdvance, ["BPRP"], []),
        new("Pokémon LeafGreen Version", "USA", 3, GameSystem.GameBoyAdvance, ["BPGE"], []),
        new("Pokémon LeafGreen Version", "Europe", 3, GameSystem.GameBoyAdvance, ["BPGP"], []),

        // Gen 4 - Nintendo DS (4-char game code at header 0x0C, same E=USA/P=Europe convention as GBA; the
        // Europe cart is multi-language, same as every Gen 1-3 Europe release above). Codes verified against
        // multiple independent retail-listing sources (box/cartridge product codes, e.g. "NTR-ADAP-EUR"),
        // cross-checked against gametdb.com's own per-code page titles where reachable via search (the site
        // itself is proxy-blocked, same restriction hit researching NDS header offsets — see findings-inbox).
        new("Pokémon Diamond Version", "USA", 4, GameSystem.NintendoDS, ["ADAE"], []),
        new("Pokémon Diamond Version", "Europe", 4, GameSystem.NintendoDS, ["ADAP"], []),
        new("Pokémon Pearl Version", "USA", 4, GameSystem.NintendoDS, ["APAE"], []),
        new("Pokémon Pearl Version", "Europe", 4, GameSystem.NintendoDS, ["APAP"], []),
        new("Pokémon Platinum Version", "USA", 4, GameSystem.NintendoDS, ["CPUE"], []),
        new("Pokémon Platinum Version", "Europe", 4, GameSystem.NintendoDS, ["CPUP"], []),
        new("Pokémon HeartGold Version", "USA", 4, GameSystem.NintendoDS, ["IPKE"], []),
        new("Pokémon HeartGold Version", "Europe", 4, GameSystem.NintendoDS, ["IPKP"], []),
        new("Pokémon SoulSilver Version", "USA", 4, GameSystem.NintendoDS, ["IPGE"], []),
        new("Pokémon SoulSilver Version", "Europe", 4, GameSystem.NintendoDS, ["IPGP"], []),

        // Gen 5 - Nintendo DS. Unlike every catalogue entry above, Black/White/Black 2/White 2 abandoned the
        // single multi-language Europe cart: each Europe language got its own single-language cart and its
        // own game code (English "O", German "D", French "F", Spanish "S", ...; confirmed live via gametdb.com
        // page titles, e.g. "IRAO - Pokémon White Version" vs. "IRAD - Pokémon Weisse Edition" vs. "IRAF -
        // Pokémon Version Blanche"). The English-language Europe cart shares its game code with the USA cart
        // (one retail listing gives the EU White box's own product code as "TWL-IRAO-EUR" — same "IRAO" as the
        // USA release), so one code per game covers this catalogue's USA/Europe (English) target market, same
        // as GB/GBC's English-only header titles above; German/French/Spanish/Italian carts are out of scope.
        new("Pokémon Black Version", "USA/Europe", 5, GameSystem.NintendoDS, ["IRBO"], []),
        new("Pokémon White Version", "USA/Europe", 5, GameSystem.NintendoDS, ["IRAO"], []),
        new("Pokémon Black Version 2", "USA/Europe", 5, GameSystem.NintendoDS, ["IREO"], []),
        new("Pokémon White Version 2", "USA/Europe", 5, GameSystem.NintendoDS, ["IRDO"], []),

        // Gen 6-7 - Nintendo 3DS (task V13-5a). The 4-letter code ends the NCCH product code (CTR-P-<code>), read from the
        // real test dumps (X EKJA, Y EK2A, Omega Ruby ECRA, Alpha Sapphire ECLA, Sun BNDA, Moon BNEA, Ultra Sun A2AA,
        // Ultra Moon A2BA); the last letter is the destination, A = USA and P = Europe (English carts share one code).
        new("Pokémon X", "USA", 6, GameSystem.Nintendo3DS, ["EKJA"], []),
        new("Pokémon X", "Europe", 6, GameSystem.Nintendo3DS, ["EKJP"], []),
        new("Pokémon Y", "USA", 6, GameSystem.Nintendo3DS, ["EK2A"], []),
        new("Pokémon Y", "Europe", 6, GameSystem.Nintendo3DS, ["EK2P"], []),
        new("Pokémon Omega Ruby", "USA", 6, GameSystem.Nintendo3DS, ["ECRA"], []),
        new("Pokémon Omega Ruby", "Europe", 6, GameSystem.Nintendo3DS, ["ECRP"], []),
        new("Pokémon Alpha Sapphire", "USA", 6, GameSystem.Nintendo3DS, ["ECLA"], []),
        new("Pokémon Alpha Sapphire", "Europe", 6, GameSystem.Nintendo3DS, ["ECLP"], []),
        new("Pokémon Sun", "USA", 7, GameSystem.Nintendo3DS, ["BNDA"], []),
        new("Pokémon Sun", "Europe", 7, GameSystem.Nintendo3DS, ["BNDP"], []),
        new("Pokémon Moon", "USA", 7, GameSystem.Nintendo3DS, ["BNEA"], []),
        new("Pokémon Moon", "Europe", 7, GameSystem.Nintendo3DS, ["BNEP"], []),
        new("Pokémon Ultra Sun", "USA", 7, GameSystem.Nintendo3DS, ["A2AA"], []),
        new("Pokémon Ultra Sun", "Europe", 7, GameSystem.Nintendo3DS, ["A2AP"], []),
        new("Pokémon Ultra Moon", "USA", 7, GameSystem.Nintendo3DS, ["A2BA"], []),
        new("Pokémon Ultra Moon", "Europe", 7, GameSystem.Nintendo3DS, ["A2BP"], []),
    ];

    /// <summary>Matches an identified ROM against the catalogue: GameCode for GBA (exact), Title for
    /// GB/GBC (case-insensitive, trimmed - matches how RomInfo.Identify already reads the header). Null if
    /// the header doesn't match a catalogued Gen 1-3 release (a different game, a hack, or a bad dump).</summary>
    public static CatalogueEntry? Match(RomInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        foreach (var entry in Entries)
        {
            if (entry.System != info.System)
            {
                continue;
            }

            if (entry.GameCodes.Length > 0 && entry.GameCodes.Contains(info.GameCode, StringComparer.OrdinalIgnoreCase))
            {
                return entry;
            }

            if (entry.HeaderTitles.Length > 0 && info.Title.Length > 0
                && entry.HeaderTitles.Any(t => string.Equals(t, info.Title, StringComparison.OrdinalIgnoreCase)))
            {
                return entry;
            }
        }

        return null;
    }
}
