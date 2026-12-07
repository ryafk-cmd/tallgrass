using Avalonia.Styling;

namespace Tallgrass.App.Theme;

/// <summary>Task V115-10a: the app's own theme variants beyond Light and Dark. HighContrast inherits Dark's Fluent controls and takes the
/// HighContrast palette of Palette/Colours.axaml; a high-contrast switch (V115-13) sets RequestedThemeVariant to it.</summary>
public static class TgThemeVariants
{
    public static readonly ThemeVariant HighContrast = new("HighContrast", ThemeVariant.Dark);
}
