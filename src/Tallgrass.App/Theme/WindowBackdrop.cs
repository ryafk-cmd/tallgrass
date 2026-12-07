using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;

namespace Tallgrass.App;

/// <summary>Task V125-1: the optional Windows 11 Mica ground of the main window (Settings > Display > Windows 11 backdrop). Mica needs a
/// transparent window Background and Windows to grant it (Windows 11 only); until it does, and whenever the player has not asked, the
/// window keeps the solid Tallgrass ground from the theme. The title bar already extends over the ground (<see cref="TitleBar"/>), so the
/// system caption buttons sit on the backdrop without any extra drawing.</summary>
internal static class WindowBackdrop
{
    /// <summary>Mica is wanted only when the player asked and neither Reduce motion nor Windows high contrast is on.</summary>
    internal static bool Wanted(bool preference, bool reduceMotion, bool highContrast) => preference && !reduceMotion && !highContrast;

    /// <summary>True while Windows has "Contrast themes" on; the player then always gets the solid ground.</summary>
    internal static bool HighContrastOn() =>
        Avalonia.Application.Current?.PlatformSettings?.GetColorValues().ContrastPreference == ColorContrastPreference.High;

    internal static void SetHint(Window window, bool wanted) =>
        window.TransparencyLevelHint = wanted ? [WindowTransparencyLevel.Mica, WindowTransparencyLevel.None] : [WindowTransparencyLevel.None];

    internal static bool IsMica(Window window) => window.ActualTransparencyLevel == WindowTransparencyLevel.Mica;

    /// <summary>Transparent while Mica is the ground; otherwise the local value is cleared so the theme's solid ground shows again.</summary>
    internal static void SetGround(Window window, bool mica)
    {
        if (mica)
        {
            window.Background = Brushes.Transparent;
        }
        else
        {
            window.ClearValue(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty);
        }
    }
}
