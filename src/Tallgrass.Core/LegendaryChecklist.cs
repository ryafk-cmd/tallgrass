using System.Text;
using System.Text.Json;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One line of the checklist: the species name (several joined with "or" when any one counts), what kind of
/// encounter it is (Legendary, Gift, Fossil, Static), the town, route or named area, and whether the save has it.</summary>
public sealed record LegendaryItem(string Name, string Kind, string Place, bool Done);

/// <summary>Task V139-3: the checklist for one save. <see cref="Items"/> are in the game's table order.</summary>
public sealed record LegendaryList(string Game, int Done, IReadOnlyList<LegendaryItem> Items)
{
    public int Total => Items.Count;
}

/// <summary>What the game page shows: the list, or (when null) one plain sentence saying why there is none.</summary>
public sealed record LegendaryResult(LegendaryList? List, string Message);

/// <summary>
/// Task V139-3: the one-time encounters of sixteen main-series games (legendaries, gifts, eggs, fossils, statics), from a small
/// hand-written table (Data/legendary-checklist.json, sources in plans/V139-3.md). An entry is ticked when the save's Pokedex has
/// the species as caught, or the party or a box holds it. Only species with no ordinary wild source in that game are listed, so the
/// tick means this encounter (a trade or transfer also ticks it: the save cannot tell). A game with no table, or a ROM hack, gets
/// nothing: show less rather than a wrong fact.
/// </summary>
public static class LegendaryChecklist
{
    private sealed record Entry(int[] Species, string Kind, string Place);

    private sealed record GameTable(string Id, string Name, IReadOnlyList<string> Versions, IReadOnlyList<Entry> Entries);

    private static readonly Lazy<IReadOnlyList<GameTable>> Embedded = new(Load);

    /// <summary>The ids of the games that have a table, in file order (for tests and the plan).</summary>
    public static IReadOnlyList<string> GameIds => Embedded.Value.Select(g => g.Id).ToList();

    /// <summary>True when the game has a table.</summary>
    public static bool Covers(GameVersion version) => Find(version) is not null;

    /// <summary>Task V139-4: true when a library game gets the Game page card at all: an official game with a table (a ROM hack, a 3DS game
    /// or a game outside the table gets no card, not even a message).</summary>
    public static bool AppliesTo(LibraryEntry entry) =>
        !entry.IsHack && entry.System is not GameSystem.Nintendo3DS && DexPlanner.VersionOf(entry) is { } version && Covers(version);

    /// <summary>The checklist for a loaded save, or null when the save is null, unreadable or from a game with no table.</summary>
    public static LegendaryList? From(SaveFile? sav)
    {
        if (sav is null || Find(sav.Version) is not { } game)
        {
            return null;
        }

        HashSet<int> held;
        try
        {
            held = sav.PartyData.Concat(sav.BoxData).Where(p => p.Species > 0 && !p.IsEgg).Select(p => (int)p.Species).ToHashSet();
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException)
        {
            return null;   // a half-formed save proves nothing: no tick is claimed
        }

        var items = game.Entries.Select(e => new LegendaryItem(NameOf(e.Species), e.Kind, e.Place, e.Species.Any(s => IsOwned(sav, held, s)))).ToList();
        return new LegendaryList(game.Name, items.Count(i => i.Done), items);
    }

    /// <summary>The checklist for a library game's newest save, or <see cref="LegendaryResult.Message"/> saying plainly why there
    /// is none (no save yet, 3DS, a ROM hack, unreadable, a game outside the table). Never throws on a bad file.</summary>
    public static LegendaryResult ForGame(string title, GameSystem system, string romPath, Func<byte[], SaveFile?>? loadSave = null, bool isHack = false)
    {
        if (system is GameSystem.Nintendo3DS)
        {
            return new LegendaryResult(null, "Tallgrass cannot read 3DS saves yet, so there is no checklist to show.");
        }

        // A ROM hack keeps its base game's save layout but moves and changes encounters, so the list would be a guess.
        if (isHack)
        {
            return new LegendaryResult(null, $"{title} is a ROM hack, and Tallgrass does not know where its Pokémon are, so there is no checklist to show.");
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (!File.Exists(savePath))
        {
            return new LegendaryResult(null, $"{title} has no save yet. Play it and save in the game first.");
        }

        try
        {
            var bytes = File.ReadAllBytes(savePath);
            var sav = loadSave is not null ? loadSave(bytes) : SaveUtil.TryGetSaveFile(bytes, out var found) ? found : null;
            if (sav is null)
            {
                return new LegendaryResult(null, "The save could not be read.");
            }

            return From(sav) is { } list
                ? new LegendaryResult(list, "")
                : new LegendaryResult(null, "Tallgrass has a checklist for Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed, LeafGreen, Diamond, Pearl, Platinum, HeartGold and SoulSilver. This game is outside that list.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new LegendaryResult(null, $"The save could not be opened ({ex.Message}).");
        }
    }

    private static bool IsOwned(SaveFile sav, HashSet<int> held, int species)
    {
        if (held.Contains(species))
        {
            return true;
        }

        try
        {
            return species <= sav.MaxSpeciesID && sav.GetCaught((ushort)species);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException)
        {
            return false;
        }
    }

    private static string NameOf(int[] species)
    {
        var names = species.Select(s => SpeciesName.GetSpeciesName((ushort)s, (int)LanguageID.English)).ToList();
        return names.Count == 1 ? names[0] : string.Join(", ", names[..^1]) + " or " + names[^1];
    }

    private static GameTable? Find(GameVersion version)
    {
        var key = version.ToString();
        return Embedded.Value.FirstOrDefault(g => g.Versions.Contains(key, StringComparer.Ordinal));
    }

    private static List<GameTable> Load()
    {
        var asm = typeof(LegendaryChecklist).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(".legendary-checklist.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        using var doc = JsonDocument.Parse(reader.ReadToEnd());
        return doc.RootElement.GetProperty("games").EnumerateArray().Select(g => new GameTable(
            g.GetProperty("id").GetString()!,
            g.GetProperty("name").GetString()!,
            g.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!).ToList(),
            g.GetProperty("entries").EnumerateArray().Select(e => new Entry(
                e.GetProperty("species").EnumerateArray().Select(s => s.GetInt32()).ToArray(),
                e.GetProperty("kind").GetString()!,
                e.GetProperty("place").GetString()!)).ToList())).ToList();
    }
}
