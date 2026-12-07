using Avalonia.Controls;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V138-2: the small card shown when a game closes (Settings > Play > Session summary). Headline tiles for the time, the
/// battles and the catches, one line per milestone unlocked, and a plain note when only the time is known. Enter or Esc closes it.</summary>
internal sealed class SessionSummaryWindow : Window
{
    private readonly Button _close;

    internal SessionSummaryWindow(string gameTitle, SessionSummary summary)
    {
        Title = "Session summary";
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 480);

        var tiles = new List<Control> { Ui.StatTile(SessionSummary.Played(summary.Length), "played") };
        if (summary.Battles is > 0)
        {
            // "3 of 4 / battles won" fits the tile; a plain count when none was won (the label never wraps or clips)
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            tiles.Add(summary.BattlesWon is > 0
                ? Ui.StatTile(string.Create(inv, $"{summary.BattlesWon} of {summary.Battles}"), "battles won")
                : Ui.StatTile(summary.Battles.Value.ToString(inv), summary.Battles == 1 ? "battle" : "battles"));
        }

        if (summary.Caught is > 0)
        {
            tiles.Add(Ui.StatTile(summary.Caught.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "caught"));
        }

        var body = new StackPanel { Spacing = 12, Name = "SessionSummaryBody" };
        body.Children.Add(Ui.Muted(gameTitle));
        body.Children.Add(Ui.StatRow([.. tiles]));
        if (summary.Milestones is { Count: > 0 })
        {
            var list = new StackPanel { Spacing = 4, Name = "SessionSummaryMilestones" };
            foreach (var title in summary.Milestones)
            {
                list.Children.Add(Ui.MilestoneLine(title, true));
            }

            body.Children.Add(list);
        }

        if (summary.TimeOnly)
        {
            var note = Ui.Hint("Only the time is shown for this game; battles and catches are not tracked here.");
            note.Name = "SessionSummaryTimeOnly";
            note.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            body.Children.Add(note);
        }

        _close = DialogShell.Primary("Close");
        _close.IsCancel = true;
        _close.Name = "SessionSummaryClose";
        _close.Click += (_, _) => Close();
        Content = DialogShell.Build("Notebook", "Session summary", body, [_close]);
    }

    internal Button CloseButton => _close;
}
