using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>Task V183-2 (Comfort only): a patch's base checksum matches no game in the library, so before it is put on the
/// nearest game anyway the player is told what it was made for, which game it would go on and that it may not run right.
/// Cancel is the default (Enter and Esc). Closes true to apply anyway.</summary>
internal sealed class ApplyAnywayWindow : Window
{
    internal const string HeadingText = "Apply this patch anyway?"; // the longer "made for a different version" ran off the 460 dialog (shots)

    internal ApplyAnywayWindow(string patchName, string need, string baseTitle)
    {
        // DialogShell.Style blanks Title, so the heading keeps its own copy (as RemoveGameWindow, S1024).
        Title = HeadingText;
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 460);

        var needLine = Ui.Text($"{patchName}: {need}");
        needLine.Name = "ApplyAnywayNeed";
        var onLine = Ui.Text($"It would be put on {baseTitle}, the closest game in your library.");
        onLine.Name = "ApplyAnywayBase";
        var warn = Ui.Error("It may not start or may break later. Your original game is not changed.");
        foreach (var line in new[] { needLine, onLine })
        {
            line.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        }

        var text = new StackPanel { Spacing = 8 };
        text.Children.AddRange([needLine, onLine, warn]);
        var apply = DialogShell.Primary("Apply anyway", isDefault: false);
        apply.Name = "ApplyAnywayConfirmButton";
        var cancel = DialogShell.Ghost("Cancel");
        cancel.Name = "ApplyAnywayCancelButton";
        cancel.IsDefault = true;
        cancel.IsCancel = true;
        apply.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);

        Content = DialogShell.Build("Warning", HeadingText, text, [apply, cancel]);
    }
}
