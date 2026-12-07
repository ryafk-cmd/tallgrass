using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V150-3: the Where it came from card on the Vault page, between the Ability and Moves to learn cards. A line with the
/// origin game, label and value rows for place, level, ball and date as recorded, a wrap of chips for each step that brought it here
/// (Pal Park, Poké Transfer, Poké Transporter, Pokémon Bank, Virtual Console, Pokéwalker, Event), a note for what the rows cannot show
/// and a footer naming the generation whose place list named the places.</summary>
internal static class VaultOriginCard
{
    public static StackPanel Build(VaultEntry entry, OriginCard? card, bool reading = false)
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Ui.H3("Where it came from"));
        if (reading || card is null)
        {
            panel.Children.Add(Wrapped(Ui.Text(reading ? $"{entry.SpeciesName} · reading where it came from…" : $"{entry.SpeciesName} · where it came from could not be read.", "small", "muted")));
            return panel;
        }

        panel.Children.Add(Wrapped(Ui.Small($"{card.PokemonName} · from {card.Game}")));
        if (card.Rows.Count > 0)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16, RowSpacing = 8, Name = "VaultOriginRows" };
            for (var i = 0; i < card.Rows.Count; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var label = Ui.Text(card.Rows[i].Label, "small", "muted");
                Grid.SetRow(label, i);
                grid.Children.Add(label);
                var value = Wrapped(Ui.Small(card.Rows[i].Value));
                Grid.SetRow(value, i);
                Grid.SetColumn(value, 1);
                grid.Children.Add(value);
            }

            panel.Children.Add(grid);
        }

        if (card.Route.Count > 0)
        {
            var block = new StackPanel { Spacing = 8, Name = "VaultOriginRoute" };
            block.Children.Add(Ui.Text("How it got here", "tiny", "dimmer"));
            var chips = new WrapPanel();
            foreach (var step in card.Route)
            {
                var chip = new Border { Child = Ui.Small(step), Margin = new Thickness(0, 0, 8, 8) };
                chip.Classes.Add("chip");
                chips.Children.Add(chip);
            }

            block.Children.Add(chips);
            panel.Children.Add(block);
        }

        if (card.Note.Length > 0)
        {
            panel.Children.Add(Wrapped(Ui.Text(card.Note, "small", "muted")));
        }

        if (card.ListGeneration > 0)
        {
            panel.Children.Add(Wrapped(Ui.Text($"Place names from the Gen {card.ListGeneration} games' lists.", "tiny", "muted")));
        }

        return panel;
    }

    private static TextBlock Wrapped(TextBlock block)
    {
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }
}
