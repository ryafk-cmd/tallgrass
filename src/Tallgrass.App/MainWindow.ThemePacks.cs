using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V119-9: Settings > Display > Theme packs. Tiles for the built-in look and every folder under the library's themes folder; a pack
/// that fails validation stays listed with its one reason and can never be chosen. Choosing saves the folder name and re-skins the app at once.</summary>
public partial class MainWindow
{
    private IReadOnlyList<ThemePack> _themePacks = [];

    internal IReadOnlyList<ThemePack> ThemePackList => _themePacks;

    internal IEnumerable<ToggleButton> ThemePackTileButtons => ThemePackTiles.Children.OfType<ToggleButton>();

    internal void InitThemePacks()
    {
        ThemePacksOpenButton.Click += (_, _) => OpenFolder(ThemePacks.Folder(_libraryRoot));
        ThemePacksRefreshButton.Click += (_, _) => LoadThemePacks();
        LoadThemePacks();
    }

    /// <summary>Reads the themes folder, puts the chosen pack in force (the built-in look when none is chosen or the pack is gone or wrong) and redraws the tiles.</summary>
    internal void LoadThemePacks()
    {
        _themePacks = ThemePacks.Load(_libraryRoot);
        var folder = Offered("theme-packs") ? ReadPrefs().ThemePackFolder : ""; // V200-6: an Extra
        if (Avalonia.Application.Current is { } app)
        {
            ThemePackLook.Apply(app, ThemePacks.Find(_libraryRoot, folder));
            ApplyThemeFromPrefs();
            ApplyHeroAccent();
        }

        ThemePackAppearanceNote.IsVisible = ThemePackLook.Active is not null;
        var previous = _settingsLoading;
        _settingsLoading = true;
        ThemePackTiles.Children.Clear();
        ThemePackTiles.Children.Add(Tile(null, folder));
        foreach (var pack in _themePacks)
        {
            ThemePackTiles.Children.Add(Tile(pack, folder));
        }

        _settingsLoading = previous;
    }

    private ToggleButton Tile(ThemePack? pack, string chosen)
    {
        var body = new StackPanel { Spacing = 8 };
        if (pack is null)
        {
            body.Children.Add(Ui.Strong("Tallgrass"));
            body.Children.Add(Ui.Hint("The built-in look"));
        }
        else
        {
            if (pack.IsUsable)
            {
                body.Children.Add(ThemePackLook.Swatches(pack));
            }

            body.Children.Add(Ui.Strong(pack.Name));
            if (pack.Error is { } error)
            {
                body.Children.Add(Ui.Text(error, "hint"));
                ((TextBlock)body.Children[^1]).MaxWidth = 216;
                ((TextBlock)body.Children[^1]).TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            }
            else
            {
                body.Children.Add(Ui.Hint($"{(pack.Dark ? "Dark" : "Light")}{(pack.Font is { } f ? $" · {f}" : "")}"));
                if (pack.Font is { } font && !ThemePackLook.FontInstalled(font))
                {
                    body.Children.Add(Ui.Hint("Font not installed here; the usual one is used."));
                }

                if (pack.Warning is { } warning)
                {
                    var note = Ui.Hint("Hard to read: " + warning);
                    note.MaxWidth = 216;
                    note.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                    body.Children.Add(note);
                }
            }
        }

        var tile = new ToggleButton
        {
            Content = body,
            Margin = new Avalonia.Thickness(0, 0, 12, 12),
            IsChecked = pack is null ? ThemePackLook.Active is null : ThemePackLook.Active is { } a && string.Equals(a.Folder, pack.Folder, StringComparison.OrdinalIgnoreCase),
            Tag = pack?.Folder ?? "",
        };
        tile.Classes.Add("stylecard");
        tile.Classes.Add("packtile");
        Avalonia.Automation.AutomationProperties.SetName(tile, pack is null ? "Built-in look" : $"Theme pack {pack.Name}" + (pack.Error is null ? "" : ", not usable"));
        tile.Click += (_, _) => ChooseThemePack(pack);
        return tile;
    }

    private void ChooseThemePack(ThemePack? pack)
    {
        if (_settingsLoading)
        {
            return;
        }

        if (pack is { IsUsable: false })
        {
            LoadThemePacks();
            ShowStatus($"{pack.Name} cannot be used: {pack.Error}");
            return;
        }

        SaveSetting(() => Prefs.Apply(s => s.SetThemePack(pack?.Folder ?? "")));
        LoadThemePacks();
    }
}
