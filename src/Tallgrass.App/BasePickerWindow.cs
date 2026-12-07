using Avalonia.Controls;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V12-1: "Which game is this patch for?" An IPS patch names no base game, so when more than one game in the
/// library could fit, the user picks. Closes with the chosen <see cref="LibraryEntry"/>, or null on Cancel.</summary>
internal sealed class BasePickerWindow : Window
{
    private readonly ListBox _list;

    internal BasePickerWindow(string patchName, IReadOnlyList<LibraryEntry> candidates)
    {
        Title = "Choose the game to patch";
        Height = 420;
        DialogShell.Style(this, 460);

        _list = new ListBox
        {
            ItemsSource = candidates.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<LibraryEntry>(
                (e, _) => new TextBlock { Text = e is null ? "" : Label(e) }),
            SelectedIndex = 0,
        };
        var ok = DialogShell.Primary("Patch this game");
        var cancel = DialogShell.Ghost("Cancel");
        ok.Click += (_, _) => Close(_list.SelectedItem as LibraryEntry);
        cancel.Click += (_, _) => Close(null);
        _list.DoubleTapped += (_, _) => Close(_list.SelectedItem as LibraryEntry);

        // V183-2: also shown before "Apply anyway" for a UPS/BPS that names a version you do not have, so it no longer says the patch names no game.
        var hint = Ui.Hint($"Several games could fit \"{patchName}\". Pick the original game to apply it to.");
        var body = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(hint, Dock.Top);
        hint.Margin = new Avalonia.Thickness(0, 0, 0, 8);
        body.Children.Add(hint);
        body.Children.Add(_list);
        Content = DialogShell.Build("Hammer", "Choose the game to patch", body, [ok, cancel], fill: true);
    }

    internal LibraryEntry? Selected => _list.SelectedItem as LibraryEntry;

    /// <summary>The row text: title and region, once. Some titles already end with their region ("Pocket Monsters Green (Japan)"),
    /// which showed "(Japan) (Japan)" (V183-3d pictures).</summary>
    internal static string Label(LibraryEntry e) =>
        e.Region.Length == 0 || e.Title.EndsWith($"({e.Region})", StringComparison.OrdinalIgnoreCase) ? e.Title : $"{e.Title} ({e.Region})";
}
