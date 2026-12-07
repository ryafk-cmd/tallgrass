using Avalonia.Controls;
using Avalonia.Media;

namespace Tallgrass.App.Theme;

/// <summary>Task V200-11: measures a text block in its own font (kept in Theme/, where font sizes may be named).</summary>
internal static class TextMeasure
{
    /// <summary>The width of the text on one line (no wrapping), rounded up, plus one DIP.</summary>
    internal static double OneLineWidth(TextBlock text)
    {
        var formatted = new FormattedText(text.Text ?? "", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), text.FontSize, null);
        return Math.Ceiling(formatted.WidthIncludingTrailingWhitespace) + 1;
    }

    /// <summary>The height of one line: the set line height, else 1.2 times the font size.</summary>
    internal static double LineHeight(TextBlock text) => text.LineHeight is > 0 and var height ? height : text.FontSize * 1.2;
}
