using System.Globalization;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V144-4: Collection > Ball collection. Each Poke Ball the player's games can hold, with the species owned in it across
/// the saves and the Vault (<see cref="BallTracker"/>), then the balls not used yet. No ball art ships: V145-1 shows each Gen 3 ball's
/// bag icon read from the player's own Emerald, FireRed or LeafGreen, and names later balls in text; each species shows its shared box
/// icon. Read once, off the UI thread; changes nothing.</summary>
internal sealed class BallsView : StackPanel
{
    private const int MaxSpecies = 60;
    private const int ChipWidth = 176;

    private readonly StackPanel _result = new() { Spacing = 8 };
    private readonly SpriteImages? _sprites;
    private BallReport? _report;
    private string? _loadError;

    public BallsView(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load, SpriteImages? sprites = null)
    {
        _sprites = sprites;
        Spacing = 8;
        Children.Add(Ui.PageHeader("Ball collection",
            "Which species you own in each kind of Poké Ball, from the ball stored on each Pokémon in your saves and the Vault (Gen 3 and later). It only reads."));
        Children.Add(_result);
        Render();
        Ready = LoadAsync(load);
    }

    /// <summary>Completes (on the UI thread) once the page shows its grid or the reason it cannot.</summary>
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
                return BallTracker.Build(pool, read);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the ball collection pool could not be read", ex);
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
            _result.Children.Add(Ui.EmptyState("CirclesFour", "No Pokémon yet",
                "Catch some Pokémon and save, or add files to the Vault, then come back. This page reads your saves and the Vault."));
            return;
        }

        if (report.Balls.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("MagnifyingGlass", "No balls to show",
                "Your Pokémon all come from Game Boy and Game Boy Color games, which do not store the ball a Pokémon was caught in. Pokémon from Ruby, Sapphire, Emerald and later games show here."));
            return;
        }

        var used = report.Used.ToList();
        _result.Children.Add(Ui.StatRow(
            Ui.StatTile($"{used.Count.ToString(CultureInfo.InvariantCulture)} of {report.Balls.Count.ToString(CultureInfo.InvariantCulture)}", "balls used"),
            Ui.StatTile(report.Pairs.ToString("N0", CultureInfo.InvariantCulture), "species and ball pairs"),
            Ui.StatTile(report.Compared.ToString("N0", CultureInfo.InvariantCulture), "Pokémon checked")));

        foreach (var ball in used)
        {
            var heading = Ui.H3($"{ball.Name} · {ball.Species.Count.ToString(CultureInfo.InvariantCulture)} species");
            _result.Children.Add(Ui.PageSection(SpriteImages.WithBall(_sprites, heading, ball.Ball, iconSlot: true), [.. Chips(ball)]));
        }

        var unused = report.Unused.ToList();
        if (unused.Count > 0)
        {
            // One pill per ball, not a comma run, so the missing balls scan like a checklist (V144-7 review).
            var pills = new WrapPanel();
            foreach (var ball in unused)
            {
                var pill = new Border { Child = SpriteImages.WithBall(_sprites, Ui.Text(ball.Name, "small", "muted"), ball.Ball), Margin = new Avalonia.Thickness(0, 0, 8, 8) };
                pill.Classes.Add("chip");
                pills.Children.Add(pill);
            }

            _result.Children.Add(Ui.PageSection("Not used yet", pills));
        }

        var notes = new List<string>();
        if (report.NoBall > 0)
        {
            notes.Add($"{report.NoBall} Game Boy {(report.NoBall == 1 ? "Pokémon is" : "Pokémon are")} not counted: those games store no ball.");
        }

        if (report.Skipped > 0)
        {
            notes.Add($"{report.Skipped} {(report.Skipped == 1 ? "Pokémon is" : "Pokémon are")} not counted: the file could not be read or holds no ball.");
        }

        foreach (var note in notes)
        {
            _result.Children.Add(Ui.Hint(note));
        }
    }

    private List<Control> Chips(BallRow ball)
    {
        var wrap = new WrapPanel { ItemWidth = ChipWidth };
        foreach (var s in ball.Species.Take(MaxSpecies))
        {
            var text = s.Copies.Count > 1 ? $"{s.Name} ×{s.Copies.Count.ToString(CultureInfo.InvariantCulture)}" : s.Name;
            var label = Ui.Text(text, "small");
            label.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            var chip = SpriteImages.WithIcon(_sprites, label, s.Species, keepSlot: true);
            chip.Margin = new Avalonia.Thickness(0, 4);
            ToolTip.SetTip(chip, string.Join("\n", s.Copies.Select(DuplicatesView.Place)));
            wrap.Children.Add(chip);
        }

        List<Control> rows = [wrap];
        if (ball.Species.Count > MaxSpecies)
        {
            rows.Add(Ui.Small($"and {ball.Species.Count - MaxSpecies} more"));
        }

        return rows;
    }
}
