using Avalonia.Controls;
using Avalonia.Layout;

namespace Tallgrass.App;

/// <summary>Task V183-3d: a BSP patch's own menu question (Pokémon Prism asks "Release ROM / Debug ROM / GBS file"). Looks like
/// <see cref="BasePickerWindow"/>: the script's last line is the heading, its earlier lines the text above, one button per option
/// (the first is the default) and Cancel, which adds nothing. The same for Classic and Comfort: the question is the patch's, not
/// a helper. Closes with the option's index, or null on Cancel.</summary>
internal sealed class BspMenuWindow : Window
{
    internal const string FallbackHeading = "This patch asks a question";

    internal BspMenuWindow(string patchName, string text, IReadOnlyList<string> options)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var heading = lines.Length > 0 ? lines[^1] : FallbackHeading;
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 460);

        var body = new StackPanel { Spacing = 8 };
        var said = lines.Length > 1 ? string.Join('\n', lines[..^1]) : $"{patchName} asks you to pick one.";
        var saidText = Ui.Text(said);
        saidText.Name = "BspMenuText";
        saidText.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        body.Children.Add(saidText);

        var choices = new StackPanel { Name = "BspMenuOptions", Spacing = 8, Margin = new Avalonia.Thickness(0, 8, 0, 0) };
        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            var option = i == 0 ? DialogShell.Primary(options[i]) : new Button { Content = options[i] };
            option.HorizontalAlignment = HorizontalAlignment.Stretch;
            option.HorizontalContentAlignment = HorizontalAlignment.Center;
            option.Click += (_, _) => Close(index);
            choices.Children.Add(option);
        }

        // A patch may list many options; past a screenful they scroll.
        body.Children.Add(new ScrollViewer { Content = choices, MaxHeight = 320, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });

        var cancel = DialogShell.Ghost("Cancel");
        cancel.Name = "BspMenuCancelButton";
        cancel.Click += (_, _) => Close(null);
        Content = DialogShell.Build("Hammer", heading, body, [cancel]);
    }
}
