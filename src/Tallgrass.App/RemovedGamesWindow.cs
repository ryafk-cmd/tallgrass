using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V182-3 (plans/V182-1.md part 2): the games taken out of the library, newest first, each with Restore. Restore is off,
/// with the reason, when the game file is gone. The last restore leaves the empty state. Esc and Close shut it.</summary>
internal sealed class RemovedGamesWindow : Window
{
    /// <summary>Above this the list scrolls instead of growing the dialog past the screen.</summary>
    private const double ListMaxHeight = 432;

    private readonly Func<RemovedGameRow, Task<bool>> _restore;
    private readonly List<RemovedGameRow> _rows;
    private bool _restoring;
    /// <summary>The bottom margin keeps the last card's shadow inside the scroller, which clipped it flat (V182-3 shots).</summary>
    private readonly StackPanel _list = new() { Spacing = 8, Name = "RemovedGamesList", Margin = new Avalonia.Thickness(0, 0, 0, 8) };
    private readonly TextBlock _empty = Ui.Text("No removed games. Games you remove from the library show here, so you can put them back.");

    /// <param name="restore">Puts the row's games back and rebuilds the tiles; true when the row may leave the list.</param>
    internal RemovedGamesWindow(IReadOnlyList<RemovedGameRow> rows, Func<RemovedGameRow, Task<bool>> restore)
    {
        _rows = [.. rows];
        _restore = restore;
        Title = "Removed games";
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 560);

        _empty.Name = "RemovedGamesEmpty";
        _empty.TextWrapping = TextWrapping.Wrap;
        var scroller = new ScrollViewer { Content = _list, MaxHeight = ListMaxHeight, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var body = new StackPanel { Spacing = 8, Children = { _empty, scroller } };
        var close = DialogShell.Ghost("Close");
        close.Name = "RemovedGamesCloseButton";
        close.IsDefault = true;
        close.Click += (_, _) => Close();

        // DialogShell.Style blanks Title, so the heading is passed as text (S1024).
        Content = DialogShell.Build("SquaresFour", "Removed games", body, [close]);
        Fill();
    }

    /// <summary>The rows still shown, newest first.</summary>
    internal IReadOnlyList<RemovedGameRow> Rows => _rows;

    /// <summary>True when nothing is left to restore and the empty line shows.</summary>
    internal bool ShowsEmptyState => _empty.IsVisible;

    /// <summary>The Restore button of row <paramref name="index"/> (tests read its state and tooltip).</summary>
    internal Button RestoreButton(int index) => _list.Children[index].GetLogicalDescendants().OfType<Button>().Single();

    /// <summary>What Restore on row <paramref name="index"/> does: the games go back, the row leaves the list.</summary>
    internal async Task RestoreAsync(int index)
    {
        var row = _rows[index];
        if (!row.CanRestore || _restoring)
        {
            return;
        }

        // One restore at a time: two Undo calls at once could both rewrite library.json and lose one (V182-6 review minor 1).
        _restoring = true;
        for (var i = 0; i < _rows.Count; i++)
        {
            RestoreButton(i).IsEnabled = false;
        }

        try
        {
            if (await _restore(row))
            {
                _rows.Remove(row);
            }
        }
        finally
        {
            _restoring = false;
            Fill();
        }
    }

    private void Fill()
    {
        _list.Children.Clear();
        for (var i = 0; i < _rows.Count; i++)
        {
            _list.Children.Add(BuildRow(_rows[i], i));
        }

        _empty.IsVisible = _rows.Count == 0;
        _list.IsVisible = _rows.Count > 0;
    }

    private Border BuildRow(RemovedGameRow row, int index)
    {
        var icon = new Border { Child = Ui.Icon("GameController", 24), VerticalAlignment = VerticalAlignment.Center };
        icon.Classes.Add("hubicon");
        ((Control)icon.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((Control)icon.Child).VerticalAlignment = VerticalAlignment.Center;

        var title = Ui.Strong(row.Main.Title);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(title, row.Main.Title);
        var meta = string.Join(" · ", new[] { row.ConsoleLabel, row.WhenLine, RemovedGames.OlderLine(row.OlderVersions) }.Where(s => s.Length > 0));
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { title, Ui.Hint(meta) } };
        if (row.Why is { } why)
        {
            var reason = Ui.Hint(why);
            reason.Classes.Add("warn");
            reason.TextWrapping = TextWrapping.Wrap;
            reason.Name = "RemovedGameWhy" + index;
            text.Children.Add(reason);
        }

        var restore = DialogShell.Primary("Restore", isDefault: false);
        restore.Name = "RestoreRemoved" + index;
        restore.VerticalAlignment = VerticalAlignment.Center;
        restore.IsEnabled = row.CanRestore;
        if (row.Why is { } tip)
        {
            ToolTip.SetTip(restore, tip);
            ToolTip.SetShowOnDisabled(restore, true);
        }

        var at = index;
        restore.Click += (_, _) => CrashNet.SafeAsync(() => RestoreAsync(at));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Grid.SetColumn(restore, 2);
        grid.Children.Add(restore);
        var card = new Border { Child = grid, Name = "RemovedGameRow" + index };
        card.Classes.Add("card");
        return card;
    }
}
