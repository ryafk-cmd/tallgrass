using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Tallgrass.App.Theme;

/// <summary>Task V115-G1: the TV screen is drawn for a dark room in every theme, and its Viewbox leaves bars when the window is not 16:9, so
/// the TV host paints the Dark theme's own background behind it (a Light window showed white bars).
/// V200-19 LF3 F5: Big Picture is Dark by design in Dark and Light, and High contrast in High contrast (TvView and PadFolderBrowser
/// scopes). The window itself takes that look while Big Picture shows, so the caption buttons are drawn for it (Light drew dark glyphs on
/// the dark screen), and the bars are the same look's ground (High contrast had Dark's #0A0C10 bars round its black screen).</summary>
internal static class TvBackdrop
{
    /// <summary>Big Picture's look for the app's current one: High contrast stays, every other look is Dark.</summary>
    internal static ThemeVariant Look(ThemeVariant? app) => app == TgThemeVariants.HighContrast ? TgThemeVariants.HighContrast : ThemeVariant.Dark;

    internal static void Apply(Window window, ContentControl host)
    {
        var look = Look(Application.Current?.ActualThemeVariant);
        // Only a look the app does not have is set on the window (Light), so Dark and High contrast change with the app as before.
        if (look == Application.Current?.ActualThemeVariant)
        {
            Clear(window);
        }
        else
        {
            window.RequestedThemeVariant = look;
        }

        host.Background = Application.Current is { } app && app.TryGetResource("TgBackBrush", look, out var back) && back is IBrush brush ? brush : Brushes.Black;
    }

    /// <summary>Big Picture closed: the window follows the app's look again.</summary>
    internal static void Clear(Window window) => window.ClearValue(TopLevel.RequestedThemeVariantProperty);
}
