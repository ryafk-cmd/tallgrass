namespace Tallgrass.Core;

/// <summary>
/// Task V110-5: the pause menu's Challenge row (Off / Monotype / Small team / No evolutions). One challenge at a time per
/// game. "No items" was dropped: the live read has no bag, so an item use can never be seen.
/// </summary>
public sealed class ChallengeSetting(string mode = "Off")
{
    public const string Monotype = "Monotype";
    public const string SmallTeam = "Small team";
    public const string NoEvolutions = "No evolutions";

    public static readonly string[] Modes = ["Off", Monotype, SmallTeam, NoEvolutions];

    public string Mode { get; private set; } = Modes.Contains(mode) ? mode : "Off";

    public bool Active => Mode != "Off";

    public string Label => Mode;

    public void Cycle(int direction) =>
        Mode = Modes[(Array.IndexOf(Modes, Mode) + direction + Modes.Length) % Modes.Length];

    public void Set(string mode) => Mode = Modes.Contains(mode) ? mode : "Off";
}

/// <summary>The saved state of one game's challenge (challenges/&lt;game&gt;.json).</summary>
public sealed class ChallengeState
{
    public string GameId { get; set; } = "";

    public string Mode { get; set; } = ChallengeSetting.Monotype;

    /// <summary>Monotype: the type locked from the first Pokémon in the party (empty until a party was seen).</summary>
    public string TypeName { get; set; } = "";

    /// <summary>Small team: the most Pokémon the party may hold.</summary>
    public int TeamLimit { get; set; } = 3;

    /// <summary>No evolutions: species numbers that appeared by evolving during the run.</summary>
    public List<int> Evolved { get; set; } = [];

    public bool Active { get; set; } = true;
}

public enum ChallengeEventKind
{
    TypeChosen,
    TypeBreach,
    TeamTooBig,
    Evolved,
}

public sealed record ChallengeEvent(ChallengeEventKind Kind, string SpeciesName, int Level, string Text);

/// <summary>
/// Task V110-5: turns successive live snapshots into challenge rule breaks. Pure logic on <see cref="LiveSnapshot"/>, like
/// <see cref="NuzlockeTracker"/>: a null or insane snapshot changes nothing, and a party only counts once it was read
/// <c>confirmReads</c> times in a row (so a map transition cannot flag a break). Limits: Monotype locks the first type of
/// the first Pokémon of the first committed party; a Pokémon that goes straight to a box is never seen; an evolution is
/// a committed party that differs from the previous one in exactly one slot with the same size.
/// </summary>
public sealed class ChallengeTracker(ChallengeState state, int generation, int confirmReads = 2)
{
    private const int MaxBannerNames = 3;

    private string pendingSignature = "";
    private int pendingReads;
    private int[]? committed;
    private HashSet<string> offenderKeys = [];

    public ChallengeState State { get; } = state;

    /// <summary>True after an update changed the saved state, until <see cref="MarkSaved"/>.</summary>
    public bool Dirty { get; private set; }

    /// <summary>Species names currently breaking the rule (the party's size shows as "Party 5/3" for Small team).</summary>
    public IReadOnlyList<string> Offenders { get; private set; } = [];

    /// <summary>One short line for the corner of the game picture, "" before the first party was seen.</summary>
    public string Banner { get; private set; } = "";

    public void MarkSaved() => Dirty = false;

    /// <summary>
    /// The game jumped (rewind, state load, reset): forget the last committed party and what was pending so the first party read
    /// afterwards is only a new baseline, never an evolution or a trade. The saved state (type, Evolved list) stays.
    /// </summary>
    public void Rebase()
    {
        pendingSignature = "";
        pendingReads = 0;
        committed = null;
        offenderKeys = [];
    }

    public IReadOnlyList<ChallengeEvent> Update(LiveSnapshot? snapshot)
    {
        if (snapshot is null || !LivePanelModel.IsSane(snapshot, generation))
        {
            pendingReads = 0;
            return [];
        }

        var party = snapshot.Party.Where(p => !p.Egg).ToList(); // V132-7: an egg is not a team member (no species, no type, no evolution)
        if (party.Count == 0)
        {
            return [];
        }

        var signature = string.Join(',', party.Select(p => p.Species));
        if (signature == pendingSignature)
        {
            pendingReads++;
        }
        else
        {
            pendingSignature = signature;
            pendingReads = 1;
        }

        if (pendingReads < confirmReads || (committed is not null && string.Join(',', committed) == signature))
        {
            return [];
        }

        var events = new List<ChallengeEvent>();
        var species = party.Select(p => p.Species).ToArray();
        if (State.Mode == ChallengeSetting.NoEvolutions)
        {
            NoteEvolution(species);
        }

        committed = species;
        var offenders = new Dictionary<string, (string Name, int Level, ChallengeEventKind Kind, string Text)>();
        switch (State.Mode)
        {
            case ChallengeSetting.Monotype:
                CheckMonotype(party, events, offenders);
                break;
            case ChallengeSetting.SmallTeam:
                if (party.Count > State.TeamLimit)
                {
                    offenders["team"] = ("Party", party.Count, ChallengeEventKind.TeamTooBig,
                        $"Party of {party.Count} is over the limit of {State.TeamLimit}");
                }

                break;
            case ChallengeSetting.NoEvolutions:
                foreach (var mon in party.Where(p => State.Evolved.Contains(p.Species)))
                {
                    offenders[$"evo:{mon.Species}"] = (mon.SpeciesName, mon.Level, ChallengeEventKind.Evolved,
                        $"{mon.SpeciesName} is an evolved Pokémon");
                }

                break;
        }

        foreach (var o in offenders.Where(p => !offenderKeys.Contains(p.Key)).Select(p => p.Value))
        {
            events.Add(new ChallengeEvent(o.Kind, o.Name, o.Level, o.Text));
        }

        offenderKeys = [.. offenders.Keys];
        Offenders = [.. offenders.Values.Select(o => o.Name)];
        Banner = BuildBanner(party.Count);
        return events;
    }

    private void NoteEvolution(int[] species)
    {
        if (committed is null || committed.Length != species.Length)
        {
            return;
        }

        var changed = Enumerable.Range(0, species.Length).Where(i => committed[i] != species[i]).ToList();
        if (changed.Count != 1 || State.Evolved.Contains(species[changed[0]]))
        {
            return;
        }

        State.Evolved.Add(species[changed[0]]);
        Dirty = true;
    }

    private void CheckMonotype(List<LivePartyMon> party, List<ChallengeEvent> events,
        Dictionary<string, (string Name, int Level, ChallengeEventKind Kind, string Text)> offenders)
    {
        if (party.Count == 0)
        {
            return;
        }

        if (State.TypeName.Length == 0)
        {
            State.TypeName = BattleHelper.TypeNames[BattleHelper.SpeciesTypes(generation, party[0].Species).Type1];
            Dirty = true;
            events.Add(new ChallengeEvent(ChallengeEventKind.TypeChosen, party[0].SpeciesName, party[0].Level,
                $"Type locked to {State.TypeName} by {party[0].SpeciesName}"));
        }

        var type = Array.IndexOf(BattleHelper.TypeNames, State.TypeName);
        foreach (var mon in party)
        {
            var (t1, t2) = BattleHelper.SpeciesTypes(generation, mon.Species);
            if (t1 != type && t2 != type)
            {
                offenders[$"type:{mon.Species}"] = (mon.SpeciesName, mon.Level, ChallengeEventKind.TypeBreach,
                    $"{mon.SpeciesName} is not {State.TypeName}");
            }
        }
    }

    private string BuildBanner(int partyCount)
    {
        var broken = Offenders.Count > 0;
        if (broken && State.Mode != ChallengeSetting.SmallTeam)
        {
            return Offenders.Count > MaxBannerNames ? $"BREAK: {Offenders.Count} Pokémon" : "BREAK: " + string.Join(", ", Offenders);
        }

        return State.Mode switch
        {
            ChallengeSetting.Monotype => State.TypeName.Length == 0 ? "" : $"Monotype {State.TypeName} OK",
            ChallengeSetting.SmallTeam => broken ? $"BREAK: party {partyCount}/{State.TeamLimit}" : $"Small team {partyCount}/{State.TeamLimit} OK",
            _ => "No evolutions OK",
        };
    }
}

/// <summary>One challenge file per game under the library (challenges/&lt;game&gt;.json), beside the Nuzlocke and splits folders.</summary>
public sealed class ChallengeStore(string libraryRoot)
{
    public const string FolderName = "challenges";

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string PathFor(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return Path.Combine(FolderPath, (safe.Length == 0 ? "game" : safe) + ".json");
    }

    /// <summary>The saved challenge for the game, or null when there is none (a damaged file is moved aside and reads as none).</summary>
    public ChallengeState? Read(string gameId, Action<string>? onQuarantined = null)
    {
        var path = PathFor(gameId);
        return File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<ChallengeState?>(path, null, onQuarantined) : null;
    }

    public void Save(ChallengeState state)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(state.GameId), state);
    }

    public void End(string gameId)
    {
        var path = PathFor(gameId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
