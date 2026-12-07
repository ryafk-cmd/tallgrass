using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Tallgrass.App;

/// <summary>Task V115-13e (D-25): the one look of every App dialog window: a Surface3 plate (Border.dialog) with a 24 epx gutter, an
/// icon and an h2 title, the body, and a right-aligned button row (primary action first in code, then a ghost Cancel). Windows only
/// supply the icon, title, body and buttons; sizes, colour and spacing live in Theme/Tallgrass.axaml.</summary>
internal static class DialogShell
{
    /// <summary>Name of the hidden panel <see cref="Build"/> adds under a content-sized dialog's buttons for the on-screen keyboard.</summary>
    internal const string KeyboardHostName = "DialogKeyboardHost";

    /// <summary>A primary (accent) button; <paramref name="isDefault"/> makes Enter press it.</summary>
    internal static Button Primary(string label, bool isDefault = true)
    {
        var button = new Button { Content = label, IsDefault = isDefault };
        button.Classes.Add("primary");
        return button;
    }

    /// <summary>A quiet button (Cancel, "Start fresh"); <paramref name="isCancel"/> makes Esc press it.</summary>
    internal static Button Ghost(string label, bool isCancel = true)
    {
        var button = new Button { Content = label, IsCancel = isCancel };
        button.Classes.Add("ghost");
        return button;
    }

    /// <summary>Give <paramref name="window"/> the dialog look: fixed width, no resize, themed background and font.</summary>
    internal static void Style(Window window, double width)
    {
        window.Width = width;
        window.CanResize = false;
        window.CanMinimize = false;
        window.CanMaximize = false;
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        TitleBar.Extend(window);
        TitleBar.HideDrawnTitle(window);
        window.Bind(TemplatedControl.BackgroundProperty, window.GetResourceObservable("TgSurface3Brush"));
        window.Bind(TemplatedControl.FontFamilyProperty, window.GetResourceObservable("TgFont"));
    }

    /// <summary>Title row, <paramref name="body"/>, then the buttons. A <see cref="Control"/> with <paramref name="fill"/> takes the
    /// remaining height (a list); otherwise the dialog sizes to its content.</summary>
    internal static Border Build(string icon, string title, Control body, IReadOnlyList<Button> buttons, bool fill = false)
    {
        var heading = Ui.H2(title);
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.TextWrapping = TextWrapping.Wrap;
        // V183-3d: a DockPanel gives the heading the row's width, so a long title (a patch's own question) wraps instead of running off.
        var mark = Ui.Icon(icon, 24);
        mark.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(mark, Dock.Left);
        var titleRow = new DockPanel { LastChildFill = true, Children = { mark, heading } };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var button in buttons) row.Children.Add(button);

        Control content;
        if (fill)
        {
            var dock = new DockPanel { LastChildFill = true };
            titleRow.Margin = new Thickness(0, 0, 0, 16);
            row.Margin = new Thickness(0, 16, 0, 0);
            DockPanel.SetDock(titleRow, Dock.Top);
            DockPanel.SetDock(row, Dock.Bottom);
            dock.Children.Add(titleRow);
            dock.Children.Add(row);
            // V200-17: the same hidden keyboard panel, so a controller can work a filling dialog too (DialogPad needs it).
            var keys = new Grid { Name = KeyboardHostName, IsVisible = false };
            DockPanel.SetDock(keys, Dock.Bottom);
            dock.Children.Add(keys);
            dock.Children.Add(body);
            content = dock;
        }
        else
        {
            row.Margin = new Thickness(0, 8, 0, 0);
            // V133-2b: a hidden panel under the buttons; DialogPad shows the on-screen keyboard plate in it.
            content = new StackPanel { Spacing = 16, Children = { titleRow, body, row, new Grid { Name = KeyboardHostName, IsVisible = false } } };
        }

        // V115-S2: the plate's 24 epx gutter sits under the 48 epx title bar, so the drag strip pulls out over the top gutter and
        // the two side gutters; the system caption buttons draw over its right end.
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var strip = DragStrip(new Thickness(-24, -24, -24, 0));
        Grid.SetRow(content, 1);
        layout.Children.Add(strip);
        layout.Children.Add(content);
        var shell = new Border { Child = layout };
        shell.Classes.Add("dialog");
        return shell;
    }

    /// <summary>The empty, draggable title-bar strip of a dialog or gallery window (role TitleBar, 48 epx tall).</summary>
    internal static Border DragStrip(Thickness margin)
    {
        var strip = new Border { Height = TitleBar.Height, Background = Brushes.Transparent, Margin = margin };
        TitleBar.MarkDragArea(strip);
        return strip;
    }
}
