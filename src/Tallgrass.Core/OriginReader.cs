using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One labelled line on the Where it came from card ("Met at", "Met at level", "Ball", "Egg from", "Hatched at", "Date").</summary>
public sealed record OriginRow(string Label, string Value);

/// <summary>Task V150-3: where one held Pokemon came from. <see cref="Game"/> names its origin game; <see cref="Rows"/> hold place, level,
/// ball and date as recorded; <see cref="Route"/> names each step that brought it to this format (Pal Park, Poké Transfer, Poké Transporter,
/// Pokémon Bank, Virtual Console) plus Pokéwalker and Event marks. <see cref="ListGeneration"/> is the generation whose place list named
/// the places (0 when nothing is recorded); <see cref="Note"/> is a short line for what the rows cannot show.</summary>
public sealed record OriginCard(int Species, string PokemonName, int Generation, string Game, IReadOnlyList<OriginRow> Rows,
    IReadOnlyList<string> Route, string Note, int ListGeneration);

/// <summary>Task V150-3: the Where it came from card for a Vault Pokemon, read through PKHeX.Core 26.8.26: <c>PKM.MetLocation</c>,
/// <c>EggLocation</c>, <c>MetLevel</c>, <c>Ball</c>, <c>Version</c>, <c>Generation</c>, <c>FatefulEncounter</c>, <c>MetDate</c> and
/// <c>PK2.CaughtData</c>; places named by <c>GameInfo.GetLocationName</c> from the list the place number belongs to (plans/V150-3.md).
/// Offline; never writes.</summary>
public static class OriginReader
{
    public const string PalPark = "Pal Park";
    public const string PokeTransfer = "Poké Transfer";
    public const string Transporter = "Poké Transporter";
    public const string Bank = "Pokémon Bank";
    public const string VirtualConsole = "Virtual Console";
    public const string Pokewalker = "Pokéwalker";
    public const string Event = "Event";
    public const string EventOrGift = "Event or gift";

    /// <summary>The card for a held Pokemon, or null for a format outside Gen 1-7 or an empty slot.</summary>
    public static OriginCard? For(PKM pk)
    {
        var format = GenerationOf(pk.Context);
        var species = pk.Species;
        if (format == 0 || species == 0 || species > PokemonReference.MaxSpecies(format))
        {
            return null;
        }

        var strings = GameInfo.GetStrings("en");
        var name = strings.specieslist[species];
        if (format == 1)
        {
            return new OriginCard(species, name, 1, "Red, Blue or Yellow", [], [], "Red, Blue and Yellow do not record where, when or in which ball a Pokémon was caught.", 0);
        }

        if (pk is PK2 pk2)
        {
            if (pk2.CaughtData == 0)
            {
                return new OriginCard(species, name, 2, "Gold, Silver or Crystal", [], [],
                    "Only Crystal records where and at what level a Pokémon was caught; Gold and Silver do not, and no Game Boy game records the ball.", 0);
            }

            return new OriginCard(species, name, 2, "Crystal",
                [new OriginRow("Met at", Place(false, pk2.MetLocation, 2, GameVersion.C)), new OriginRow("Met at level", Level(pk2.MetLevel))], [],
                "Game Boy games record no ball.", 2);
        }

        var origin = pk.Generation;
        var version = pk.Version;
        var list = ListOf(origin, format);
        var rows = new List<OriginRow>();
        var hatchedGen3 = origin == 3 && format == 3 && pk.MetLevel == 0;
        var eggFrom = origin >= 4 && list == origin && pk.EggLocation != 0;
        if (eggFrom)
        {
            rows.Add(new OriginRow("Egg from", Place(true, pk.EggLocation, list, version)));
        }

        if (hatchedGen3 || eggFrom)
        {
            rows.Add(new OriginRow("Hatched at", Place(false, pk.MetLocation, list, version)));
        }
        else
        {
            rows.Add(new OriginRow("Met at", Place(false, pk.MetLocation, list, version)));
            rows.Add(new OriginRow("Met at level", Level(pk.MetLevel)));
        }

        var ball = pk.Ball;
        rows.Add(new OriginRow("Ball", ball > 0 && ball < strings.balllist.Length ? strings.balllist[ball] : "Not recorded"));
        if (format >= 4 && pk.MetDate is { } date)
        {
            rows.Add(new OriginRow("Date", date.ToString("d MMM yyyy", CultureInfo.InvariantCulture)));
        }

        var route = new List<string>();
        if (origin is 1 or 2)
        {
            route.AddRange([VirtualConsole, Transporter, Bank]);
        }

        if (origin == 3 && format >= 4)
        {
            route.Add(PalPark);
        }

        if (origin is 3 or 4 && format >= 5)
        {
            route.Add(PokeTransfer);
        }

        if (origin is >= 3 and <= 5 && format >= 6)
        {
            route.AddRange([Transporter, Bank]);
        }

        if (origin == 6 && format == 7)
        {
            route.Add(Bank);
        }

        if (origin == 4 && format == 4 && pk.MetLocation == Locations.PokeWalker4 && version is GameVersion.HG or GameVersion.SS)
        {
            route.Add(Pokewalker);
        }

        if (pk.FatefulEncounter)
        {
            // In Gen 3-5 the flag also marks some in-game gifts and static legendaries, so do not claim an event.
            route.Add(format <= 5 ? EventOrGift : Event);
        }

        var note = origin == 0
            ? "Its origin game is not recorded."
            : route.Any(step => step is PalPark or PokeTransfer or VirtualConsole)
                ? "A move up from an older game records the place and level of the move, not of the catch."
                : "";
        return new OriginCard(species, name, format, GameName(version, origin), rows, route, note, list);
    }

    /// <summary>The card for a Vault entry, or null when its file cannot be read or is outside Gen 1-7.</summary>
    public static OriginCard? ForVault(string libraryRoot, VaultEntry entry)
    {
        try
        {
            var data = File.ReadAllBytes(new VaultStore(libraryRoot).PathFor(entry));
            var pk = EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None));
            return pk is null ? null : For(pk);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The generation whose place list a met location belongs to: a move rewrites the place into the new game's list (Pal Park in
    /// Gen 4's, Poké Transfer in Gen 5's, the Virtual Console regions in Gen 7's); Gen 5 and later places are kept on later moves.</summary>
    internal static int ListOf(int origin, int format) => origin switch
    {
        1 or 2 => format == 7 ? 7 : 2,
        3 or 4 => Math.Min(format, 5),
        0 => format,
        _ => origin,
    };

    /// <summary>The place's name from PKHeX's list, or "Place n" when the list has no name for it.</summary>
    private static string Place(bool egg, int location, int list, GameVersion version)
    {
        string name;
        try
        {
            name = GameInfo.GetLocationName(egg, (ushort)location, (byte)list, (byte)list, version) ?? "";
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException)
        {
            name = "";
        }

        return name.Length == 0 || name == "(None)" || name.Trim('—').Length == 0 ? $"Place {location}" : name;
    }

    private static string Level(int level) => level == 0 ? "Not recorded" : $"Level {level}";

    /// <summary>The origin game's name; Game Boy versions are spelled out (PKHeX's list says "Blue [INT]/Green [JP]").</summary>
    private static string GameName(GameVersion version, int origin)
    {
        var name = version switch
        {
            GameVersion.RD => "Red",
            GameVersion.GN => "Blue (Green in Japan)",
            GameVersion.BU => "Blue (Japan)",
            GameVersion.YW => "Yellow",
            GameVersion.GD => "Gold",
            GameVersion.SI => "Silver",
            GameVersion.C => "Crystal",
            _ => (int)version > 0 && (int)version < GameInfo.GetStrings("en").gamelist.Length ? GameInfo.GetStrings("en").gamelist[(int)version] : "",
        };
        if (name.Length == 0 || origin == 0)
        {
            return "an unknown game";
        }

        return origin <= 2 ? $"{name} (Virtual Console)" : name;
    }

    private static int GenerationOf(EntityContext context) => context switch
    {
        EntityContext.Gen1 => 1,
        EntityContext.Gen2 => 2,
        EntityContext.Gen3 => 3,
        EntityContext.Gen4 => 4,
        EntityContext.Gen5 => 5,
        EntityContext.Gen6 => 6,
        EntityContext.Gen7 => 7,
        _ => 0,
    };
}
