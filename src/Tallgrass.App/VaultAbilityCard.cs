using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V150-2: the Ability card on the Vault page, between the Stats and Moves to learn cards. A line with the held ability
/// (and "Hidden ability" when it is one), a wrap of chips for every ability the species can have (the held one on the accent edge), then
/// what an Ability Capsule would do and the Ability Patch named, and a footer naming the game whose table answered.</summary>
internal static class VaultAbilityCard
{
    public static StackPanel Build(VaultEntry entry, AbilityCard? card, bool reading = false)
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Ui.H3("Ability"));
        if (reading || card is null)
        {
            panel.Children.Add(Wrapped(Ui.Text(reading ? $"{entry.SpeciesName} · reading its ability…" : $"{entry.SpeciesName} · its ability could not be read.", "small", "muted")));
            return panel;
        }

        if (card.Generation <= 2)
        {
            panel.Children.Add(Wrapped(Ui.Small($"{card.PokemonName} · no ability")));
            panel.Children.Add(Wrapped(Ui.Text(card.Note, "tiny", "muted")));
            return panel;
        }

        panel.Children.Add(Wrapped(Ui.Small(card.Hidden ? $"{card.PokemonName} · {card.Ability} · Hidden ability" : $"{card.PokemonName} · {card.Ability}")));
        if (card.Options.Count > 0)
        {
            var block = new StackPanel { Spacing = 8, Name = "VaultAbilityOptions" };
            block.Children.Add(Ui.Text(card.Options.Count == 1 ? "Its species has one ability" : "Its species can have", "tiny", "dimmer"));
            var chips = new WrapPanel();
            foreach (var option in card.Options)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                content.Children.Add(Ui.Small(option.Name));
                var slot = Ui.Text(option.Held ? $"{option.Slot} · has it" : option.Slot, "tiny", "muted");
                slot.VerticalAlignment = VerticalAlignment.Center;
                content.Children.Add(slot);
                var chip = new Border { Child = content, Margin = new Thickness(0, 0, 8, 8) };
                chip.Classes.Add("chip");
                if (option.Held)
                {
                    chip.Classes.Add("owned");
                }

                chips.Children.Add(chip);
            }

            block.Children.Add(chips);
            panel.Children.Add(block);
        }

        if (card.Note.Length > 0)
        {
            panel.Children.Add(Wrapped(Ui.Text(card.Note, "small", "muted")));
        }

        panel.Children.Add(Wrapped(Ui.Small(card.Capsule)));
        panel.Children.Add(Wrapped(Ui.Text(card.Patch, "small", "muted")));
        panel.Children.Add(Wrapped(Ui.Text($"Ability lists from {card.Game}.", "tiny", "muted")));
        return panel;
    }

    private static TextBlock Wrapped(TextBlock block)
    {
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }
}
