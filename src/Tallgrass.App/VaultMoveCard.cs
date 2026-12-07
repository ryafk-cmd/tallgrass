using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V149-4: the Moves to learn card on the Vault page, under the Stats card. One block per way (relearn, level up, missed,
/// TM or HM, tutor, egg): a dim label and a wrap of chips, each the move and where it comes from ("Lv 42", "TM24"). A block over
/// 12 chips shows 12 and a "Show all" button. A footer names the games whose tables answered.</summary>
internal static class VaultMoveCard
{
    private const int Shown = 12;

    private static readonly (ReminderWay Way, string Label)[] Groups =
    [
        (ReminderWay.Relearn, "Relearn (Move Reminder)"),
        (ReminderWay.LevelUp, "By level up"),
        (ReminderWay.Missed, "Missed (no Move Reminder in this generation)"),
        (ReminderWay.Machine, "TM or HM"),
        (ReminderWay.Tutor, "Move tutor"),
        (ReminderWay.Egg, "Egg moves"),
    ];

    public static StackPanel Build(VaultEntry entry, MoveReminderCard? card, bool reading = false)
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Ui.H3("Moves to learn"));
        if (reading || card is null)
        {
            panel.Children.Add(Wrapped(Ui.Text(reading ? $"{entry.SpeciesName} · reading its moves…" : $"{entry.SpeciesName} · its moves could not be read.", "small", "muted")));
            return panel;
        }

        panel.Children.Add(Wrapped(Ui.Small($"{card.PokemonName} · Lv {N(card.Level)} · {card.Summary}")));
        foreach (var (way, label) in Groups)
        {
            var moves = card.Of(way).ToList();
            if (moves.Count > 0)
            {
                panel.Children.Add(Group(way, way == ReminderWay.Egg && card.EggFamily.Length > 0 ? $"{label} (an egg of {card.EggFamily})" : label, moves));
            }
        }

        panel.Children.Add(Wrapped(Ui.Text(Footer(card), "tiny", "muted")));
        return panel;
    }

    private static string Footer(MoveReminderCard card) =>
        card.Game == card.MachineGame || card.MachineGame.Length == 0
            ? $"Learn tables from {card.Game}. Moves only an earlier evolution learns are not listed."
            : $"Level-up and egg tables from {card.Game}; TMs and tutors from {card.MachineGame}. Moves only an earlier evolution learns are not listed.";

    private static StackPanel Group(ReminderWay way, string label, List<ReminderMove> moves)
    {
        var block = new StackPanel { Spacing = 8, Name = "VaultMoves" + way };
        block.Children.Add(Ui.Text(label, "tiny", "dimmer"));
        var chips = new WrapPanel();
        Fill(chips, moves, Math.Min(Shown, moves.Count));
        block.Children.Add(chips);
        if (moves.Count > Shown)
        {
            var more = Ui.CompactButton($"Show all {N(moves.Count)}");
            more.Name = "VaultMovesMore" + way;
            more.HorizontalAlignment = HorizontalAlignment.Left;
            more.Click += (_, _) =>
            {
                Fill(chips, moves, moves.Count);
                more.IsVisible = false;
            };
            block.Children.Add(more);
        }

        return block;
    }

    private static void Fill(WrapPanel chips, List<ReminderMove> moves, int count)
    {
        chips.Children.Clear();
        foreach (var m in moves.Take(count))
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            content.Children.Add(Ui.Small(m.Move));
            if (m.Way is not (ReminderWay.Tutor or ReminderWay.Egg) && m.Detail.Length > 0) // the group label already says Tutor or Egg
            {
                var detail = Ui.Text(m.Detail, "tiny", "muted");
                detail.VerticalAlignment = VerticalAlignment.Center;
                content.Children.Add(detail);
            }

            var chip = new Border { Child = content, Margin = new Thickness(0, 0, 8, 8) };
            chip.Classes.Add("chip");
            chips.Children.Add(chip);
        }
    }

    private static TextBlock Wrapped(TextBlock block)
    {
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
}
