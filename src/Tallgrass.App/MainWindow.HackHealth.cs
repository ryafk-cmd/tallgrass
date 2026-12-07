using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V126-2: the Game page's "Hack health" card for ROM hacks on Game Boy, Color and Advance. A Comfort feature: with Classic play
/// style the card is not built. Nothing runs until the player presses a button; the check reads the hack's file and the start-up test plays
/// a scratch copy for about a minute (the hack and its saves are never touched). The words come from <see cref="HackHealthReport"/>.</summary>
public partial class MainWindow
{
    /// <summary>Test seam: plays a scratch copy of the hack and returns the boot findings (null = the real Player for 60 s).</summary>
    internal Func<string, IReadOnlyList<HealthFinding>>? HackBootRunner { get; set; }

    /// <summary>Test-only: runs the card's check (and the start-up test when <paramref name="boot"/> is true) as its buttons would.</summary>
    internal Func<bool, Task>? RunHackHealth { get; private set; }

    internal void AddHackHealthCard(LibraryEntry entry, string romPath)
    {
        var verdict = Ui.H3("");
        verdict.Name = "HackHealthVerdict";
        var rows = new StackPanel { Spacing = 8, Name = "HackHealthRows" };
        var note = Ui.Hint("");
        note.Name = "HackHealthNote";
        note.IsVisible = false; // V138-6: an empty note left a blank line between the buttons and the rule
        note.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) note.IsVisible = !string.IsNullOrEmpty(note.Text);
        };
        var check = new Button { Content = "Check this hack", Name = "HackHealthCheckButton" };
        check.Classes.Add("primary");
        var boot = new Button { Content = "Also test start-up", Name = "HackHealthBootButton" };
        boot.Classes.Add("ghost");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { check, boot } };
        var subtitle = Ui.Hint("Checks the hack's header, save type, clock and base game, and says what it needs in plain words. It only reads the file.");
        var rule = Ui.Hint("The start-up test plays a copy for about a minute. Your hack and your saves are not touched.");
        rule.Name = "HackHealthRule";
        rule.TextWrapping = TextWrapping.Wrap;
        verdict.IsVisible = false;

        async Task Run(bool withBoot)
        {
            check.IsEnabled = false;
            boot.IsEnabled = false;
            note.Text = withBoot ? "Testing the start-up on a copy. This takes about a minute." : "Checking...";
            using var stop = new CancellationTokenSource();
            void OnClosing(object? s, WindowClosingEventArgs e)
            {
                // V127-1: closing the window ends the test's Player at once; V128-1: not when another handler vetoed the close
                if (!e.Cancel)
                {
                    stop.Cancel();
                }
            }

            Closing += OnClosing;
            try
            {
                var catalogue = LibraryCatalogue();
                var runner = HackBootRunner;
                var report = await Task.Run(() =>
                {
                    var r = HackHealth.CheckFile(romPath, catalogue);
                    return withBoot
                        ? r.With(runner is null ? HackBootCheck.Run(romPath, PlayerPath(), cancel: stop.Token) : runner(romPath))
                        : r;
                });
                ShowHackHealth(report, verdict, rows);
                note.Text = withBoot ? "" : "The start-up test was not run.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                AppDiagnostics.Log.Error("hack health check could not run", ex);
                note.Text = "The check could not run. See Settings > About > Copy diagnostics.";
            }
            finally
            {
                Closing -= OnClosing;
                check.IsEnabled = true;
                boot.IsEnabled = true;
            }
        }

        RunHackHealth = Run;
        check.Click += (_, _) => CrashNet.SafeAsync(() => Run(false));
        boot.Click += (_, _) => CrashNet.SafeAsync(() => Run(true));
        GameHub._gameLower!.Children.Add(Ui.Section("Hack health", "HackHealthPanel", subtitle, buttons, note, verdict, rows, rule));
    }

    /// <summary>The report as a verdict line over one row per finding: a word mark (never colour alone), then the plain sentence.</summary>
    private static void ShowHackHealth(HackHealthReport report, TextBlock verdict, StackPanel rows)
    {
        verdict.Text = report.Verdict;
        verdict.IsVisible = true;
        verdict.Classes.Set("warn", report.Worst >= HealthLevel.Warning);
        rows.Children.Clear();
        foreach (var finding in report.Findings)
        {
            var mark = Ui.Tiny(finding.Level switch { HealthLevel.Ok => "Fine", HealthLevel.Note => "Note", HealthLevel.Warning => "Check", _ => "Fix" });
            mark.Classes.Add("strong");
            mark.Classes.Set("warn", finding.Level >= HealthLevel.Warning);
            mark.Classes.Set("muted", finding.Level < HealthLevel.Warning);
            var pill = new Border { Child = mark };
            pill.Classes.Add("mark");
            pill.Classes.Set("warn", finding.Level >= HealthLevel.Warning);
            var text = Ui.Text(finding.Text);
            text.TextWrapping = TextWrapping.Wrap;
            text.Name = "HackHealthFinding";
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("56,*"), ColumnSpacing = 12 };
            row.Children.Add(pill);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            rows.Children.Add(row);
        }
    }
}
