using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V138-4: the Game page's "Welcome back" card. A Comfort card behind its own Settings > Play switch (<see cref="AppPrefs.WelcomeBackOn"/>,
/// off in Classic). <see cref="WelcomeBack.For"/> reads everything; the card is only added when the game was played at least
/// <see cref="AppPrefs.WelcomeBackDays"/> days ago and at least one part (place, recent lines, goal, run) is known, so a game played lately or
/// never played shows nothing. It never writes anything and never guesses.</summary>
public partial class MainWindow
{
    internal void AddWelcomeBackCard(LibraryEntry entry, int days)
    {
        WelcomeBackRecap? recap;
        try
        {
            recap = WelcomeBack.For(_libraryRoot, entry, DateTimeOffset.Now, days, m => AppDiagnostics.Log.Info(m));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("welcome back: recap failed", ex);
            return;
        }

        if (recap is not null)
        {
            GameHub._gameLower!.Children.Add(Ui.Section("Welcome back", "WelcomeBackPanel", [.. WelcomeBackRows(recap)]));
        }
    }

    internal static IEnumerable<Control> WelcomeBackRows(WelcomeBackRecap recap)
    {
        var lines = recap.Lines().ToList();
        var headline = Ui.Strong(lines[0]);
        headline.Name = "WelcomeBackHeadline";
        yield return headline;

        var list = new StackPanel { Spacing = 4, Name = "WelcomeBackList" };
        foreach (var line in lines.Skip(1))
        {
            list.Children.Add(Ui.Small(line));
        }

        yield return list;
        yield return Ui.Hint("From what Tallgrass saved on this PC. Anything it could not read is left out.");
    }
}
