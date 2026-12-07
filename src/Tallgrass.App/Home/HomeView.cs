using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-13 step 1.7: the Home page (moved out of MainWindow unchanged): the home cards (profile, tour, what's new), the
/// Continue hero, the Today card (task V142-4), the library shelves and the filter chips. The XAML stays in MainWindow.axaml, so the
/// view reads the window's named controls; the window keeps one-line forwarders for its tests and its XAML click handlers.</summary>
internal sealed class HomeView
{
    private readonly MainWindow _w;

    internal HomeView(MainWindow window) => _w = window;

    /// <summary>The strip above the library (profile, tour or the one-time "New in this update"), then the Continue card for the game
    /// played last. Never a pop-up, and nothing here appears during play. A new install's first run is FirstRunView (V200-16).</summary>
    internal void BuildHomeCards()
    {
        _w.HomeCardsPanel.Children.Clear();
        _todayGeneration++;
        _todayItems = null;
        _todayHost = null;
        var prefs = _w.ReadPrefs();
        var profileStore = _w.ActiveProfiles;

        // V200-13 (look rule 3, plans/V200-12.md section 2): one update strip at most, one line, at most 40 px tall, never a card above
        // the games. Only one at a time: the profile notice (V1141-2 S4: a damaged or too-new profiles.json was set aside) or the
        // "Playing as" picker (V114-7, a second profile), then the first-run tour, then "New in this update".
        // V200-6: the "How do you like to play?" card is gone; the start-up upgrade answers it. V200-16 removed its code.
        var hasExtras = profileStore is { HasExtras: true }; // loads the list first: the load is what sets Notice
        if (profileStore is { Notice.Length: > 0 } noted)
        {
            _w.HomeCardsPanel.Children.Add(Strip("ProfileNoticeStrip", Ui.Text(noted.Notice)));
        }
        else if (hasExtras && profileStore is { } profiles)
        {
            _w.HomeCardsPanel.Children.Add(BuildProfileCard(profiles));
        }
        else if (_introRequest == IntroRequest.Tour || (_introRequest == IntroRequest.None && FirstRunTour.Due(prefs)))
        {
            _w.HomeCardsPanel.Children.Add(BuildTourCard());
        }
        else if ((_introRequest == IntroRequest.News
            ? WhatsNewCard.Reopen(_w.VersionForNotes, ReleaseNotes.All)
            : WhatsNewCard.For(prefs, _w.VersionForNotes, ReleaseNotes.All)) is { } news)
        {
            _w.HomeCardsPanel.Children.Add(BuildWhatsNewCard(news));
        }

        ContinueCard? next = null;
        try
        {
            next = ContinueCard.Pick(_w._libraryRoot, _w._tileManifest, DateTimeOffset.Now, AppDiagnostics.Log.Info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("the Continue card could not be built", ex);
        }

        // V115-12a (D-01): a library with games but nothing played still leads with a hero (the first title; its button reads "Play").
        // V200-13: the lead is the game "Recently played" puts first, so a save written before Tallgrass counts as played too.
        var root = _w._libraryRoot;
        var lead = ContinueCard.Lead(_w._tileManifest, next is null ? _ => null : LibraryCards.LastPlayedLookup(root), e => LibraryCards.SavedAtOf(root, e));
        if (lead is not null)
        {
            BuildHero(lead);
            AddTodayCard(next?.Entry, prefs);
        }
        else
        {
            _heroHost = null;
            _heroShown = null;
            _w.ApplyHeroAccent();
        }
    }

    private static Border Card(Control content) => Ui.Card(content);

    /// <summary>V200-13: the update strip: one line, <see cref="WhatsNewStripHeight"/> tall, a hairline plate (class "newsstrip").</summary>
    private static Border Strip(string name, Control content)
    {
        content.VerticalAlignment = VerticalAlignment.Center;
        if (content is TextBlock line)
        {
            line.TextWrapping = TextWrapping.NoWrap;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip(line, line.Text);
        }

        var strip = new Border { Child = content, Name = name, Height = WhatsNewStripHeight };
        strip.Classes.Add("newsstrip");
        return strip;
    }

    /// <summary>A strip's buttons: ghost, small, so the line stays inside 40 px.</summary>
    private static Button StripButton(string text, string name)
    {
        var button = new Button { Content = text, Name = name, VerticalAlignment = VerticalAlignment.Center };
        button.Classes.Add("ghost");
        button.Classes.Add("sm");
        return button;
    }

    /// <summary>Task V114-7: "Playing as" picker, only on a PC with a second profile. Picking one saves the choice and offers a restart
    /// (the library is read once at start-up); refused with a plain line while a game is open. V200-13: one line in the update strip.</summary>
    private Border BuildProfileCard(ProfileStore store)
    {
        var profiles = store.List();
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var label = Ui.Text("Playing as", "strong");
        label.VerticalAlignment = VerticalAlignment.Center;
        panel.Children.Add(label);
        var picker = new ComboBox { Name = "HomeProfilePicker", MinWidth = 220, MinHeight = 32, Height = 32, VerticalAlignment = VerticalAlignment.Center, [Avalonia.Automation.AutomationProperties.NameProperty] = "Profile" };
        picker.ItemsSource = profiles.Select(p => p.Name).ToList();
        picker.SelectedIndex = profiles.ToList().FindIndex(p => p.IsActive);
        var note = Ui.Muted("");
        note.VerticalAlignment = VerticalAlignment.Center;
        note.TextTrimming = TextTrimming.CharacterEllipsis;
        var restart = StripButton("Restart now", "HomeRestartButton");
        restart.IsVisible = false;
        restart.Click += (_, _) => _w.RestartNow();
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex < 0 || picker.SelectedIndex >= profiles.Count || profiles[picker.SelectedIndex].IsActive)
            {
                return;
            }

            var chosen = profiles[picker.SelectedIndex];
            if (_w.GameOpenCheck()())
            {
                note.Text = "Close your games first: the profile cannot be changed while one is open.";
                picker.SelectedIndex = profiles.ToList().FindIndex(p => p.IsActive);
                return;
            }

            var result = store.SetActive(chosen.Id);
            AppDiagnostics.Log.Info($"profiles: switch to {chosen.Name} from Home: {(result.Ok ? "ok" : "refused")}: {result.Message}");
            note.Text = result.Message;
            restart.IsVisible = result.Ok;
            if (!result.Ok)
            {
                picker.SelectedIndex = profiles.ToList().FindIndex(p => p.IsActive);
            }
        };
        panel.Children.Add(picker);
        panel.Children.Add(note);
        panel.Children.Add(restart);
        return Strip("ProfileStrip", panel);
    }

    /// <summary>Test-only: rebuilds the Home cards (the profile store is set after the window is built).</summary>
    internal void RebuildHomeCardsForTest() => BuildHomeCards();

    /// <summary>Test-only: the Home "Playing as" card's picker, or null when it is not showing.</summary>
    internal ComboBox? HomeProfilePicker => _w.HomeCardsPanel.GetLogicalDescendants().OfType<ComboBox>().FirstOrDefault(c => c.Name == "HomeProfilePicker");

    /// <summary>Test-only: the text of every line in the Home cards.</summary>
    internal IReadOnlyList<string> HomeCardTexts => [.. _w.HomeCardsPanel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>V200-11 (look rule 3): "New in this update" is a one-line strip, at most 40 px tall, never a card above the games: the
    /// version, the first note (trimmed), "See all" (every note in a flyout) and "Got it" (dismiss, remembered per version).</summary>
    internal const double WhatsNewStripHeight = 40;

    private Border BuildWhatsNewCard(WhatsNewCard news)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 12, VerticalAlignment = VerticalAlignment.Center };
        var label = Ui.Text("New in this update (" + news.Version + ")", "strong");
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        var first = Ui.Muted(news.Lines.Count > 0 ? news.Lines[0] : "");
        first.TextWrapping = TextWrapping.NoWrap;
        first.TextTrimming = TextTrimming.CharacterEllipsis;
        first.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(first, 1);
        row.Children.Add(first);

        var notes = new StackPanel { Spacing = 8, MaxWidth = Ui.PageTextMaxWidth, Margin = new Avalonia.Thickness(4) };
        foreach (var line in news.Lines)
        {
            // V126-6: the bullet is its own column so a wrapped note hangs under its first word instead of under the dot.
            var noteRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
            noteRow.Children.Add(Ui.Text("•", "kicker"));
            var note = new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left };
            Grid.SetColumn(note, 1);
            noteRow.Children.Add(note);
            notes.Children.Add(noteRow);
        }

        var all = new Button { Content = "See all", Name = "WhatsNewAllButton", Flyout = new Flyout { Content = notes } };
        all.Classes.Add("ghost");
        all.Classes.Add("sm");
        Grid.SetColumn(all, 2);
        row.Children.Add(all);
        var gotIt = new Button { Content = "Got it", Name = "WhatsNewDismissButton" };
        gotIt.Classes.Add("ghost");
        gotIt.Classes.Add("sm");
        Avalonia.Automation.AutomationProperties.SetName(gotIt, "Dismiss what's new");
        gotIt.Click += (_, _) =>
        {
            _introRequest = IntroRequest.None;
            _w.SaveSetting(() => _w.Prefs.Apply(s => s.MarkSeen(news.Version)));
            BuildHomeCards();
        };
        Grid.SetColumn(gotIt, 3);
        row.Children.Add(gotIt);
        var strip = new Border { Child = row, Name = "WhatsNewStrip", Height = WhatsNewStripHeight };
        strip.Classes.Add("newsstrip");
        return strip;
    }

    // ---- First-run tour and reopening from About (task V125-5) -------------------------------------------------------------------

    internal enum IntroRequest { None, Tour, News }

    private IntroRequest _introRequest;
    private int _tourStep;

    private Border BuildTourCard()
    {
        var steps = FirstRunTour.Steps;
        var step = Math.Clamp(_tourStep, 0, steps.Count - 1);
        var last = step == steps.Count - 1;

        // V200-13 (look rule 3): the tour is one line in the update strip: the step, its title, its text (trimmed; whole in the tip),
        // then Next or Done and Skip.
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 12, VerticalAlignment = VerticalAlignment.Center };
        var kicker = Ui.Muted($"Step {step + 1} of {steps.Count}"); // short, so the step's sentence stays whole on one line at 1500
        kicker.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(kicker);
        var title = Ui.Text(steps[step].Title, "strong");
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        row.Children.Add(title);
        var text = Ui.Muted(steps[step].Text);
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(text, steps[step].Text);
        Grid.SetColumn(text, 2);
        row.Children.Add(text);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(buttons, 3);
        row.Children.Add(buttons);
        var forward = StripButton(last ? "Done" : "Next", last ? "TourDoneButton" : "TourNextButton");
        forward.Click += (_, _) =>
        {
            if (last)
            {
                EndTour();
            }
            else
            {
                _tourStep = step + 1;
                BuildHomeCards();
            }
        };
        buttons.Children.Add(forward);
        if (!last)
        {
            var skip = StripButton("Skip tour", "TourSkipButton");
            ToolTip.SetTip(skip, "You can show this again from Settings, About and updates.");
            skip.Click += (_, _) => EndTour();
            buttons.Children.Add(skip);
        }

        return Strip("TourStrip", row);
    }

    private void EndTour()
    {
        _introRequest = IntroRequest.None;
        _tourStep = 0;
        _w.SaveSetting(() => _w.Prefs.Apply(s => s.FinishTour(_w.VersionForNotes)));
        BuildHomeCards();
    }

    /// <summary>About's "Show the tour" / "Show what's new": shows the card on Home whatever was seen before or switched off.</summary>
    internal void ShowIntro(IntroRequest request)
    {
        if (request == IntroRequest.News && WhatsNewCard.Reopen(_w.VersionForNotes, ReleaseNotes.All) is null)
        {
            _w.ShowStatus("There are no notes for this version.");
            return;
        }

        _introRequest = request;
        _tourStep = 0;
        _w.Navigate(AppPage.Home);
        BuildHomeCards();
    }

    private readonly Dictionary<string, HomeHero> _heroCache = new(StringComparer.Ordinal);
    internal Border? _heroHost;
    internal HomeHero? _heroShown;

    /// <summary>The hero for the game played last; the cover grid below is the one list of games (V17-7c4). Nothing played yet: no hero
    /// (the library shelves below are the way in).</summary>
    private SpriteImages? _heroSprites;

    /// <summary>V200-19 LF A2: the party chips' sprites, from the player's own Gen 3 and DS games; made once per Home rebuild.</summary>
    private SpriteImages HeroSprites() => _heroSprites ??= _w.BreedingSprites
        ?? new SpriteImages(SpriteLibrary.ForLibrary(_w._libraryRoot, _w.AllEntries(), SpriteLibrary.DefaultCacheRoot));

    private void BuildHero(LibraryEntry lastPlayed)
    {
        _heroCache.Clear();
        _heroSprites = null;
        _w.Ambient.Invalidate(); // Home rebuilds after play: the resume frame may be new
        _heroHost = new Border { Height = HomeHeroHeight(_w.Bounds.Height) };
        _heroHost.Classes.Add("hero");
        _w.HomeCardsPanel.Children.Add(_heroHost);
        ShowHero(lastPlayed);
    }

    /// <summary>V200-13 (look rule 4, plans/V200-12.md section 2): the Home hero takes 37.5 % of the window height on the 4-px grid,
    /// 216-288 DIPs: 240 DIP (300 px) in a 1100 x 800 px window on a 125 % screen, so the first whole cover row shows under it. Before a
    /// first layout the window reports 0 and 240 holds.</summary>
    internal static double HomeHeroHeight(double windowHeight) =>
        windowHeight <= 0 ? 240 : Math.Clamp(Math.Round(windowHeight * 0.375 / 4) * 4, 216, 288);

    /// <summary>Puts this game in the hero and gives the app its accent (Dark only; HubLook leaves Light alone).</summary>
    private void ShowHero(LibraryEntry entry)
    {
        if (_heroHost is null || (_heroShown is { } shown && shown.Entry == entry && _heroHost.Child is not null))
        {
            return;
        }

        if (!_heroCache.TryGetValue(entry.LibraryFileName, out var hero))
        {
            hero = HomeHero.For(_w._libraryRoot, entry, DateTimeOffset.Now, AppDiagnostics.Log.Info);
            _heroCache[entry.LibraryFileName] = hero;
        }

        _heroShown = hero;
        Tallgrass.App.Theme.Crossfade.Swap(_heroHost, BuildHeroContent(hero));
        _w.ApplyHeroAccent();
    }

    private Control BuildHeroContent(HomeHero hero)
    {
        var grid = _w.BuildHeroBackdrop(hero, bleed: true);

        // V200-19 LF A1 (look rules 4 and 7): the art runs full height on the right; top-left, the console chip, the last-played line
        // and the Today line (only when something is due) on one row; bottom-left on the scrim, the title (Display 40/48) and Play
        // with the save's facts beside it.
        var meta = new DockPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Avalonia.Thickness(32, 20), Name = "HeroMetaRow" };
        var chip = new Border { Child = Ui.Tiny(hero.Entry.System.DisplayName()), VerticalAlignment = VerticalAlignment.Center };
        chip.Classes.Add("chip");
        DockPanel.SetDock(chip, Dock.Left);
        meta.Children.Add(chip);
        var detail = Ui.Muted(hero.CanResume ? hero.Detail + " · " + ContinueCard.ResumeLine : hero.Detail);
        detail.VerticalAlignment = VerticalAlignment.Center;
        detail.Margin = new Avalonia.Thickness(12, 0, 0, 0);
        detail.TextTrimming = TextTrimming.WordEllipsis;
        DockPanel.SetDock(detail, Dock.Left);
        meta.Children.Add(detail);
        _todayHost = new Border { Name = "HeroTodayHost", IsVisible = false, Margin = new Avalonia.Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        meta.Children.Add(_todayHost);
        if (_todayItems is { Count: > 0 } due)
        {
            ShowToday(due);
        }

        grid.Children.Add(meta);

        var column = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Avalonia.Thickness(32, 20), Name = "HeroTitleColumn" };
        var title = Ui.Text(hero.Entry.Title, "display");
        title.Name = "HeroTitle";
        title.TextWrapping = TextWrapping.Wrap;
        title.TextTrimming = TextTrimming.WordEllipsis;
        title.MaxLines = 2;
        column.Children.Add(title);
        var strip = _w.BuildHeroStrip(hero, hero.Party.Any(m => m.Species > 0) ? HeroSprites() : null);
        column.Children.Add(strip);
        grid.Children.Add(column);

        // V200-13 step 1.10: the text stops HeroArtGap short of the art's left edge (the Today line and a long title trim there at a
        // word) instead of running over the game's own logo. V200-19 LF A1: the title wraps to a second line only when that line
        // still clears the top row; otherwise it trims at a word.
        grid.LayoutUpdated += (_, _) =>
        {
            var art = grid.GetVisualDescendants().OfType<CaptureSlot>().Select(s => s.Child).FirstOrDefault(c => c is { IsVisible: true, Bounds.Width: > 0 });
            var left = art is null ? null : Avalonia.VisualExtensions.TranslatePoint(art, default, grid)?.X;
            var room = left is { } x ? Math.Max(0, x - MainWindow.HeroArtGap - column.Margin.Left) : double.PositiveInfinity;
            if (!room.Equals(column.MaxWidth))
            {
                column.MaxWidth = room;
                meta.MaxWidth = room;
            }

            // V200-19 LF4 G2: the Play row stays on the scrim; facts past it step aside (FitRowPanel) rather than sit on the bright art.
            var scrimmed = grid.Bounds.Width > 0 ? Math.Max(0, (grid.Bounds.Width * MainWindow.HeroScrimTextShare) - column.Margin.Left) : double.PositiveInfinity;
            if (!scrimmed.Equals(strip.MaxWidth))
            {
                strip.MaxWidth = scrimmed;
            }

            var line = title.LineHeight; // TgLineDisplay, scaled by the Text size setting
            var below = column.Bounds.Height - title.Bounds.Height; // the Play row, the spacing
            var free = grid.Bounds.Height - meta.Bounds.Bottom - column.Margin.Bottom - below; // the line box's own leading is the gap
            var lines = free >= (2 * line) - 0.5 ? 2 : 1;
            if (grid.Bounds.Height > 0 && title.MaxLines != lines)
            {
                title.MaxLines = lines;
            }
        };
        return MainWindow.InDarkScope(grid);
    }

    private Border? _todayHost;
    private IReadOnlyList<TodayItem>? _todayItems;

    /// <summary>V200-13: the Today card is one line inside the hero, under the title ("Today: Crystal: Wednesday ... +2"); the whole
    /// list opens in a flyout. Nothing due: no line.</summary>
    private void ShowToday(IReadOnlyList<TodayItem> items)
    {
        if (_todayHost is not { } host)
        {
            return;
        }

        var first = items[0];
        // A dock, not a row, so the line trims when the column is held clear of the title art (BuildHeroContent).
        var line = new DockPanel();
        // The short name, and no weekday prefix ("Today" names the day), keep the line whole at 1500; the flyout has the full lines.
        var detail = first.Kind == TodayKind.Weekday && first.Text.IndexOf(": ", StringComparison.Ordinal) is > 0 and var colon ? first.Text[(colon + 2)..] : first.Text;
        // V200-19 LF D8: the line names only the game ("Today · Crystal +2"); the detail cut off at 1100 and 1600 ("Today · Crystal…"),
        // so it lives in the tip and the flyout.
        var text = Ui.Text("Today · " + TvShelf.ShortName(first.Game), "strong");
        ToolTip.SetTip(text, detail);
        text.TextTrimming = TextTrimming.WordEllipsis; // V200-19 LF A2: never cut mid-word ("gate on R...")
        text.MaxWidth = Ui.PageTextMaxWidth;
        text.VerticalAlignment = VerticalAlignment.Center;
        if (items.Count > 1)
        {
            var more = Ui.Muted("+" + (items.Count - 1));
            more.VerticalAlignment = VerticalAlignment.Center;
            more.Margin = new Avalonia.Thickness(8, 0, 0, 0);
            DockPanel.SetDock(more, Dock.Right);
            line.Children.Add(more);
        }

        line.Children.Add(text);

        var list = new StackPanel { Spacing = 8, MaxWidth = Ui.PageTextMaxWidth, Margin = new Avalonia.Thickness(4) };
        foreach (var row in TodayRows(items))
        {
            list.Children.Add(row);
        }

        // Its own TextBlocks sit 2 px higher than a plain sm label (layout lint: -1.7 px with sm's 4/4), so the band started 4 px lower.
        // V200-19 LF D8: with the detail gone the line's ink measured 2.3 px low with 8/4 (the cut detail's taller glyphs set the ink top), so sm's 4/4.
        var button = new Button { Content = line, Name = "TodayPanel", Flyout = new Flyout { Content = list }, Margin = new Avalonia.Thickness(-12, 0, 0, 0), Padding = new Avalonia.Thickness(12, 4, 12, 4) };
        button.Classes.Add("ghost");
        button.Classes.Add("sm");
        Avalonia.Automation.AutomationProperties.SetName(button, "Today: " + items.Count + (items.Count == 1 ? " thing" : " things") + " due");
        host.Child = button;
        host.IsVisible = true;
    }

    /// <summary>Test-only: the Today flyout's list (TodayRows), or null while no Today line shows.</summary>
    internal Control? TodayFlyoutList => _todayHost is { IsVisible: true, Child: Button { Flyout: Flyout { Content: Control list } } } ? list : null;

    /// <summary>Rebuilds the library shelves. The home cards (first run, what's new, Continue) come along unless the rebuild is only a
    /// search or filter change, which cannot change them.</summary>
    internal void BuildShelves(bool refreshCards = true, bool keepCards = false)
    {
        _w.ControllerSetupDsButton.IsVisible = _w._controller.Shelves.Any(s => s.System == GameSystem.NintendoDS);
        _w.SettingsPage.ApplySettingsSearch();

        // Everything in the panel is rebuilt (V17-7c4: the static "Library" title is gone).
        while (_w.ShelvesPanel.Children.Count > 0)
        {
            _w.ShelvesPanel.Children.RemoveAt(_w.ShelvesPanel.Children.Count - 1);
        }

        // The new lists start with nothing selected, so a game page left over from before a search or filter would be stale.
        _w.ShowGameDetails(null);

        _w._tileManifest = _w._controller.Shelves.SelectMany(s => s.Games).ToList();
        _w._tileCatalogue = _w.LibraryCatalogue();
        _w._allEntries = _w.AllEntries();
        BuildFilterChips();
        if (refreshCards)
        {
            BuildHomeCards();
        }

        // V115-12a (D-36): an empty library has Add games once, in its own panel (not also above it).
        _w.AddGamesButton.IsVisible = _w._controller.Shelves.Count > 0;
        _w.AddFolderButton.IsVisible = _w.AddGamesButton.IsVisible; // V200-15: the empty panel has its own Add folder
        _w.HomeShelvesHost.Children.Clear();
        if (_w._controller.Shelves.Count == 0)
        {
            _w.ShelvesPanel.Children.Add(_w.BuildEmptyLibraryPanel());
            _w.AddRemovedGamesLink();
            return;
        }

        var visible = _w.VisibleShelves;
        if (visible.Count == 0)
        {
            _w.ShelvesPanel.Children.Add(Ui.WithMargin(Ui.EmptyState("No games match these filters. Click \"Clear filters\" to see everything."), 0, 16, 0, 0));
            _w.AddRemovedGamesLink();
            return;
        }

        // Task V17-6c3b: one cover grid for all consoles (its own pills pick a console); the filters above already narrowed the games.
        // V200-13: its shelves (Recent, Pinned, Hacks, own) sit above All games; Recent and Hacks step aside while a filter is on.
        if (_w._coverGrid is null)
        {
            _w._coverGrid = _w.CreateCoverGrid();
            _w._coverGrid.SeeAll += SeeAll;
            _w._coverGrid.AddHackButton.Click += _w.OnAddHackClick;
            _w._coverGrid.StudioHacksButton.Click += _w.OnStudioHacksClick;
            _w.ShowStudioHacks();
            // V200-13 (Manager, item A): the grid's pills, sort box and "New shelf" join the one All games row.
            _w.CoverPillsHost.Content = _w._coverGrid.PillStrip;
            _w.CoverSortHost.Content = _w._coverGrid.SortBox;
            if (_w.AllGamesMoreButton.Flyout is MenuFlyout more)
            {
                more.Items.Add(_w._coverGrid.NewShelfItem);
            }
        }

        _w._coverGrid.ClearSelection();
        _w._coverGrid.ShowShelves = _w._filter.IsEmpty;
        _w._coverGrid.SetGames(visible.SelectMany(s => s.Games).ToList(), keepCards);
        _w.HomeShelvesHost.Children.Add(_w._coverGrid.ShelfRows);
        _w.ShelvesPanel.Children.Add(Ui.WithMargin(_w._coverGrid, 0, 4, 0, 0));
        _w.AddRemovedGamesLink();
    }

    /// <summary>"See all" on a Home shelf sets All games to match: Recent sorts it by last played, Hacks filters it to ROM hacks; then the
    /// page brings All games into view.</summary>
    internal void SeeAll(CoverGridView.HomeShelf shelf)
    {
        if (shelf == CoverGridView.HomeShelf.Recent)
        {
            _w._coverGrid?.ChooseSort(LibrarySort.RecentlyPlayed);
            SetFilter(LibraryFilter.None);
            return;
        }

        SetFilter(LibraryFilter.None.WithHack(HackFacet.HacksOnly));
    }

    /// <summary>Task D1-7: chips for the facets this library actually has (a library with no hacks shows no hack chips,
    /// one system shows no system chips). Each chip is a toggle; the search box is left alone so typing keeps focus.</summary>
    private void BuildFilterChips()
    {
        var entries = _w._controller.Shelves.SelectMany(s => s.Games).ToList();
        _w.AllGamesMoreButton.IsVisible = entries.Count > 0;
        _w.SearchBox.IsVisible = entries.Count > 0;
        _w.AllGamesHeading.IsVisible = entries.Count > 0;
        _w.FilterChips.Children.Clear();
        _w.ClearFiltersButton.IsVisible = !_w._filter.IsEmpty;
        ShowFilterState();
        if (entries.Count == 0)
        {
            _w.FilterChips.IsVisible = false;
            _w.FilterPanel.IsVisible = false;
            return;
        }

        var facets = LibraryFacets.From(entries);
        if (facets.Systems.Count > 1)
        {
            foreach (var system in facets.Systems)
            {
                AddChip(system.DisplayName(), _w._filter.Systems.Contains(system), () => _w._filter.ToggleSystem(system));
            }
        }

        if (facets.Generations.Count > 1)
        {
            foreach (var gen in facets.Generations)
            {
                AddChip("Gen " + gen, _w._filter.Generations.Contains(gen), () => _w._filter.ToggleGeneration(gen));
            }
        }

        if (facets.Regions.Count > 1)
        {
            foreach (var region in facets.Regions)
            {
                AddChip(region, _w._filter.Regions.Contains(region), () => _w._filter.ToggleRegion(region));
            }
        }

        if (facets.HasHacks && facets.HasOfficial)
        {
            AddChip("Official", _w._filter.Hack == HackFacet.OfficialOnly, () => _w._filter.WithHack(HackFacet.OfficialOnly));
            AddChip("ROM hacks", _w._filter.Hack == HackFacet.HacksOnly, () => _w._filter.WithHack(HackFacet.HacksOnly));
        }

        // V12-4: hack facets (base game, difficulty, region, Pokemon generation, QoL, state, translation), only values the
        // library's hacks actually have; "unknown" is a value of its own, never a guess.
        foreach (var value in HackFacets.Offered(entries.Where(e => e.IsHack).Select(_w.HackFacetsOf)))
        {
            AddChip(value.Label, _w._filter.HackChoices.Contains(value), () => _w._filter.ToggleHackChoice(value));
        }

        AddChip("Has a save", _w._filter.HasSaveOnly, () => _w._filter.ToggleHasSave());
        _w.FilterChips.IsVisible = _w.FilterChips.Children.Count > 0;
        ShowFilterState();
    }

    private bool _filterOpen;

    /// <summary>V200-13: true while the filter chips show (More > Show filters); the chips stay hidden until asked for.</summary>
    internal bool FilterOpen
    {
        get => _filterOpen;
        set
        {
            _filterOpen = value;
            ShowFilterState();
        }
    }

    /// <summary>The More menu's filter line says what it does and how many filters are on; the chip panel follows it.</summary>
    private void ShowFilterState()
    {
        var on = _w._filter.ActiveCount > 0 ? $" · {_w._filter.ActiveCount} on" : "";
        _w.FilterMenuItem.Header = (_filterOpen ? "Hide filters" : "Show filters") + on;
        _w.FilterPanel.IsVisible = _filterOpen && _w.FilterChips.IsVisible && _w.FilterChips.Children.Count > 0;
    }

    private void AddChip(string text, bool on, Func<LibraryFilter> toggled)
    {
        var chip = new ToggleButton { Content = text, IsChecked = on, Margin = new Avalonia.Thickness(0, 0, 8, 8) };
        chip.Classes.Add("chip");
        chip.Click += (_, _) => SetFilter(toggled());
        _w.FilterChips.Children.Add(chip);
    }

    internal void SetFilter(LibraryFilter filter)
    {
        _w._filter = filter;
        if (_w.SearchBox.Text != filter.Search)
        {
            _w.SearchBox.Text = filter.Search;
        }

        _w._controller.Select(null);
        BuildShelves(refreshCards: false);
        RevealResults();
    }

    internal void OnSearchTextChanged()
    {
        if (_w.SearchBox.Text != _w._filter.Search)
        {
            _w._filter = _w._filter.WithSearch(_w.SearchBox.Text);
            _w._controller.Select(null);
            BuildShelves(refreshCards: false);
            _w.SearchFromAnyPage();
            RevealResults();
        }
    }

    /// <summary>V164-3 (look and feel round 42): a search, filter chip or console pill whose first row of results ends below the window
    /// scrolls the library so its controls row (Add games, Filter) sits at the top; results already in view stay where they are.
    /// Before, a search on a 1100 x 800 window drew every match under the hero, off-screen.</summary>
    internal void RevealResults()
    {
        if (_w._page != AppPage.Home)
        {
            return;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var first = _w._coverGrid?.FirstView;
            var top = Avalonia.VisualExtensions.TranslatePoint(_w.PlayControls, default, _w.PageHost)?.Y;
            var bottom = (first is null ? null : Avalonia.VisualExtensions.TranslatePoint(first, new Avalonia.Point(0, first.Bounds.Height), _w.PageHost)?.Y)
                ?? Avalonia.VisualExtensions.TranslatePoint(_w.ShelvesPanel, new Avalonia.Point(0, _w.ShelvesPanel.Bounds.Height), _w.PageHost)?.Y;
            if (top is not { } y || bottom is not { } end)
            {
                return;
            }

            var offset = _w.PageScroll.Offset.Y;
            if (offset <= y && end <= offset + _w.PageScroll.Viewport.Height)
            {
                return;
            }

            _w.PageScroll.Offset = new Avalonia.Vector(0, y);
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private ShelfStore OwnShelves => new(_w._libraryRoot);

    private static bool IsShelfIoError(Exception ex) => ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException;

    internal void ConfigureShelves(CoverGridView grid)
    {
        grid.ShelvesOf = games =>
        {
            if (!_w.PinsOn)
            {
                return null;
            }

            try
            {
                return OwnShelves.Resolve(games, OwnShelves.HasNuzlockeRun);
            }
            catch (Exception ex) when (IsShelfIoError(ex))
            {
                AppDiagnostics.Log.Error("shelves could not be read", ex);
                return [];
            }
        };

        grid.NewShelfRequested += () => _ = EditShelfAsync(null);
        grid.EditShelfRequested += shelf => _ = EditShelfAsync(shelf);
    }

    /// <summary>Opens the New / Edit shelf dialog and applies what it returns.</summary>
    private async Task EditShelfAsync(OwnShelf? shelf)
    {
        var store = OwnShelves;
        var dialog = new ShelfWindow(store, shelf, _w._controller.Shelves.SelectMany(s => s.Games).ToList(), store.HasNuzlockeRun);
        var edit = await dialog.ShowDialog<ShelfEdit?>(_w);
        ApplyShelfEdit(shelf, edit);
    }

    /// <summary>Saves a dialog result: create, rename + filter, or delete. A failed save leaves Shelves.json as it was and says so.</summary>
    internal void ApplyShelfEdit(OwnShelf? shelf, ShelfEdit? edit)
    {
        if (edit is null)
        {
            return;
        }

        try
        {
            var store = OwnShelves;
            if (shelf is null)
            {
                store.Create(edit.Name, edit.Kind, edit.Filter);
            }
            else if (edit.Delete)
            {
                store.Delete(shelf.Id);
            }
            else
            {
                store.Rename(shelf.Id, edit.Name);
                if (shelf.Kind == ShelfKind.Filter)
                {
                    store.SetFilter(shelf.Id, edit.Filter);
                }
            }
        }
        catch (Exception ex) when (IsShelfIoError(ex) || ex is ArgumentException)
        {
            AppDiagnostics.Log.Error("shelf could not be saved", ex);
            _w.ShowStatus(ex is ArgumentException ? ex.Message : "Could not save the shelf. See Settings > About > Copy diagnostics.");
            return;
        }

        _w._coverGrid?.Refresh();
    }

    /// <summary>The "Add to shelf" submenu of a cover card: one checkable item per hand-made shelf, then "New shelf...". Null in Classic.</summary>
    internal MenuItem? BuildShelfMenu(LibraryEntry entry)
    {
        if (!_w.PinsOn)
        {
            return null;
        }

        IReadOnlyList<OwnShelf> shelves;
        try
        {
            shelves = OwnShelves.Read();
        }
        catch (Exception ex) when (IsShelfIoError(ex))
        {
            AppDiagnostics.Log.Error("shelves could not be read", ex);
            return null;
        }

        var store = OwnShelves;
        var items = new List<Control>();
        foreach (var shelf in shelves.Where(s => s.Kind == ShelfKind.Manual))
        {
            var has = store.Contains(shelf, entry);
            var item = new MenuItem { Header = (has ? "✓ " : "") + shelf.Name, Name = "CardShelfItem" };
            var id = shelf.Id;
            item.Click += (_, _) => ToggleOnShelf(id, entry, has);
            items.Add(item);
        }

        var create = new MenuItem { Header = "New shelf...", Name = "CardNewShelfItem" };
        create.Click += (_, _) => _ = EditShelfAsync(null);
        items.Add(create);
        return new MenuItem { Header = "Add to shelf", Name = "CardShelfMenu", ItemsSource = items };
    }

    internal void ToggleOnShelf(string shelfId, LibraryEntry entry, bool remove)
    {
        try
        {
            if (remove)
            {
                OwnShelves.Remove(shelfId, entry);
            }
            else
            {
                OwnShelves.Add(shelfId, entry);
            }
        }
        catch (Exception ex) when (IsShelfIoError(ex) || ex is ArgumentException)
        {
            AppDiagnostics.Log.Error("shelf could not be saved", ex);
            _w.ShowStatus("Could not save the shelf. See Settings > About > Copy diagnostics.");
            return;
        }

        _w._coverGrid?.Refresh();
    }

    private int _todayGeneration;

    /// <summary>The card's "now"; a test pins it so the weekday line does not depend on the day the tests run (V155-T).</summary>
    internal static Func<DateTime> TodayNow { get; set; } = () => DateTime.Now;

    /// <summary>Completes when the Today card for the latest Home build has been added (or dropped); tests await it.</summary>
    internal Task TodayCardReady { get; private set; } = Task.CompletedTask;

    /// <summary>The card reads every Gen 2-4 and Ruby/Sapphire/Emerald save, so it is built on a worker thread and added to Home
    /// when ready; a newer Home build (or a page rebuild) before then drops the stale result (V143-1, review minor 5).</summary>
    private void AddTodayCard(LibraryEntry? lastPlayed, AppPrefs prefs)
    {
        if (!prefs.TodayCardOn || _w._tileManifest.Count == 0)
        {
            return;
        }

        TodayCardReady = AddTodayCardAsync(lastPlayed, prefs, _todayGeneration);
    }

    private async Task AddTodayCardAsync(LibraryEntry? lastPlayed, AppPrefs prefs, int generation)
    {
        var root = _w._libraryRoot;
        var now = TodayNow();
        var manifest = _w._tileManifest.ToList();
        IReadOnlyList<TodayItem> items;
        try
        {
            items = await Task.Run(() =>
            {
                var clock = new GameSettingsStore(root);
                return TodayCard.For(
                    root,
                    manifest,
                    lastPlayed,
                    now,
                    e => GameSettingsStore.SupportFor(e) == ClockSupport.Shiftable
                        ? clock.EffectiveClockOffset(Path.Combine(root, e.LibraryFileName), manifest).Minutes
                        : 0,
                    WelcomeBack.NormaliseDays(prefs.WelcomeBackDays),
                    log: m => AppDiagnostics.Log.Info(m));
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException) // any read failure (a corrupt save too) only hides the card; log it
        {
            AppDiagnostics.Log.Error("today: card failed", ex);
            return;
        }

        if (generation == _todayGeneration && items.Count > 0)
        {
            _todayItems = items;
            ShowToday(items);
        }
    }

    internal static IEnumerable<Control> TodayRows(IReadOnlyList<TodayItem> items)
    {
        var list = new StackPanel { Spacing = 8, Name = "TodayList" };
        foreach (var item in items)
        {
            var row = new StackPanel { Spacing = 0 };
            row.Children.Add(Ui.Strong(item.Game));
            row.Children.Add(Ui.Small(item.Text));
            list.Children.Add(row);
        }

        yield return list;
        yield return Ui.Hint("Read from your last saves and the PC's clock. Play since your last save and it may be out of date.");
    }
}
