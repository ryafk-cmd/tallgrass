using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V140-3: the Game page's "Know your opponent" card, under the Next goal card. A Comfort card behind its own Settings > Play
/// switch (<see cref="AppPrefs.BossPreviewOn"/>, off in Classic). <see cref="BossGoal.ForGame"/> decides everything: a ROM hack, a 3DS game
/// or a game with no boss table gets no card, a game with no readable save gets one plain sentence. The boss's name and level cap show
/// at once; the Pokemon stay hidden until the player presses the button, so the card is spoiler-safe.</summary>
public partial class MainWindow
{
    /// <summary>Tests only: reads the save bytes into a save, so a picture or a test can show a real boss without a real save file.</summary>
    internal Func<byte[], PKHeX.Core.SaveFile?>? BossSaveLoaderForTest { get; set; }

    internal void AddBossPreviewCard(LibraryEntry entry, string romPath)
    {
        var result = BossGoal.ForGame(entry.Title, entry.System, romPath, BossSaveLoaderForTest, entry.IsHack);
        GameHub._gameLower!.Children.Add(Ui.Section("Know your opponent", "BossPreviewPanel", [.. BossPreviewRows(result)]));
    }

    internal static IEnumerable<Control> BossPreviewRows(BossGoalResult result)
    {
        if (result.Facts is not { } facts)
        {
            var note = Ui.Hint(result.Message);
            note.Name = "BossPreviewNote";
            yield return note;
            yield break;
        }

        var headline = Ui.Strong(facts.Boss);
        headline.Name = "BossPreviewHeadline";
        yield return headline;

        var cap = facts.Teams.Max(t => t.Foes.Max(f => f.Level));
        yield return Ui.Hint($"{BossKind(facts.Kind)} · top level {cap} · {facts.Teams[0].Foes.Count} Pokémon");

        var teams = new StackPanel { Spacing = 8, Name = "BossPreviewTeams", IsVisible = false };
        foreach (var team in facts.Teams)
        {
            var one = new StackPanel { Spacing = 4 };
            if (team.Variant is not null)
            {
                one.Children.Add(Ui.Text($"If their last Pokémon is {team.Variant}", "small", "strong"));
            }

            foreach (var foe in team.Foes)
            {
                one.Children.Add(Ui.Small(FoeLine(foe)));
                if (MatchupLine(foe) is { } line)
                {
                    var detail = Ui.Hint(line);
                    detail.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                    detail.Margin = new Avalonia.Thickness(16, 0, 0, 0);
                    one.Children.Add(detail);
                }
            }

            teams.Children.Add(one);
        }

        var toggle = new Button { Content = "Show their team", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        toggle.Name = "BossPreviewToggle";
        toggle.Click += (_, _) =>
        {
            teams.IsVisible = !teams.IsVisible;
            toggle.Content = teams.IsVisible ? "Hide their team" : "Show their team";
        };
        yield return toggle;
        yield return teams;
        yield return Ui.Hint("Worked out from your newest save's badges and saved party, by type only (not moves). It cannot tell your Elite Four progress.");
    }

    internal static string BossKind(string kind) => kind switch
    {
        "gym" => "Gym leader",
        "champion" => "Champion",
        "bonus" => "Bonus boss",
        _ => "Elite Four",
    };

    internal static string FoeLine(BossGoalFoe foe) => $"{foe.Name} Lv{foe.Level} · {foe.Types}";

    /// <summary>Null when the party is empty (nothing to compare); never says more than the type chart does.</summary>
    internal static string? MatchupLine(BossGoalFoe foe)
    {
        if (foe.BestName is null)
        {
            return null;
        }

        var best = foe.BestMultiplier switch
        {
            0 => "none of your types can hurt it",
            <= 1 => "nothing in your party has a type edge on it",
            _ => $"{foe.BestName} hits it x{Mult(foe.BestMultiplier)}",
        };
        return foe.RiskName is null ? best : $"{best} · {foe.RiskName} takes x{Mult(foe.RiskMultiplier)} from it";
    }

    private static string Mult(double m) => m.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
