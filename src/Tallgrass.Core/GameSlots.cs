namespace Tallgrass.Core;

/// <summary>Task V17-4c4: one save-state slot as the game page shows it (picture, label, when it was saved).</summary>
public sealed record GameSlot(int Slot, string Label, DateTimeOffset? SavedAt, string? ThumbnailPath, string When, string? Name = null)
{
    public bool IsAuto => Slot == SaveStateManager.AutoSlot;

    /// <summary>V126-4: the name the timeline shows: the state's own name (route, lead, badges) when it has one, else its slot label.</summary>
    public string Title => Name ?? Label;
}

/// <summary>Task V200-24 (A4): one cell of the slot grid: a numbered slot and its state, or null when the slot is empty.</summary>
public sealed record GameSlotCell(int Slot, string Label, GameSlot? State)
{
    public bool IsEmpty => State is null;
}

/// <summary>Task V17-4c4: reads a game's save-state folder for display. Static and read-only: unlike <c>new SaveStateManager</c> it never
/// creates the folder, so looking at a game that has no states leaves nothing behind.</summary>
public static class GameSlots
{
    /// <summary>The numbered slots that hold a state (in order), then the quick slot if it holds one. Empty when the folder has none.</summary>
    public static IReadOnlyList<GameSlot> Numbered(string folder, DateTimeOffset now)
    {
        var list = new List<GameSlot>();
        for (var i = 0; i < SaveStateManager.SlotCount; i++)
        {
            Add(list, folder, i, $"Slot {i + 1}", now);
        }

        Add(list, folder, SaveStateManager.QuickSlot, "Quick save", now);
        return list;
    }

    /// <summary>The auto-save the game writes on quit, or null.</summary>
    public static GameSlot? Auto(string folder, DateTimeOffset now)
    {
        var list = new List<GameSlot>();
        Add(list, folder, SaveStateManager.AutoSlot, "Auto-save", now);
        return list.Count == 0 ? null : list[0];
    }

    public static string When(TimeSpan ago)
    {
        if (ago < TimeSpan.FromMinutes(2))
        {
            return "just now";
        }

        if (ago < TimeSpan.FromHours(1))
        {
            return $"{(int)ago.TotalMinutes} minutes ago";
        }

        if (ago < TimeSpan.FromHours(24))
        {
            var h = (int)ago.TotalHours;
            return $"{h} hour{(h == 1 ? "" : "s")} ago";
        }

        var d = (int)ago.TotalDays;
        return $"{d} day{(d == 1 ? "" : "s")} ago";
    }

    /// <summary>Task V200-24 (A4): the slot grid: one cell for each numbered slot 0..<paramref name="count"/>-1, in order, empty or
    /// holding its state (picture, time, name). Unlike <see cref="Numbered"/> it lists empty slots too and is not tied to
    /// <see cref="SaveStateManager.SlotCount"/>, so the grid can be drawn for more slots than the manager takes today.</summary>
    public static IReadOnlyList<GameSlotCell> Grid(string folder, DateTimeOffset now, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var cells = new List<GameSlotCell>(count);
        for (var i = 0; i < count; i++)
        {
            var list = new List<GameSlot>();
            var label = $"Slot {i + 1}";
            Add(list, folder, i, label, now);
            cells.Add(new GameSlotCell(i, label, list.Count == 0 ? null : list[0]));
        }

        return cells;
    }

    private static void Add(List<GameSlot> list, string folder, int slot, string label, DateTimeOffset now)
    {
        try
        {
            var name = SaveStateManager.SlotName(slot);
            if (!File.Exists(Path.Combine(folder, name + ".state")))
            {
                return;
            }

            var thumb = Path.Combine(folder, name + ".png");
            DateTimeOffset? savedAt = null;
            var meta = Path.Combine(folder, name + ".meta");
            if (File.Exists(meta) && DateTimeOffset.TryParse(File.ReadAllText(meta), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var parsed))
            {
                savedAt = parsed;
            }

            var when = savedAt is { } t ? When(now - t) : "earlier";
            list.Add(new GameSlot(slot, label, savedAt, File.Exists(thumb) ? thumb : null, when, SaveStateManager.ReadLabelFile(Path.Combine(folder, name + ".label"))));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // a folder that cannot be read shows no slots
        }
    }
}
