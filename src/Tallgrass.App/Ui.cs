using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V17-3: the small helpers pages build their text and surfaces with, so no page names a font size, weight, colour or
/// opacity itself. They only pick a class from Theme/Tallgrass.axaml (h1, h2, h3, hint, muted, warn, card ...).</summary>
internal static class Ui
{
    public static TextBlock Text(string text, params string[] classes)
    {
        var block = new TextBlock { Text = text };
        foreach (var name in classes) block.Classes.Add(name);
        return block;
    }

    public static TextBlock H1(string text) => Text(text, "h1");
    public static TextBlock H2(string text) => Text(text, "h2");
    public static TextBlock H3(string text) => Text(text, "h3");
    public static TextBlock Strong(string text) => Text(text, "strong");

    /// <summary>Small grey explanation under a title or button; wraps.</summary>
    public static TextBlock Hint(string text) => Text(text, "hint");

    public static TextBlock Small(string text) => Text(text, "small");
    public static TextBlock Tiny(string text) => Text(text, "tiny");
    public static TextBlock Muted(string text) => Text(text, "muted");

    /// <summary>LF2-9: the "Experimental" tag (warn yellow outline) for a feature whose real-session checks are still open. Nothing is hidden by it.</summary>
    public static Border ExperimentalBadge()
    {
        var badge = new Border { Child = Text("Experimental", "warn", "hint") };
        badge.Classes.Add("experimental");
        return badge;
    }

    /// <summary>Same title (and optional one-line explanation) on every page.</summary>
    public static StackPanel PageHeader(string title, string? subtitle = null, bool experimental = false)
    {
        var header = new StackPanel { Spacing = 8 }; // V131-4: 4 read tight under the title (reviewer, Link Room)
        if (experimental)
        {
            // LF2-9: the title and the yellow "Experimental" tag on one line.
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            line.Children.Add(H1(title));
            line.Children.Add(ExperimentalBadge());
            header.Children.Add(line);
        }
        else
        {
            header.Children.Add(H1(title));
        }

        if (!string.IsNullOrEmpty(subtitle))
        {
            // V115-G2 (gate item 5): a paragraph runs 640 px at most (about 80 characters), not the whole page width.
            var hint = Hint(subtitle);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.MaxWidth = PageTextMaxWidth;
            hint.HorizontalAlignment = HorizontalAlignment.Left;
            header.Children.Add(hint);
        }

        return header;
    }

    public const double PageTextMaxWidth = 640;

    /// <summary>V115-G2/G4: the card every sub-page form section sits in: the card surface filling the page column, so every sub-page
    /// (Library care, Link Room, Transfer, Event gallery) shares one width and the column stays centred in the window.</summary>
    public static Border PageCard(Control inner)
    {
        // 8 px of margin on top of the page's 8 px spacing: 16 px between the header and the first card and between cards.
        var card = new Border { Child = inner, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 8, 0, 0) };
        card.Classes.Add("card");
        card.Classes.Add("pagecard"); // V123-5b: FlowColumnsPanel pages flow these into columns
        return card;
    }

    /// <summary>LF3-1a: one section of a sub-page: a <see cref="PageCard"/> with an h3 heading and its rows at one 8 px rhythm. Every plain
    /// page (Journal, Living Dex, Profiles, Vault, then the rest of LF3-1) is a header, an optional <see cref="StatRow"/> and sections.</summary>
    public static Border PageSection(string heading, params Control[] rows) => PageSection(H3(heading), rows);

    /// <summary>V145-1: a <see cref="PageSection"/> whose heading is a control (an h3 with a picture beside it).</summary>
    public static Border PageSection(Control heading, params Control[] rows)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(heading);
        panel.Children.AddRange(rows);
        return PageCard(panel);
    }

    /// <summary>LF3-7: a closed-by-default fold: a ghost button with the title and an arrow, and the rows under it once opened.</summary>
    public static FoldPanel Fold(string title, params Control[] rows) => new(title, rows);

    /// <summary>LF3-1a: one headline number on a card: the value large, what it counts small under it. V148-1: an optional
    /// <paramref name="icon"/> (a Theme/Icons.axaml name) sits in the accent colour on the tile's right, so a wide tile has no empty half.
    /// V163-3: <paramref name="word"/> marks a value that is a state, not a number ("not recorded"): it uses the quieter statword style.</summary>
    public static Border StatTile(string value, string? label = null, string? icon = null, bool word = false)
    {
        var stack = new StackPanel { Spacing = 4 };
        var number = word ? Text(value, "statword") : Text(value, "h2", "num");
        number.TextWrapping = TextWrapping.Wrap;
        stack.Children.Add(number);
        if (!string.IsNullOrEmpty(label))
        {
            stack.Children.Add(Text(label, "tiny", "dimmer"));
        }

        Control content = stack;
        if (!string.IsNullOrEmpty(icon))
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
            var glyph = Icon(icon, 32, fill: icon != "Check"); // the filled Check is a solid square, far heavier than the other glyphs
            glyph.Bind(TemplatedControl.ForegroundProperty, glyph.GetResourceObservable("TgAccentBrush"));
            glyph.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(glyph, 1);
            grid.Children.Add(stack);
            grid.Children.Add(glyph);
            content = grid;
        }

        var tile = Card(content);
        tile.Margin = new Thickness(0, 0, 12, 0);
        return tile;
    }

    /// <summary>LF3-1a: the tiles of <see cref="StatTile"/> in one row of equal widths (at most five to a row) under the page header.</summary>
    public static UniformGrid StatRow(params Control[] tiles)
    {
        var row = new UniformGrid { Columns = Math.Clamp(tiles.Length, 1, 5), HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 8, -12, 0) };  // each tile carries a 12 px right gap; the last one's gap hangs outside so the row ends flush with the cards under it
        row.Children.AddRange(tiles);
        return row;
    }

    /// <summary>LF3-1a: a line of text with a thin progress bar under it (<paramref name="fraction"/> 0 to 1), for counts of a whole
    /// such as the Living Dex's owned over total. The bar is two star-sized columns, so it has no pixel width of its own.</summary>
    public static StackPanel ProgressRow(string text, double fraction, bool strong = false)
    {
        var row = new StackPanel { Spacing = 4 };
        row.Children.Add(strong ? Strong(text) : Text(text));
        row.Children.Add(Bar(fraction));
        return row;
    }

    /// <summary>V147-3: the thin bar of <see cref="ProgressRow"/> on its own (<paramref name="fraction"/> 0 to 1), for a row that
    /// lays out its own text. V148-1: <paramref name="height"/> 12 for a page whose bars are the subject (the EV planner).</summary>
    public static Grid Bar(double fraction, double height = 8)
    {
        var filled = Math.Clamp(fraction, 0, 1);
        var bar = new Grid { Height = height, ColumnDefinitions = new ColumnDefinitions(), HorizontalAlignment = HorizontalAlignment.Stretch };
        bar.ColumnDefinitions.Add(new ColumnDefinition(filled, GridUnitType.Star));
        bar.ColumnDefinitions.Add(new ColumnDefinition(1 - filled, GridUnitType.Star));
        var track = new Border { IsHitTestVisible = false };
        track.Classes.Add("bartrack");
        Grid.SetColumnSpan(track, 2);
        var fill = new Border { IsHitTestVisible = false };
        fill.Classes.Add("bar");
        bar.Children.Add(track);
        bar.Children.Add(fill);
        return bar;
    }

    /// <summary>LF3-1a: the empty page (or section) as a card: the page's mark in the accent colour beside one plain sentence.</summary>
    public static Border EmptyNote(string iconName, string text) => PageCard(EmptyRow(iconName, text));

    /// <summary>V123-5c: the shared empty state (V123-1 problem 10): the page's mark in the accent colour, a heading and one muted sentence
    /// in a card, the pattern of the Vault's empty page without its preview panel. For a page or a result that has nothing to show.</summary>
    public static Border EmptyState(string iconName, string title, string body) => PageCard(EmptyBlock(iconName, title, body));

    /// <summary>V143-5: the one empty-state pattern without a card: the page's mark in the accent colour, a heading, one muted sentence and
    /// an optional button, all left-aligned in a column. <see cref="EmptyState"/> and <see cref="EmptyPreview"/> build on it, so two empty
    /// states side by side (the Vault's halves) read as the same thing.</summary>
    public static StackPanel EmptyBlock(string iconName, string title, string body, string? actionLabel = null, Action<Control>? action = null)
    {
        var mark = Icon(iconName, 32, fill: true);
        mark.Bind(TemplatedControl.ForegroundProperty, mark.GetResourceObservable("TgAccentBrush"));
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        var heading = H2(title);
        heading.TextWrapping = TextWrapping.Wrap;
        var words = Text(body, "muted", "body");
        words.TextWrapping = TextWrapping.Wrap;
        // V146-9: the column keeps a reading width (about 75 characters) in a full-width card; Left, not Stretch, or a MaxWidth block centres (V133-5).
        var column = new StackPanel { Spacing = 8, MaxWidth = 576, HorizontalAlignment = HorizontalAlignment.Left };
        column.Children.Add(mark);
        column.Children.Add(heading);
        column.Children.Add(words);
        if (actionLabel is not null && action is not null)
        {
            var button = new Button { Content = actionLabel, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            button.Classes.Add("cta");
            Avalonia.Automation.AutomationProperties.SetName(button, actionLabel);
            button.Click += (_, _) => action(button);
            column.Children.Add(button);
        }

        return column;
    }

    /// <summary>LF3-1a: the inside of <see cref="EmptyNote"/> without its card, for a section that already sits in one. Beside the text
    /// by default; <paramref name="stacked"/> puts the mark above it, for a narrow column.</summary>
    public static Control EmptyRow(string iconName, string text, bool stacked = false)
    {
        var mark = Icon(iconName, 32, fill: true);
        mark.Bind(TemplatedControl.ForegroundProperty, mark.GetResourceObservable("TgAccentBrush"));
        var words = Text(text, "muted", "body");
        words.TextWrapping = TextWrapping.Wrap;
        if (stacked)
        {
            mark.HorizontalAlignment = HorizontalAlignment.Left;
            var column = new StackPanel { Spacing = 8 };
            column.Children.Add(mark);
            column.Children.Add(words);
            return column;
        }

        mark.VerticalAlignment = VerticalAlignment.Center;
        words.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(words, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 };
        row.Children.Add(mark);
        row.Children.Add(words);
        return row;
    }

    /// <summary>LF3-3: an empty page as a preview of the filled one: the page's mark, a title, one plain sentence and one button on the left;
    /// on the right an inset panel that lists, by their real names, the things the page will show (each beside a grey placeholder bar, so
    /// nothing in it looks like data). <paramref name="previewLines"/> are only names the page really has. <paramref name="action"/> null
    /// leaves the button out; <paramref name="stacked"/> puts the panel under the text, for a narrow column. <paramref name="card"/> false
    /// returns the bare content for a section that already sits in a card.</summary>
    public static Control EmptyPreview(string iconName, string title, string body, string previewHeading, IReadOnlyList<string> previewLines,
        string? actionLabel = null, Action<Control>? action = null, bool stacked = false, bool card = true)
    {
        var left = EmptyBlock(iconName, title, body, actionLabel, action);
        left.VerticalAlignment = VerticalAlignment.Center;

        var lines = new StackPanel { Spacing = 12 };
        lines.Children.Add(Text(previewHeading, "tiny", "dimmer"));
        for (var i = 0; i < previewLines.Count; i++)
        {
            // Bar lengths step down (a star pair per row) so the rows read as a list of different-sized entries, not a table.
            var share = 1.0 - 0.15 * (i % 3);
            var bar = new Grid { Height = 8, ColumnDefinitions = new ColumnDefinitions(), HorizontalAlignment = HorizontalAlignment.Stretch };
            bar.ColumnDefinitions.Add(new ColumnDefinition(share, GridUnitType.Star));
            bar.ColumnDefinitions.Add(new ColumnDefinition(1 - share, GridUnitType.Star));
            var track = new Border { IsHitTestVisible = false };
            track.Classes.Add("bartrack");
            Grid.SetColumn(track, 0);
            bar.Children.Add(track);
            var row = new StackPanel { Spacing = 4 };
            row.Children.Add(Text(previewLines[i], "small", "muted"));
            row.Children.Add(bar);
            lines.Children.Add(row);
        }

        var panel = new Border { Child = lines, VerticalAlignment = VerticalAlignment.Center };
        panel.Classes.Add("previewpanel");
        if (!card)
        {
            // V145-L1: inside a card that is top-aligned with a card beside it (the Vault), the panel's top meets the mark's top
            // instead of sitting ~24 px lower, centred against the taller text column.
            left.VerticalAlignment = VerticalAlignment.Top;
            panel.VerticalAlignment = VerticalAlignment.Top;
        }
        Control content;
        if (stacked)
        {
            var column = new StackPanel { Spacing = 16 };
            column.Children.Add(left);
            column.Children.Add(panel);
            content = column;
        }
        else
        {
            Grid.SetColumn(panel, 2);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,32,*") };
            grid.Children.Add(left);
            grid.Children.Add(panel);
            content = grid;
        }

        return card ? PageCard(content) : content;
    }

    /// <summary>LF3-3: the click handler of an empty page's button: open <paramref name="target"/> from whatever control was clicked.</summary>
    public static Action<Control> GoToPage(AppPage target) => c =>
    {
        if (TopLevel.GetTopLevel(c) is MainWindow window) window.GoTo(target);
    };

    /// <summary>Nothing here yet: what is missing, and (optionally) what to do about it.</summary>
    public static TextBlock EmptyState(string text)
    {
        var block = Text(text, "muted", "body");
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    /// <summary>Task V115-13a: a page with nothing on it yet: the page's mark, a title, one plain sentence and one button that opens
    /// the page where the player can fix it (the button finds the main window itself, so the page views need no navigation wiring).
    /// V146-9: the same full-width <see cref="EmptyState"/> card as every other empty page (it was a ~400 px glass card on Team builder
    /// and Living Dex beside full-width cards on Balls and Evolve).</summary>
    public static Border EmptyCard(string iconName, string title, string body, string actionLabel, AppPage target) =>
        PageCard(EmptyBlock(iconName, title, body, actionLabel, GoToPage(target)));

    /// <summary>Task V115-13a (D-15): one labelled field. A fixed label column and one control width on every page, label centred on the
    /// control, so a stack of pickers lines up instead of an H3 above each combo.</summary>
    public const double FormLabelWidth = 176;
    public const double FormControlWidth = 320;

    /// <summary>LF5-2: <paramref name="fill"/> is for a dialog body, which is narrower than the 496 px of label plus control: the control takes
    /// what is left of the row instead of a fixed width that spilled into the right gutter.</summary>
    public static Grid FormRow(string label, Control control, bool fill = false)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(fill ? $"{FormLabelWidth},*" : $"{FormLabelWidth},{FormControlWidth}"),
            HorizontalAlignment = fill ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
        };
        var text = H3(label);
        text.VerticalAlignment = VerticalAlignment.Center;
        if (fill)
        {
            control.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        else
        {
            control.Width = FormControlWidth;
        }

        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        row.Children.Add(text);
        row.Children.Add(control);
        return row;
    }

    /// <summary>V148-5: a short field with its label above it, for a row of pickers that share one line (<see cref="FieldRow"/>) where
    /// three label-left <see cref="FormRow"/>s would push the page's main list below the fold.</summary>
    public static StackPanel Field(string label, Control control, double width)
    {
        control.Width = width;
        control.HorizontalAlignment = HorizontalAlignment.Left;
        return new StackPanel { Spacing = 4, Children = { Text(label, "caption"), control } };
    }

    /// <summary>V148-5: <see cref="Field"/>s side by side, wrapping to the next line when the card is narrow.</summary>
    public static WrapPanel FieldRow(params Control[] fields)
    {
        var row = new WrapPanel { ItemSpacing = 16, LineSpacing = 8 };
        row.Children.AddRange(fields);
        return row;
    }

    /// <summary>V150-5: a <see cref="FieldRow"/> whose last field fills the rest of its line; build that field with
    /// <see cref="FillField"/> so it has a minimum width instead of a fixed one.</summary>
    public static Panel FillFieldRow(params Control[] fields)
    {
        var row = new FillWrapPanel();
        row.Children.AddRange(fields);
        return row;
    }

    /// <summary>V150-5: a <see cref="Field"/> that is at least <paramref name="minWidth"/> wide and stretches when its row has room.</summary>
    public static StackPanel FillField(string label, Control control, double minWidth)
    {
        control.MinWidth = minWidth;
        return new StackPanel { Spacing = 4, Children = { Text(label, "caption"), control } };
    }

    /// <summary>Something is being read or built in the background.</summary>
    public static TextBlock Loading(string text) => Text(text, "muted");

    /// <summary>Something went wrong: say what happened and what to do.</summary>
    public static TextBlock Error(string text)
    {
        // The marker keeps the line readable for colour-blind people: the amber colour is never the only signal.
        var block = Text("⚠ " + text, "warn");
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    /// <summary>A line of status text under a button: hidden until there is something to say.</summary>
    public static TextBlock StatusLine()
    {
        var block = Text("", "small");
        block.TextWrapping = TextWrapping.Wrap;
        block.IsVisible = false;
        return block;
    }

    public static TextBlock SmallWrapped(string text, VerticalAlignment align = VerticalAlignment.Stretch)
    {
        var block = Text(text, "small");
        block.TextWrapping = TextWrapping.Wrap;
        block.VerticalAlignment = align;
        return block;
    }

    /// <summary>A game-page milestone row: a star glyph (filled when unlocked) and the line; unlocked ones in full colour, locked ones
    /// dimmed. The line's Tag holds the unlocked flag so tests can tell the two apart.</summary>
    public static StackPanel MilestoneLine(string text, bool unlocked)
    {
        var line = unlocked ? Small(text) : Text(text, "small", "dim");
        line.Tag = unlocked;
        line.VerticalAlignment = VerticalAlignment.Center;
        var star = Icon("Star", 16, fill: unlocked);
        star.VerticalAlignment = VerticalAlignment.Center;
        star.Bind(TemplatedControl.ForegroundProperty, star.GetResourceObservable(unlocked ? "TgAccentBrush" : "TgDimBrush"));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(star);
        row.Children.Add(line);
        return row;
    }

    /// <summary>V115-G3: one game-page section: a heading and its rows at one spacing (Milestones, Cover picture, Game clock,
    /// Comfort). <paramref name="name"/> lets the tests find the panel. V200-14 look fix (look rule 8): the heading is Subtitle 20/28
    /// SemiBold (TextBlock.sectionhead) and the section has no plate (Border.card.gamesection is transparent, no edge or padding).</summary>
    public static Border Section(string heading, string name, params Control[] rows)
    {
        var panel = new StackPanel { Spacing = 8, Name = name };
        panel.Children.Add(Text(heading, "sectionhead"));
        panel.Children.AddRange(rows);
        var card = Card(panel);
        card.Classes.Add("gamesection");
        return card;
    }

    /// <summary>LF2-5 step c: a game-page zone (board HubGame) holding <paramref name="content"/>. V200-14 look fix (look rule 8): the
    /// glass surface and accent wash went, so the sections sit on the ground at the page edge; the zone only names the block.</summary>
    public static Grid Zone(string name, Control content)
    {
        // The page's StackPanel spaces its rows 4 apart; 12 more keeps the hero's 16-px rhythm between zones.
        var zone = new Grid { Name = name, Margin = new Thickness(0, 0, 0, 12) };
        zone.Children.Add(content);
        return zone;
    }

    /// <summary>LF2-5 step c: the game page of a game with no save yet. The hero's Play button stays the one action; this says what
    /// will show here once the player has saved.</summary>
    public static Grid StartPanel()
    {
        var mark = Icon("Footprints", 32, fill: true);
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Bind(TemplatedControl.ForegroundProperty, mark.GetResourceObservable("TgAccentBrush"));
        var words = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(H3("Start your adventure"));
        var line = Text("Your team, Pokédex and save states show here after your first save in the game.", "muted");
        line.TextWrapping = TextWrapping.Wrap;
        words.Children.Add(line);
        Grid.SetColumn(words, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16, Name = "StartPanel" };
        row.Children.Add(mark);
        row.Children.Add(words);
        return Zone("StartZone", row);
    }

    public static Button CompactButton(string content)
    {
        var button = new Button { Content = content };
        button.Classes.Add("compact");
        return button;
    }

    /// <summary>V170-3: the previous/next box arrow of Collection home and the Vault, as the HubCollection board draws it: a 44 px round
    /// `icon` button holding a 20 px caret glyph (it was a bare "‹"/"&lt;" text glyph). The glyph is centred in the whole box, not on the
    /// label padding.</summary>
    public static Button BoxArrow(bool forward, string? name = null)
    {
        var button = new Button
        {
            Content = Icon(forward ? "CaretRight" : "CaretLeft", 20),
            Padding = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Name = name,
        };
        button.Classes.Add("icon");
        Avalonia.Automation.AutomationProperties.SetName(button, forward ? "Next box" : "Previous box");
        return button;
    }

    /// <summary>V148-1: a button's content as a leading glyph (16 epx, the button's ink) and its label, so a rail of actions reads as
    /// a launcher, not a form. The label stays the button's accessible name unless one is already set.</summary>
    public static T WithIcon<T>(T button, string icon, string label) where T : Button
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        var glyph = Icon(icon, 16);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(glyph);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        button.Content = row;
        // The theme's 16,12,16,4 padding is tuned for a plain label; the glyph row sat 4.3 px low in the 44 box (QaLayout text-centre),
        // so centre the row in the whole box as the Play button does.
        button.Padding = new Thickness(16, 0);
        button.VerticalContentAlignment = VerticalAlignment.Center;
        if (string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(button)))
        {
            Avalonia.Automation.AutomationProperties.SetName(button, label);
        }

        return button;
    }

    public static T WithMargin<T>(T control, double left, double top, double right, double bottom) where T : Layoutable
    {
        control.Margin = new Thickness(left, top, right, bottom);
        return control;
    }

    public static T WithWidth<T>(T control, double width) where T : Layoutable
    {
        control.Width = width;
        return control;
    }

    public static Border Card(Control content)
    {
        var card = new Border { Child = content };
        card.Classes.Add("card");
        return card;
    }

    /// <summary>V126-6: a note that asks for an action (the advisor's suggestion): <see cref="Border"/>.callout (accent wash, accent edge on the left)
    /// holding a small accent kicker over the body rows.</summary>
    public static Border Callout(string kicker, params Control[] rows)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Text(kicker, "kicker"));
        panel.Children.AddRange(rows);
        var callout = new Border { Child = panel };
        callout.Classes.Add("callout");
        return callout;
    }

    /// <summary>V115-10d: a vendored Phosphor glyph (Theme/Icons.axaml key TgIcon&lt;Name&gt;, plus Fill) at <paramref name="size"/> epx, in the text colour.</summary>
    public static Avalonia.Controls.PathIcon Icon(string name, double size = 20, bool fill = false)
    {
        var icon = new Avalonia.Controls.PathIcon { Width = size, Height = size, IsHitTestVisible = false };
        icon.Bind(Avalonia.Controls.PathIcon.DataProperty, icon.GetResourceObservable("TgIcon" + name + (fill ? "Fill" : "")));
        return icon;
    }

    /// <summary>Follow Windows (System) or force the light, the dark or the high-contrast look. V125-3: High contrast, chosen here or
    /// switched on in Windows while Follow Windows is chosen, beats a theme pack (a pack could be low-contrast).</summary>
    public static void ApplyTheme(Application app, ThemeChoice choice)
    {
        HookPlaceholderOpacity();
        app.RequestedThemeVariant = ThemeVariantFor(choice);
    }

    private static ThemeVariant ThemeVariantFor(ThemeChoice choice) => choice == ThemeChoice.HighContrast || (choice == ThemeChoice.System && WindowBackdrop.HighContrastOn())
            ? TgThemeVariants.HighContrast
            : ThemePackLook.Active is { } pack
                ? (pack.Dark ? ThemeVariant.Dark : ThemeVariant.Light) // V119-9: a theme pack decides light or dark
                : choice switch
                {
                    ThemeChoice.Light => ThemeVariant.Light,
                    ThemeChoice.Dark => ThemeVariant.Dark,
                    _ => ThemeVariant.Default,
                };

    /// <summary>The type steps of Theme/Palette/Type.axaml: key suffix, size, line height (px at 100 %).</summary>
    private static readonly (string Step, double Size, double Line)[] TypeSteps =
    [
        ("Caption", 12, 16), ("Body", 14, 20), ("BodyLarge", 16, 24), ("Subtitle", 20, 28), ("Title", 28, 36), ("Display", 40, 48),
        ("TvTitle", 60, 72),
    ];

    /// <summary>Task V17-5a: scales the type scale (Tg font resources, the Fluent control font size and the window's own size) by the
    /// chosen text size. Application resources win over the ones in Theme/Tallgrass.axaml, so no page needs to know.</summary>
    public static void ApplyTextSize(Application app, Window? window, TextSizeChoice choice)
    {
        var scale = TextScale.For(choice);
        var resources = app.Resources;
        foreach (var (step, size, line) in TypeSteps)
        {
            resources["TgFont" + step] = size * scale;
            resources["TgLine" + step] = Math.Round(line * scale / 2) * 2;
        }

        resources["ControlContentThemeFontSize"] = BodyFontPx * scale;
        if (window is not null) window.FontSize = BodyFontPx * scale;
    }

    /// <summary>The Body step of the type scale (px at 100 %): the Fluent control and window font size.</summary>
    private const double BodyFontPx = 14;

    /// <summary>The motion tokens of Theme/Palette/Motion.axaml (the durations; the curves are not times).</summary>
    internal static readonly string[] MotionTokens = ["TgMotionFast", "TgMotionFocusOut", "TgMotionPage", "TgMotionBackdrop", "TgMotionHero", "TgMotionArtFade", "TgMotionLaunch", "TgMotionPulse"];

    /// <summary>Task V115-QA6: Reduce Motion. Application resources win over Theme/Palette/Motion.axaml, so every duration token goes to
    /// zero (and back to its theme value when off); every transition in the theme reads a token, so none needs to know.</summary>
    public static void ApplyReduceMotion(Application app, bool on)
    {
        HookFluentMotion();
        foreach (var key in MotionTokens)
        {
            if (on)
            {
                app.Resources[key] = TimeSpan.Zero;
            }
            else
            {
                app.Resources.Remove(key);
            }
        }
    }

    private static bool _fluentMotionHooked;

    /// <summary>Fluent's ScrollViewer template sets a 0.1 s fade on its corner square as a local value, which no style can override, so a
    /// class handler swaps it for one whose duration follows the Fast token (and so Reduce Motion).</summary>
    private static void HookFluentMotion()
    {
        if (_fluentMotionHooked)
        {
            return;
        }

        _fluentMotionHooked = true;
        Avalonia.Controls.Primitives.TemplatedControl.TemplateAppliedEvent.AddClassHandler<ScrollViewer>((_, e) =>
        {
            if (e.NameScope.Find<Control>("PART_ScrollBarsSeparator") is { } corner)
            {
                FadeOnFastToken(corner);
            }
        });

        // The scrollbar's track rectangle carries the same local 0.1 s fade (a bar shows once a page is taller than the window).
        Avalonia.Controls.Primitives.TemplatedControl.TemplateAppliedEvent.AddClassHandler<Avalonia.Controls.Primitives.ScrollBar>((_, e) =>
        {
            if (e.NameScope.Find<Control>("TrackRect") is { } track)
            {
                FadeOnFastToken(track);
            }
        });
    }

    private static bool _placeholderHooked;

    /// <summary>OPS-14 (TGU-M1): the TextBox template sets the placeholder at Opacity 0.5 as a template value no style can override
    /// (2.06:1 Light, 2.79:1 Dark); a class handler sets it to full, so the placeholder reads as Dim (4.5:1).</summary>
    private static void HookPlaceholderOpacity()
    {
        if (_placeholderHooked)
        {
            return;
        }

        _placeholderHooked = true;
        Avalonia.Controls.Primitives.TemplatedControl.TemplateAppliedEvent.AddClassHandler<TextBox>((_, e) =>
        {
            if (e.NameScope.Find<Control>("PART_Placeholder") is { } placeholder)
            {
                placeholder.Opacity = 1;
            }
        });
    }

    private static void FadeOnFastToken(Control target)
    {
        var fade = new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty };
        fade.Bind(Avalonia.Animation.DoubleTransition.DurationProperty,
            target.GetResourceObservable("TgMotionFast", value => value is TimeSpan span ? span : TimeSpan.Zero));
        target.Transitions = [fade];
    }

    /// <summary>A brush from the current theme (for the rare place code needs one, such as a picture).</summary>
    public static IBrush? ThemeBrush(Control host, string key) =>
        host.TryFindResource(key, host.ActualThemeVariant, out var value) ? value as IBrush : null;
}
