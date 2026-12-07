namespace Tallgrass.Core;

/// <summary>Task V119-2: whether a game can be played right now. <see cref="NoSave"/> is a hint only: the game still starts.</summary>
public enum ReadinessState
{
    Ready,
    MissingRom,
    MissingCore,
    NoSave,
}

public sealed record GameReadiness(ReadinessState State)
{
    /// <summary>True when Play will start the game (a missing save only means a fresh start).</summary>
    public bool CanPlay => State is ReadinessState.Ready or ReadinessState.NoSave;

    /// <summary>The plain badge text: "Ready", or the one reason it is not.</summary>
    public string Text => State switch
    {
        ReadinessState.MissingRom => "ROM file missing",
        ReadinessState.MissingCore => "Core missing",
        ReadinessState.NoSave => "No save yet",
        _ => "Ready",
    };

    /// <summary>First reason found, in the order a player would fix them: ROM, then core, then (a hint) the save.</summary>
    public static GameReadiness For(LibraryEntry entry, string libraryRoot, IReadOnlyList<string> coreDirs)
    {
        var romPath = Path.Combine(libraryRoot, entry.LibraryFileName);
        if (!File.Exists(romPath))
        {
            return new(ReadinessState.MissingRom);
        }

        if (SystemCores.CoreFileName(entry.System) is not null && SystemCores.ResolveCorePath(entry.System, [.. coreDirs]) is null)
        {
            return new(ReadinessState.MissingCore);
        }

        return new(SaveFileState.HasProgress(entry.System, romPath) ? ReadinessState.Ready : ReadinessState.NoSave);
    }
}
