using System.Text;
using System.Text.Json.Serialization;

namespace Tallgrass.Core;

/// <summary>Task V1201-5: the code families a player can type. Action Replay and GameShark share one format on Game Boy / Color
/// (8 hex digits) and on Game Boy Advance (8 + 8 hex digits); Game Genie is Game Boy / Color only.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CheatType
{
    GameShark,
    GameGenie,
    ActionReplay,
}

/// <summary>Task V1201-5: one cheat the player typed for one game. <see cref="Lines"/> are normalised (see <see cref="CheatParser"/>).
/// <see cref="Enabled"/> only means "on for the next or current play"; the Player turns every code off again when the game closes.</summary>
public sealed class GameCheat
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public CheatType Type { get; set; }

    public List<string> Lines { get; set; } = [];

    public bool Enabled { get; set; }

    public DateTimeOffset CreatedUtc { get; set; }

    /// <summary>The string handed to the core's retro_cheat_set: lines joined by '+' (the libretro convention).</summary>
    [JsonIgnore]
    public string CoreCode => string.Join('+', Lines);
}

/// <summary>What <see cref="CheatParser.Parse"/> found. <see cref="Error"/> is the one plain line for the dialog (null = fine).</summary>
public sealed record CheatParse(CheatType? Type, IReadOnlyList<string> Lines, string? Error)
{
    public bool Ok => Error is null;

    /// <summary>The live line under the code box: what it looks like, or the exact problem.</summary>
    public string Describe(GameSystem system) => Error ?? $"Looks like a {TypeName(Type!.Value)} code for {system.DisplayName()}. {Lines.Count} line{(Lines.Count == 1 ? "" : "s")}.";

    public static string TypeName(CheatType type) => type switch
    {
        CheatType.GameShark => "GameShark",
        CheatType.GameGenie => "Game Genie",
        _ => "Action Replay",
    };
}

/// <summary>Task V1201-5: reads what a player pasted. Pure; no file or core. Game Boy / Color: GameShark and Action Replay are 8 hex digits per
/// line, Game Genie 6 or 9 hex digits (dashes optional, written back as ABC-DEF-GHI). Game Boy Advance: Action Replay v3 / GameShark v3, two
/// groups of 8 hex digits per line (space optional, written back as XXXXXXXX YYYYYYYY). Anything else is refused with the line number.</summary>
public static class CheatParser
{
    public const int MaxLines = 40;

    /// <summary>Which game systems can use cheats at all (the DS and 3DS cores do not take these formats).</summary>
    public static bool Supports(GameSystem system) => system is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance;

    public static bool Supports(LibraryEntry entry) => Supports(entry.System);

    /// <param name="requested">null = find the type from the text.</param>
    public static CheatParse Parse(GameSystem system, string? text, CheatType? requested = null)
    {
        if (!Supports(system))
        {
            return new CheatParse(null, [], "Cheat codes are not available for this system.");
        }

        var raw = (text ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').ToList();
        while (raw.Count > 0 && raw[^1].Trim().Length == 0)
        {
            raw.RemoveAt(raw.Count - 1);
        }

        if (raw.Count == 0)
        {
            return new CheatParse(null, [], "Type or paste a code.");
        }

        if (raw.Count > MaxLines)
        {
            return new CheatParse(null, [], $"A code can have {MaxLines} lines at most.");
        }

        var lines = new List<string>();
        CheatType? found = null;
        for (var i = 0; i < raw.Count; i++)
        {
            var line = NormaliseLine(system, raw[i], requested, out var type);
            if (line is null || (found is not null && type != found))
            {
                return new CheatParse(null, [], $"Line {i + 1} is not a valid code.");
            }

            found = type;
            lines.Add(line);
        }

        return new CheatParse(requested ?? found, lines, null);
    }

    private static string? NormaliseLine(GameSystem system, string raw, CheatType? requested, out CheatType type)
    {
        type = requested ?? CheatType.GameShark;
        var digits = new StringBuilder();
        foreach (var c in raw.Trim())
        {
            if (c is ' ' or '-' or '\t')
            {
                continue;
            }

            if (!char.IsAsciiHexDigit(c))
            {
                return null;
            }

            digits.Append(char.ToUpperInvariant(c));
        }

        var d = digits.ToString();
        if (system == GameSystem.GameBoyAdvance)
        {
            // Game Genie is a Game Boy format; the other two share the two-word raw layout.
            if (requested == CheatType.GameGenie || d.Length != 16 || raw.Contains('-', StringComparison.Ordinal))
            {
                return null;
            }

            return d[..8] + " " + d[8..];
        }

        if (d.Length == 8 && !raw.Contains('-', StringComparison.Ordinal) && requested != CheatType.GameGenie)
        {
            return d;
        }

        if ((d.Length is 6 or 9) && requested is null or CheatType.GameGenie)
        {
            type = CheatType.GameGenie;
            return d.Length == 6 ? d[..3] + "-" + d[3..] : d[..3] + "-" + d[3..6] + "-" + d[6..];
        }

        return null;
    }
}

/// <summary>Task V1201-5: which run-keeping features stand still once a cheat has been on in a session. One pure rule so it is tested
/// without a window: the first time any code is switched on the session is "cheated", and turning the code off again does not undo that
/// (the game may already hold its effect).</summary>
public sealed class CheatSession
{
    public bool Cheated { get; private set; }

    /// <summary>Call whenever the set of enabled codes changes (or at game start with the enabled list).</summary>
    public void Update(int enabledCodes)
    {
        if (enabledCodes > 0)
        {
            Cheated = true;
        }
    }
}

public static class CheatRules
{
    /// <summary>True when Nuzlocke, challenges, milestones, the shiny-hunt counter and splits record nothing for the rest of the session.</summary>
    public static bool PausesTrackers(CheatSession session) => session.Cheated;

    public const string PausedNote = "Nuzlocke, challenges and milestones are paused while any cheat is on.";

    public const string PanelLine = "Paused: cheats on";
}

/// <summary>The JSON file of one game's cheats.</summary>
public sealed class GameCheatsFile
{
    public List<GameCheat> Cheats { get; set; } = [];
}

/// <summary>Task V1201-5: a game's cheat list, one JSON file per game under the library's game-cheats folder (same key and safe name as
/// <see cref="GameSettingsStore"/>, so a hack and its base game never share a file). Runtime only: this class never touches a save or a
/// state file. A Comfort feature: the page never calls it for a Classic player.</summary>
public sealed class GameCheatsStore(string libraryRoot)
{
    public const string FolderName = "game-cheats";
    public const int MaxCodes = 50;
    public const int MaxNameLength = 60;

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string PathFor(string romPath) => Path.Combine(FolderPath, GameSettingsStore.SafeFileName(keys.KeyFor(romPath)));

    /// <summary>Newest first. Empty for a game with no file or a corrupt one (which is moved aside, <paramref name="onQuarantined"/> says where).</summary>
    public IReadOnlyList<GameCheat> Read(string romPath, Action<string>? onQuarantined = null) =>
        [.. ReadFile(romPath, onQuarantined).Cheats.OrderByDescending(c => c.CreatedUtc)];

    /// <summary>The codes the Player applies right now.</summary>
    public IReadOnlyList<GameCheat> Enabled(string romPath) => [.. Read(romPath).Where(c => c.Enabled)];

    /// <summary>The line the Add button shows when the game is full, or null while there is room.</summary>
    public string? LimitProblem(string romPath) =>
        ReadFile(romPath, null).Cheats.Count >= MaxCodes ? $"Code limit reached ({MaxCodes}). Delete one to add more." : null;

    public static string? NameProblem(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
        {
            return "Give the code a name.";
        }

        return trimmed.Length > MaxNameLength ? $"Use {MaxNameLength} characters or fewer." : null;
    }

    public GameCheat Add(string romPath, GameSystem system, string name, string codeText, CheatType? type = null, DateTimeOffset? now = null, Action<string>? onQuarantined = null)
    {
        var parsed = CheatParser.Parse(system, codeText, type);
        var file = ReadFile(romPath, onQuarantined);
        var problem = NameProblem(name) ?? parsed.Error ?? (file.Cheats.Count >= MaxCodes ? $"Code limit reached ({MaxCodes}). Delete one to add more." : null);
        if (problem is not null)
        {
            throw new ArgumentException(problem);
        }

        var cheat = new GameCheat
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Type = parsed.Type!.Value,
            Lines = [.. parsed.Lines],
            CreatedUtc = (now ?? DateTimeOffset.UtcNow).ToUniversalTime(),
        };
        file.Cheats.Add(cheat);
        Save(romPath, file);
        return cheat;
    }

    /// <summary>Changes a code's name, type and text. It keeps its id, its place in time and its switch. False when it no longer exists.</summary>
    public bool Update(string romPath, GameSystem system, Guid id, string name, string codeText, CheatType? type = null, Action<string>? onQuarantined = null)
    {
        var file = ReadFile(romPath, onQuarantined);
        if (file.Cheats.FirstOrDefault(c => c.Id == id) is not { } cheat)
        {
            return false;
        }

        var parsed = CheatParser.Parse(system, codeText, type);
        if ((NameProblem(name) ?? parsed.Error) is { } problem)
        {
            throw new ArgumentException(problem);
        }

        cheat.Name = name.Trim();
        cheat.Type = parsed.Type!.Value;
        cheat.Lines = [.. parsed.Lines];
        Save(romPath, file);
        return true;
    }

    public bool SetEnabled(string romPath, Guid id, bool enabled)
    {
        var file = ReadFile(romPath, null);
        if (file.Cheats.FirstOrDefault(c => c.Id == id) is not { } cheat)
        {
            return false;
        }

        cheat.Enabled = enabled;
        Save(romPath, file);
        return true;
    }

    /// <summary>Switches every code off ("Turn all off", and what the Player does when the game closes so the next start has cheats off).</summary>
    public int TurnAllOff(string romPath)
    {
        var file = ReadFile(romPath, null);
        var changed = file.Cheats.Count(c => c.Enabled);
        if (changed > 0)
        {
            file.Cheats.ForEach(c => c.Enabled = false);
            Save(romPath, file);
        }

        return changed;
    }

    public bool Remove(string romPath, Guid id, Action<string>? onQuarantined = null)
    {
        var file = ReadFile(romPath, onQuarantined);
        if (file.Cheats.RemoveAll(c => c.Id == id) == 0)
        {
            return false;
        }

        Save(romPath, file);
        return true;
    }

    private GameCheatsFile ReadFile(string romPath, Action<string>? onQuarantined)
    {
        var path = PathFor(romPath);
        return (File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<GameCheatsFile?>(path, null, onQuarantined) : null) ?? new GameCheatsFile();
    }

    private void Save(string romPath, GameCheatsFile file)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(romPath), file);
    }
}

/// <summary>Task V1201-5: the pause-menu "Cheats" row. It switches all of the game's saved codes on together, or all off; picking single
/// codes is the Game page's job. <see cref="Enabled"/> is how many are on right now.</summary>
public sealed class CheatsSetting(int total, int enabled)
{
    public int Total { get; } = total;

    public int Enabled { get; private set; } = enabled;

    public bool On => Enabled > 0;

    public void Toggle() => Enabled = On ? 0 : Total;

    public string Label => On ? $"On ({Enabled})" : "Off";
}
