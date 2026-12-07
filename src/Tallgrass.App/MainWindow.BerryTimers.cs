using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V137-2: the Game page's "Berry timers" card. A Comfort card behind its own Settings > Play switch (<see cref="AppPrefs.BerryTimersOn"/>,
/// off in Classic), placed beside the Game clock card. Everything it says is read from the newest save by <see cref="BerryTimers"/>: planted berries,
/// soonest first, each with how long until it is ripe counted from the save file's write time. It never writes anything and never guesses; a game it
/// cannot read says why in one sentence.</summary>
public partial class MainWindow
{
    internal void AddBerryTimersCard(LibraryEntry entry, string romPath)
    {
        var card = BerryTimers.ForGame(entry.Title, entry.System, romPath, isHack: entry.IsHack);
        GameHub._gameLower!.Children.Add(Ui.Section("Berry timers", "BerryTimersPanel", [.. BerryTimersRows(card, DateTimeOffset.UtcNow)]));
    }

    internal static IEnumerable<Control> BerryTimersRows(BerryTimersCard card, DateTimeOffset now)
    {
        if (card.Berries is not { } berries)
        {
            var empty = Ui.EmptyRow("Footprints", card.Message);
            empty.Name = "BerryTimersEmpty";
            yield return empty;
            yield break;
        }

        if (berries.Count == 0)
        {
            var none = Ui.EmptyRow("Footprints", "No berries are planted in your newest save.");
            none.Name = "BerryTimersEmpty";
            yield return none;
        }
        else
        {
            var since = now - card.SavedAt;
            var list = new StackPanel { Spacing = 4, Name = "BerryTimersList" };
            foreach (var berry in berries.OrderBy(b => b.Ripe ? 0 : BerryTimers.MinutesLeft(b, since)).ThenBy(b => b.Berry, StringComparer.Ordinal).ThenBy(b => b.TreeId))
            {
                var ripeNow = berry.Ripe && (int)Math.Max(0, since.TotalMinutes) <= berry.MinutesUntilReset
                    || !berry.Ripe && BerryTimers.MinutesLeft(berry, since) == 0;
                list.Children.Add(Ui.MilestoneLine($"{berry.Berry}: {BerryTimers.Describe(berry, since)}", ripeNow));
            }

            yield return list;
        }

        if (!string.IsNullOrEmpty(card.Message))
        {
            yield return Ui.Hint(card.Message);
        }

        yield return Ui.Hint($"Counted from your last save ({card.SavedAt.ToLocalTime():d MMM, h:mm tt}). Berries planted or picked since are not counted.");
    }
}
