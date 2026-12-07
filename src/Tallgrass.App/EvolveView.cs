using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V144-3: Collection > Ready to evolve. Pokemon across the saves and the Vault that reached a level evolution, then those
/// waiting on an item, a trade, friendship or another condition (<see cref="EvolveFinder"/>). Read once, off the UI thread; evolves nothing.</summary>
internal sealed class EvolveView : StackPanel
{
    private const int MaxRows = 20;

    private readonly StackPanel _result = new() { Spacing = 8 };
    private readonly SpriteImages? _sprites;
    private EvolveReport? _report;
    private string? _loadError;

    public EvolveView(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load, SpriteImages? sprites = null)
    {
        _sprites = sprites;
        Spacing = 8;
        Children.Add(Ui.PageHeader("Ready to evolve",
            "Pokémon in your saves and the Vault that have reached their evolution level, and those waiting on a stone, a trade or friendship. It only reads; nothing is evolved."));
        Children.Add(_result);
        Render();
        Ready = LoadAsync(load);
    }

    /// <summary>Completes (on the UI thread) once the page shows its lists or the reason it cannot.</summary>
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
                return EvolveFinder.Find(pool, read);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the ready-to-evolve pool could not be read", ex);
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
            _result.Children.Add(Ui.EmptyState("ArrowFatLinesUp", "No Pokémon yet",
                "Catch some Pokémon and save, or add files to the Vault, then come back. This page reads your saves and the Vault."));
            return;
        }

        _result.Children.Add(Ui.StatRow(
            Ui.StatTile(report.Ready.Count.ToString(CultureInfo.InvariantCulture), "ready to evolve"),
            Ui.StatTile(report.Waiting.Count.ToString(CultureInfo.InvariantCulture), "need an item, trade or friendship"),
            Ui.StatTile(report.Compared.ToString("N0", CultureInfo.InvariantCulture), "Pokémon checked")));

        if (report.Ready.Count == 0 && report.Waiting.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("MagnifyingGlass", "Nothing to evolve yet",
                "None of your Pokémon has reached its evolution level, and none waits on a stone, a trade or friendship."));
        }

        if (report.Ready.Count > 0)
        {
            _result.Children.Add(Ui.PageSection("Ready now", [.. Rows(report.Ready)]));
        }

        if (report.Waiting.Count > 0)
        {
            _result.Children.Add(Ui.PageSection("Needs an item, a trade or friendship", [.. Rows(report.Waiting)]));
        }

        if (report.Skipped > 0)
        {
            _result.Children.Add(Ui.Hint($"{report.Skipped} {(report.Skipped == 1 ? "Pokémon is" : "Pokémon are")} not checked: the file could not be read."));
        }
    }

    private List<Control> Rows(IReadOnlyList<EvolveCandidate> list)
    {
        var rows = list.Take(MaxRows).Select(c => (Control)Row(c)).ToList();
        if (list.Count > MaxRows)
        {
            rows.Add(Ui.Small($"and {list.Count - MaxRows} more"));
        }

        return rows;
    }

    private Control Row(EvolveCandidate c)
    {
        var left = new StackPanel { Spacing = 4, Margin = new Avalonia.Thickness(0, 4) };
        // Species as an item name (as in the Vault), steps one step lighter: ready in the body colour, waiting muted (V144-7 review).
        left.Children.Add(Ui.Text(SpeciesName.GetSpeciesName((ushort)c.Mon.Species, (int)LanguageID.English), "itemname"));
        foreach (var step in c.Steps)
        {
            left.Children.Add(step.Ready ? Ui.Small(step.Text) : Ui.Text(step.Text, "small", "muted"));
        }

        var where = Ui.Text(DuplicatesView.Place(c.Mon), "tiny", "dimmer");
        where.TextWrapping = TextWrapping.Wrap;
        left.Children.Add(where);
        return SpriteImages.IconCard(_sprites, left, c.Mon.Species, VerticalAlignment.Top); // V166-3: one text edge; V182-4: slot-size icon
    }
}
