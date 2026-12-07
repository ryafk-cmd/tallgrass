using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V17-4g2, V200-17 (look rule 12): Big Picture, the TV screen. The 1920x1080 design is drawn inside a Viewbox, so its pixel
/// numbers are real pixels on a 1080p TV at any window size. The ground is the focused game's blurred art (<see cref="AmbientBackdrop"/>,
/// 88 % scrim, cross-faded); console pills (the rows) top-left, clock and profile top-right; the focused game's title, one facts line and
/// an 80 px Play on the left; one row of whole 2:3 covers 300 px wide with the name UNDER each cover, the focused one grown to 1.08 with a
/// 6 px accent ring; the button prompts bottom-right. Everything shown comes from <see cref="TvShelf"/>, <see cref="HomeHero"/> and
/// <see cref="CoverBitmaps"/>; the view holds no game rules. The window drives it through <see cref="Step"/>, <see cref="StepConsole"/>,
/// <see cref="PlaySelected"/> and <see cref="GoBack"/>.</summary>
internal sealed class TvView : Viewbox
{
    private const double DesignWidth = 1920;
    private const double DesignHeight = 1080;

    /// <summary>Head-room above the covers for the focused (1.08) and hovered (1.1) growth, which runs up from the cover's bottom edge.</summary>
    private const double GrowRoom = 48;

    private readonly string _libraryRoot;
    private readonly Action<LibraryEntry> _play;
    private readonly Action _back;
    private readonly Action? _addGames;
    private readonly StackPanel _legend = new() { Orientation = Orientation.Horizontal, Spacing = 48, Margin = new Thickness(0, 0, 96, 40), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right, Name = "TvLegend" };
    private readonly Grid _root = new() { Width = DesignWidth, Height = DesignHeight, ClipToBounds = true, Name = "TvRoot" };
    private readonly AmbientBackdrop _ambient = new() { Name = "TvAmbient" };
    private readonly StackPanel _pills = new() { Orientation = Orientation.Horizontal, Spacing = 12, Name = "TvPills" };
    private readonly StackPanel _hero = new() { Spacing = 16, Name = "TvHero" };
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Spacing = TvShelf.Gap, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Name = "TvCards" };
    private readonly Dictionary<string, HomeHero> _heroes = [];
    private readonly Dictionary<string, CoverArt> _covers = [];
    private TextBlock _title = new();

    private readonly string _profile;
    private readonly bool _backWithB;
    private readonly TextBlock _clock = Ui.Text("", "tvlabel", "num");
    private DispatcherTimer? _clockTimer;

    /// <summary>The game list the card row was built for: a move inside the row only re-marks the focus, a console change rebuilds.</summary>
    private IReadOnlyList<LibraryEntry>? _builtFor;

    private LibraryEntry? _ambientWanted;

    /// <param name="profile">The active profile's name for the top-right corner, "" when profiles are off.</param>
    /// <param name="backWithB">Whether B leaves the screen; with the TV mode setting on it does not (Esc and F11 do), and the prompts say so.</param>
    /// <param name="addGames">V200-17 step 3: opens the pad folder browser; when given, the All row ends with an Add games tile.</param>
    public TvView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Action<LibraryEntry> play, Action back, string profile = "", bool backWithB = true, Action? addGames = null)
    {
        _libraryRoot = libraryRoot;
        _play = play;
        _back = back;
        _addGames = addGames;
        _profile = profile;
        _backWithB = backWithB;
        Shelf = new TvShelf(games, addTile: addGames is not null);
        Stretch = Stretch.Uniform;
        _root.Bind(Panel.BackgroundProperty, _root.GetResourceObservable("TgBackBrush")); // keep a Light window from showing through
        // Drawn for a dark room (in Light the title and prompts were dark on dark); V146-9: High contrast stays High contrast.
        var scope = new ThemeVariantScope { RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark, Child = _root };
        Child = scope;
        ActualThemeVariantChanged += (_, _) => scope.RequestedThemeVariant =
            ActualThemeVariant == TgThemeVariants.HighContrast ? TgThemeVariants.HighContrast : Avalonia.Styling.ThemeVariant.Dark;
        Build();
        AttachedToVisualTree += (_, _) =>
        {
            UpdateClock();
            _clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, (_, _) => CrashNet.Safe(UpdateClock));
            _clockTimer.Start();
        };
        DetachedFromVisualTree += (_, _) => _clockTimer?.Stop();
    }

    /// <summary>V200-17: cover loads started and not yet shown, over every Big Picture view (the picture tests wait on it).</summary>
    internal static int PendingCovers => Volatile.Read(ref _pendingCovers);

    private static int _pendingCovers;

    /// <summary>Test-only: the clock text in the top-right corner.</summary>
    internal string ClockText => _clock.Text ?? "";

    /// <summary>Test-only: the profile name shown beside the clock, "" when none.</summary>
    internal string ProfileText => _profile;

    /// <summary>Test-only: the blurred-art ground behind the screen.</summary>
    internal AmbientBackdrop Ambient => _ambient;

    private string? _clockOverride;

    private void UpdateClock() => _clock.Text = _clockOverride ?? DateTime.Now.ToString("t", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Visual-regression pictures must not change with the time of day: pins the clock text.</summary>
    internal void FreezeClockForTest(string text)
    {
        _clockOverride = text;
        UpdateClock();
    }

    /// <summary>What the screen shows now; each move replaces it.</summary>
    internal TvShelf Shelf { get; private set; }

    /// <summary>Test-only: the picked game's big title, "" for an empty library.</summary>
    internal string SelectedTitle => _title.Text ?? "";

    internal IReadOnlyList<string> PillLabels => [.. _pills.Children.OfType<ToggleButton>().Select(b => b.Content?.ToString() ?? "")];

    internal string CheckedPill => _pills.Children.OfType<ToggleButton>().FirstOrDefault(b => b.IsChecked == true)?.Content?.ToString() ?? "";

    /// <summary>Test-only: the game covers in the row (the Add games tile is not one).</summary>
    internal int CardCount => _row.Children.Count(c => c.Name != AddTileName);

    /// <summary>Test-only: whether the row ends with the Add games tile.</summary>
    internal bool HasAddTile => _row.Children.Any(c => c.Name == AddTileName);

    private const string AddTileName = "TvAddTile";

    /// <summary>Test-only: the facts line under the title and the trainer line beside Play.</summary>
    internal IReadOnlyList<string> HeroLines => [.. _hero.GetLogicalDescendants().OfType<TextBlock>()
        .Where(t => t.Classes.Contains("tvline") || t.Classes.Contains("tvlabel")).Select(t => t.Text ?? "")];

    internal bool PlayEnabled => FindPlay()?.IsEnabled == true;

    internal string PlayLabel => FindPlay()?.Content?.ToString() ?? "";

    /// <summary>Test-only: the names under the covers, in row order.</summary>
    internal IReadOnlyList<string> CardNames => [.. _row.Children.OfType<StackPanel>().Where(t => t.Name != AddTileName).Select(t => t.Children.OfType<TextBlock>().Single().Text ?? "")];

    /// <summary>Test-only: the prompts' captions, in order.</summary>
    internal IReadOnlyList<string> LegendTexts => [.. LegendPanel().Children.OfType<StackPanel>().Select(p => p.Children.OfType<TextBlock>().Last().Text ?? "")];

    /// <summary>Moves the picked card by <paramref name="by"/> (D-pad Left/Right) and stops at either end.</summary>
    internal void Step(int by)
    {
        Shelf = Shelf.Move(by);
        Refresh();
    }

    /// <summary>Moves to the next (+1) or previous (-1) row (console pill) that has games: the shoulder buttons and D-pad Up/Down.</summary>
    internal void StepConsole(int by)
    {
        Shelf = by >= 0 ? Shelf.NextConsole() : Shelf.PreviousConsole();
        Refresh();
    }

    /// <summary>A on the picked game: starts it (it resumes when it has a save to resume). The window fades this view out when the
    /// Player starts (<see cref="SetLaunching"/>) and brings Big Picture back on the same cover when it ends (<see cref="Restore"/>).</summary>
    internal void PlaySelected()
    {
        if (Shelf.OnAddTile)
        {
            _addGames?.Invoke();
        }
        else if (Shelf.Selected is { } entry)
        {
            _play(entry);
        }
    }

    /// <summary>V200-17 step 2: shows the row and cover the player left for a game (<see cref="TvShelf.Restore"/>).</summary>
    internal void Restore(TvConsole console, int index, string? libraryFileName)
    {
        Shelf = Shelf.Restore(console, index, libraryFileName);
        Refresh();
    }

    /// <summary>Test-only: whether the view is faded out for a starting game.</summary>
    internal bool Launching { get; private set; }

    /// <summary>The launch fade's length now: the TgMotionLaunch token (200 ms, look rule 13), zero (a cut) under Reduce motion,
    /// with Windows animations off, or in a test that switched fades off.</summary>
    internal TimeSpan LaunchFade => PageFade.IsOn && _root.TryFindResource("TgMotionLaunch", _root.ActualThemeVariant, out var token) && token is TimeSpan span ? span : TimeSpan.Zero;

    /// <summary>V200-17 step 2 (look rule 13): fades the whole screen out as a game starts (true) or shows it again at once (false: the
    /// window came back while the game still runs).</summary>
    internal void SetLaunching(bool on)
    {
        Launching = on;
        var fade = on ? LaunchFade : TimeSpan.Zero;
        _root.Transitions = fade > TimeSpan.Zero ? [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = fade }] : null;
        _root.Classes.Set("tvlaunching", on); // Theme/Tallgrass.axaml: transparent
    }

    /// <summary>B: leaves the TV screen.</summary>
    internal void GoBack() => _back();

    /// <summary>V200-19 C1 (look rule 6): one accent. Big Picture keeps the theme's own TgAccent for Play and the focus ring; the game's
    /// colour stays inside its designed cover frame (it used to recolour the whole app, so Play turned blue on Blue, orange on GBA).</summary>
    private static void ApplyAccent()
    {
        if (Application.Current is { } app)
        {
            HubLook.ApplyAccent(app, null);
        }
    }

    private void Build()
    {
        _root.Children.Add(_ambient);

        _pills.Margin = new Thickness(96, 48, 0, 0);
        _pills.VerticalAlignment = VerticalAlignment.Top;
        _pills.HorizontalAlignment = HorizontalAlignment.Left;
        _root.Children.Add(_pills);

        // Top-right corner: the profile (when profiles are on) and the clock, level with the console pills.
        var corner = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(0, 48, 96, 0), Height = 56, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, Name = "TvCorner" };
        if (_profile.Length > 0)
        {
            var who = new Border { Child = Ui.Text(_profile, "tvlabel"), Name = "TvProfile", VerticalAlignment = VerticalAlignment.Center };
            who.Classes.Add("chip");
            corner.Children.Add(who);
        }

        _clock.VerticalAlignment = VerticalAlignment.Center;
        corner.Children.Add(_clock);
        _root.Children.Add(corner);
        UpdateClock();

        _hero.Margin = new Thickness(96, 152, 96, 0);
        _hero.VerticalAlignment = VerticalAlignment.Top;
        _hero.HorizontalAlignment = HorizontalAlignment.Left;
        _root.Children.Add(_hero);

        // The row: covers from y 448 (with head-room above for the focus growth), names under them, clipped at the page margin so a
        // card that slid off to the left never shows a cut-off name. V200-19 C1 (look rule 12): the focused tile is always the first slot,
        // whole with its 1.08 head-room; the tiles up to the right page margin are whole, and the next one is a faded "more" peek
        // (45 % fading to nothing at the screen edge), never a hard-cut cover.
        var rowHost = new Grid { Margin = new Thickness(RowHostLeft, 448 - GrowRoom, 0, 0), Height = GrowRoom + TvShelf.CardHeight + 12 + 40 + 8, VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true, Name = "TvRowHost" };
        rowHost.OpacityMask = Tallgrass.App.Theme.ShelfSlide.EdgeFade(DesignWidth - RowHostLeft, WholeRowEnd + TvShelf.Gap / 2, WholeRowEnd + TvShelf.Gap);
        _row.Margin = new Thickness(RowStart, GrowRoom, 0, 0);
        rowHost.Children.Add(_row);
        _root.Children.Add(rowHost);

        // V200-17 (look rule 12): the button prompts sit bottom-right (filled by RefreshLegend: A says what it does on the focused tile).
        _root.Children.Add(_legend);

        ApplyAccent();
        Refresh();
    }

    /// <summary>The prompts, left to right: A plays (or, on the Add games tile, chooses a folder).</summary>
    private IEnumerable<(string[] Keys, string Caption)> Prompts()
    {
        yield return (["A"], Shelf.OnAddTile ? "Choose" : "Play");
        if (_skippedPrompt)
        {
            yield return (["X"], "Skipped files");
        }

        yield return _backWithB ? (["B"], "Back") : (["Esc"], "Desktop");
        yield return (["LB", "RB"], "Console");
    }

    private bool _skippedPrompt;

    /// <summary>V200-17 step 4: while the toast offers "See skipped files" after an import, X opens it and the prompts say so.</summary>
    internal void ShowSkippedPrompt(bool on)
    {
        if (_skippedPrompt == on)
        {
            return;
        }

        _skippedPrompt = on;
        RefreshLegend();
    }

    private void RefreshLegend()
    {
        _legend.Children.Clear();
        foreach (var (keys, caption) in Prompts())
        {
            _legend.Children.Add(LegendItem(keys, caption));
        }
    }

    private StackPanel LegendPanel() => _legend;

    /// <summary>One prompt: the round key caps, then the caption (also the pad folder browser's prompts).</summary>
    internal static StackPanel LegendItem(string[] keys, string caption)
    {
        var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center };
        var keyRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var key in keys)
        {
            var cap = new Border { Child = Ui.Text(key, "tvlabel", "num") };
            cap.Classes.Add("tvkey");
            ((TextBlock)cap.Child!).VerticalAlignment = VerticalAlignment.Center;
            ((TextBlock)cap.Child).HorizontalAlignment = HorizontalAlignment.Center;
            keyRow.Children.Add(cap);
        }

        item.Children.Add(keyRow);
        var captionText = Ui.Text(caption, "tvlabel");
        captionText.Margin = new Thickness(0, 12, 0, 0); // the label font rides high in its line, the caps are centred circles
        item.Children.Add(captionText);
        return item;
    }

    private Button? FindPlay() => _hero.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "TvPlay");

    private void Refresh()
    {
        RefreshBackdrop();
        RefreshPills();
        RefreshHero();
        RefreshCards();
        RefreshLegend();
    }

    /// <summary>V200-17 (look rules 5 and 12): the ground is the focused game's blurred art, shown at once when seen before, else loaded
    /// off the UI thread; the backdrop cross-fades (a cut under Reduce motion) and is hidden in High contrast.</summary>
    private void RefreshBackdrop()
    {
        _ambientWanted = Shelf.Selected;
        if (Shelf.Selected is not { } entry)
        {
            _ambient.Clear();
            return;
        }

        if (HeroArt.Last(_libraryRoot, entry) is { } seen)
        {
            _ambient.Show(seen.Key, seen.Blur);
        }

        _ = ShowAmbientAsync(entry);
    }

    private async Task ShowAmbientAsync(LibraryEntry entry)
    {
        var art = await HeroArt.LoadAsync(_libraryRoot, entry);
        if (ReferenceEquals(_ambientWanted, entry))
        {
            _ambient.Show(art.Key, art.Blur);
        }
    }

    private void RefreshPills()
    {
        _pills.Children.Clear();
        foreach (var pill in Shelf.Pills)
        {
            var label = TvShelf.PillLabel(pill);
            var button = new ToggleButton { Content = label, IsChecked = pill == Shelf.Console, Name = "TvPill" + label };
            button.Classes.Add("tvpill");
            AutomationProperties.SetName(button, "Show " + (pill == TvConsole.All ? "all games" : label + " games"));
            var target = pill;
            button.Click += (_, _) =>
            {
                Shelf = Shelf.WithConsole(target);
                Refresh();
            };
            _pills.Children.Add(button);
        }
    }

    private void RefreshHero()
    {
        _hero.Children.Clear();
        _title = Ui.Text("", "tvtitle");
        if (Shelf.OnAddTile)
        {
            // V200-17 step 3: the Add games tile's hero says what A does; its one accent action opens the pad folder browser.
            _title.Text = "Add games";
            _hero.Children.Add(_title);
            _hero.Children.Add(Ui.Text("Choose a folder with the pad. Tallgrass adds every game in it, sub-folders too.", "tvline"));
            var choose = new Button { Content = "Choose a folder", Name = "TvPlay" };
            choose.Classes.Add("cta");
            choose.Classes.Add("tvplay");
            choose.Click += (_, _) => PlaySelected();
            _hero.Children.Add(new StackPanel { Margin = new Thickness(0, 8, 0, 0), Name = "TvAction", Children = { choose } });
            return;
        }

        if (Shelf.Selected is not { } entry)
        {
            _title.Text = "No games yet";
            _hero.Children.Add(_title);
            _hero.Children.Add(Ui.Text("Add a game in the library, then come back.", "tvline"));
            return;
        }

        var facts = HeroFor(entry);
        _title.Text = TvShelf.ShortName(entry.Title);
        _title.MaxWidth = DesignWidth - 2 * 96;
        _hero.Children.Add(_title);
        var line = Ui.Text(entry.System.DisplayName() + " · " + facts.Detail + (facts.Badges is { } badges ? $" · {badges} of {HomeHero.BadgeSlots} badges" : ""), "tvline");
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        line.MaxWidth = DesignWidth - 2 * 96;
        _hero.Children.Add(line);

        var play = new Button { Content = facts.CanResume ? "Continue" : "Play", Name = "TvPlay", IsEnabled = true };
        play.Classes.Add("cta");
        play.Classes.Add("tvplay");
        AutomationProperties.SetName(play, (facts.CanResume ? "Continue " : "Play ") + entry.Title);
        play.Click += (_, _) => PlaySelected();
        var action = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 32, Margin = new Thickness(0, 8, 0, 0), Name = "TvAction" };
        action.Children.Add(play);

        var who = facts.Trainer is { Length: > 0 } t ? "Trainer " + t : "";
        var dex = facts.DexCaught is { } caught ? caught + " in the Pokédex" : "";
        var trainer = string.Join(" · ", new[] { who, dex }.Where(s => s.Length > 0));
        if (trainer.Length > 0)
        {
            var label = Ui.Text(trainer, "tvlabel");
            label.VerticalAlignment = VerticalAlignment.Center;
            action.Children.Add(label);
        }

        _hero.Children.Add(action);
    }

    /// <summary>Builds the row when the shown games change (a new console) and otherwise only moves the focus mark and slides the row,
    /// so a D-pad move never reloads a cover.</summary>
    private void RefreshCards()
    {
        if (!ReferenceEquals(_builtFor, Shelf.Games))
        {
            _builtFor = Shelf.Games;
            _row.Children.Clear();
            var index = 0;
            foreach (var card in Shelf.Cards)
            {
                _row.Children.Add(BuildCard(card, index++));
            }

            if (Shelf.ShowsAddTile)
            {
                _row.Children.Add(BuildAddTile(index));
            }
        }

        var cards = Shelf.Cards;
        for (var i = 0; i < _row.Children.Count; i++)
        {
            var on = i < cards.Count ? cards[i].Selected : Shelf.OnAddTile;
            var tile = (StackPanel)_row.Children[i];
            var button = tile.Children.OfType<Button>().Single();
            var name = tile.Children.OfType<TextBlock>().Single();
            button.Classes.Set("sel", on);
            name.Classes.Set("sel", on);
            // A tile cut by the screen's right edge keeps its half-visible cover but hides its name: a cut word ("Add gam") never shows.
            name.IsVisible = TileFits(i);
        }

        // V200-18 (look rule 13): the row slides to its new offset over the Fast token (150 ms, decelerate); a cut when motion is off.
        if (PageFade.IsOn != (_row.Transitions is not null))
        {
            _row.Transitions = PageFade.IsOn ? Tallgrass.App.Theme.ShelfSlide.Transitions(_row) : null;
        }

        _row.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(
            FormattableString.Invariant($"translateX({-Shelf.RowOffset}px)"));
    }

    /// <summary>Test-only: the row's slide now (null when motion is off).</summary>
    internal Avalonia.Animation.Transitions? RowTransitions => _row.Transitions;

    /// <summary>Whether tile <paramref name="i"/> is one of the whole tiles (inside the right page margin) after the row has slid; the faded
    /// peek past it shows no name.</summary>
    private bool TileFits(int i) => RowStart + i * (TvShelf.CardWidth + TvShelf.Gap) - Shelf.RowOffset + TvShelf.CardWidth <= WholeRowEnd;

    private const int RowHostLeft = 80;
    private const int RowStart = 16;

    /// <summary>The page margin each side of the TV screen (the pills, the hero and the prompts sit inside it).</summary>
    private const int PageMargin = 96;

    private const int Stride = TvShelf.CardWidth + TvShelf.Gap;

    /// <summary>V200-19 C1: how many whole covers the row shows between the page margins (5 at 1920 wide).</summary>
    internal const int WholeTiles = ((int)DesignWidth - PageMargin - RowHostLeft - RowStart + TvShelf.Gap) / Stride;

    /// <summary>The right edge of the last whole cover, in the row host's coordinates (1664: screen x 1744).</summary>
    internal const int WholeRowEnd = RowStart + WholeTiles * Stride - TvShelf.Gap;

    /// <summary>Test-only: the row's edge fade (an opacity mask over the row host).</summary>
    internal IBrush? RowFade => _root.GetLogicalDescendants().OfType<Grid>().FirstOrDefault(g => g.Name == "TvRowHost")?.OpacityMask;

    /// <summary>Test-only: whether tile <paramref name="i"/> shows its name (only whole tiles do).</summary>
    internal bool TileNameShown(int i) => ((StackPanel)_row.Children[i]).Children.OfType<TextBlock>().Single().IsVisible;

    /// <summary>One cover with its name under it: the button is the cover (2:3, whole art, rounded and clipped) with the ring over its
    /// edge; the name is on the ground below, never on the art.</summary>
    private StackPanel BuildCard(TvCard card, int at)
    {
        var art = new Grid { Name = "TvCoverArt" };
        var cover = new Border { Child = art };
        cover.Classes.Add("tvcover");
        var ring = new Border { IsHitTestVisible = false };
        ring.Classes.Add("tvring");
        var face = new Grid();
        face.Children.Add(cover);
        face.Children.Add(ring);

        var button = new Button { Content = face, Width = card.Width, Height = card.Height, Name = "TvCard" + at };
        button.Classes.Add("tvcard");
        AutomationProperties.SetName(button, card.Entry.Title);
        button.Click += (_, _) =>
        {
            if (at == Shelf.Cards.ToList().FindIndex(c => c.Selected))
            {
                PlaySelected();
                return;
            }

            Shelf = Shelf.Select(at);
            Refresh();
        };

        var name = Ui.Text(card.ShortName, "tvcardname");
        name.Width = card.Width;
        var tile = new StackPanel { Spacing = 12, Width = card.Width, Name = "TvTile" + at };
        tile.Children.Add(button);
        tile.Children.Add(name);

        if (_covers.TryGetValue(card.Entry.LibraryFileName, out var known))
        {
            ShowCover(art, card.Entry, known);
        }
        else
        {
            var placeholder = new Border();
            placeholder.Classes.Add("coverart");
            art.Children.Add(placeholder);
            _ = LoadCoverAsync(art, card.Entry);
        }

        return tile;
    }

    /// <summary>V200-17 step 3: the Add games tile at the end of the All row, the size and ring of a cover, a plus on the plain surface (no
    /// art, so no text over art) and its name under it like every cover. A on it opens the pad folder browser.</summary>
    private StackPanel BuildAddTile(int at)
    {
        var plus = Ui.Icon("Plus", 96);
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        plus.VerticalAlignment = VerticalAlignment.Center;
        var cover = new Border { Child = plus };
        cover.Classes.Add("tvcover");
        cover.Classes.Add("tvaddtile");
        var ring = new Border { IsHitTestVisible = false };
        ring.Classes.Add("tvring");
        var face = new Grid();
        face.Children.Add(cover);
        face.Children.Add(ring);

        var button = new Button { Content = face, Width = TvShelf.CardWidth, Height = TvShelf.CardHeight, Name = "TvAddGames" };
        button.Classes.Add("tvcard");
        AutomationProperties.SetName(button, "Add games from a folder");
        button.Click += (_, _) =>
        {
            if (Shelf.OnAddTile)
            {
                PlaySelected();
                return;
            }

            Shelf = Shelf.Select(at);
            Refresh();
        };

        var name = Ui.Text("Add games", "tvcardname");
        name.Width = TvShelf.CardWidth;
        var tile = new StackPanel { Spacing = 12, Width = TvShelf.CardWidth, Name = AddTileName };
        tile.Children.Add(button);
        tile.Children.Add(name);
        return tile;
    }

    /// <summary>The cover is found and decoded off the UI thread (<see cref="CoverBitmaps"/>, shared and cached), then shown.</summary>
    private async Task LoadCoverAsync(Grid art, LibraryEntry entry)
    {
        Interlocked.Increment(ref _pendingCovers);
        try
        {
            var root = _libraryRoot;
            var cover = await Task.Run(() => CoverBitmaps.Resolve(root, entry));
            _covers[entry.LibraryFileName] = cover;
            ShowCover(art, entry, cover);
        }
        finally
        {
            Interlocked.Decrement(ref _pendingCovers);
        }
    }

    /// <summary>Look rule 2, as on the desktop shelves (CoverCardView.Show): the player's own art whole on a darkened blurred copy of itself,
    /// else the designed Tallgrass cover with the capture in its window. Never cropped, never a letter tile, no text over the art.</summary>
    private static void ShowCover(Grid art, LibraryEntry entry, CoverArt cover)
    {
        art.Children.Clear();
        if (cover.Kind == CoverPicture.Custom && cover.Picture is { } own)
        {
            art.Children.Add(new Border
            {
                Background = cover.Backdrop is null
                    ? HubLook.PictureFallbackBrush
                    : new ImageBrush(cover.Backdrop) { Stretch = Stretch.UniformToFill, SourceRect = new RelativeRect(0, 0, 1, cover.VisibleHeight, RelativeUnit.Relative) },
            });
            art.Children.Add(new Border { Background = HubLook.PictureDimBrush });
            art.Children.Add(new Border
            {
                Background = new ImageBrush(own) { Stretch = Stretch.Uniform, SourceRect = new RelativeRect(0, 0, 1, cover.VisibleHeight, RelativeUnit.Relative) },
            });
            return;
        }

        var capture = cover.Kind is CoverPicture.Title or CoverPicture.Resume ? cover.Picture : null;
        art.Children.Add(new DesignedCover(entry, LibraryCards.ConsoleLabel(entry.System), capture, capture is null ? null : cover.Backdrop, cover.VisibleHeight));
    }

    private HomeHero HeroFor(LibraryEntry entry)
    {
        if (!_heroes.TryGetValue(entry.LibraryFileName, out var hero))
        {
            hero = HomeHero.For(_libraryRoot, entry, DateTimeOffset.Now);
            _heroes[entry.LibraryFileName] = hero;
        }

        return hero;
    }
}
