using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V132-2: the Journal page's Badges section: the local badges (<see cref="LocalBadges"/>) in groups of three
/// columns, each a diamond (lit when earned, the same mark as the game page's journey strip), its name, and one detail line:
/// when and where it was earned, or how close the best game is, with a thin bar for the countable ones.</summary>
internal static class JournalBadgesView
{
    public const int Columns = 3;

    public static Border Build(IReadOnlyList<LocalBadge> badges)
    {
        var rows = new List<Control>();
        var earned = badges.Count(b => b.Earned);
        rows.Add(Ui.Text(earned == 0
            ? "None earned yet. They come from what you play: a badge, the Hall of Fame, a shiny, the hours you put in."
            : LocalBadges.Summary(badges), "small", "muted"));
        foreach (var group in badges.GroupBy(b => b.Group))
        {
            rows.Add(Ui.WithMargin(Ui.Strong(group.Key), 0, 8, 0, 0));
            var grid = new UniformGrid { Columns = Columns, HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var badge in group)
            {
                grid.Children.Add(Tile(badge));
            }

            rows.Add(grid);
        }

        return Ui.PageSection("Badges", [.. rows]);
    }

    private static Grid Tile(LocalBadge badge)
    {
        var diamond = new Border { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 8, 12, 0), Name = "Diamond" + badge.Id };
        diamond.Classes.Add("badge");
        diamond.Classes.Add(badge.Earned ? "earned" : "locked");
        var text = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 12), Name = "Badge-" + badge.Id };
        var title = Ui.Text(badge.Title, badge.Earned ? "strong" : "muted");
        title.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        text.Children.Add(title);
        var detail = Ui.Text(badge.Detail, "tiny", "dimmer");
        detail.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        text.Children.Add(detail);
        if (!badge.Earned && badge.Fraction > 0)
        {
            text.Children.Add(Bar(badge.Fraction));
        }

        var tile = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        tile.Children.Add(diamond);
        Grid.SetColumn(text, 1);
        tile.Children.Add(text);
        ToolTip.SetTip(tile, badge.Meaning);
        return tile;
    }

    private static Grid Bar(double fraction)
    {
        var filled = Math.Clamp(fraction, 0, 1);
        var bar = new Grid { Height = 4, ColumnDefinitions = new ColumnDefinitions(), HorizontalAlignment = HorizontalAlignment.Stretch };
        bar.ColumnDefinitions.Add(new ColumnDefinition(filled, GridUnitType.Star));
        bar.ColumnDefinitions.Add(new ColumnDefinition(1 - filled, GridUnitType.Star));
        var track = new Border { IsHitTestVisible = false };
        track.Classes.Add("bartrack");
        Grid.SetColumnSpan(track, 2);
        var fill = new Border { IsHitTestVisible = false };
        fill.Classes.Add("bar");
        bar.Children.Add(track);
        bar.Children.Add(fill);
        return bar;
    }
}
