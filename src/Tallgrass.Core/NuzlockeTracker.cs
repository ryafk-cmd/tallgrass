namespace Tallgrass.Core;

/// <summary>
/// Task V14-3a: the rules of one Nuzlocke run. <see cref="NoBattleItems"/> is a label only: nothing in the live read can
/// tell whether an item was used in battle, so it is shown to the player and never checked.
/// </summary>
public sealed record NuzlockeRules
{
    public string Preset { get; init; } = "Classic";

    /// <summary>A species already owned does not use up a route (duplicates clause).</summary>
    public bool DupesClause { get; init; } = true;

    /// <summary>A second new party member on a route that already gave one is flagged as a rule break.</summary>
    public bool FirstEncounterOnly { get; init; } = true;

    /// <summary>A party member above the current level cap is flagged (needs a cap from <see cref="NuzlockeState.LevelCap"/>).</summary>
    public bool LevelCaps { get; init; }

    public bool NoBattleItems { get; init; }

    /// <summary>When true, a shiny wild encounter is allowed even on a used route or duplicate species and does not consume the route.</summary>
    public bool ShinyClause { get; init; }

    /// <summary>When true, gift and static encounters recorded by hand do not consume the route's wild encounter slot.</summary>
    public bool GiftStaticClause { get; init; }

    /// <summary>When true alongside <see cref="DupesClause"/>, owning any member of an evolution line treats the whole family as duplicates.</summary>
    public bool EvolutionFamilyDupes { get; init; }

    /// <summary>Task V122-2: the run recipe these rules came from (<see cref="RunRecipes.Apply"/>), or null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RecipeName { get; init; }

    public static NuzlockeRules Classic { get; } = new() { Preset = "Classic" };

    public static NuzlockeRules Hardcore { get; } = new() { Preset = "Hardcore", LevelCaps = true, NoBattleItems = true };

    /// <summary>Every rule is chosen by the player.</summary>
    public static NuzlockeRules Custom(
        bool dupesClause,
        bool firstEncounterOnly,
        bool levelCaps,
        bool noBattleItems,
        bool shinyClause = false,
        bool giftStaticClause = false,
        bool evolutionFamilyDupes = false) =>
        new()
        {
            Preset = "Custom",
            DupesClause = dupesClause,
            FirstEncounterOnly = firstEncounterOnly,
            LevelCaps = levelCaps,
            NoBattleItems = noBattleItems,
            ShinyClause = shinyClause,
            GiftStaticClause = giftStaticClause,
            EvolutionFamilyDupes = evolutionFamilyDupes,
        };

    public static NuzlockeRules FromPreset(string? preset) => preset switch
    {
        "Hardcore" => Hardcore,
        "Custom" => Custom(true, true, false, false),
        _ => Classic,
    };
}

/// <summary>One Pokémon the run knows about. A dead one (<see cref="Alive"/> false) is the graveyard.</summary>
public sealed class NuzlockeMon
{
    public int Id { get; set; }
    public int Species { get; set; }
    public string SpeciesName { get; set; } = "";
    public int Level { get; set; }
    public bool Alive { get; set; } = true;
    public bool InParty { get; set; }
    public int Slot { get; set; }

    /// <summary>The map the mon first showed up on ("group:number"; "start" for the party the run began with).</summary>
    public string Route { get; set; } = "";

    /// <summary>Allowed extra by the duplicates clause: it did not use its route.</summary>
    public bool Free { get; set; }

    /// <summary>A second catch on a route that was already used: a rule break.</summary>
    public bool Extra { get; set; }

    /// <summary>Added by hand (e.g. a catch sent straight to a box): never absorbed by a new party catch of the same species.</summary>
    public bool Manual { get; set; }

    public string? DiedOn { get; set; }
    public int DiedAtLevel { get; set; }
    public int BreachedLevel { get; set; }

    /// <summary>Optional name of the Pokémon or trainer that felled this mon (null when unknown).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Killer { get; set; }

    /// <summary>Optional move or cause of the faint (e.g. "Critical Self-Destruct"; null when unknown).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Cause { get; set; }

    /// <summary>True when this catch was recorded as a gift or static encounter.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool GiftOrStatic { get; set; }
}

/// <summary>What a route gave: a species, or a failed encounter (<see cref="Failed"/>).</summary>
public sealed class NuzlockeRoute
{
    public string MapKey { get; set; } = "";
    public int Species { get; set; }
    public string SpeciesName { get; set; } = "";
    public bool Failed { get; set; }
}

/// <summary>The whole saved state of one run: what the store writes under the Player's data folder.</summary>
public sealed class NuzlockeState
{
    public string GameId { get; set; } = "";

    /// <summary>The run was played on a ROM hack, whose map names may differ from its base game's (so the Soul Link page shows ids, not names).</summary>
    public bool Hack { get; set; }

    public NuzlockeRules Rules { get; set; } = NuzlockeRules.Classic;
    public List<NuzlockeMon> Mons { get; set; } = [];
    public List<NuzlockeRoute> Routes { get; set; } = [];
    public int NextId { get; set; } = 1;
    public int Whiteouts { get; set; }

    /// <summary>The party was wiped out: the run is over (classic and hardcore rules).</summary>
    public bool Failed { get; set; }

    /// <summary>True from a whiteout until some party member is alive again, so one wipe counts once.</summary>
    public bool InWhiteout { get; set; }

    /// <summary>The level cap to enforce, set by the caps data (V14-3c); null while unknown.</summary>
    public int? LevelCap { get; set; }

    /// <summary>False while the player has Nuzlocke set to Off in the pause menu: the run stays on disk but is not tracked.</summary>
    public bool Active { get; set; } = true;

    /// <summary>V200-32: the hand fixes, oldest first; undo takes back the last one (<see cref="NuzlockeFixes"/>). Files from older builds have none.</summary>
    public List<NuzlockeFix> Fixes { get; set; } = [];

    /// <summary>Unique stamp for this run instance, so ending and restarting a run never falsely rematches old Soul Link pairs.</summary>
    public string RunGuid { get; set; } = Guid.NewGuid().ToString("N");
}

public enum NuzlockeEventKind
{
    /// <summary>A new party member on a route not yet used: it is the route's catch.</summary>
    FirstEncounter,

    /// <summary>A new party member whose species is already owned (duplicates clause): it uses no route.</summary>
    DuplicateSkipped,

    /// <summary>A new party member on a route already used: a rule break.</summary>
    ExtraEncounter,

    /// <summary>A member of the party the run started with (more than one at the first read): no route used.</summary>
    Adopted,

    /// <summary>A party member went from alive to 0 HP: it joins the graveyard.</summary>
    Faint,

    /// <summary>A living party member is above the level cap.</summary>
    LevelCapBreach,

    /// <summary>The whole party is at 0 HP.</summary>
    Whiteout,
}

public sealed record NuzlockeEvent(NuzlockeEventKind Kind, string MapKey, int Species, string SpeciesName, int Level, int Cap = 0);

/// <summary>
/// Task V14-3a: turns successive live snapshots into Nuzlocke events. Pure logic on <see cref="LiveSnapshot"/>: it never
/// touches game memory or a save, and a snapshot that fails <see cref="LivePanelModel.IsSane"/> (or is null) changes
/// nothing. Party Pokémon carry no unique id in the snapshot, so they are matched by species (same slot first, a
/// different species in the same slot counts as an evolution), and a dead one that shows again after a revive is still
/// the dead one. Limits: the duplicates clause compares species only (no evolution families); a catch that goes straight
/// to a box is never in the party, so it is never seen; a route failure cannot be read, use <see cref="MarkRouteFailed"/>.
/// A change is only applied after it has been seen in <c>confirmReads</c> consecutive updates, so one garbled read
/// (a map transition) cannot bury a Pokémon or burn a route.
/// </summary>
public sealed class NuzlockeTracker(NuzlockeState state, int generation, int confirmReads = 2)
{
    private const int MaxFamilySpecies = 807;

    private static readonly Lazy<int[]> EvolutionFamilyRoots = new(BuildEvolutionFamilyRoots);

    private Dictionary<string, int> pending = [];

    public NuzlockeState State { get; } = state;

    /// <summary>True after an update changed the run, until <see cref="MarkSaved"/>.</summary>
    public bool Dirty { get; private set; }

    public IEnumerable<NuzlockeMon> Graveyard => State.Mons.Where(m => !m.Alive);

    public static string MapKey(LiveSnapshot snapshot) => $"{snapshot.MapGroup}:{snapshot.MapNumber}";

    /// <summary>True when <paramref name="speciesA"/> and <paramref name="speciesB"/> belong to the same evolution family (Gen 1–7).</summary>
    public static bool SameEvolutionFamily(int speciesA, int speciesB)
    {
        if (speciesA <= 0 || speciesB <= 0)
        {
            return false;
        }

        if (speciesA == speciesB)
        {
            return true;
        }

        if (speciesA > MaxFamilySpecies || speciesB > MaxFamilySpecies)
        {
            return false;
        }

        var roots = EvolutionFamilyRoots.Value;
        return roots[speciesA] == roots[speciesB];
    }

    /// <summary>True when <paramref name="species"/> is a duplicate under <paramref name="state"/>'s rules (including evolution-family dupes when enabled).</summary>
    public static bool IsDuplicate(NuzlockeState state, int species, int? excludeMonId = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.Rules.DupesClause)
        {
            return false;
        }

        var byFamily = state.Rules.EvolutionFamilyDupes;
        return state.Mons.Any(m => m.Id != excludeMonId && (m.Species == species || (byFamily && SameEvolutionFamily(m.Species, species))));
    }

    private static int[] BuildEvolutionFamilyRoots()
    {
        var parent = new int[MaxFamilySpecies + 1];
        for (var i = 0; i <= MaxFamilySpecies; i++)
        {
            parent[i] = i;
        }

        int Find(int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }

            return x;
        }

        void Union(int a, int b)
        {
            var ra = Find(a);
            var rb = Find(b);
            if (ra != rb)
            {
                if (ra < rb)
                {
                    parent[rb] = ra;
                }
                else
                {
                    parent[ra] = rb;
                }
            }
        }

        var tree = PKHeX.Core.EvolutionTree.GetEvolutionTree(PKHeX.Core.EntityContext.Gen7);
        for (var from = 1; from <= MaxFamilySpecies; from++)
        {
            foreach (var evo in tree.Forward.GetForward((ushort)from, 0).Span)
            {
                if (evo.Species is > 0 and <= MaxFamilySpecies)
                {
                    Union(from, evo.Species);
                }
            }
        }

        var roots = new int[MaxFamilySpecies + 1];
        for (var i = 1; i <= MaxFamilySpecies; i++)
        {
            roots[i] = Find(i);
        }

        return roots;
    }

    public void MarkSaved() => Dirty = false;

    public void SetLevelCap(int? cap)
    {
        if (State.LevelCap != cap)
        {
            State.LevelCap = cap;
            Dirty = true;
        }
    }

    /// <summary>Records that the route's encounter was lost (nothing caught); a route that already has a catch is left alone.</summary>
    public void MarkRouteFailed(string mapKey)
    {
        if (State.Routes.Any(r => r.MapKey == mapKey))
        {
            return;
        }

        State.Routes.Add(new NuzlockeRoute { MapKey = mapKey, Failed = true });
        Dirty = true;
    }

    public IReadOnlyList<NuzlockeEvent> Update(LiveSnapshot? snapshot, string? killer = null, string? cause = null)
    {
        if (snapshot is null || !LivePanelModel.IsSane(snapshot, generation))
        {
            pending = []; // a bad read breaks the run of consecutive confirmations
            return [];
        }

        var events = new List<NuzlockeEvent>();
        var seen = new Dictionary<string, int>();
        var map = MapKey(snapshot);
        var party = snapshot.Party;

        // Match every non-egg party member to a known mon: same species first (same slot, then any in party, then non-manual alive).
        // A dead mon only matches while it was still in the party at the last read: once it is boxed, a new mon of that species is a new catch (V14-8 M1).
        // A manually-added boxed catch (Manual && !InParty) never absorbs a new party catch of the same species.
        var matched = new NuzlockeMon?[party.Count];
        var used = new HashSet<int>();
        for (var i = 0; i < party.Count; i++)
        {
            if (party[i].Egg)
            {
                continue;
            }

            var slot = i;
            var species = party[i].Species;
            matched[i] = State.Mons
                .Where(m => m.Species == species && !used.Contains(m.Id) && (m.InParty || (m.Alive && !m.Manual)))
                .OrderByDescending(m => m.InParty && m.Slot == slot ? 3 : m.InParty ? 2 : 1)
                .FirstOrDefault();
            if (matched[i] is { } found)
            {
                used.Add(found.Id);
            }
        }

        // A living mon that was in this slot with another species is the same one, evolved.
        for (var i = 0; i < party.Count; i++)
        {
            if (party[i].Egg || matched[i] is not null)
            {
                continue;
            }

            var slot = i;
            var evolved = State.Mons.FirstOrDefault(m => m.Alive && m.InParty && m.Slot == slot && !used.Contains(m.Id));
            if (evolved is not null)
            {
                used.Add(evolved.Id);
                evolved.Species = party[i].Species;
                evolved.SpeciesName = party[i].SpeciesName;
                matched[i] = evolved;
                Dirty = true;
            }
        }

        // Anything still unmatched (and not an egg) is new to the run.
        var initial = State.Mons.Count == 0;
        var nonEggCount = party.Count(m => !m.Egg);
        for (var i = 0; i < party.Count; i++)
        {
            if (party[i].Egg || matched[i] is not null || !Confirmed($"new:{i}:{party[i].Species}", seen))
            {
                continue;
            }

            matched[i] = AddNew(party[i], i, map, initial && nonEggCount > 1, events);
        }

        foreach (var mon in State.Mons)
        {
            mon.InParty = false;
        }

        for (var i = 0; i < party.Count; i++)
        {
            if (matched[i] is not { } mon)
            {
                continue;
            }

            mon.InParty = true;
            mon.Slot = i;
            mon.Level = party[i].Level;
            mon.SpeciesName = party[i].SpeciesName;
            if (mon.Alive && party[i].Hp == 0 && Confirmed($"faint:{mon.Id}", seen))
            {
                mon.Alive = false;
                mon.DiedOn = map;
                mon.DiedAtLevel = party[i].Level;
                mon.Killer = string.IsNullOrWhiteSpace(killer) ? null : killer.Trim();
                mon.Cause = string.IsNullOrWhiteSpace(cause) ? null : cause.Trim();
                events.Add(new NuzlockeEvent(NuzlockeEventKind.Faint, map, mon.Species, mon.SpeciesName, party[i].Level));
            }
        }

        if (State.Rules.LevelCaps && State.LevelCap is { } cap)
        {
            for (var i = 0; i < party.Count; i++)
            {
                if (matched[i] is { Alive: true } mon && party[i].Level > cap && party[i].Level > mon.BreachedLevel
                    && Confirmed($"cap:{mon.Id}:{party[i].Level}", seen))
                {
                    mon.BreachedLevel = party[i].Level;
                    events.Add(new NuzlockeEvent(NuzlockeEventKind.LevelCapBreach, map, mon.Species, mon.SpeciesName, party[i].Level, cap));
                }
            }
        }

        var nonEgg = party.Where(m => !m.Egg).ToList();
        if (nonEgg.Count > 0 && nonEgg.All(m => m.Hp == 0))
        {
            if (!State.InWhiteout && Confirmed("whiteout", seen))
            {
                State.InWhiteout = true;
                State.Whiteouts++;
                State.Failed = true;
                events.Add(new NuzlockeEvent(NuzlockeEventKind.Whiteout, map, 0, "", 0));
            }
        }
        else if (nonEgg.Count > 0 && State.InWhiteout)
        {
            State.InWhiteout = false;
            Dirty = true;
        }

        pending = seen;
        if (events.Count > 0)
        {
            Dirty = true;
        }

        return events;
    }

    /// <summary>True once <paramref name="key"/> has been seen in <c>confirmReads</c> updates in a row; keeps counting in <paramref name="seen"/>.</summary>
    private bool Confirmed(string key, Dictionary<string, int> seen)
    {
        var count = (pending.TryGetValue(key, out var before) ? before : 0) + 1;
        seen[key] = count;
        return count >= confirmReads;
    }

    private NuzlockeMon AddNew(LivePartyMon member, int slot, string map, bool adopt, List<NuzlockeEvent> events)
    {
        var mon = new NuzlockeMon
        {
            Id = State.NextId++,
            Species = member.Species,
            SpeciesName = member.SpeciesName,
            Level = member.Level,
            Route = adopt ? "start" : map,
        };
        State.Mons.Add(mon);
        var kind = NuzlockeEventKind.Adopted;
        if (!adopt)
        {
            var owned = IsDuplicate(State, member.Species, excludeMonId: mon.Id);
            var routeUsed = State.Routes.Any(r => r.MapKey == map);
            if (State.Rules.ShinyClause && member.Shiny)
            {
                mon.Free = true;
                kind = NuzlockeEventKind.FirstEncounter;
            }
            else if (owned)
            {
                mon.Free = true;
                kind = NuzlockeEventKind.DuplicateSkipped;
            }
            else if (routeUsed && State.Rules.FirstEncounterOnly)
            {
                mon.Extra = true;
                kind = NuzlockeEventKind.ExtraEncounter;
            }
            else
            {
                kind = NuzlockeEventKind.FirstEncounter;
                if (!routeUsed)
                {
                    State.Routes.Add(new NuzlockeRoute { MapKey = map, Species = member.Species, SpeciesName = member.SpeciesName });
                }
            }
        }

        events.Add(new NuzlockeEvent(kind, mon.Route, member.Species, member.SpeciesName, member.Level));
        return mon;
    }
}

/// <summary>
/// Task V14-3a: one run-state file per game under the Player's data folder (nuzlocke/&lt;game&gt;.json, same versioned JSON as
/// player-settings.json). It lives beside the library, never inside a save or game memory, and survives quit and restart.
/// </summary>
public sealed class NuzlockeStore(string libraryRoot)
{
    public const string FolderName = "nuzlocke";

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string PathFor(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return Path.Combine(FolderPath, (safe.Length == 0 ? "game" : safe) + ".json");
    }

    /// <summary>The saved run for the game, or null when there is none (a damaged file is moved aside and reads as none).</summary>
    public NuzlockeState? Read(string gameId, Action<string>? onQuarantined = null)
    {
        var path = PathFor(gameId);
        return File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<NuzlockeState?>(path, null, onQuarantined) : null;
    }

    public void Save(NuzlockeState state)
    {
        if (string.IsNullOrEmpty(state.RunGuid))
        {
            state.RunGuid = Guid.NewGuid().ToString("N");
        }

        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(state.GameId), state);
    }

    /// <summary>Ends the run for the game: its state file is removed and any Soul Link pairings for this game are cleared.</summary>
    public void End(string gameId)
    {
        var path = PathFor(gameId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        new SoulLinkStore(libraryRoot).EndAllFor(gameId);
    }
}
