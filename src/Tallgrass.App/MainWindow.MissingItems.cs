using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V140-5: the Game page's "Missing TMs and key items" card. A Comfort card behind its own Settings > Play switch
/// (<see cref="AppPrefs.MissingItemsCardOn"/>, off in Classic). <see cref="MissingItems.ForGame"/> decides everything: a ROM hack, a 3DS game
/// or a game with no table gets no card, a game with no readable save gets one plain sentence. A TM is used up in Gen 1-3, so a TM that is not
/// in the bag says "not in bag", never "missing"; only HMs and key items say "missing".</summary>
public partial class MainWindow
{
    /// <summary>Tests only: reads the save bytes into a save, so a picture or a test can show a real count without a real save file.</summary>
    internal Func<byte[], PKHeX.Core.SaveFile?>? MissingItemsSaveLoaderForTest { get; set; }

    internal void AddMissingItemsCard(LibraryEntry entry, string romPath)
    {
        var result = MissingItems.ForGame(entry.Title, entry.System, romPath, MissingItemsSaveLoaderForTest, entry.IsHack);
        GameHub._gameLower!.Children.Add(Ui.Section("Missing TMs and key items", "MissingItemsPanel", [.. MissingItemsRows(result)]));
    }

    internal static IEnumerable<Control> MissingItemsRows(MissingItemsResult result)
    {
        if (result.List is not { } list)
        {
            var note = Ui.Hint(result.Message);
            note.Name = "MissingItemsNote";
            yield return note;
            yield break;
        }

        var headline = Ui.Strong($"{list.Have} of {list.Total} in your bag");
        headline.Name = "MissingItemsHeadline";
        yield return headline;

        var gaps = new List<string>();
        if (list.Missing > 0)
        {
            gaps.Add($"{list.Missing} HM or key item{(list.Missing == 1 ? "" : "s")} missing");
        }

        if (list.NotInBag > 0)
        {
            gaps.Add($"{list.NotInBag} TM{(list.NotInBag == 1 ? "" : "s")} not in bag");
        }

        if (gaps.Count > 0)
        {
            var summary = Ui.Small(string.Join(" · ", gaps));
            summary.Name = "MissingItemsSummary";
            yield return summary;
        }

        // V140-6: a Crystal list is 68 lines (about 1700 px), so the TMs start folded behind a button and the HMs and key items show at once.
        // The list keeps every line (hidden ones included); a game whose list is only TMs shows them all, with no button.
        var tmCount = list.Items.Count(i => i.Kind == "TM");
        var fold = tmCount > 0 && tmCount < list.Items.Count;
        var rows = new StackPanel { Spacing = 4, Name = "MissingItemsList" };
        foreach (var item in list.Items)
        {
            var row = MissingItemRow(item);
            row.IsVisible = !fold || item.Kind != "TM";
            rows.Children.Add(row);
        }

        yield return rows;
        if (fold)
        {
            var toggle = new Button { Content = $"Show the {tmCount} TMs", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Name = "MissingItemsToggle" };
            toggle.Click += (_, _) =>
            {
                var show = toggle.Content?.ToString()?.StartsWith("Show", StringComparison.Ordinal) == true;
                for (var i = 0; i < list.Items.Count; i++)
                {
                    if (list.Items[i].Kind == "TM")
                    {
                        rows.Children[i].IsVisible = show;
                    }
                }

                toggle.Content = show ? "Hide the TMs" : $"Show the {tmCount} TMs";
            };
            yield return toggle;
        }

        yield return Ui.Hint("Read from your newest save's bag and PC. A TM is used up when you teach it, so \"not in bag\" may only mean you used it; an HM or key item stays in the bag, so \"missing\" means you do not have it.");
    }

    // The mark sits in its own fixed-width column so the names line up whichever glyph a line has; a line that can be missed for good
    // carries its reason underneath (only while the item is not in the bag, when it matters).
    private static Grid MissingItemRow(MissingItem item)
    {
        var mark = Ui.Small(item.Status switch { MissingItemStatus.Have => "✓", MissingItemStatus.NotInBag => "○", _ => "✕" });
        mark.Width = 16;
        var state = item.Status switch { MissingItemStatus.Have => "", MissingItemStatus.NotInBag => " · not in bag", _ => " · missing" };
        var flag = item.CanBeMissed is null ? "" : " · can be missed";
        // TM and HM names already start with their kind, so only a key item says what it is.
        var kind = item.Name.StartsWith(item.Kind, StringComparison.Ordinal) ? "" : $" · {item.Kind}";
        var text = new StackPanel { Spacing = 0 };
        text.Children.Add(Ui.Small($"{item.Name}{kind}{state}{flag}"));
        if (item.CanBeMissed is { } reason && item.Status != MissingItemStatus.Have)
        {
            var why = Ui.Hint(reason);
            why.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            text.Children.Add(why);
        }

        // A grid, not a horizontal stack, so the reason wraps inside the card instead of running off its edge.
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("16,*") };
        Grid.SetColumn(text, 1);
        line.Children.Add(mark);
        line.Children.Add(text);
        return line;
    }
}
