namespace Tallgrass.Core;

/// <summary>One official ROM dump Tallgrass recognises by the exact SHA-256 of its file contents, not just its
/// header - task V1-15. A header title or game code alone can't tell a real cartridge dump apart from a ROM
/// hack built on the same base (most keep the base's header unchanged), so only a whole-file hash match is
/// trusted for the "this is really the official game" title and metadata.</summary>
public sealed record KnownDump(string Sha256, string Title, GameSystem System, string Region, int Generation);

/// <summary>Hashes taken directly from the owner's own supplied copies in test-games/ (never a downloaded or
/// assumed value). Covers the Gen 1-3 USA/Europe releases v1 ships, plus the two header-identical Crystal
/// revisions and the Japanese Green that a header sniff alone can't tell apart (findings 2 and 3 of V1-15).</summary>
public static class KnownDumps
{
    public static readonly IReadOnlyList<KnownDump> All =
    [
        new("6576B4E0979E93D4A6FA02DB893C294B7AEAB3B841B1ACC8658BC10B3554F33C", "Pocket Monsters Green (Japan)", GameSystem.GameBoy, "Japan", 1),
        new("5CA7BA01642A3B27B0CC0B5349B52792795B62D3ED977E98A09390659AF96B7B", "Pokémon Red Version", GameSystem.GameBoy, "USA/Europe", 1),
        new("2A951313C2640E8C2CB21F25D1DB019AE6245D9C7121F754FA61AFD7BEE6452D", "Pokémon Blue Version", GameSystem.GameBoy, "USA/Europe", 1),
        new("8CBAA499397E4F1A679C992EA9382A2DD7942AB398B48C19829C2D9529DE47BF", "Pokémon Yellow Version", GameSystem.GameBoyColor, "USA/Europe", 1),
        new("FB0016D27B1E5374E1EC9FCAD60E6628D8646103B5313CA683417F52B97E7E4E", "Pokémon Gold Version", GameSystem.GameBoyColor, "USA/Europe", 2),
        new("72B190859A59623CBEF6C49D601F8DE52C1D2331B4F08A8D2ACC17274FC19A8C", "Pokémon Silver Version", GameSystem.GameBoyColor, "USA/Europe", 2),
        new("D6702E353DCBE2D2C69183046C878EF13A0DAE4006E8CDFF521CCA83DD1582FE", "Pokémon Crystal Version", GameSystem.GameBoyColor, "USA", 2),
        new("FDCC3C8C43813CF8731FC037D2A6D191BAC75439C34B24BA1C27526E6ACDC8A2", "Pokémon Crystal Version (Rev 1)", GameSystem.GameBoyColor, "USA/Europe", 2),
        new("53D591215DE2CAB847D14FBCF8C516F0128CFA8556F1236065E0535AA5936D4E", "Pokémon Ruby Version", GameSystem.GameBoyAdvance, "USA", 3),
        new("C36C1B899503E8823EE7EB607EEA583ADCEF7EA92FF804838B193C227F2C6657", "Pokémon Sapphire Version", GameSystem.GameBoyAdvance, "USA", 3),
        new("A9DEC84DFE7F62AB2220BAFAEF7479DA0929D066ECE16A6885F6226DB19085AF", "Pokémon Emerald Version", GameSystem.GameBoyAdvance, "USA/Europe", 3),
        new("3D0C79F1627022E18765766F6CB5EA067F6B5BF7DCA115552189AD65A5C3A8AC", "Pokémon FireRed Version", GameSystem.GameBoyAdvance, "USA", 3),
        new("78D310D557CEEBC593BD393ACC52D1B19A8F023FEC40BC200E6063880D8531FC", "Pokémon LeafGreen Version", GameSystem.GameBoyAdvance, "USA", 3),
    ];

    /// <summary>Null if the hash isn't a dump Tallgrass recognises - a hack, a bad dump, or a game not in this list.</summary>
    public static KnownDump? Match(string sha256) =>
        All.FirstOrDefault(d => string.Equals(d.Sha256, sha256, StringComparison.OrdinalIgnoreCase));
}
