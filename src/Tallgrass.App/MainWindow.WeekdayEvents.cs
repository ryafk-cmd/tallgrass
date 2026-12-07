using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V139-2: the Game page's "Weekday events" card. A Comfort card behind its own Settings > Play switch (<see cref="AppPrefs.WeekdayEventsOn"/>,
/// off in Classic), placed right after the Game clock card. <see cref="WeekdayEvents.ForGame"/> decides everything: the weekday is the PC's day plus the
/// Game clock offset, and a ROM hack, a game with no table or a system with no readable clock gets no card at all (nothing is guessed).</summary>
public partial class MainWindow
{
    internal void AddWeekdayEventsCard(LibraryEntry entry, string romPath)
    {
        var offset = GameSettingsStore.SupportFor(entry) == ClockSupport.Shiftable
            ? new GameSettingsStore(_libraryRoot).EffectiveClockOffset(romPath, _tileManifest).Minutes
            : 0;
        if (WeekdayEvents.ForGame(entry, DateTime.Now, offset) is { } card)
        {
            GameHub._gameLower!.Children.Add(Ui.Section("Weekday events", "WeekdayEventsPanel", [.. WeekdayEventsRows(card)]));
        }
    }

    internal static IEnumerable<Control> WeekdayEventsRows(WeekdayCard card)
    {
        var headline = Ui.Strong($"Today is {card.Day}");
        headline.Name = "WeekdayEventsHeadline";
        yield return headline;

        var list = new StackPanel { Spacing = 4, Name = "WeekdayEventsList" };
        foreach (var e in card.Events)
        {
            list.Children.Add(Ui.Small($"{e.Title} · {e.Where}"));
        }

        yield return list;
        yield return Ui.Hint("Your PC's day plus the Game clock offset. It matches the game only if you set the game's day to the real day.");
    }
}
