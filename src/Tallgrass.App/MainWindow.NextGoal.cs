using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V136-7: the Game page's "Next goal" card. A Comfort card behind its own Settings > Play switch (<see cref="AppPrefs.NextGoalOn"/>,
/// off in Classic). Everything it says is read from the newest save by <see cref="NextGoal"/>: badges held, the next gym town, and which party
/// Pokemon know a field move. It never writes anything and never guesses; a game with no gym list shows the badge count only.</summary>
public partial class MainWindow
{
    internal void AddNextGoalCard(LibraryEntry entry, string romPath)
    {
        var result = NextGoal.ForGame(entry.Title, entry.System, romPath, isHack: entry.IsHack);
        var rows = new List<Control>();
        if (result.Facts is not { } facts)
        {
            var empty = Ui.EmptyRow("Footprints", result.Message);
            empty.Name = "NextGoalEmpty";
            rows.Add(empty);
        }
        else
        {
            rows.AddRange(NextGoalRows(facts));
        }

        GameHub._gameLower!.Children.Add(Ui.Section("Next goal", "NextGoalPanel", [.. rows]));
    }

    internal static IEnumerable<Control> NextGoalRows(NextGoalFacts facts)
    {
        var headline = Ui.Strong(!facts.Detailed
            ? $"{facts.BadgesOwned} of {facts.BadgesTotal} badges"
            : facts.NextGym is { } gym ? $"Next gym: {gym.Town}" : $"All {facts.BadgesTotal} badges collected");
        headline.Name = "NextGoalHeadline";
        yield return headline;

        yield return Ui.Hint(!facts.Detailed
            ? $"Tallgrass has no gym list for {facts.Game}, so it shows the badge count only."
            : facts.NextGym is { } next ? $"Win the {next.Name} Badge there" : $"{facts.Game}: every gym badge in your newest save");

        yield return Ui.ProgressRow($"{facts.BadgesOwned} of {facts.BadgesTotal} badges", (double)facts.BadgesOwned / Math.Max(1, facts.BadgesTotal));

        if (!facts.Detailed)
        {
            yield break;
        }

        var grid = new UniformGrid { Columns = 2, Name = "NextGoalBadges" };
        foreach (var badge in facts.Badges)
        {
            grid.Children.Add(Ui.MilestoneLine($"{badge.Name} · {badge.Town}", badge.Owned));
        }

        yield return grid;

        if (facts.Moves.Count > 0)
        {
            var moves = new StackPanel { Spacing = 4, Name = "NextGoalMoves" };
            moves.Children.Add(Ui.Text("Field moves on your team", "small", "strong"));
            foreach (var move in facts.Moves)
            {
                var line = Ui.Small(MoveLine(move));
                line.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                if (!move.Known)
                {
                    line.Classes.Add("dim");
                }

                moves.Children.Add(line);
            }

            yield return moves;
        }

        yield return Ui.Hint("Read from your newest save. Only the party counts, not the boxes.");
    }

    internal static string MoveLine(NextGoalMove move)
    {
        if (!move.Known)
        {
            return $"{move.Move}: nobody on your team knows it";
        }

        var who = string.Join(", ", move.KnownBy);
        return move.Usable ? $"{move.Move}: {who} · ready to use" : $"{move.Move}: {who} · needs the {move.BadgeName}";
    }
}
