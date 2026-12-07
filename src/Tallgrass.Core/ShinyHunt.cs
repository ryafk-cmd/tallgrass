namespace Tallgrass.Core;

/// <summary>
/// Task V14-4a: the pause-menu Shiny hunt row. Off (no counting; the saved count stays on disk), Any (every wild encounter
/// counts) or Lock (only the locked species counts; the player locks on the species of the last wild Pokémon seen).
/// Also holds the two-press Reset hunt confirmation, like Nuzlocke's End run.
/// </summary>
public sealed class ShinyHuntSetting(string mode = "Off")
{
    public static readonly string[] Modes = ["Off", "Any", "Lock"];

    public string Mode { get; private set; } = Modes.Contains(mode) ? mode : "Off";

    public bool Active => Mode != "Off";

    /// <summary>The species name Lock is locked on, shown in the row label.</summary>
    public string LockName { get; set; } = "";

    public bool ConfirmingReset { get; private set; }

    /// <summary>Task V14-4b: Quick reset (off by default): the reset hotkey restarts the game and counts one attempt.</summary>
    public bool QuickReset { get; set; }

    /// <summary>V200-23b: no key in the label; the key is the player's (F12 unless moved), named in the toast.</summary>
    public string QuickResetLabel => QuickReset ? "On" : "Off";

    public string Label => Mode == "Lock" && LockName.Length > 0 ? "Lock " + LockName : Mode == "Any" ? "Any species" : Mode;

    public string ResetLabel => ConfirmingReset ? "Reset hunt: press again to zero" : "Reset hunt";

    public void Cycle(int direction) =>
        Mode = Modes[(Array.IndexOf(Modes, Mode) + direction + Modes.Length) % Modes.Length];

    public void Set(string mode) => Mode = Modes.Contains(mode) ? mode : "Off";

    /// <summary>True on the second press: the count is to be zeroed now.</summary>
    public bool ConfirmReset()
    {
        if (!ConfirmingReset)
        {
            ConfirmingReset = true;
            return false;
        }

        ConfirmingReset = false;
        return true;
    }

    public void CancelReset() => ConfirmingReset = false;
}

/// <summary>The saved hunt for one game: what the store writes under the library's shiny folder.</summary>
public sealed class ShinyHuntState
{
    public string GameId { get; set; } = "";

    /// <summary>Any or Lock; Off is the setting, kept here as Active = false so the count survives.</summary>
    public string Mode { get; set; } = "Any";

    public bool Active { get; set; } = true;

    /// <summary>The locked species (national number), 0 while hunting any species.</summary>
    public int TargetSpecies { get; set; }

    public string TargetName { get; set; } = "";

    /// <summary>Wild encounters counted since the hunt started or was last reset (only the target species in Lock mode).</summary>
    public int Count { get; set; }

    /// <summary>Shiny wild Pokémon met that matched the hunt.</summary>
    public int ShinyFound { get; set; }

    public string Started { get; set; } = "";

    /// <summary>The species of the last wild Pokémon seen (what Lock locks on), 0 when none yet.</summary>
    public int LastSeenSpecies { get; set; }

    public string LastSeenName { get; set; } = "";

    /// <summary>V14-8 M2: the count of every target hunted before, by species (0 = any), so switching Lock/Any never wipes a count;
    /// switching back restores it. Reset hunt clears only the current count.</summary>
    public Dictionary<int, int> StashedCounts { get; set; } = [];

    public Dictionary<int, int> StashedShinies { get; set; } = [];
}

public enum ShinyEventKind
{
    /// <summary>A wild battle began with a foe the hunt counts.</summary>
    Encounter,

    /// <summary>The wild foe is shiny (any species, even one the hunt does not count).</summary>
    ShinyFoe,

    /// <summary>A shiny Pokémon is newly in the party.</summary>
    ShinyParty,
}

public sealed record ShinyEvent(ShinyEventKind Kind, int Species, string SpeciesName, int Level, int Count);

/// <summary>
/// Task V14-4a: turns successive live reads into hunt events. A wild battle counts once, when the same believable foe has been
/// seen for <c>confirmReads</c> reads in a row (one garbled read, or stale foe data before the game fills it in, never counts);
/// the battle ends after <c>confirmReads</c> reads with no wild battle, which re-arms the counter. A shiny party member is
/// announced when the number of shiny members rises between two sane reads. Pure: no game access, no disk.
/// </summary>
public sealed class ShinyHuntTracker
{
    private readonly int confirmReads;
    private LiveFoe? candidate;
    private int candidateSeen;
    private int idleReads;
    private bool counted = true;           // true until a fresh battle starts, so a hunt turned on mid-battle waits for the next one
    private int? shinyInParty;
    private int shinyRise;

    public ShinyHuntTracker(ShinyHuntState state, int generation, int confirmReads = 2)
    {
        State = state;
        Generation = generation;
        this.confirmReads = confirmReads;
    }

    public ShinyHuntState State { get; }

    public int Generation { get; }

    /// <summary>True once the state changed since <see cref="MarkSaved"/>.</summary>
    public bool Dirty { get; private set; }

    public void MarkSaved() => Dirty = false;

    /// <summary>The foe being faced right now (believable, confirmed), for the panel; null between battles.</summary>
    public LiveFoe? CurrentFoe { get; private set; }

    /// <summary>Zero the count and restart the clock; the mode and target stay.</summary>
    public void Reset(DateTimeOffset now)
    {
        State.Count = 0;
        State.ShinyFound = 0;
        State.Started = now.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
        Dirty = true;
    }

    /// <summary>Task V14-4b: a quick soft-reset is one attempt at a static encounter; it adds 1 to the count and drops any battle in progress.</summary>
    public void AddResetAttempt()
    {
        State.Count++;
        candidate = null;
        candidateSeen = 0;
        CurrentFoe = null;
        Dirty = true;
    }

    /// <summary>Hunt any species (0) or one species.</summary>
    public void SetTarget(int species, string name)
    {
        if (State.TargetSpecies == species)
        {
            return;
        }

        // Keep the count of the target being left; bring back any count this target had before (V14-8 M2).
        Stash(State.StashedCounts, State.TargetSpecies, State.Count);
        Stash(State.StashedShinies, State.TargetSpecies, State.ShinyFound);
        State.TargetSpecies = species;
        State.TargetName = name;
        State.Mode = species == 0 ? "Any" : "Lock";
        State.Count = Take(State.StashedCounts, species);
        State.ShinyFound = Take(State.StashedShinies, species);
        Dirty = true;
    }

    private static void Stash(Dictionary<int, int> stash, int species, int value)
    {
        if (value > 0)
        {
            stash[species] = value;
        }
        else
        {
            stash.Remove(species);
        }
    }

    private static int Take(Dictionary<int, int> stash, int species)
    {
        if (!stash.Remove(species, out var value))
        {
            return 0;
        }

        return value;
    }

    public IEnumerable<ShinyEvent> Update(LiveEncounterSnapshot? encounter, LiveSnapshot? party)
    {
        var events = new List<ShinyEvent>();
        UpdateFoe(encounter, events);
        UpdateParty(party, events);
        return events;
    }

    private void UpdateFoe(LiveEncounterSnapshot? encounter, List<ShinyEvent> events)
    {
        if (encounter is null)
        {
            return;
        }

        if (encounter is not { Wild: true, Foe: { } foe })
        {
            candidate = null;
            candidateSeen = 0;
            if (encounter.Wild)
            {
                return;   // a wild battle whose data is not believable (yet): neither idle nor counted
            }

            CurrentFoe = null;
            if (++idleReads >= confirmReads)
            {
                counted = false;
            }

            return;
        }

        idleReads = 0;
        if (candidate == foe)
        {
            candidateSeen++;
        }
        else
        {
            candidate = foe;
            candidateSeen = 1;
        }

        if (candidateSeen < confirmReads || counted)
        {
            return;
        }

        counted = true;
        CurrentFoe = foe;
        if (State.LastSeenSpecies != foe.Species)
        {
            State.LastSeenSpecies = foe.Species;
            State.LastSeenName = foe.SpeciesName;
            Dirty = true;
        }

        var matches = State.TargetSpecies == 0 || State.TargetSpecies == foe.Species;
        if (matches)
        {
            State.Count++;
            Dirty = true;
            events.Add(new ShinyEvent(ShinyEventKind.Encounter, foe.Species, foe.SpeciesName, foe.Level, State.Count));
        }

        if (foe.Shiny)
        {
            if (matches)
            {
                State.ShinyFound++;
                Dirty = true;
            }

            events.Add(new ShinyEvent(ShinyEventKind.ShinyFoe, foe.Species, foe.SpeciesName, foe.Level, State.Count));
        }
    }

    private void UpdateParty(LiveSnapshot? party, List<ShinyEvent> events)
    {
        if (party is null)
        {
            return;
        }

        var shiny = party.Party.Count(m => m.Shiny);
        if (party.Party.Count == 0)
        {
            shinyInParty = null;   // the game has not loaded the save yet (or it is a new game): the next party is a baseline, not news
            shinyRise = 0;
            return;
        }

        if (shinyInParty is null)
        {
            shinyInParty = shiny;   // the first sane read is the baseline: shinies the player already owns are not news
            return;
        }

        if (shiny > shinyInParty)
        {
            if (++shinyRise >= confirmReads)
            {
                shinyRise = 0;
                shinyInParty = shiny;
                var mon = party.Party.Last(m => m.Shiny);
                events.Add(new ShinyEvent(ShinyEventKind.ShinyParty, mon.Species, mon.SpeciesName, mon.Level, State.Count));
            }

            return;
        }

        shinyRise = 0;
        shinyInParty = shiny;
    }
}

/// <summary>Reads and writes the hunt for each game as JSON under the library's shiny folder (never inside a save).</summary>
public sealed class ShinyHuntStore(string libraryRoot)
{
    public const string FolderName = "shiny";

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string PathFor(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return Path.Combine(FolderPath, (safe.Length == 0 ? "game" : safe) + ".json");
    }

    /// <summary>The saved hunt for the game, or null when there is none (a damaged file is moved aside and reads as none).</summary>
    public ShinyHuntState? Read(string gameId, Action<string>? onQuarantined = null)
    {
        var path = PathFor(gameId);
        return File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<ShinyHuntState?>(path, null, onQuarantined) : null;
    }

    public void Save(ShinyHuntState state)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(state.GameId), state);
    }
}

/// <summary>The hunt lines the panel draws.</summary>
public static class ShinyHuntPanelModel
{
    /// <summary>"Hunt: Pidgey 37 (1/8192)" or "Hunt: any 37 (1/8192)".</summary>
    public static string Line(ShinyHuntState state, int generation) =>
        $"Hunt: {(state.TargetSpecies == 0 ? "any" : Shorten(state.TargetName, 8))} {state.Count} ({ShinyRules.OddsLabel(generation)})";

    /// <summary>"Chance so far 0.5%  Shiny 0".</summary>
    public static string Detail(ShinyHuntState state, int generation)
    {
        var chance = ShinyRules.ChanceSoFar(generation, state.Count) * 100;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Chance so far {chance:0.##}%  Found {state.ShinyFound}");
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max];
}
