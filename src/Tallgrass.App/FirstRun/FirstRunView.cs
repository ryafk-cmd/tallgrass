using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V200-16: the first run, exactly three screens over the window: (1) welcome, (2) "Where are your games?" with a live count
/// (the V200-15 folder import, its toast, Stop and skipped-files report), (3) a controller check that never blocks. No settings: the
/// old questions have defaults that stay changeable in Settings (plans/V200-16.md). Heading plus content on the ground, one primary
/// action per screen, "Skip setup" on the first two (the third's only action ends it).</summary>
internal sealed class FirstRunView : Grid
{
    internal const int StepCount = 3;

    /// <summary>The grass mark of the title bar (MainWindow.axaml), drawn large on the welcome screen.</summary>
    private const string GrassMark = "M4 21c1-6 1-11 0-17 3 4 4 9 4 17 M10 21c0-5 1-10 4-15 0 6 0 10-1 15 M16 21c0-4 2-7 5-9-1 4-2 6-2 9";

    private readonly MainWindow _w;
    // Stretch up to 720: every screen's text starts on the same left edge, centred in the window.
    private readonly StackPanel _body = new() { Spacing = 24, MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
    private int _step;

    // screen 2
    private TextBlock? _count;
    private TextBlock? _countLabel;
    private TextBlock? _skipLine;
    private Button? _skippedButton;
    private Button? _choose;
    private Button? _next;

    // screen 3
    private TextBlock? _padTitle;
    private TextBlock? _padLine;

    internal FirstRunView(MainWindow window)
    {
        _w = window;
        Name = "FirstRunView";
        RowDefinitions = new RowDefinitions("Auto,*");
        this.Bind(BackgroundProperty, this.GetResourceObservable("TgBackBrush"));

        // The top row is the window's title bar while the first run shows: the mark and name, and the drag area under them.
        var bar = new Border { Name = "FirstRunTitleDrag", Height = TitleBar.Height };
        bar.Bind(Border.BackgroundProperty, bar.GetResourceObservable("TgBackBrush"));
        TitleBar.MarkDragArea(bar);
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Avalonia.Thickness(24, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        brand.Children.Add(Mark(24));
        var name = Ui.H3("Tallgrass");
        name.VerticalAlignment = VerticalAlignment.Center;
        brand.Children.Add(name);
        bar.Child = brand;
        Children.Add(bar);

        var scroll = new ScrollViewer { Content = new Border { Child = _body, Padding = new Avalonia.Thickness(24, 24, 24, 48) } };
        SetRow(scroll, 1);
        Children.Add(scroll);
        Show(0);
    }

    /// <summary>The screen on show, 1 to 3.</summary>
    internal int Step => _step + 1;

    /// <summary>Games in the library as screen 2 counts them (live while an import runs).</summary>
    internal int GamesFound { get; private set; }

    /// <summary>Test-only: the controller line screen 3 shows ("Found ..." or "No controller found").</summary>
    internal string PadTitle => _padTitle?.Text ?? "";

    /// <summary>Goes to the next screen; after the third, the first run ends on Home.</summary>
    internal void Next()
    {
        if (_step + 1 >= StepCount)
        {
            _w.EndFirstRun(skipped: false);
            return;
        }

        Show(_step + 1);
    }

    private void Show(int step)
    {
        _step = step;
        _body.Children.Clear();
        _count = _countLabel = _skipLine = _padTitle = _padLine = null;
        _skippedButton = _choose = _next = null;
        _body.Children.Add(Ui.Muted($"Step {Step} of {StepCount}"));
        switch (step)
        {
            case 0:
                BuildWelcome();
                break;
            case 1:
                BuildGames();
                break;
            default:
                BuildController();
                break;
        }

        // Keyboard and pad start on the screen's primary action.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _body.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.IsVisible && b.Classes.Contains("primary"))?.Focus());
    }

    private void BuildWelcome()
    {
        // Art: five designed covers, one per generation pair the app plays, Game Boy to 3DS (the V200-10 fallback cover, drawn from tokens).
        var fan = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Left, Name = "FirstRunArt" };
        foreach (var (system, title, gen) in new[]
        {
            (GameSystem.GameBoy, "Pokémon Red Version", 1),
            (GameSystem.GameBoyColor, "Pokémon Crystal Version", 2),
            (GameSystem.GameBoyAdvance, "Pokémon Emerald Version", 3),
            (GameSystem.NintendoDS, "Pokémon Platinum Version", 4),
            (GameSystem.Nintendo3DS, "Pokémon X", 6),
        })
        {
            var entry = new LibraryEntry(system, title, "", "", gen, "", "", DateTimeOffset.UnixEpoch, "");
            var cover = new Border { Width = 128, Height = 192, ClipToBounds = true, Child = new DesignedCover(entry, LibraryCards.ConsoleLabel(system), null, null, 1) };
            cover.Bind(Border.CornerRadiusProperty, cover.GetResourceObservable("TgRadiusSmall"));
            cover.IsHitTestVisible = false;
            fan.Children.Add(cover);
        }

        _body.Children.Add(fan);
        var title1 = Ui.Text("Welcome to Tallgrass", "display");
        title1.TextWrapping = TextWrapping.Wrap;
        _body.Children.Add(title1);
        _body.Children.Add(Lead("Play the Pokémon games you own, from Game Boy to 3DS, with your saves and your Pokémon kept together. Everything stays on this PC."));
        _body.Children.Add(Actions(Primary("Get started", "FirstRunStartButton", Next), Skip()));
    }

    private void BuildGames()
    {
        _body.Children.Add(Heading("Where are your games?"));
        _body.Children.Add(Lead("Choose the folder that holds your game files. Tallgrass looks in its sub-folders too and copies each game into your library."));

        var countRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Center };
        _count = Ui.Text("0", "display");
        _count.Name = "FirstRunCount";
        _count.VerticalAlignment = VerticalAlignment.Center;
        countRow.Children.Add(_count);
        _countLabel = Ui.H2("games found");
        _countLabel.VerticalAlignment = VerticalAlignment.Center;
        countRow.Children.Add(_countLabel);
        var drop = new StackPanel { Spacing = 12 };
        drop.Children.Add(countRow);
        var dropLine = Ui.Hint("Or drop a folder or game files anywhere on this window.");
        dropLine.HorizontalAlignment = HorizontalAlignment.Center;
        dropLine.TextAlignment = TextAlignment.Center;
        drop.Children.Add(dropLine);
        _skipLine = Ui.Muted("");
        _skipLine.HorizontalAlignment = HorizontalAlignment.Center;
        _skipLine.IsVisible = false;
        _skippedButton = new Button { Content = "See skipped files", Name = "FirstRunSkippedButton", HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
        _skippedButton.Classes.Add("ghost");
        _skippedButton.Click += (_, _) => _w.OnImportSkippedClick(null, new Avalonia.Interactivity.RoutedEventArgs());
        drop.Children.Add(_skipLine);
        drop.Children.Add(_skippedButton);
        var area = new Border { Child = drop, Name = "FirstRunDropArea" };
        area.Classes.Add("emptydrop");
        _body.Children.Add(area);

        _choose = Primary("Choose a folder", "FirstRunChooseButton", () => _w.ChooseFirstRunFolder());
        _next = new Button { Content = "Next", Name = "FirstRunNextButton", IsVisible = false };
        _next.Classes.Add("lg");
        _next.Click += (_, _) => Next();
        _body.Children.Add(Actions(_next, _choose, Skip())); // Next (hidden until a game is in) leads once it is the primary
        ShowCount(_w._tileManifest.Count);
    }

    private void BuildController()
    {
        _body.Children.Add(Heading("Controller check"));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 }; // the text column wraps
        var icon = Ui.Icon("GameController", 48);
        icon.Bind(PathIcon.ForegroundProperty, icon.GetResourceObservable("TgAccentBrush"));
        icon.VerticalAlignment = VerticalAlignment.Top;
        row.Children.Add(icon);
        var text = new StackPanel { Spacing = 8 };
        _padTitle = Ui.H2("");
        _padTitle.Name = "FirstRunPadTitle";
        _padLine = new TextBlock { TextWrapping = TextWrapping.Wrap };
        text.Children.Add(_padTitle);
        text.Children.Add(_padLine);
        SetColumn(text, 1);
        row.Children.Add(text);
        _body.Children.Add(row);
        _body.Children.Add(Actions(Primary("Start playing", "FirstRunDoneButton", Next)));
        RefreshPads(_w._gamepad?.PadNames ?? []);
    }

    /// <summary>Screen 3 follows the pad source: called when shown and after every controller poll.</summary>
    internal void RefreshPads(IReadOnlyList<string> pads)
    {
        if (_padTitle is null || _padLine is null)
        {
            return;
        }

        if (pads.Count > 0)
        {
            _padTitle.Text = "Found " + string.Join(" and ", pads.Distinct());
            _padLine.Text = "It moves around Tallgrass and plays your games. You can plug in more at any time.";
        }
        else
        {
            _padTitle.Text = "No controller found";
            _padLine.Text = "That is fine: the keyboard works everywhere. Arrow keys move, Enter picks and Esc goes back. Plug a controller in at any time and Tallgrass finds it.";
        }
    }

    /// <summary>Screen 2 while an import runs: the library's games plus the ones added so far.</summary>
    internal void OnImportProgress(ImportProgress progress, int before) => ShowCount(before + progress.Added);

    /// <summary>Screen 2 after an import: the library's count, the skips in one line with the existing report, and Next as the primary.</summary>
    internal void OnImportDone(ImportSummary summary)
    {
        if (_count is null)
        {
            return;
        }

        ShowCount(_w._tileManifest.Count);
        // One skip is said with its reason; more than one offers the V200-15 report, one reason per file.
        var skips = summary.Skipped;
        var skipped = skips.Count;
        _skipLine!.Text = skipped switch
        {
            0 => "",
            1 => $"{Path.GetFileName(skips[0].Path.TrimEnd('\\', '/'))} was not added: {skips[0].Reason}.",
            _ => $"{skipped} files were skipped.",
        };
        _skipLine.IsVisible = skipped > 0;
        _skippedButton!.IsVisible = skipped > 1;
    }

    private void ShowCount(int count)
    {
        GamesFound = count;
        if (_count is null)
        {
            return;
        }

        _count.Text = count.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _countLabel!.Text = count == 1 ? "game found" : "games found";
        // One primary per screen: Choose a folder until a game is in, then Next (choosing another folder stays as a plain button).
        var any = count > 0;
        _next!.IsVisible = any;
        _next.Classes.Set("primary", any);
        _choose!.Classes.Set("primary", !any);
        _choose.Content = any ? "Choose another folder" : "Choose a folder";
    }

    private Button Skip()
    {
        var skip = new Button { Content = "Skip setup", Name = "FirstRunSkipButton" };
        skip.Classes.Add("ghost");
        skip.Classes.Add("lg");
        ToolTip.SetTip(skip, "Go straight to Home. Add games there at any time.");
        skip.Click += (_, _) => _w.EndFirstRun(skipped: true);
        return skip;
    }

    private static Button Primary(string text, string name, Action click)
    {
        var button = new Button { Content = text, Name = name };
        button.Classes.Add("primary");
        button.Classes.Add("lg");
        button.Click += (_, _) => click();
        return button;
    }

    private static StackPanel Actions(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Avalonia.Thickness(0, 8, 0, 0) };
        foreach (var button in buttons)
        {
            row.Children.Add(button);
        }

        return row;
    }

    private static TextBlock Heading(string text)
    {
        var heading = Ui.Text(text, "display");
        heading.TextWrapping = TextWrapping.Wrap;
        return heading;
    }

    private static TextBlock Lead(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Classes = { "body" } };

    private static Avalonia.Controls.Shapes.Path Mark(double size)
    {
        var mark = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(GrassMark), StrokeThickness = 2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center,
        };
        mark.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, mark.GetResourceObservable("TgAccentBrush"));
        return mark;
    }
}
