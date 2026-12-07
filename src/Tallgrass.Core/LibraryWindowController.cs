namespace Tallgrass.Core;

/// <summary>UI-framework-agnostic logic for the library window: holds the shelves, tracks the selected
/// game, and launches it on activation (double-click / Enter) — exactly once per activation, and only when
/// something is selected. The actual launch mechanism (spawning the player process) is injected, so this
/// is fully testable without a real window, process, or display.</summary>
public sealed class LibraryWindowController
{
    private readonly Action<LibraryEntry> _launch;

    public LibraryWindowController(IReadOnlyList<LibraryShelf> shelves, Action<LibraryEntry> launch)
    {
        ArgumentNullException.ThrowIfNull(shelves);
        ArgumentNullException.ThrowIfNull(launch);
        Shelves = shelves;
        _launch = launch;
    }

    /// <summary>Loads a library's manifest (task 1.6) and groups it into shelves (task 1.8's "clean
    /// install, import -> shelf -> play" path). A hack version a newer one replaced (task V12-5) stays off the shelves.</summary>
    public static LibraryWindowController Load(string libraryRoot, Action<LibraryEntry> launch)
    {
        var entries = new LibraryImporter(libraryRoot).ReadManifest();
        return new LibraryWindowController(LibraryShelves.Group(HackUpdates.Current(entries)), launch);
    }

    public IReadOnlyList<LibraryShelf> Shelves { get; }

    public LibraryEntry? Selected { get; private set; }

    public void Select(LibraryEntry? entry) => Selected = entry;

    /// <summary>Double-click or Enter on the selected game: launches it. No-op (returns false) if nothing
    /// is selected.</summary>
    public bool Activate()
    {
        if (Selected is null)
        {
            return false;
        }

        _launch(Selected);
        return true;
    }
}
