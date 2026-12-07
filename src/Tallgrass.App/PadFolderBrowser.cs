using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-17 step 3: Big Picture's pad-friendly folder browser for Add games, drawn like <see cref="TvView"/> (a 1920x1080
/// design in a Viewbox, Dark, High contrast kept). Title and the folder shown top-left, then up to <see cref="VisibleRows"/> large rows
/// (88 px, the 32/40 name type) of the <see cref="FolderBrowser"/> model in the left column, the picked one with the accent ring; the right
/// column (V200-19 C2) lists the consoles and file types Tallgrass picks up; prompts bottom-right. Up/Down
/// move, A opens a folder or (on "Use this folder") chooses it, B goes up a level and leaves from the places list. The window drives it
/// through <see cref="Step"/>, <see cref="Accept"/> and <see cref="Back"/>.</summary>
internal sealed class PadFolderBrowser : Viewbox
{
    internal const int VisibleRows = 7;
    private const double RowHeight = 88;

    private readonly Action<string> _chosen;
    private readonly Action _leave;
    private readonly Grid _root = new() { Width = 1920, Height = 1080, ClipToBounds = true, Name = "PadBrowserRoot" };
    private readonly TextBlock _where = Ui.Text("", "tvline");
    private readonly TextBlock _problem = Ui.Text("", "tvlabel");
    private readonly StackPanel _rows = new() { Spacing = 8, Name = "PadBrowserRows" };
    private readonly StackPanel _legend = new() { Orientation = Orientation.Horizontal, Spacing = 48, Margin = new Thickness(0, 0, 96, 40), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right, Name = "PadBrowserLegend" };

    public PadFolderBrowser(FolderBrowser model, Action<string> chosen, Action leave)
    {
        Model = model;
        _chosen = chosen;
        _leave = leave;
        Stretch = Stretch.Uniform;
        _root.Bind(Panel.BackgroundProperty, _root.GetResourceObservable("TgBackBrush"));
        var scope = new ThemeVariantScope { RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark, Child = _root };
        Child = scope;
        ActualThemeVariantChanged += (_, _) => scope.RequestedThemeVariant =
            ActualThemeVariant == TgThemeVariants.HighContrast ? TgThemeVariants.HighContrast : Avalonia.Styling.ThemeVariant.Dark;

        var head = new StackPanel { Spacing = 16, Margin = new Thickness(96, 96, 96, 0), VerticalAlignment = VerticalAlignment.Top };
        head.Children.Add(Ui.Text("Add games", "tvtitle"));
        _where.TextTrimming = TextTrimming.CharacterEllipsis;
        head.Children.Add(_where);
        _problem.Name = "PadBrowserProblem";
        head.Children.Add(_problem);
        _root.Children.Add(head);

        // V200-19 C2 (look rules 8 and 12): the page uses its width with purpose. The folder rows (the one primary action: the picked row
        // carries the accent ring) fill the left column; the right column says what Tallgrass picks up, as headings plus lines on the
        // ground (no card). The two columns span the page between its 96 px margins.
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,96,576"), Margin = new Thickness(96, 320, 96, 0), VerticalAlignment = VerticalAlignment.Top, Name = "PadBrowserBody" };
        _rows.VerticalAlignment = VerticalAlignment.Top;
        body.Children.Add(_rows);
        var aside = Aside();
        Grid.SetColumn(aside, 2);
        body.Children.Add(aside);
        _root.Children.Add(body);

        _root.Children.Add(_legend);
        Refresh();
    }

    internal FolderBrowser Model { get; private set; }

    /// <summary>The right column: the consoles Tallgrass plays and the file types it picks up (from <see cref="LibraryImportBatch"/>),
    /// then how a folder is chosen.</summary>
    private static StackPanel Aside()
    {
        var aside = new StackPanel { Spacing = 48, Name = "PadBrowserAside" };
        var finds = new StackPanel { Spacing = 16 };
        finds.Children.Add(Ui.Text("Games it finds", "tvheading"));
        var systems = new StackPanel();
        foreach (var system in Enum.GetValues<GameSystem>().Where(s => s != GameSystem.Unknown))
        {
            systems.Children.Add(Ui.Text(system.DisplayName(), "tvline", "tvitem"));
        }

        finds.Children.Add(systems);
        finds.Children.Add(Ui.Text("Files: " + string.Join(" ", LibraryImportBatch.PickerExtensions), "tvline", "tvnote"));
        aside.Children.Add(finds);

        var how = new StackPanel { Spacing = 16 };
        how.Children.Add(Ui.Text("How it works", "tvheading"));
        how.Children.Add(Ui.Text("Open a place, then a folder, and choose Use this folder. Tallgrass adds every game in it, sub-folders too.", "tvline", "tvnote"));
        aside.Children.Add(how);
        return aside;
    }

    /// <summary>Test-only: the right column's text, top to bottom.</summary>
    internal IReadOnlyList<string> AsideTexts => [.. _root.GetLogicalDescendants().OfType<StackPanel>().First(p => p.Name == "PadBrowserAside")
        .GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>Test-only: the rows' names as shown, top to bottom, and which of them is picked.</summary>
    internal IReadOnlyList<string> RowNames => [.. _rows.Children.OfType<Button>().Select(RowText)];

    internal string PickedRow => _rows.Children.OfType<Button>().FirstOrDefault(b => b.Classes.Contains("sel")) is { } picked ? RowText(picked) : "";

    private static string RowText(Button row) => (row.Content as Border)?.Child is TextBlock { Text: { } text } ? text : "";

    internal string WhereText => _where.Text ?? "";

    internal string ProblemText => _problem.Text ?? "";

    /// <summary>The prompts, left to right; inside a folder X chooses it from any row (V200-17 step 4).</summary>
    private IEnumerable<(string[] Keys, string Caption)> Prompts()
    {
        yield return (["A"], "Open or choose");
        if (Model.Folder is not null)
        {
            yield return (["X"], "Use this folder");
        }

        yield return (["B"], "Up a level");
    }

    /// <summary>Test-only: the prompt captions, left to right.</summary>
    internal IReadOnlyList<string> LegendTexts => [.. _legend.Children.OfType<StackPanel>().Select(i => i.Children.OfType<TextBlock>().Last().Text ?? "")];

    /// <summary>X on the pad: chooses the folder shown, whichever row is picked. Does nothing on the places list.</summary>
    internal bool UseShownFolder()
    {
        if (Model.Folder is not { } folder)
        {
            return false;
        }

        _chosen(folder);
        return true;
    }

    /// <summary>D-pad Up (-1) and Down (+1).</summary>
    internal void Step(int by)
    {
        Model = Model.Move(by);
        Refresh();
    }

    /// <summary>A or Enter: opens the picked folder, or on "Use this folder" hands the folder to the import.</summary>
    internal void Accept()
    {
        if (Model.Choice is { } folder)
        {
            _chosen(folder);
            return;
        }

        Model = Model.Enter();
        Refresh();
    }

    /// <summary>B or Esc: up a level; from the places list, back to Big Picture.</summary>
    internal void Back()
    {
        if (Model.Folder is null)
        {
            _leave();
            return;
        }

        Model = Model.Up();
        Refresh();
    }

    private void Refresh()
    {
        _where.Text = Model.Folder ?? "Pick a place, then a folder of games.";
        _problem.Text = Model.Problem;
        _problem.IsVisible = Model.Problem.Length > 0;
        _legend.Children.Clear();
        foreach (var (keys, caption) in Prompts())
        {
            _legend.Children.Add(TvView.LegendItem(keys, caption));
        }

        _rows.Children.Clear();
        var rows = Model.Rows;
        var first = Math.Clamp(Model.Index - VisibleRows / 2, 0, Math.Max(0, rows.Count - VisibleRows));
        for (var i = first; i < rows.Count && i < first + VisibleRows; i++)
        {
            var row = rows[i];
            var on = i == Model.Index;
            var name = Ui.Text(row.Name, "tvcardname");
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Classes.Set("sel", on);
            var face = new Border { Child = name };
            face.Classes.Add("tvrowface");
            face.Classes.Set("tvrowuse", row.UseThis);
            var button = new Button { Content = face, Height = RowHeight, HorizontalAlignment = HorizontalAlignment.Stretch, Name = "PadBrowserRow" + i };
            button.Classes.Add("tvrow");
            button.Classes.Set("sel", on);
            AutomationProperties.SetName(button, row.UseThis ? "Use this folder: " + row.Path : "Open " + row.Name);
            var at = i;
            button.Click += (_, _) =>
            {
                if (at != Model.Index)
                {
                    Model = Model.Move(at - Model.Index);
                    Refresh();
                    return;
                }

                Accept();
            };
            _rows.Children.Add(button);
        }

        if (rows.Count == 0)
        {
            _rows.Children.Add(Ui.Text("No places found.", "tvline"));
        }
    }
}
