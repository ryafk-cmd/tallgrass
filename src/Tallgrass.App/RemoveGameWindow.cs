using Avalonia.Controls;

namespace Tallgrass.App;

/// <summary>Task V179-2: "Remove <title>?" before a game leaves the library list. Its file and saves stay on disk, so the dialog says
/// where they are and that adding the file again brings everything back. Cancel is the default (Enter and Esc). Closes true to remove.</summary>
internal sealed class RemoveGameWindow : Window
{
    internal RemoveGameWindow(string title, string folder, int olderVersions, string version = "", int otherVersions = 0)
    {
        // DialogShell.Style blanks Title (the drawn title bar stays empty), so the heading keeps its own copy (S1024: the dialog showed no heading).
        Heading = $"Remove {title}?";
        Title = Heading;
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 460);

        var older = olderVersions switch
        {
            0 => "",
            1 => " Its older version goes too.",
            _ => $" Its {olderVersions} older versions go too.",
        };
        // The folder gets its own line: a long path wrapped mid-word inside the sentence (S1024 picture).
        var stays = Ui.Text("It leaves the library list. The game file and its saves stay on this PC, in this folder:");
        var where = Ui.Hint(folder);
        where.Name = "RemoveGameFolder";
        var back = Ui.Text($"Its Pokémon leave the Pokémon page until you add it again; adding the same file later brings everything back.{older}");
        // V182-RL: a tile of "2 versions" removes only the one shown, so the dialog names it and says the rest stay.
        var lines = new List<TextBlock> { stays, where, back };
        if (version.Length > 0)
        {
            var others = otherVersions == 1 ? "Its other version stays in the library." : $"Its {otherVersions} other versions stay in the library.";
            lines.Insert(0, Ui.Text($"This removes one version only: {version}. {others}"));
        }

        foreach (var line in lines)
        {
            line.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        }

        var text = new StackPanel { Spacing = 8 };
        text.Children.AddRange(lines);
        var remove = DialogShell.Primary("Remove from library", isDefault: false);
        remove.Name = "RemoveGameConfirmButton";
        var cancel = DialogShell.Ghost("Cancel");
        cancel.Name = "RemoveGameCancelButton";
        cancel.IsDefault = true;
        cancel.IsCancel = true;
        remove.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);

        Content = DialogShell.Build("Warning", Heading, text, [remove, cancel]);
    }

    /// <summary>"Remove &lt;title&gt;?", the h2 beside the warning icon.</summary>
    internal string Heading { get; }
}
