using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V148-3: the Game page's "Battle records" card for Emerald and Platinum. A Comfort card (off in Classic, where the page builds none). It shows
/// the best and current Battle Frontier streaks of every facility the player has played and the symbols earned, all read from the newest save by
/// <see cref="BattleRecords"/>. It never writes anything; a save with no Frontier play says so in one sentence.</summary>
public partial class MainWindow
{
    internal void AddBattleRecordsCard(LibraryEntry entry, string romPath)
    {
        var card = BattleRecords.ForGame(entry.Title, romPath);
        GameHub._gameLower!.Children.Add(Ui.Section("Battle records", "BattleRecordsPanel", [.. BattleRecordsRows(card)]));
    }

    internal static IEnumerable<Control> BattleRecordsRows(BattleRecordsCard card)
    {
        if (card.Lines is not { } lines)
        {
            var empty = Ui.EmptyRow("Footprints", card.Message);
            empty.Name = "BattleRecordsEmpty";
            yield return empty;
            yield break;
        }

        if (lines.Count == 0 && card.Symbols.Count == 0)
        {
            var none = Ui.EmptyRow("Footprints", card.HasPass
                ? "You hold the Frontier Pass, but your newest save has no Battle Frontier streaks yet."
                : "Your newest save has no Battle Frontier streaks yet. Win a Frontier battle and save in the game.");
            none.Name = "BattleRecordsEmpty";
            yield return none;
        }
        else
        {
            var list = new StackPanel { Spacing = 4, Name = "BattleRecordsList" };
            foreach (var line in lines.OrderByDescending(l => l.Best).ThenBy(l => l.Facility, StringComparer.Ordinal))
            {
                list.Children.Add(Ui.MilestoneLine(BattleRecords.Describe(line), line.Current > 0 && line.CurrentLabel == "now"));
            }

            yield return list;

            if (card.Symbols.Count > 0)
            {
                var symbols = new StackPanel { Spacing = 4, Name = "BattleRecordsSymbols" };
                foreach (var s in card.Symbols)
                {
                    symbols.Children.Add(Ui.MilestoneLine(BattleRecords.Describe(s), s.Gold));
                }

                yield return symbols;
            }
        }

        yield return Ui.Hint($"Read from your last save ({card.SavedAt.ToLocalTime():d MMM, h:mm tt}). Emerald marks a streak in progress; Platinum shows its last streak. Play since then is not counted.");
    }
}
