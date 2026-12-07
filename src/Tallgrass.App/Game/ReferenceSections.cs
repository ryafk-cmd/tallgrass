using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-13 step 1.5: the static fact sections of the Game page's Pokémon reference card (moved from MainWindow.Reference.cs, no
/// change): stats, moves, catch odds, level stats, abilities, breeding, evolution, wild held items, training, natures and matchups.</summary>
internal static class ReferenceSections
{
    internal static Border StatCell(string label, string value)
    {
        var inner = new StackPanel { Spacing = 4 };
        inner.Children.Add(Ui.Text(label, "small", "muted"));
        inner.Children.Add(Ui.Strong(value));
        var cell = new Border { Padding = new Thickness(12, 8), Child = inner };
        cell.Classes.Add("tile");
        return cell;
    }

    /// <summary>Task V143-2b: the TMs, HMs and tutor moves a species can learn, from the generation's stand-in game (the caption names it,
    /// since a TM's number and move differ between games of one generation).</summary>
    internal static StackPanel TeachableSection(TeachableSet teach, bool showMoveFacts = false, bool showAccuracy = false)
    {
        // V143-6: 16 px above the head (8 more than the card's gap) parts it from the Learns rows it sat tight under.
        var section = new StackPanel { Name = "ReferenceTeachable", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var title = Ui.Strong("TMs and tutors");
        title.VerticalAlignment = VerticalAlignment.Center; // on the chip's centre line, not its top
        head.Children.Add(title);
        // V144-1: the source game sits in a chip in body colour; as muted small text a FireRed player missed it (review 1.43 minor 6).
        var source = new Border { Name = "ReferenceTeachableSource", Child = Ui.Tiny($"from {teach.Game}"), VerticalAlignment = VerticalAlignment.Center };
        source.Classes.Add("chip");
        head.Children.Add(source);
        section.Children.Add(head);
        if (teach.Machines.Count == 0)
        {
            section.Children.Add(Ui.Text("Learns no TMs or HMs."));
        }
        else
        {
            section.Children.Add(MoveGrid("ReferenceMachines", teach.Machines.Select(m => (m.Label, m.Move)), showMoveFacts ? teach.MachineFacts?.ToList() : null, showAccuracy));
        }

        // V143-6: tutor moves in the same three columns as the TMs (a comma line wrapped into a wall in Emerald).
        if (teach.Tutors.Count == 0)
        {
            var none = Ui.Text("No move tutor teaches it.");
            none.Name = "ReferenceTutors";
            section.Children.Add(none);
        }
        else
        {
            // V144-1: one "Move tutors" sub-head instead of "Tutor" on every row; the blank 48 px label slot keeps the moves in line with the TMs.
            var tutorHead = Ui.Text("Move tutors", "small", "muted");
            tutorHead.Name = "ReferenceTutorsHead";
            tutorHead.Margin = new Thickness(0, 4, 0, 0);
            section.Children.Add(tutorHead);
            section.Children.Add(MoveGrid("ReferenceTutors", teach.Tutors.Select(t => (string.Empty, t)), showMoveFacts ? teach.TutorFacts?.ToList() : null, showAccuracy));
        }

        return section;
    }

    /// <summary>Level-up, TM and tutor moves as one shape: three columns (the stat cells' columns, so every edge lines up), each a
    /// 48 px muted label ("Lv 16", "TM05", "Tutor") and the move.</summary>
    internal static Grid MoveGrid(string? name, IEnumerable<(string Label, string Move)> moves, List<MoveFacts?>? facts = null, bool showAccuracy = false)
    {
        // V165-2: three equal columns (the UniformGrid's edges) but each row only as tall as its own cells; in a UniformGrid one
        // wrapped facts line made every row three lines tall.
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 8, RowSpacing = 4 };
        if (name is not null)
        {
            grid.Name = name;
        }

        var index = 0;
        foreach (var (text, move) in moves)
        {
            // V164-2: a grid row, not a horizontal stack, so the move side gets the cell's width and a long facts line can wrap
            // ("Pow 120 · Acc 100 · 10 PP" beside an Electric chip ran into the next column's label at 1100 px).
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("48,*"), ColumnSpacing = 8 };
            var label = Ui.Text(text, "small", "muted");
            label.Width = 48;
            // V158-RL: with a facts line the label sits on the move name's line (same 14/20 metrics), not centred between name and chip.
            var hasFacts = facts is not null && index < facts.Count && facts[index] is not null;
            label.VerticalAlignment = hasFacts ? VerticalAlignment.Top : VerticalAlignment.Center;
            row.Children.Add(label);
            // V144-1: the move shares the label's type metrics (14/20); a plain TextBlock had no line height, so the label sat ~2 px low.
            var moveText = Ui.Text(move, "small");
            moveText.VerticalAlignment = VerticalAlignment.Center;
            // V155-3: type, power (Gens 1-3) and PP under the name (beside it they ran into the next column at 1100 px); a move without
            // facts shows the name alone. V156-3: the type is the shared coloured chip (as Weak to and resists), power and PP muted tiny text.
            if (facts is not null && index < facts.Count && facts[index] is { } moveFacts)
            {
                // V164-2: top, like the label; a wrapped neighbour makes every uniform row taller, and a centred stack then sat 12 px below its label.
                var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
                Grid.SetColumn(stack, 1);
                stack.Children.Add(moveText);
                // V164-2: when chip and facts do not fit the cell, the facts go whole onto a second line under the chip.
                var line = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
                var chip = TypeLook.Chip(moveFacts.Type);
                chip.Name = "ReferenceMoveType";
                line.Children.Add(chip);
                // V164-2: with reference-move-accuracy on, "Pow 95 · Acc 100 · 15 PP".
                var factsBlock = Ui.Text(showAccuracy ? moveFacts.DetailWithAccuracy : moveFacts.Detail, "tiny", "muted");
                factsBlock.Name = "ReferenceMoveFacts";
                factsBlock.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(factsBlock);
                stack.Children.Add(line);
                row.Children.Add(stack);
            }
            else
            {
                Grid.SetColumn(moveText, 1);
                row.Children.Add(moveText);
            }

            if (index % 3 == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }

            Grid.SetRow(row, index / 3);
            Grid.SetColumn(row, index % 3);
            index++;
            grid.Children.Add(row);
        }

        return grid;
    }

    /// <summary>Task V151-3: the catch chance per throw (plans/V151-3.md). A generation whose formula is not verified shows only the game's
    /// catch rate number; a verified one adds a table of the three common balls at full health, 1 HP and 1 HP asleep.</summary>
    internal static StackPanel CatchOddsSection(CatchOddsCard odds)
    {
        var section = new StackPanel { Name = "ReferenceCatchOdds", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var title = Ui.Strong("Catch odds");
        title.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(title);
        if (odds.Rows is not null)
        {
            var assumption = new Border { Name = "ReferenceCatchOddsAssumption", Child = Ui.Tiny($"{CatchOdds.ReferenceMaxHp} HP Pokémon"), VerticalAlignment = VerticalAlignment.Center };
            assumption.Classes.Add("chip");
            head.Children.Add(assumption);
        }

        section.Children.Add(head);
        var rate = Ui.Text($"Catch rate {odds.CatchRate}", "small", "muted");
        rate.Name = "ReferenceCatchRate";
        section.Children.Add(rate);
        if (odds.Rows is null)
        {
            var unverified = Ui.Hint("Chance per throw is not shown for this generation: its formula is not checked yet.");
            unverified.Name = "ReferenceCatchOddsUnverified";
            unverified.TextWrapping = TextWrapping.Wrap;
            section.Children.Add(unverified);
            return section;
        }

        // V158-RL: the ball column joins the shared "FactLabel" group like every other table on the card, so the chance columns start at the value edge.
        var grid = new Grid
        {
            Name = "ReferenceCatchTable",
            ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "FactLabel" }, new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 16,
            RowSpacing = 4,
        };
        var headings = new[] { "", "Full health", "1 HP", "1 HP asleep" };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var c = 0; c < headings.Length; c++)
        {
            var heading = Ui.Text(headings[c], "small", "muted");
            Grid.SetColumn(heading, c);
            grid.Children.Add(heading);
        }

        for (var r = 0; r < odds.Rows.Count; r++)
        {
            var row = odds.Rows[r];
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var ball = Ui.Text(row.Ball, "small");
            Grid.SetRow(ball, r + 1);
            grid.Children.Add(ball);
            var column = 1;
            foreach (var chance in new[] { row.Full, row.Low, row.LowAsleep })
            {
                // V151-4: a thin bar under each chance (0 to 1) so the three balls and three states compare at a glance.
                var cell = new StackPanel { Spacing = 4 };
                cell.Children.Add(Ui.Text(CatchOdds.Percent(chance), "small"));
                cell.Children.Add(Ui.Bar(chance, 4));
                Grid.SetRow(cell, r + 1);
                Grid.SetColumn(cell, column++);
                grid.Children.Add(cell);
            }
        }

        section.Children.Add(grid);
        return section;
    }

    /// <summary>Task V152-3: the lowest to highest value of each stat at Lv 50 and Lv 100 (plans/V152-3.md). Three columns like the stat cells
    /// (stat, Lv 50, Lv 100) and one muted line saying what "lowest" and "highest" assume.</summary>
    internal static StackPanel LevelStatsSection(LevelStatsCard card)
    {
        var section = new StackPanel { Name = "ReferenceLevelStats", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        section.Children.Add(Ui.Strong("Stats at Level 50 and 100"));
        var note = Ui.Hint(card.UsesDvs
            ? "Lowest: 0 DV, no stat experience. Highest: 15 DV, full stat experience."
            : "Lowest: 0 EV, 0 IV, hindering nature. Highest: 252 EV, 31 IV, helping nature.");
        note.Name = "ReferenceLevelStatsNote";
        note.TextWrapping = TextWrapping.Wrap;
        section.Children.Add(note);
        var grid = new Avalonia.Controls.Primitives.UniformGrid { Name = "ReferenceLevelStatsTable", Columns = 3, ColumnSpacing = 8, RowSpacing = 4 };
        foreach (var heading in new[] { "", "Level 50", "Level 100" })
        {
            grid.Children.Add(Ui.Text(heading, "small", "muted"));
        }

        foreach (var row in card.Rows)
        {
            grid.Children.Add(Ui.Text(row.Label, "small"));
            foreach (var range in new[] { row.Level50, row.Level100 })
            {
                grid.Children.Add(Ui.Text(range.Low == range.High ? $"{range.Low}" : $"{range.Low} – {range.High}", "small"));
            }
        }

        section.Children.Add(grid);
        return section;
    }

    /// <summary>Task V153-4: the label-and-value table of the Abilities, Training and Breeding sections. The label column shares one width
    /// ("FactLabel", scope set on the card's result panel) so every value on the card starts at the same left edge.</summary>
    private static Grid FactsGrid(string name) => new()
    {
        Name = name,
        ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "FactLabel" }, new ColumnDefinition(GridLength.Star) },
        ColumnSpacing = 16,
        RowSpacing = 4,
    };

    /// <summary>Task V153-2: the species' abilities by slot (plans/V153-2.md). Same two-column table as the Training section: muted slot, then the name.</summary>
    internal static StackPanel AbilityFactsSection(AbilityFactsCard card)
    {
        var section = new StackPanel { Name = "ReferenceAbilities", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        section.Children.Add(Ui.Strong("Abilities"));
        var grid = FactsGrid("ReferenceAbilitiesTable");
        for (var row = 0; row < card.Rows.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = Ui.Text(card.Rows[row].Slot, "small", "muted");
            var text = Ui.Text(card.Rows[row].Name, "small");
            Grid.SetRow(name, row);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            grid.Children.Add(name);
            grid.Children.Add(text);
        }

        section.Children.Add(grid);
        return section;
    }

    /// <summary>Task V153-3: gender ratio, egg groups and egg cycles with the steps range (plans/V153-3.md). Same two-column table as Training; an
    /// Undiscovered species gets no cycles row.</summary>
    internal static StackPanel BreedingFactsSection(BreedingFactsCard card)
    {
        var section = new StackPanel { Name = "ReferenceBreeding", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        section.Children.Add(Ui.Strong("Breeding"));
        var grid = FactsGrid("ReferenceBreedingTable");
        var rows = new List<(string Label, string Value)>
        {
            ("Gender", card.Gender),
            (card.EggGroups.Count == 1 ? "Egg group" : "Egg groups", string.Join(", ", card.EggGroups) + (card.EggGroups.Contains("Undiscovered") ? " (cannot breed)" : "")),
        };
        if (card.Cycles is { } cycles)
        {
            rows.Add(("Egg cycles", $"{cycles} ({card.MinSteps:N0} to {card.MaxSteps:N0} steps)"));
        }

        for (var row = 0; row < rows.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = Ui.Text(rows[row].Label, "small", "muted");
            var text = Ui.Text(rows[row].Value, "small");
            Grid.SetRow(name, row);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            grid.Children.Add(name);
            grid.Children.Add(text);
        }

        section.Children.Add(grid);
        return section;
    }

    /// <summary>Task V158-4: its own titled section, one line per evolution (the old run-on sentence read as a caption of Catch odds above it).</summary>
    internal static StackPanel EvolutionSection(IReadOnlyList<string> evolutions)
    {
        var section = new StackPanel { Name = "ReferenceEvolutions", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        section.Children.Add(Ui.Strong("Evolution"));
        foreach (var step in evolutions.Count == 0 ? ["Does not evolve."] : evolutions)
        {
            var line = Ui.Text(step, "small");
            line.TextWrapping = TextWrapping.Wrap;
            section.Children.Add(line);
        }

        return section;
    }

    /// <summary>Task V158-3: the items a wild one may hold (plans/V158-3.md). Same two-column table as Breeding; percentages only where the card has
    /// them, with a muted line saying they are the usual chances.</summary>
    internal static StackPanel WildHeldItemsSection(WildHeldItemsCard card)
    {
        var section = new StackPanel { Name = "ReferenceWildItems", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        section.Children.Add(Ui.Strong("Held items"));
        var grid = FactsGrid("ReferenceWildItemsTable");
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var label = Ui.Text("Wild ones may hold", "small", "muted");
        var value = Ui.Text(WildHeldItems.Show(card), "small");
        Grid.SetColumn(value, 1);
        grid.Children.Add(label);
        grid.Children.Add(value);
        section.Children.Add(grid);
        if (card.HasPercent)
        {
            var note = Ui.Text("Usual chances; Compound Eyes raises them.", "small", "muted");
            note.Name = "ReferenceWildItemsNote";
            section.Children.Add(note);
        }

        return section;
    }

    /// <summary>Task V153-1: growth rate, experience to Lv 50 and Lv 100, and what the species gives when defeated (plans/V153-1.md). Two columns:
    /// a muted label and its value, as the card's other fact rows.</summary>
    internal static StackPanel TrainingFactsSection(TrainingFactsCard card)
    {
        var section = new StackPanel { Name = "ReferenceTraining", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        section.Children.Add(Ui.Strong("Training"));
        var grid = FactsGrid("ReferenceTrainingTable");
        var row = 0;
        var rows = new List<(string, string)>
        {
            ("Growth rate", card.Growth),
            ("Experience to level 50", $"{card.ExpToLevel50:N0}"),
            ("Experience to level 100", $"{card.ExpToLevel100:N0}"),
            (card.UsesStatExp ? "Stat experience given" : "EVs given", card.Yield),
            ("Base experience", $"{card.BaseExp}"),
        };
        if (card.BaseFriendship is { } friendship)
        {
            rows.Add(("Starting friendship", $"{friendship}"));
        }

        foreach (var (label, value) in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = Ui.Text(label, "small", "muted");
            var text = Ui.Text(value, "small");
            Grid.SetRow(name, row);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            grid.Children.Add(name);
            grid.Children.Add(text);
            row++;
        }

        section.Children.Add(grid);
        return section;
    }

    private static Thickness ChartCellMargin(int column) => column is >= 1 and <= 3 ? new Thickness(0, 0, 8, 0) : default;

    /// <summary>Task V154-2: the suggested natures for the species and, behind a switch, the 25-nature chart (plans/V154-2.md). The suggestion row
    /// is the card's usual label and value; the chart is a five-column table (nature, raises, lowers, likes, dislikes) with neutral natures muted.</summary>
    internal static StackPanel NatureSection(NatureCard card, bool chartOpen, Action<bool> chartChanged)
    {
        var section = new StackPanel { Name = "ReferenceNatures", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        section.Children.Add(Ui.Strong("Natures"));
        var grid = FactsGrid("ReferenceNaturesTable");
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var name = Ui.Text("Suggested natures", "small", "muted");
        var text = Ui.Text(string.Join(", ", card.Suggested.Select(NatureChart.Describe)), "small");
        text.TextWrapping = TextWrapping.Wrap;
        Grid.SetColumn(text, 1);
        grid.Children.Add(name);
        grid.Children.Add(text);
        section.Children.Add(grid);

        var chart = new Grid
        {
            Name = "ReferenceNatureChart",
            // V154-RL: the Nature column joins the shared "FactLabel" group, so the chart starts at the same left edge as every other table on the card.
            ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "FactLabel" }, new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) },
            // 16 like every card table, so "Raises" starts where the values above start; the gaps between the four stat columns are 24
            // (V154-4: 16 left "Adamant" and "Attack" almost touching at the 100 percent text size), made with a right margin on columns 1 to 3.
            ColumnSpacing = 16,
            RowSpacing = 4,
            IsVisible = chartOpen,
        };
        string[] heads = ["Nature", "Raises", "Lowers", "Likes", "Dislikes"];
        chart.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var column = 0; column < heads.Length; column++)
        {
            var head = Ui.Text(heads[column], "small", "strong"); // V154-4: a bold header row, so it reads as a header and not as a 26th nature
            Grid.SetColumn(head, column);
            head.Margin = ChartCellMargin(column);
            chart.Children.Add(head);
        }

        for (var index = 0; index < card.Chart.Count; index++)
        {
            var nature = card.Chart[index];
            chart.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            string[] cells = nature.IsNeutral
                ? [nature.Name, "neutral", "neutral", "", ""]
                : [nature.Name, nature.Raises!, nature.Lowers!, nature.Likes!, nature.Dislikes!];
            for (var column = 0; column < cells.Length; column++)
            {
                var cell = nature.IsNeutral && column > 0 ? Ui.Text(cells[column], "small", "muted") : Ui.Text(cells[column], "small");
                Grid.SetRow(cell, index + 1);
                Grid.SetColumn(cell, column);
                cell.Margin = ChartCellMargin(column);
                chart.Children.Add(cell);
            }
        }

        const string switchLabel = "Show the nature chart";
        var toggle = new ToggleSwitch
        {
            Name = "ReferenceNatureChartSwitch",
            Classes = { "bare" },
            IsChecked = chartOpen,
            OnContent = null,
            OffContent = null,
            VerticalAlignment = VerticalAlignment.Center,
            [Avalonia.Automation.AutomationProperties.NameProperty] = switchLabel,
        };
        toggle.IsCheckedChanged += (_, _) =>
        {
            chart.IsVisible = toggle.IsChecked == true;
            chartChanged(chart.IsVisible);
        };
        var switchRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        var switchText = Ui.Text(switchLabel, "small");
        switchText.VerticalAlignment = VerticalAlignment.Center;
        switchRow.Children.Add(switchText);
        Grid.SetColumn(toggle, 1);
        switchRow.Children.Add(toggle);
        section.Children.Add(switchRow);
        section.Children.Add(chart);
        return section;
    }

    /// <summary>Task V152-1: which types hit the species hard and which it resists (plans/V152-1.md). One row per group, the shared type pills
    /// with the multiplier beside each; a group with no types is left out.</summary>
    internal static StackPanel MatchupsSection(TypeMatchupCard card)
    {
        var section = new StackPanel { Name = "ReferenceMatchups", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        section.Children.Add(Ui.Strong("Weak to and resists"));
        var groups = new (string Title, string Name, IReadOnlyList<TypeMatchup> Types)[]
        {
            ("Weak to", "ReferenceWeak", card.Weak),
            ("Resists", "ReferenceResists", card.Resists),
            ("Immune to", "ReferenceImmune", card.Immune),
        };
        foreach (var (title, name, types) in groups.Where(g => g.Types.Count > 0))
        {
            var row = new Grid
            {
                Name = name,
                ColumnDefinitions = new ColumnDefinitions { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "FactLabel" }, new ColumnDefinition(GridLength.Star) },
                ColumnSpacing = 16,
            };
            var label = Ui.Text(title, "small", "muted");
            // V173-3: level with the first line of pills; centred, a label floated between two wrapped lines (1280 Game page).
            label.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Add(label);
            var pills = new WrapPanel { ItemSpacing = 8, LineSpacing = 4 };
            foreach (var matchup in types)
            {
                var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                item.Children.Add(TypeLook.Chip(TypeChart.Name(matchup.Type)));
                if (matchup.Multiplier != 0)
                {
                    var amount = Ui.Tiny(TypeChart.MultiplierLabel(matchup.Multiplier));
                    amount.VerticalAlignment = VerticalAlignment.Center;
                    item.Children.Add(amount);
                }

                pills.Children.Add(item);
            }

            Grid.SetColumn(pills, 1);
            row.Children.Add(pills);
            section.Children.Add(row);
        }

        return section;
    }
}
