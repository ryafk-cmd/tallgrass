using Avalonia.Controls;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V12-6: "Randomize a game": pick an original game from the library and one of the presets saved in the randomizer
/// folder. Closes with the pair, or null on Cancel.</summary>
internal sealed class RandomizerWindow : Window
{
    internal RandomizerWindow(IReadOnlyList<LibraryEntry> games, IReadOnlyList<RandomizerPreset> presets)
    {
        Title = "Randomize a game";
        SizeToContent = SizeToContent.Height;
        DialogShell.Style(this, 460);

        var game = new ComboBox
        {
            ItemsSource = games,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<LibraryEntry>(
                (e, _) => new TextBlock { Text = e is null ? "" : BasePickerWindow.Label(e) }),
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var preset = new ComboBox
        {
            ItemsSource = presets,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<RandomizerPreset>((p, _) => new TextBlock { Text = p?.Name ?? "" }),
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var ok = DialogShell.Primary("Randomize");
        var cancel = DialogShell.Ghost("Cancel");
        ok.Click += (_, _) => Close(game.SelectedItem is LibraryEntry g && preset.SelectedItem is RandomizerPreset p ? (g, p) : null);
        cancel.Click += (_, _) => Close(null);

        var body = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Ui.Text("Game"),
                game,
                Ui.Text("Preset (your saved randomizer settings)"),
                preset,
                Ui.Hint("The result is added to your library as a new game based on this one; the original is not changed."),
            },
        };
        Content = DialogShell.Build("Shuffle", "Randomize a game", body, [ok, cancel]);
    }
}
