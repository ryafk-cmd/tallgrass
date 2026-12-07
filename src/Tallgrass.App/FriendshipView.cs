using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V145-2: Collection > Friendship. Each Pokemon's friendship across the saves and the Vault, with a bar out of 255:
/// those ready to evolve by friendship, those still growing toward it, those at maximum, then everyone else
/// (<see cref="FriendshipFinder"/>). Read once, off the UI thread; changes nothing.</summary>
internal sealed class FriendshipView : StackPanel
{
    private const int MaxRows = 20;

    private readonly StackPanel _result = new() { Spacing = 8 };
    private readonly SpriteImages? _sprites;
    private FriendshipReport? _report;
    private string? _loadError;

    public FriendshipView(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load, SpriteImages? sprites = null)
    {
        _sprites = sprites;
        Spacing = 8;
        Children.Add(Ui.PageHeader("Friendship",
            "How friendly each Pokémon in your saves and the Vault is with you, out of 255, and which ones evolve once it reaches 220. It only reads; nothing is changed."));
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
                return FriendshipFinder.Find(pool, read);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the friendship pool could not be read", ex);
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
            _result.Children.Add(Ui.EmptyState("Heart", "No Pokémon with friendship yet",
                "Friendship starts in Gold, Silver and Crystal. Catch some Pokémon in a Gen 2 or later game and save, or add files to the Vault, then come back."));
            AddNotes(report);
            return;
        }

        _result.Children.Add(Ui.StatRow(
            Ui.StatTile(report.Ready.Count.ToString(CultureInfo.InvariantCulture), "ready to evolve"),
            Ui.StatTile(report.AtMax.Count.ToString(CultureInfo.InvariantCulture), "at maximum friendship"),
            Ui.StatTile(report.Compared.ToString("N0", CultureInfo.InvariantCulture), "Pokémon checked")));

        if (report.Ready.Count > 0)
        {
            _result.Children.Add(Ui.PageSection("Ready to evolve by friendship", [.. Rows(report.Ready)]));
        }

        if (report.Growing.Count > 0)
        {
            _result.Children.Add(Ui.PageSection("Growing toward evolution", [.. Rows(report.Growing)]));
        }

        if (report.AtMax.Count > 0)
        {
            _result.Children.Add(Ui.PageSection("At maximum friendship", [.. Rows(report.AtMax)]));
        }

        if (report.Others.Count > 0)
        {
            _result.Children.Add(Ui.PageSection("Everyone else", [.. Rows(report.Others)]));
        }

        AddNotes(report);
    }

    private void AddNotes(FriendshipReport report)
    {
        if (report.NoFriendship > 0)
        {
            _result.Children.Add(Ui.Hint($"{report.NoFriendship} {(report.NoFriendship == 1 ? "Pokémon is" : "Pokémon are")} not listed: Gen 1 games and eggs have no friendship."));
        }

        if (report.Skipped > 0)
        {
            _result.Children.Add(Ui.Hint($"{report.Skipped} {(report.Skipped == 1 ? "Pokémon is" : "Pokémon are")} not checked: the file could not be read."));
        }
    }

    private List<Control> Rows(IReadOnlyList<FriendshipEntry> list)
    {
        var rows = list.Take(MaxRows).Select(e => (Control)Row(e)).ToList();
        if (list.Count > MaxRows)
        {
            rows.Add(Ui.Small($"and {list.Count - MaxRows} more"));
        }

        return rows;
    }

    private Control Row(FriendshipEntry e)
    {
        var left = new StackPanel { Spacing = 4, Margin = new Avalonia.Thickness(0, 4) };
        left.Children.Add(Ui.Text(SpeciesName.GetSpeciesName((ushort)e.Mon.Species, (int)LanguageID.English), "itemname"));
        var bar = Ui.ProgressRow($"Friendship {e.Friendship} of {FriendshipFinder.Max}", e.Friendship / (double)FriendshipFinder.Max);
        bar.Width = 240; // one track length on every row, so the bars compare (a Left-aligned row would shrink to its label)
        bar.HorizontalAlignment = HorizontalAlignment.Left;
        left.Children.Add(bar);
        foreach (var step in e.Evolutions)
        {
            left.Children.Add(step.Ready ? Ui.Small(step.Text) : Ui.Text($"{step.Text}: {e.ToEvolve} more to go", "small", "muted"));
        }

        var where = Ui.Text(DuplicatesView.Place(e.Mon), "tiny", "dimmer");
        where.TextWrapping = TextWrapping.Wrap;
        left.Children.Add(where);
        // V166-3: keep the slot, so a Gen 4+ row's text lines up with the pictured Gen 1-3 rows above it. V182-4: slot-size icon.
        return SpriteImages.IconCard(_sprites, left, e.Mon.Species, VerticalAlignment.Top);
    }
}
