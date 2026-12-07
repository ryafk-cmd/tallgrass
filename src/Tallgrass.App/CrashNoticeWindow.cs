using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>Task V200-2: the notice <see cref="CrashNet"/> shows after an unexpected error in the window. One button (OK, Enter and
/// Esc); the window behind it stays open and usable. Names the crash file so it can be pasted to the Manager.</summary>
internal sealed class CrashNoticeWindow : Window
{
    internal const string HeadingText = "Something went wrong";

    internal CrashNoticeWindow(string message, string? crashFile)
    {
        // DialogShell.Style blanks Title, so the heading keeps its own copy (as RemoveGameWindow, S1024).
        Title = HeadingText;
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 460);

        var text = new StackPanel { Spacing = 8 };
        var line = Ui.Text(message);
        line.Name = "CrashNoticeMessage";
        line.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        text.Children.Add(line);
        // V200-9 picture check: the path gets its own line, so it is not split after "C:" mid-sentence.
        var where = Ui.Hint(crashFile is null
            ? "A note about it could not be written."
            : "A note about it was saved here, so it can be fixed:");
        where.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        text.Children.Add(where);
        if (crashFile is not null)
        {
            var file = Ui.Hint(crashFile);
            file.Name = "CrashNoticeFile";
            file.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            text.Children.Add(file);
        }

        var ok = DialogShell.Primary("OK");
        ok.Name = "CrashNoticeOkButton";
        ok.IsCancel = true;
        ok.Click += (_, _) => Close();

        Content = DialogShell.Build("Warning", HeadingText, text, [ok]);
    }
}
