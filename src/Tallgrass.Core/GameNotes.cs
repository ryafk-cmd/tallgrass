using System.Text.Json.Serialization;

namespace Tallgrass.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NoteKind
{
    /// <summary>Free text: what to do next, a Pokemon to catch.</summary>
    Note,

    /// <summary>A short label, optionally tied to one of the game's save states ("Before the Elite Four").</summary>
    Bookmark,
}

/// <summary>Task V120-2: one note or bookmark. <see cref="StateName"/> is the save-state label the bookmark points at ("Slot 2"), or null
/// for a bookmark that is just a labelled place. Only the label is stored: if the state is later overwritten or deleted the bookmark stays.</summary>
public sealed class GameNote
{
    public Guid Id { get; set; }

    public NoteKind Kind { get; set; }

    public string Text { get; set; } = "";

    public string? StateName { get; set; }

    public DateTimeOffset CreatedUtc { get; set; }
}

/// <summary>The JSON file of one game's notes (the list is kept oldest first on disk; <see cref="GameNotesStore.Read"/> sorts it).</summary>
public sealed class GameNotesFile
{
    public List<GameNote> Notes { get; set; } = [];
}

/// <summary>Task V120-2: a game's notes and bookmarks, one JSON file per game under the library's game-notes folder (same key and safe
/// name as <see cref="GameSettingsStore"/>, so a hack and its base game never share a file). A Comfort feature: the page never calls this
/// for a Classic player. Corrupt files are moved aside and read as empty; saves go through <see cref="VersionedJson"/>.</summary>
public sealed class GameNotesStore(string libraryRoot)
{
    public const string FolderName = "game-notes";
    public const int MaxEntries = 200;
    public const int MaxNoteLength = 2000;
    public const int MaxLabelLength = 80;

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string PathFor(string romPath) => Path.Combine(FolderPath, GameSettingsStore.SafeFileName(keys.KeyFor(romPath)));

    /// <summary>Newest first. Empty for a game with no file or a corrupt one (which is moved aside, <paramref name="onQuarantined"/> says where).</summary>
    public IReadOnlyList<GameNote> Read(string romPath, Action<string>? onQuarantined = null) =>
        [.. ReadFile(romPath, onQuarantined).Notes.OrderByDescending(n => n.CreatedUtc)];

    /// <summary>The line the Add buttons show when the game is full, or null while there is room.</summary>
    public string? LimitProblem(string romPath) =>
        ReadFile(romPath, null).Notes.Count >= MaxEntries ? $"Note limit reached ({MaxEntries}). Delete one to add more." : null;

    /// <summary>What is wrong with this text for this kind (the one plain line the dialog shows), or null when it can be saved.</summary>
    public static string? TextProblem(NoteKind kind, string? text)
    {
        var trimmed = (text ?? "").Trim();
        var max = kind == NoteKind.Note ? MaxNoteLength : MaxLabelLength;
        if (trimmed.Length == 0)
        {
            return kind == NoteKind.Note ? "Write something to save." : "Give the bookmark a label.";
        }

        return trimmed.Length > max ? $"Use {max} characters or fewer." : null;
    }

    public GameNote Add(string romPath, NoteKind kind, string text, string? stateName, DateTimeOffset? now = null, Action<string>? onQuarantined = null)
    {
        var problem = TextProblem(kind, text);
        var file = ReadFile(romPath, onQuarantined);
        if (problem is null && file.Notes.Count >= MaxEntries)
        {
            problem = $"Note limit reached ({MaxEntries}). Delete one to add more.";
        }

        if (problem is not null)
        {
            throw new ArgumentException(problem);
        }

        var note = new GameNote
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            Text = text.Trim(),
            StateName = kind == NoteKind.Bookmark && !string.IsNullOrWhiteSpace(stateName) ? stateName.Trim() : null,
            CreatedUtc = (now ?? DateTimeOffset.UtcNow).ToUniversalTime(),
        };
        file.Notes.Add(note);
        Save(romPath, file);
        return note;
    }

    /// <summary>Changes a note's text (and a bookmark's state). The note keeps its id and its place in time. False when it no longer exists.</summary>
    public bool Update(string romPath, Guid id, string text, string? stateName, Action<string>? onQuarantined = null)
    {
        var file = ReadFile(romPath, onQuarantined);
        if (file.Notes.FirstOrDefault(n => n.Id == id) is not { } note)
        {
            return false;
        }

        if (TextProblem(note.Kind, text) is { } problem)
        {
            throw new ArgumentException(problem);
        }

        note.Text = text.Trim();
        note.StateName = note.Kind == NoteKind.Bookmark && !string.IsNullOrWhiteSpace(stateName) ? stateName.Trim() : null;
        Save(romPath, file);
        return true;
    }

    public bool Remove(string romPath, Guid id, Action<string>? onQuarantined = null)
    {
        var file = ReadFile(romPath, onQuarantined);
        if (file.Notes.RemoveAll(n => n.Id == id) == 0)
        {
            return false;
        }

        Save(romPath, file);
        return true;
    }

    private GameNotesFile ReadFile(string romPath, Action<string>? onQuarantined)
    {
        var path = PathFor(romPath);
        return (File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<GameNotesFile?>(path, null, onQuarantined) : null) ?? new GameNotesFile();
    }

    private void Save(string romPath, GameNotesFile file)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(romPath), file);
    }
}
