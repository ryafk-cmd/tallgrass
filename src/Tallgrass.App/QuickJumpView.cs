using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V119-5: the Quick jump plate (Ctrl+K, or Y on a controller). A search box, the group chips (All, Games, Pages, Settings, Vault),
/// up to <see cref="QuickJumpIndex.MaxRows"/> result rows and a footer. It only lists and asks <c>open</c> to go; the window does the going. Typing
/// stays in the box, so the window steps, opens and closes through <see cref="Step"/>, <see cref="OpenSelected"/> and <see cref="CycleFilter"/>.</summary>
internal sealed class QuickJumpView : Border
{
    private static readonly (string Label, QuickJumpKind? Kind)[] Filters =
    [
        ("All", null), ("Games", QuickJumpKind.Game), ("Pages", QuickJumpKind.Page), ("Settings", QuickJumpKind.Setting), ("Vault", QuickJumpKind.Vault),
    ];

    // A Border subclass is styled by the Border selectors only when it says so.
    protected override Type StyleKeyOverride => typeof(Border);

    private readonly QuickJumpIndex _index;
    private readonly Action<QuickJumpItem> _open;
    private readonly TextBox _box = new() { Name = "QuickJumpBox", PlaceholderText = "Search games, pages, settings, Vault", AcceptsReturn = false };
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly StackPanel _rows = new() { Spacing = 4 };
    private readonly TextBlock _count = Ui.Text("", "caption", "muted");
    private IReadOnlyList<QuickJumpHit> _hits = [];

    internal QuickJumpView(QuickJumpIndex index, Action<QuickJumpItem> open)
    {
        _index = index;
        _open = open;
        Classes.Add("quickjump");
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Avalonia.Thickness(24, 72, 24, 24);
        MaxWidth = 560;
        AutomationProperties.SetName(this, "Quick jump");

        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        footer.Children.Add(Ui.Text("↑↓ choose · Enter open · Tab filter by group · Esc close", "caption", "muted"));
        Grid.SetColumn(_count, 1);
        footer.Children.Add(_count);

        Child = new StackPanel { Spacing = 12, Children = { _box, _chips, _rows, footer } };
        _box.TextChanged += (_, _) => Refresh(resetSelection: true);
        for (var i = 0; i < Filters.Length; i++)
        {
            var at = i;
            var chip = new ToggleButton { Content = Filters[i].Label, Focusable = false };
            chip.Classes.Add("chip");
            chip.Click += (_, _) => SetFilter(at);
            _chips.Children.Add(chip);
        }

        Refresh(resetSelection: true);
    }

    /// <summary>The text in the search box.</summary>
    internal string Query
    {
        get => _box.Text ?? "";
        set
        {
            _box.Text = value;
            Refresh(resetSelection: true); // TextChanged may arrive later than the caller (headless tests), so refresh now as well
        }
    }

    /// <summary>The group chosen with the chips or Tab; null is All.</summary>
    internal QuickJumpKind? Filter => Filters[FilterIndex].Kind;

    internal int FilterIndex { get; private set; }

    internal int SelectedIndex { get; private set; }

    internal IReadOnlyList<QuickJumpHit> Hits => _hits;

    internal void FocusBox() => _box.Focus();

    internal void Step(int by)
    {
        if (_hits.Count == 0)
        {
            return;
        }

        SelectedIndex = (SelectedIndex + by + _hits.Count) % _hits.Count;
        Refresh(resetSelection: false);
    }

    internal void CycleFilter(int by) => SetFilter((FilterIndex + by + Filters.Length) % Filters.Length);

    /// <summary>Opens the chosen row; false when nothing matches.</summary>
    internal bool OpenSelected()
    {
        if (SelectedIndex < 0 || SelectedIndex >= _hits.Count)
        {
            return false;
        }

        _open(_hits[SelectedIndex].Item);
        return true;
    }

    private void SetFilter(int index)
    {
        FilterIndex = index;
        Refresh(resetSelection: true);
    }

    private void Refresh(bool resetSelection)
    {
        _hits = _index.Search(Query, Filter);
        SelectedIndex = resetSelection ? 0 : Math.Min(SelectedIndex, Math.Max(0, _hits.Count - 1));
        for (var i = 0; i < _chips.Children.Count; i++)
        {
            ((ToggleButton)_chips.Children[i]).IsChecked = i == FilterIndex;
        }

        _rows.Children.Clear();
        if (_hits.Count == 0)
        {
            _rows.Children.Add(Ui.Text(Query.Trim().Length == 0 ? "Nothing to show in this group." : $"Nothing matches \"{Query.Trim()}\". Try fewer letters, or another group.", "small", "muted"));
        }

        QuickJumpKind? last = null;
        for (var i = 0; i < _hits.Count; i++)
        {
            var hit = _hits[i];
            if (Filter is null && hit.Item.Kind != last)
            {
                last = hit.Item.Kind;
                _rows.Children.Add(Ui.WithMargin(Ui.Text(GroupName(hit.Item.Kind), "caption", "muted"), 12, i == 0 ? 0 : 8, 0, 0));
            }

            _rows.Children.Add(Row(i, hit));
        }

        _count.Text = _hits.Count == 1 ? "1 result" : $"{_hits.Count} results";
    }

    private Border Row(int index, QuickJumpHit hit)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        grid.Children.Add(Ui.Icon(IconOf(hit.Item.Kind), 20));
        var title = Title(hit);
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        var detail = Ui.Text(hit.Item.Detail, "small", "muted");
        detail.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        detail.MaxWidth = 200;
        Grid.SetColumn(detail, 2);
        grid.Children.Add(detail);
        var row = new Border { Child = grid };
        row.Classes.Add("qjrow");
        row.Classes.Set("sel", index == SelectedIndex);
        row.PointerPressed += (_, e) =>
        {
            SelectedIndex = index;
            OpenSelected();
            e.Handled = true;
        };
        return row;
    }

    /// <summary>The title with the letters the query matched in bold: a run of TextBlocks, since no page may name a font weight.</summary>
    private static StackPanel Title(QuickJumpHit hit)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
        var title = hit.Item.Title;
        var matched = new HashSet<int>(hit.Matched);
        for (var start = 0; start < title.Length;)
        {
            var bold = matched.Contains(start);
            var end = start;
            while (end < title.Length && matched.Contains(end) == bold)
            {
                end++;
            }

            panel.Children.Add(bold ? Ui.Text(title[start..end], "small", "strong") : Ui.Text(title[start..end], "small"));
            start = end;
        }

        return panel;
    }

    private static string GroupName(QuickJumpKind kind) => kind switch
    {
        QuickJumpKind.Game => "Games",
        QuickJumpKind.Page => "Pages",
        QuickJumpKind.Setting => "Settings",
        _ => "Vault",
    };

    private static string IconOf(QuickJumpKind kind) => kind switch
    {
        QuickJumpKind.Game => "Play",
        QuickJumpKind.Page => "SquaresFour",
        QuickJumpKind.Setting => "GearSix",
        _ => "Vault",
    };
}
