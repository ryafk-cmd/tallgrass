using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Styling;

namespace Tallgrass.App;

/// <summary>Task V115-10d: the hidden Style gallery. Every control family of the design system in every state, plus the colour, type
/// and elevation tokens and the vendored Phosphor glyphs, so a theme change is judged in one picture. Opened with Ctrl+Shift+F9 from
/// the main window; never listed in a menu. Hover, pressed and focus are shown by setting the control's pseudo-classes (the real
/// pointer and keyboard paths are covered by QaStates), so what this page draws is the look, not the behaviour.</summary>
internal sealed class StyleGalleryWindow : Window
{
    internal static readonly string[] States = ["Rest", "Hover", "Pressed", "Focus", "Disabled"];

    /// <summary>The glyph names in Icons.axaml (Regular; Fill exists for the ones marked).</summary>
    internal static readonly (string Name, bool HasFill)[] Glyphs =
    [
        ("Play", true), ("Books", true), ("Wrench", false), ("GearSix", false), ("Plus", false), ("MagnifyingGlass", false),
        ("Check", false), ("CaretDown", false), ("X", false), ("Warning", false), ("GameController", false), ("FloppyDisk", false),
    ];

    private static readonly string[] Colours =
    [
        "TgBackBrush", "TgSurface1Brush", "TgSurface2Brush", "TgSurface3Brush", "TgTextBrush", "TgMutedBrush", "TgDimBrush",
        "TgAccentBrush", "TgOnAccentBrush", "TgSelectedBrush", "TgControlEdgeBrush", "TgEdgeBrush", "TgDisabledBrush", "TgWarnBrush",
    ];

    private static readonly string[] TypeSteps = ["display", "title", "subtitle", "bodylarge", "body", "caption"];
    private static readonly string[] Elevations = ["TgElevationRest", "TgElevationHover", "TgElevationOverlay"];

    /// <summary>LF2-1: the radius roles of Theme/Palette/Radii.axaml (docs/design-system.md), smallest first.</summary>
    private static readonly (string Role, string Key)[] RadiusRoles =
    [
        ("input", "TgRadiusInput"), ("tile", "TgRadiusSmall"), ("button", "TgRadiusButton"), ("button large", "TgRadiusButtonLarge"),
        ("card", "TgRadiusCard"), ("hero", "TgRadiusHero"), ("overlay", "TgRadiusOverlay"), ("chip, nav, icon", "TgRadiusPill"),
    ];

    /// <summary>LF2-1: the surface ramp by role: the ground, zones (groups), objects (cards) and raised or focused objects.</summary>
    private static readonly (string Role, string Key)[] SurfaceRamp =
    [
        ("ground", "TgBackBrush"), ("zone", "TgZoneBrush"), ("object", "TgObjectBrush"), ("raised", "TgRaisedBrush"),
    ];

    internal StyleGalleryWindow()
    {
        Title = "Style gallery";
        Width = 1100;
        Height = 900;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Name = "StyleGalleryWindow";
        TitleBar.Extend(this);
        TitleBar.HideDrawnTitle(this);

        var body = new StackPanel { Margin = new Thickness(24), Spacing = 24, MaxWidth = 1052 };
        body.Children.Add(Ui.Text("Style gallery", "title"));
        body.Children.Add(Section("Colour tokens", ColourRow()));
        body.Children.Add(Section("Type scale", TypeColumn()));
        body.Children.Add(Section("Surface ramp", RampRow()));
        body.Children.Add(Section("Radius by role", RadiusRow()));
        body.Children.Add(Section("Elevation", ElevationRow()));
        body.Children.Add(Section("Buttons", ButtonGrid()));
        body.Children.Add(Section("Navigation and pills", NavRow()));
        body.Children.Add(Section("Fields and toggles", FieldGrid()));
        body.Children.Add(Section("Surfaces", SurfaceRow()));
        body.Children.Add(Section("Icons (Phosphor, MIT)", IconGrid()));
        var scroll = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(scroll, 1);
        layout.Children.Add(DialogShell.DragStrip(new Thickness(0)));
        layout.Children.Add(scroll);
        Content = layout;
    }

    private static StackPanel Section(string title, Control content)
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Ui.Text(title, "subtitle"));
        panel.Children.Add(content);
        return panel;
    }

    private static Border Swatch(string brushKey)
    {
        var swatch = new Border { Width = 56, Height = 56, BorderThickness = new Thickness(4) };
        swatch.Classes.Add("swatch");
        swatch.Bind(Border.CornerRadiusProperty, swatch.GetResourceObservable("TgRadiusCard"));
        swatch.Bind(Border.BackgroundProperty, swatch.GetResourceObservable(brushKey));
        swatch.Bind(Border.BorderBrushProperty, swatch.GetResourceObservable("TgEdgeBrush"));
        return swatch;
    }

    private static WrapPanel ColourRow()
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var key in Colours)
        {
            var cell = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 12), Width = 100 };
            cell.Children.Add(Swatch(key));
            cell.Children.Add(Ui.Text(key.Replace("Tg", "").Replace("Brush", ""), "caption"));
            wrap.Children.Add(cell);
        }

        return wrap;
    }

    private static StackPanel TypeColumn()
    {
        var column = new StackPanel { Spacing = 8 };
        foreach (var step in TypeSteps)
        {
            column.Children.Add(Ui.Text(step + " - The quick brown fox jumps over 1234567890", step));
        }

        // The TV title step (x1.5 of display) has no text class: TV mode sets it on its own titles.
        var tv = new TextBlock { Text = "tv title - Pokemon Crystal", TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        tv.Bind(TextBlock.FontSizeProperty, tv.GetResourceObservable("TgFontTvTitle"));
        tv.Bind(TextBlock.LineHeightProperty, tv.GetResourceObservable("TgLineTvTitle"));
        column.Children.Add(tv);
        return column;
    }

    private static WrapPanel RampRow()
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (role, key) in SurfaceRamp)
        {
            var plate = new Border { Width = 160, Height = 80, Margin = new Thickness(0, 0, 12, 12), Child = Ui.Text(role, "caption") };
            plate.Bind(Border.BackgroundProperty, plate.GetResourceObservable(key));
            plate.Bind(Border.CornerRadiusProperty, plate.GetResourceObservable("TgRadiusCard"));
            plate.Child!.HorizontalAlignment = HorizontalAlignment.Center;
            plate.Child.VerticalAlignment = VerticalAlignment.Center;
            wrap.Children.Add(plate);
        }

        return wrap;
    }

    private static WrapPanel RadiusRow()
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (role, key) in RadiusRoles)
        {
            var cell = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 12), Width = 112 };
            var box = new Border { Width = 96, Height = 48 };
            box.Classes.Add("radiusbox");
            box.Bind(Border.CornerRadiusProperty, box.GetResourceObservable(key));
            box.Bind(Border.BackgroundProperty, box.GetResourceObservable("TgRaisedBrush"));
            cell.Children.Add(box);
            cell.Children.Add(Ui.Text(role, "caption"));
            wrap.Children.Add(cell);
        }

        return wrap;
    }

    private static StackPanel ElevationRow()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(8) };
        foreach (var key in Elevations)
        {
            var box = new Border { Width = 160, Height = 80, Child = Ui.Text(key.Replace("TgElevation", ""), "caption") };
            box.Classes.Add("elevationbox");
            box.Bind(Border.CornerRadiusProperty, box.GetResourceObservable("TgRadiusCard"));
            box.Bind(Border.BackgroundProperty, box.GetResourceObservable("TgObjectBrush"));
            box.Bind(Border.BoxShadowProperty, box.GetResourceObservable(key));
            box.Child!.HorizontalAlignment = HorizontalAlignment.Center;
            box.Child.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(box);
        }

        return row;
    }

    /// <summary>Sets one state on a control by its pseudo-classes; Rest sets nothing, Disabled sets IsEnabled.</summary>
    internal static T InState<T>(T control, string state) where T : Control
    {
        var pseudo = (IPseudoClasses)control.Classes;
        switch (state)
        {
            case "Hover":
                pseudo.Set(":pointerover", true);
                break;
            case "Pressed":
                pseudo.Set(":pointerover", true);
                pseudo.Set(":pressed", true);
                break;
            case "Focus":
                pseudo.Set(":focus", true);
                pseudo.Set(":focus-visible", true);
                break;
            case "Disabled":
                control.IsEnabled = false;
                break;
        }

        return control;
    }

    private static Grid StateGrid(IReadOnlyList<(string Label, Func<string, Control> Make)> rows)
    {
        var grid = new Grid { RowSpacing = 8, ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        foreach (var _ in States)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var c = 0; c < States.Length; c++)
        {
            var head = Ui.Text(States[c], "caption", "muted");
            Grid.SetColumn(head, c + 1);
            grid.Children.Add(head);
        }

        for (var r = 0; r < rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = Ui.Text(rows[r].Label, "caption");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Width = 120;
            Grid.SetRow(label, r + 1);
            grid.Children.Add(label);
            for (var c = 0; c < States.Length; c++)
            {
                var cell = rows[r].Make(States[c]);
                cell.HorizontalAlignment = HorizontalAlignment.Left;
                cell.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetRow(cell, r + 1);
                Grid.SetColumn(cell, c + 1);
                grid.Children.Add(cell);
            }
        }

        return grid;
    }

    private static Button MakeButton(string text, string state, params string[] classes)
    {
        var button = new Button { Content = text };
        foreach (var c in classes)
        {
            button.Classes.Add(c);
        }

        return InState(button, state);
    }

    private static Grid ButtonGrid() => StateGrid(
    [
        ("Primary lg", s => MakeButton("Play", s, "primary", "lg")),
        ("Primary md", s => MakeButton("Continue", s, "primary", "md")),
        ("Primary sm", s => MakeButton("Save", s, "primary", "sm")),
        ("Secondary md", s => MakeButton("Add games", s, "md")),
        ("Secondary sm", s => MakeButton("Browse", s, "sm")),
        ("Ghost md", s => MakeButton("Cancel", s, "ghost", "md")),
        ("Icon", s => InState(IconButton("Plus"), s)),
    ]);

    private static Button IconButton(string glyph)
    {
        var button = new Button { Content = Ui.Icon(glyph, 24) };
        button.Classes.Add("icon");
        AutomationProperties.SetName(button, glyph);
        return button;
    }

    private static Grid NavRow()
    {
        var grid = StateGrid(
        [
            ("Nav (off)", s => InState(new ToggleButton { Content = "Collection", Classes = { "nav" } }, s)),
            ("Nav (on)", s => InState(new ToggleButton { Content = "Play", IsChecked = true, Classes = { "nav" } }, s)),
            ("Pill (off)", s => InState(new ToggleButton { Content = "GBA", Classes = { "pill" } }, s)),
            ("Pill (on)", s => InState(new ToggleButton { Content = "GBA", IsChecked = true, Classes = { "pill" } }, s)),
        ]);
        return grid;
    }

    private static Grid FieldGrid() => StateGrid(
    [
        ("TextBox", s => InState(new TextBox { PlaceholderText = "Search games", Width = 160 }, s)),
        ("TextBox (filled)", s => InState(new TextBox { Text = "Crystal", Width = 160 }, s)),
        ("ComboBox", s => InState(Combo(), s)),
        ("NumericUpDown", s => InState(new NumericUpDown { Value = 3, Width = 160 }, s)),
        ("CheckBox", s => InState(new CheckBox { Content = "Off" }, s)),
        ("CheckBox (on)", s => InState(new CheckBox { Content = "On", IsChecked = true }, s)),
        ("RadioButton", s => InState(new RadioButton { Content = "Off", GroupName = "g" + s }, s)),
        ("RadioButton (on)", s => InState(new RadioButton { Content = "On", IsChecked = true, GroupName = "h" + s }, s)),
        ("ToggleSwitch", s => InState(new ToggleSwitch { OnContent = "On", OffContent = "Off" }, s)),
        ("ToggleSwitch (on)", s => InState(new ToggleSwitch { OnContent = "On", OffContent = "Off", IsChecked = true }, s)),
    ]);

    private static ComboBox Combo()
    {
        var combo = new ComboBox { Width = 160, ItemsSource = new[] { "Recently played", "Title" }, SelectedIndex = 0 };
        return combo;
    }

    private static WrapPanel SurfaceRow()
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var kind in new[] { "card", "tile", "chip", "glass" })
        {
            var surface = new Border { Width = 160, Height = 80, Margin = new Thickness(0, 0, 24, 24), Child = Ui.Text(kind, "caption") };
            surface.Classes.Add(kind);
            surface.Child!.HorizontalAlignment = HorizontalAlignment.Center;
            surface.Child.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(surface);
        }

        return row;
    }

    private static WrapPanel IconGrid()
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (name, hasFill) in Glyphs)
        {
            var cell = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 12), Width = 100 };
            var pair = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            pair.Children.Add(Ui.Icon(name, 32));
            if (hasFill)
            {
                pair.Children.Add(Ui.Icon(name, 32, fill: true));
            }

            cell.Children.Add(pair);
            cell.Children.Add(Ui.Text(name, "caption"));
            wrap.Children.Add(cell);
        }

        return wrap;
    }
}
