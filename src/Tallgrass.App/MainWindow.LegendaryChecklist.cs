using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V139-4: the Game page's "Legendary checklist" card. A Comfort card behind its own Settings > Play switch
/// (<see cref="AppPrefs.LegendaryChecklistOn"/>, off in Classic). <see cref="LegendaryChecklist.ForGame"/> decides everything: a ROM hack, a 3DS
/// game or a game with no table gets no card, a game with no readable save gets one plain sentence. A tick means "caught or held", so the card
/// says "caught" and never claims where the Pokemon came from.</summary>
public partial class MainWindow
{
    /// <summary>Tests only: reads the save bytes into a save, so a picture or a test can show a real count without a real save file.</summary>
    internal Func<byte[], PKHeX.Core.SaveFile?>? LegendarySaveLoaderForTest { get; set; }

    internal void AddLegendaryChecklistCard(LibraryEntry entry, string romPath)
    {
        var result = LegendaryChecklist.ForGame(entry.Title, entry.System, romPath, LegendarySaveLoaderForTest, entry.IsHack);
        GameHub._gameLower!.Children.Add(Ui.Section("Legendary checklist", "LegendaryChecklistPanel", [.. LegendaryChecklistRows(result)]));
    }

    internal static IEnumerable<Control> LegendaryChecklistRows(LegendaryResult result)
    {
        if (result.List is not { } list)
        {
            var note = Ui.Hint(result.Message);
            note.Name = "LegendaryChecklistNote";
            yield return note;
            yield break;
        }

        var headline = Ui.Strong($"{list.Done} of {list.Total} caught");
        headline.Name = "LegendaryChecklistHeadline";
        yield return headline;

        var rows = new StackPanel { Spacing = 4, Name = "LegendaryChecklistList" };
        foreach (var item in list.Items)
        {
            // The tick sits in its own fixed-width column so the names line up whichever glyph a line has.
            var mark = Ui.Small(item.Done ? "✓" : "○");
            mark.Width = 16;
            rows.Children.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { mark, Ui.Small($"{item.Name} · {item.Kind} · {item.Place}") } });
        }

        yield return rows;
        yield return Ui.Hint("Ticked when your newest save has caught it or holds it. A trade or transfer ticks it too, because the save cannot tell.");
    }
}
