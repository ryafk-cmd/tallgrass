using Avalonia.Controls;
using Avalonia.Media;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-15: what an "Add games" or "Add folder" action skipped. One group per reason (a heading with the count), each
/// skipped file's name under it, so a folder of 200 files reads at a glance. Opens from the toast's "See skipped files".</summary>
internal sealed class ImportReportWindow : Window
{
    internal const string HeadingText = "What was added";

    /// <summary>V200-19 G3: at most this many file names show under one reason; the rest are one "and N more" line.</summary>
    internal const int MaxNamesPerGroup = 100;

    internal ImportReportWindow(ImportSummary summary)
    {
        Title = HeadingText;
        DialogShell.Style(this, 560);
        // V200-19 G3: as tall as its list, up to 520, so a short report is not a few lines in a large empty dialog.
        SizeToContent = SizeToContent.Height;
        MaxHeight = 520;

        var lines = new StackPanel { Name = "ImportReportList", Spacing = 16 };
        var top = Ui.Text(Lead(summary));
        top.Name = "ImportReportLead";
        top.TextWrapping = TextWrapping.Wrap;
        lines.Children.Add(top);
        foreach (var group in Groups(summary))
        {
            var block = new StackPanel { Spacing = 4 };
            var head = Ui.H3($"{Capital(group.Reason)} ({group.Count})");
            head.TextWrapping = TextWrapping.Wrap;
            block.Children.Add(head);
            foreach (var file in group.Files.Take(MaxNamesPerGroup))
            {
                var name = Ui.Hint(file);
                name.TextWrapping = TextWrapping.Wrap;
                block.Children.Add(name);
            }

            if (group.Count > Math.Min(group.Files.Count, MaxNamesPerGroup))
            {
                var more = Ui.Hint($"and {group.Count - Math.Min(group.Files.Count, MaxNamesPerGroup):N0} more");
                more.Name = "ImportReportMore";
                block.Children.Add(more);
            }

            lines.Children.Add(block);
        }

        var close = DialogShell.Primary("Close");
        close.Name = "ImportReportCloseButton";
        close.IsCancel = true;
        close.Click += (_, _) => Close();
        Content = DialogShell.Build("FloppyDisk", HeadingText, new ScrollViewer { Content = lines }, [close], fill: true);
    }

    /// <summary>"Added 3 games. 5 files were skipped:" (the groups follow).</summary>
    internal static string Lead(ImportSummary summary)
    {
        var added = summary.Imported.Count switch
        {
            0 => "No games were added.",
            1 => "Added 1 game.",
            var n => $"Added {n} games.",
        };
        var skipped = (summary.Skipped.Count + summary.LeftOut) switch
        {
            0 => "",
            1 => " 1 file was skipped:",
            var n => $" {n} files were skipped:",
        };
        var stopped = summary.NotReached > 0 ? $" Stopped before {summary.NotReached} more." : "";
        return added + skipped + stopped;
    }

    /// <summary>The skipped files grouped by reason, the biggest group last so the rarer, more telling reasons come first. V200-19 G3:
    /// the files a folder search left out unopened (not game types) are named too, under "not a game file"; <c>Count</c> is the
    /// group's full size, <c>Files</c> the names known (left-out names stop at <see cref="LibraryImportBatch.MaxListedLeftOut"/>).</summary>
    internal static IReadOnlyList<(string Reason, int Count, IReadOnlyList<string> Files)> Groups(ImportSummary summary)
    {
        var named = summary.Skipped.Select(s => (Reason: s.Reason!, s.Path))
            .Concat(summary.LeftOutFiles.Select(p => (Reason: LibraryImportBatch.Reasons.NotAGame, Path: p)));
        var unnamed = summary.LeftOut - summary.LeftOutFiles.Count;
        var groups = named.GroupBy(s => s.Reason)
            .Select(g => (Reason: g.Key, Count: g.Count() + (g.Key == LibraryImportBatch.Reasons.NotAGame ? unnamed : 0),
                Files: (IReadOnlyList<string>)[.. g.Select(f => Path.GetFileName(f.Path.TrimEnd('\\', '/')))]))
            .ToList();
        if (unnamed > 0 && !groups.Any(g => g.Reason == LibraryImportBatch.Reasons.NotAGame))
        {
            groups.Add((LibraryImportBatch.Reasons.NotAGame, unnamed, []));
        }

        return [.. groups.OrderBy(g => g.Count).ThenBy(g => g.Reason, StringComparer.Ordinal)];
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
