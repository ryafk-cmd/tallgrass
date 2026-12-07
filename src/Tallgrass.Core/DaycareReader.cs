using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One Pokemon left at the daycare. Gender is PKHeX's (0 male, 1 female, 2 genderless).</summary>
public sealed record DaycareParent(int Species, string Name, string Nickname, int Gender, int DepositLevel, int LevelNow)
{
    public int LevelsGained => LevelNow - DepositLevel;
}

/// <summary>
/// Task V145-4a: who is in a save's daycare (Gen 2 to 4), levels gained, whether an egg waits and the likely egg.
/// <see cref="EggSpecies"/> is 0 when the pair cannot breed (or fewer than two are in); <see cref="EggAltSpecies"/> is the "or" species
/// (Nidoran, Volbeat/Illumise, a baby that needs <see cref="EggAltItem"/>), 0 when none. <see cref="Note"/> says why when not supported.
/// </summary>
public sealed record DaycareReport(
    int Generation,
    bool Supported,
    IReadOnlyList<DaycareParent> Parents,
    bool EggWaiting,
    int EggSpecies,
    int EggAltSpecies,
    string EggAltItem,
    string Note);

public static class DaycareReader
{
    public const int Ditto = 132;
    private const int EggGroupDitto = 13;
    private const int EggGroupUndiscovered = 15;

    /// <summary>Gen 3 and 4 incense babies: the egg is the baby only when a parent holds the incense (Gen 4 list includes Gen 3's).</summary>
    private static readonly Dictionary<int, (int Generation, string Item)> IncenseBabies = new()
    {
        [298] = (3, "Sea Incense"), // Azurill
        [360] = (3, "Lax Incense"), // Wynaut
        [446] = (4, "Full Incense"), // Munchlax
        [440] = (4, "Luck Incense"), // Happiny
        [439] = (4, "Odd Incense"), // Mime Jr.
        [438] = (4, "Rock Incense"), // Bonsly
        [458] = (4, "Wave Incense"), // Mantyke
        [433] = (4, "Pure Incense"), // Chingling
        [406] = (4, "Rose Incense"), // Budew
    };

    /// <summary>The daycare of a library game from its own battery save; null when there is no readable save.</summary>
    public static DaycareReport? ReadLibrarySave(string romPath)
    {
        try
        {
            var path = LibrarySavePaths.BatterySavePath(romPath);
            return File.Exists(path) && SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var sav) ? Read(sav) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Task V145-4b: the daycare of every Gen 2 to 4 library game with a readable save, in library order.</summary>
    public static IReadOnlyList<(LibraryEntry Entry, DaycareReport Report)> ReadLibrary(string libraryRoot, IReadOnlyList<LibraryEntry> library) =>
        [.. library.Where(e => e.Generation is >= 2 and <= 4)
            .Select(e => (Entry: e, Report: ReadLibrarySave(Path.Combine(libraryRoot, e.LibraryFileName))))
            .Where(r => r.Report is { Supported: true })
            .Select(r => (r.Entry, r.Report!))];

    public static DaycareReport Read(SaveFile sav)
    {
        int gen = sav.Generation;
        if (gen is < 2 or > 4 || sav is not IDaycareStorage daycare)
        {
            return new(gen, false, [], false, 0, 0, "", gen == 1 ? "Gen 1 has no breeding." : "Daycare is shown for Gen 2 to 4 saves only.");
        }

        var parents = new List<DaycareParent>();
        for (var i = 0; i < daycare.DaycareSlotCount; i++)
        {
            if (!daycare.IsDaycareOccupied(i))
            {
                continue;
            }

            var raw = daycare.GetDaycareSlot(i).Span;
            var pk = gen == 2 ? PokeList2.ReadFromSingle(raw) : sav.GetStoredSlot(raw[..sav.SIZE_STORED]);
            if (pk.Species is 0 || pk.Species > sav.MaxSpeciesID)
            {
                continue;
            }

            var growth = pk.PersonalInfo.EXPGrowth;
            var extra = sav is IDaycareExperience x ? x.GetDaycareEXP(i) : 0;
            var deposit = gen == 2 ? ((PK2)pk).Stat_Level : Experience.GetLevel(pk.EXP, growth);
            var now = Math.Min(100, (int)Experience.GetLevel(pk.EXP + extra, growth));
            parents.Add(new(pk.Species, SpeciesFinder.NameOf(pk.Species), pk.Nickname, pk.Gender, deposit, Math.Max(deposit, now)));
        }

        var egg = sav is IDaycareEggState e && e.IsEggAvailable;
        var (species, alt, item) = parents.Count == 2 ? LikelyEgg(gen, parents[0], parents[1]) : (0, 0, "");
        return new(gen, true, parents, egg, species, alt, item, "");
    }

    /// <summary>The likely egg of two parents in a generation's rules: (species, or-species, item for the or-species). (0, 0, "") when they cannot breed.</summary>
    public static (int Species, int Alt, string Item) LikelyEgg(int generation, DaycareParent a, DaycareParent b)
    {
        var table = Table(generation);
        var ia = table[a.Species];
        var ib = table[b.Species];
        if (IsUndiscovered(ia) || IsUndiscovered(ib) || (a.Species == Ditto && b.Species == Ditto))
        {
            return (0, 0, "");
        }

        if (a.Species != Ditto && b.Species != Ditto)
        {
            var oneOfEach = (a.Gender, b.Gender) is (0, 1) or (1, 0);
            var shared = ia.EggGroup1 == ib.EggGroup1 || ia.EggGroup1 == ib.EggGroup2 || ia.EggGroup2 == ib.EggGroup1 || ia.EggGroup2 == ib.EggGroup2;
            if (!oneOfEach || !shared)
            {
                return (0, 0, "");
            }
        }

        var parent = a.Species == Ditto ? b : b.Species == Ditto ? a : a.Gender == 1 ? a : b;
        if (generation >= 4 && parent.Species == 490)
        {
            return (489, 0, ""); // Manaphy -> Phione
        }

        var bottom = BaseOf(generation, parent.Species);
        if (IncenseBabies.TryGetValue(bottom, out var baby) && generation >= baby.Generation)
        {
            return (NextStage(generation, bottom), bottom, baby.Item);
        }

        return bottom switch
        {
            29 or 32 => (29, 32, ""), // Nidoran F or M
            313 or 314 when generation >= 3 => (313, 314, ""), // Volbeat or Illumise
            _ => (bottom, 0, ""),
        };
    }

    private static bool IsUndiscovered(PersonalInfo info) => info.EggGroup1 == EggGroupUndiscovered || info.EggGroup2 == EggGroupUndiscovered;

    private static IPersonalTable Table(int generation) => generation switch
    {
        2 => PersonalTable.C,
        3 => PersonalTable.E,
        _ => PersonalTable.HGSS,
    };

    private static int MaxSpecies(int generation) => generation switch { 2 => 251, 3 => 386, _ => 493 };

    private static readonly Dictionary<int, Dictionary<int, int>> Parents = [];
    private static readonly Lock ParentsLock = new();

    /// <summary>Each species' pre-evolution in a generation (from PKHeX's evolution tree for that context).</summary>
    private static Dictionary<int, int> PreEvolutions(int generation)
    {
        lock (ParentsLock)
        {
            if (Parents.TryGetValue(generation, out var map))
            {
                return map;
            }

            var max = MaxSpecies(generation);
            var context = generation switch { 2 => EntityContext.Gen2, 3 => EntityContext.Gen3, _ => EntityContext.Gen4 };
            var tree = EvolutionTree.GetEvolutionTree(context);
            map = [];
            for (var from = 1; from <= max; from++)
            {
                foreach (var m in tree.Forward.GetForward((ushort)from, 0).Span)
                {
                    if (m.Species is not 0 && m.Species <= max && m.Species != from)
                    {
                        map.TryAdd(m.Species, from);
                    }
                }
            }

            Parents[generation] = map;
            return map;
        }
    }

    private static int BaseOf(int generation, int species)
    {
        var map = PreEvolutions(generation);
        for (var guard = 0; guard < 4 && map.TryGetValue(species, out var up); guard++)
        {
            species = up;
        }

        return species;
    }

    private static int NextStage(int generation, int baby) =>
        PreEvolutions(generation).Where(kv => kv.Value == baby).Select(kv => kv.Key).DefaultIfEmpty(baby).Min();
}
