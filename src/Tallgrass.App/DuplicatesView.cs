using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V144-2: Collection > Duplicate finder. Lists every Pokemon held more than once across the saves and the Vault (same species,
/// OT, trainer ID and IVs, <see cref="DuplicateFinder"/>) with where each copy lives. Read once, off the UI thread; never changes a save.</summary>
internal sealed class DuplicatesView : StackPanel
{
    private const int MaxGroups = 20;

    private readonly StackPanel _result = new() { Spacing = 8 };
    private readonly SpriteImages? _sprites;
    private readonly Action<string, string>? _compare;
    private DuplicateReport? _report;
    private string? _loadError;

    public DuplicatesView(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load, SpriteImages? sprites = null,
        Action<string, string>? compare = null)
    {
        _sprites = sprites;
        _compare = compare;
        Spacing = 8;
        Children.Add(Ui.PageHeader("Duplicate finder",
            "Pokémon you hold more than once in your saves and the Vault: same species, trainer, ID and IVs. It only reads; it never changes a save."));
        Children.Add(_result);
        Render();
        Ready = LoadAsync(load);
    }

    /// <summary>Completes (on the UI thread) once the page shows its groups or the reason it cannot.</summary>
    internal Task Ready { get; }

    /// <summary>Test seam: every text on the result area.</summary>
    internal IReadOnlyList<string> ResultTexts => [.. _result.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    private async Task LoadAsync(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load)
    {
        try
        {
            _report = await Task.Run(() =>
            {
                var (pool, read) = load();
                return DuplicateFinder.Find(pool, read);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the duplicate finder pool could not be read", ex);
            _loadError = "Your Pokémon could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats.";
        }

        Render();
    }

    private void Render()
    {
        _result.Children.Clear();
        if (_loadError is not null)
        {
            _result.Children.Add(Ui.Error(_loadError));
            return;
        }

        if (_report is not { } report)
        {
            _result.Children.Add(Ui.Loading("Reading your saves and the Vault..."));
            return;
        }

        if (report.Compared == 0)
        {
            _result.Children.Add(Ui.EmptyState("Users", "No Pokémon yet",
                "Catch some Pokémon and save, or add files to the Vault, then come back. The finder reads your saves and the Vault."));
            return;
        }

        _result.Children.Add(Ui.StatRow(
            Ui.StatTile(report.Groups.Count.ToString(CultureInfo.InvariantCulture), "Pokémon held twice or more"),
            Ui.StatTile(report.Extra.ToString(CultureInfo.InvariantCulture), report.Extra == 1 ? "extra copy" : "extra copies"),
            Ui.StatTile(report.Compared.ToString("N0", CultureInfo.InvariantCulture), "Pokémon compared")));

        if (report.Groups.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("MagnifyingGlass", "No duplicates",
                "Every Pokémon in your saves and the Vault is held once. A copy counts only when species, trainer, ID and all six IVs match."));
        }
        else
        {
            var cards = report.Groups.Take(MaxGroups).Select(g => (Control)Group(g)).ToList();
            if (report.Groups.Count > MaxGroups)
            {
                cards.Add(Ui.Small($"and {report.Groups.Count - MaxGroups} more"));
            }

            _result.Children.Add(Ui.PageSection("Held more than once", [.. cards]));
        }

        if (report.Skipped > 0)
        {
            _result.Children.Add(Ui.Hint($"{report.Skipped} {(report.Skipped == 1 ? "Pokémon is" : "Pokémon are")} not compared: the file could not be read."));
        }
    }

    /// <summary>Where one copy lives, without the species the group name already says: "Emerald, Box 1, slot 3 · Lv12".</summary>
    internal static string Place(TeamPoolMon copy)
    {
        var h = copy.Holding;
        var spot = h.VaultFile is null && h.Spot.Length > 0 ? $"{h.Where}, {h.Spot}" : h.Where;
        return spot + (h.Level > 0 ? $" · Lv{h.Level}" : "") + (h.Legal ? "" : " · flagged");
    }

    private Control Group(DuplicateGroup g)
    {
        // The species leads as an item name (as in the Vault) with its copy count beside it, so a group scans by name (V144-7 review).
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(Ui.Text(g.Name, "itemname"));
        var count = Ui.Text($"{g.Copies.Count} copies", "small", "muted");
        count.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(count);
        var left = new StackPanel { Spacing = 4 };
        left.Children.Add(head);
        left.Children.Add(Ui.Text(g.Identity, "tiny", "dimmer"));
        // V146-1: with three or more copies each line is numbered, so "Compare 1 and 2" says which two it opens.
        var numbered = _compare is not null && g.Copies.Count > 2;
        for (var i = 0; i < g.Copies.Count; i++)
        {
            var where = Ui.Text((numbered ? $"{i + 1}. " : "") + Place(g.Copies[i]), "small", "muted");
            where.TextWrapping = TextWrapping.Wrap;
            left.Children.Add(where);
        }

        var row = SpriteImages.WithIcon(_sprites, left, g.Species, VerticalAlignment.Top, keepSlot: true); // V166-3: one text edge
        row.Margin = new Avalonia.Thickness(0, 4);
        if (_compare is null || g.Copies.Count < 2)
        {
            return row;
        }

        // V145-3: Compare opens the two first copies side by side (Comfort, pokemon-compare; the window passes it only with Comfort on).
        var compare = Ui.CompactButton(numbered ? "Compare 1 and 2" : "Compare");
        compare.Name = "DuplicatesCompareButton";
        compare.VerticalAlignment = VerticalAlignment.Top;
        Avalonia.Automation.AutomationProperties.SetName(compare,
            numbered ? $"Compare copies 1 and 2 of {g.Copies.Count} of {g.Name}" : $"Compare two copies of {g.Name}");
        ToolTip.SetTip(compare, numbered
            ? "See copies 1 and 2 side by side, differences marked. Pick any two on the Compare page."
            : "See the two copies side by side, differences marked.");
        var (a, b) = (g.Copies[0].Key, g.Copies[1].Key);
        compare.Click += (_, _) => _compare(a, b);
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        line.Children.Add(row);
        Grid.SetColumn(compare, 1);
        line.Children.Add(compare);
        return line;
    }
}
