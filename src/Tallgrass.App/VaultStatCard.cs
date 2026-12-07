using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V147-3: the Stats card on the Vault page. One grid for every row so the columns line up: stat name, the stat now, a
/// bar of its IV out of the top IV (V147-6), the IV, the range, and a Max / Good / Low chip. V149-2: a Gen 7 hyper-trained stat shows
/// "12 → 31" and a Trained chip, and a Bottle Cap line under the rows names the trained stats and those a cap could still lift.</summary>
internal static class VaultStatCard
{
    // V151-2: characteristic = the Comfort line "Characteristic: ..." under the header (Gen 4+ only; the card carries null before that).
    public static StackPanel Build(VaultEntry entry, StatCard? card, bool reading = false, bool characteristic = false)
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Ui.H3("Stats"));
        if (reading || card is null)
        {
            panel.Children.Add(Wrapped(Ui.Text(reading ? $"{entry.SpeciesName} · reading its stats…" : $"{entry.SpeciesName} · its stats could not be read.", "small", "muted")));
            return panel;
        }

        panel.Children.Add(Ui.Small(Header(card)));
        if (characteristic && card.Characteristic is { } trait)
        {
            var line = Wrapped(Ui.Small("Characteristic: " + trait));
            line.Name = "VaultCharacteristic";
            ToolTip.SetTip(line, "The Characteristic names the stat with the highest IV and hints at how high it is (the same line the in-game Pokémon summary shows).");
            panel.Children.Add(line);
        }

        panel.Children.Add(Rows(card));
        if (card.BottleCapNote is { } bottleCap)
        {
            var line = Wrapped(Ui.Small(bottleCap));
            line.Name = "VaultBottleCapNote";
            panel.Children.Add(line);
        }

        panel.Children.Add(Wrapped(Ui.Text(card.Note, "tiny", "muted")));
        return panel;
    }

    /// <summary>"Garchomp · Level 78 · Adamant (+Attack, −Sp. Atk) · 3 good, 3 low".</summary>
    private static string Header(StatCard card)
    {
        var parts = new List<string> { card.PokemonName, "Level " + N(card.Level) };
        if (card.NatureName is { } nature)
        {
            var up = card.Lines.FirstOrDefault(l => l.Nature > 0);
            var down = card.Lines.FirstOrDefault(l => l.Nature < 0);
            parts.Add(up is null || down is null ? nature + " (no stat change)" : $"{nature} (+{up.Name}, −{down.Name})");
        }

        parts.Add(card.Summary);
        return string.Join(" · ", parts);
    }

    private static Grid Rows(StatCard card)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto,Auto"), ColumnSpacing = 16, RowSpacing = 12, Name = "VaultStatRows" };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Add(grid, Ui.Text("Stat", "tiny", "dimmer"), 0, 0);
        Add(grid, Ui.Text("Now", "tiny", "dimmer"), 0, 1);
        Add(grid, Ui.Text(card.IvWord, "tiny", "dimmer"), 0, 3);
        Add(grid, Ui.Text("Range", "tiny", "dimmer"), 0, 4);
        for (var i = 0; i < card.Lines.Count; i++)
        {
            var l = card.Lines[i];
            var row = i + 1;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Add(grid, Ui.Small(l.Name), row, 0);
            var now = Ui.Strong(N(l.Value));
            now.HorizontalAlignment = HorizontalAlignment.Right;
            Add(grid, now, row, 1);
            var bar = Ui.Bar(l.Fill);
            bar.MinWidth = 96;
            Add(grid, bar, row, 2);
            Add(grid, Ui.Text(l.HyperTrained ? $"{N(l.Iv)} → {N(l.MaxIv)}" : $"{N(l.Iv)} of {N(l.MaxIv)}", "small", "muted"), row, 3);
            Add(grid, Ui.Text($"{N(l.Min)} to {N(l.Max)}", "small", "muted"), row, 4);
            var word = Ui.Tiny(l.VerdictText);
            word.HorizontalAlignment = HorizontalAlignment.Center;
            var chip = new Border { Child = word, MinWidth = 80 }; // V149-2: 80 fits "Trained", so every chip is one width, word centred
            chip.Classes.Add("chip");
            if (l.HyperTrained)
            {
                chip.Classes.Add("trained");
            }
            else if (l.Verdict == StatVerdict.Max)
            {
                chip.Classes.Add("owned");
            }

            ToolTip.SetTip(chip, l.HyperTrained ? $"{l.Name} was hyper trained with a Bottle Cap: it counts as {N(l.MaxIv)}; its own {card.IvWord} is {N(l.Iv)}."
                : l.Verdict == StatVerdict.Max ? $"{l.Name} has the top {card.IvWord}: no higher stat at this level."
                : l.BelowBest == 0 ? $"{l.Name} is already at its best at this level; the lower {card.IvWord} shows as it levels up."
                : $"{l.Name} is {N(l.BelowBest)} below its best at this level.");
            Add(grid, chip, row, 5);
        }

        return grid;
    }

    private static void Add(Grid grid, Control control, int row, int column)
    {
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static TextBlock Wrapped(TextBlock block)
    {
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}
