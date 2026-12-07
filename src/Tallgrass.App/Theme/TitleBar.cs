using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Automation;

namespace Tallgrass.App;

/// <summary>Task V115-S2: the one 48 epx title bar of every App window. The client area is extended into the decorations while the
/// window keeps WindowDecorations.Full, so Windows still draws the caption buttons and keeps snap layouts, drag-to-restore and the
/// minimise/maximise animations (BorderOnly would lose them, knowledge/ui-research.md). The window supplies a drag area (a control
/// with an empty background) and clears the caption buttons with <see cref="CaptionInset"/>.</summary>
internal static class TitleBar
{
    /// <summary>The bar's height in epx (the Win11 caption buttons are 46 x 3 wide and are made as tall as the bar).</summary>
    internal const double Height = 48;

    /// <summary>Width the system caption buttons take at the right edge, plus a breath of 8 epx.</summary>
    internal const double CaptionInset = 46 * 3 + 8;

    /// <summary>Extend <paramref name="window"/> into its title bar; call before it is shown.</summary>
    internal static void Extend(Window window)
    {
        window.WindowDecorations = WindowDecorations.Full;
        window.ExtendClientAreaToDecorationsHint = true;
        window.ExtendClientAreaTitleBarHeightHint = Height;
    }

    /// <summary>Make <paramref name="area"/> the drag area: dragging it moves the window, double-clicking maximises it.</summary>
    internal static void MarkDragArea(Control area) =>
        WindowDecorationProperties.SetElementRole(area, WindowDecorationsElementRole.TitleBar);

    /// <summary>The system draws the window Title as small caption text over the extended bar, where our own brand mark already sits
    /// (tried and rejected: hiding it in the visual tree, SetWindowThemeAttribute NODRAWCAPTION). So an extended window has an empty
    /// Title and carries its name for screen readers in AutomationProperties.Name instead.</summary>
    internal static void HideDrawnTitle(Window window)
    {
        AutomationProperties.SetName(window, window.Title);
        window.Title = "";
    }

    /// <summary>Title text and icons dim while the window is in the background (WinUI title-bar guidance).</summary>
    internal static void DimWhenInactive(Window window, Control bar)
    {
        window.Activated += (_, _) => bar.Opacity = 1;
        window.Deactivated += (_, _) => bar.Opacity = 0.6;
    }

    /// <summary>Right padding that keeps content of width <paramref name="contentWidth"/>, centred in a window <paramref name="windowWidth"/>
    /// wide, clear of the caption buttons. Rounded up to the 4 epx grid.</summary>
    internal static double RightClearance(double windowWidth, double contentWidth, double contentGutter)
    {
        var gap = Math.Max(0, (windowWidth - Math.Min(windowWidth, contentWidth)) / 2);
        return Math.Ceiling(Math.Max(0, CaptionInset - gap - contentGutter) / 4) * 4;
    }
}
