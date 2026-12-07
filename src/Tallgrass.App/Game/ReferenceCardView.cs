using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V120-3: the Game page's "Pokemon reference" card (plans/V120-1.md section 3). A Comfort feature: with Classic play style
/// the card is not built. It finds species by name prefix in the game's own generation, shows types and base stats, and hides where a
/// Pokemon evolves and what it learns until the player turns the per-game switch on. Encounter places are never shown.
/// V200-13 step 1.5: moved out of MainWindow.Reference.cs unchanged; the window passes a <see cref="Host"/> for what is its own.</summary>
internal static class ReferenceCardView
{
    /// <summary>The window side of the card: the library folder, the shared sprite source (made on first search), the CSV save
    /// picker, the status line and the clipboard.</summary>
    internal sealed record Host(string LibraryRoot, Func<SpriteImages> Sprites, Func<string, Task<string?>> PickCsvPath, Action<string> ShowStatus, Func<Avalonia.Input.Platform.IClipboard?> Clipboard);

    /// <summary>How many species the "Find by" list shows before "Show all".</summary>
    private const int FinderRowsShown = 48;

    /// <summary>A finder button's text: the name, "(hidden)" for a hidden-only ability, and the sorted stat when the list is sorted by one ("Dragonite · 134").</summary>
    private static string FinderHitLabel(FinderHit hit) => ReferenceFinder.HitLabel(hit);

    private const double SpeciesButtonMinHeight = 52;

    /// <summary>V157-1: the one builder for every species button on the reference card (the Name matches and each Find by list): the
    /// species' 32 px box icon from the player's own Gen 3 ROM on the left of its label, an empty disc where the ROM has no picture.
    /// With no readable Gen 3 game the content stays the plain label string, so the buttons keep their text-only look.</summary>
    private static Button SpeciesButton(SpriteImages? sprites, string label, int species)
    {
        var button = new Button { Name = "ReferenceMatch", [Avalonia.Automation.AutomationProperties.NameProperty] = label };
        if (sprites is not { Available: true })
        {
            button.Content = label;
            return button;
        }

        var row = (Grid)SpriteImages.WithIcon(sprites, new TextBlock { Text = label }, species, keepSlot: true);
        // V157-6 (review 1.57 blocker 2): the game's icons are drawn in the lower part of their 32 px frame, so they sat below the
        // text's centre line; lift the picture 3 px (a transform, so the button keeps its height).
        row.Children[0].RenderTransform = new TranslateTransform(0, -3);
        button.MinHeight = SpeciesButtonMinHeight; // V159-RL: icon (32) + padding + border measured 50, off the 4 px grid; 52 keeps every finder row on it
        button.Content = row;
        return button;
    }

    private static string FinderKindLabel(FinderKind kind) => ReferenceFinder.KindLabel(kind);

    /// <summary>Builds the card for one game; the caller adds it to the Game page.</summary>
    internal static Border Build(LibraryEntry entry, string romPath, Host host)
    {
        var generation = entry.Generation;
        var showLevelStats = FeatureCatalogue.GamePageHas("reference-level-stats", entry);
        var showAbilities = FeatureCatalogue.GamePageHas("reference-abilities", entry);
        var showTraining = FeatureCatalogue.GamePageHas("reference-training", entry);
        var showBreeding = FeatureCatalogue.GamePageHas("reference-breeding", entry);
        var showWildItems = FeatureCatalogue.GamePageHas("reference-wild-items", entry);
        var showNatures = FeatureCatalogue.GamePageHas("reference-natures", entry);
        var showFinder = FeatureCatalogue.GamePageHas("reference-finder", entry);
        var natureChartOpen = false;
        var showMatchups = FeatureCatalogue.GamePageHas("reference-matchups", entry);
        var showTeachable = FeatureCatalogue.GamePageHas("reference-teachable", entry);
        var showCatchOdds = FeatureCatalogue.GamePageHas("reference-catch-odds", entry);
        var settings = new GameSettingsStore(host.LibraryRoot);
        var reveal = false;
        var showRecent = showFinder && FeatureCatalogue.GamePageHas("reference-finder-recent", entry);
        List<RecentFinderSearch> recent = [];
        try
        {
            var saved = settings.Read(romPath);
            reveal = saved.ReferenceSpoilers;
            recent = showRecent ? [.. RecentFinderSearches.Tidy(saved.FinderRecent)] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("reference setting could not be read", ex);
        }

        var search = new TextBox
        {
            Name = "ReferenceSearch",
            PlaceholderText = "Search a Pokémon, e.g. Mudkip",
            MaxLength = 24,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Search a Pokémon",
        };
        var matches = new WrapPanel { Name = "ReferenceMatches", ItemSpacing = 8, LineSpacing = 8 };
        // V157-1: made on first use, since opening a game page must not scan ROMs for a card the player never searches.
        SpriteImages? referenceSprites = null;
        SpriteImages ReferenceSprites() => referenceSprites ??= host.Sprites();
        const string spoilersLabel = "Show where it evolves and what it learns";
        var spoilers = new ToggleSwitch
        {
            Name = "ReferenceSpoilers",
            Classes = { "bare" },
            IsChecked = reveal,
            OnContent = null,
            OffContent = null,
            VerticalAlignment = VerticalAlignment.Center,
            [Avalonia.Automation.AutomationProperties.NameProperty] = spoilersLabel,
        };
        var spoilersRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        var spoilersText = Ui.Text(spoilersLabel);
        spoilersText.VerticalAlignment = VerticalAlignment.Center;
        spoilersText.TextWrapping = TextWrapping.Wrap;
        spoilersRow.Children.Add(spoilersText);
        Grid.SetColumn(spoilers, 1);
        spoilersRow.Children.Add(spoilers);
        var result = new StackPanel { Name = "ReferenceResult", Spacing = 8 };
        Grid.SetIsSharedSizeScope(result, true);
        var picked = 0;
        var typed = "";
        var showMoves = FeatureCatalogue.GamePageHas("reference-finder-moves", entry);
        var showEvolution = FeatureCatalogue.GamePageHas("reference-finder-evolution", entry);
        var showHeldItems = FeatureCatalogue.GamePageHas("reference-finder-items", entry);
        var showEvYield = FeatureCatalogue.GamePageHas("reference-finder-evyield", entry);
        var showMatchupFinder = FeatureCatalogue.GamePageHas("reference-finder-matchups", entry);
        var showMoveFacts = FeatureCatalogue.GamePageHas("reference-move-facts", entry);
        var showMoveAccuracy = showMoveFacts && FeatureCatalogue.GamePageHas("reference-move-accuracy", entry);
        // V156-1: the Move kind is hidden while Spoilers are hidden (who learns what is a spoiler); V156-5: so is Evolution.
        IReadOnlyList<FinderKind> FinderKindsFor(bool spoilersShown) => showFinder ? [.. ReferenceFinder.Kinds(generation, spoilersShown).Where(k => (k != FinderKind.Move || showMoves) && (k != FinderKind.Evolution || showEvolution) && (k != FinderKind.HeldItem || showHeldItems) && (k != FinderKind.EvYield || showEvYield) && (k != FinderKind.Weakness || showMatchupFinder))] : [];
        var finderKinds = FinderKindsFor(reveal);
        var kindBox = new ComboBox
        {
            Name = "ReferenceFinderKind",
            ItemsSource = (string[])["Name", .. finderKinds.Select(FinderKindLabel)],
            SelectedIndex = 0,
            MinWidth = 144,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Find a Pokémon by",
        };
        var valueBox = new ComboBox
        {
            Name = "ReferenceFinderValue",
            IsVisible = false,
            MinWidth = 192,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Value to find",
        };
        var sortOptions = FeatureCatalogue.GamePageHas("reference-finder-sort", entry) ? ReferenceFinder.SortOptions(generation) : [];
        var sortBox = new ComboBox
        {
            Name = "ReferenceFinderSort",
            ItemsSource = sortOptions.Select(o => o.Label).ToList(),
            SelectedIndex = 0,
            IsVisible = false,
            MinWidth = 144,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Sort the list by",
        };
        // V156-4: "At least" row under the finder: pick a stat and a minimum ("Speed at least 100"); the list keeps the chosen sort.
        var showThreshold = FeatureCatalogue.GamePageHas("reference-finder-threshold", entry);
        var thresholdStats = showThreshold ? ReferenceFinder.SortOptions(generation).Where(o => o.Sort != FinderSort.Number).ToList() : [];
        var thresholdStatBox = new ComboBox
        {
            Name = "ReferenceFinderAtLeastStat",
            ItemsSource = (string[])["Any stat", .. thresholdStats.Select(o => o.Label)],
            SelectedIndex = 0,
            MinWidth = 144,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Stat to filter by",
        };
        var thresholdValueBox = new NumericUpDown
        {
            Name = "ReferenceFinderAtLeastValue",
            Minimum = 0,
            Maximum = 999,
            Increment = 5,
            FormatString = "0",
            Value = 100,
            Width = 144,
            // The theme hides Fluent's square spinner on every number box (V156-RL); the arrow keys still step by 5.
            IsVisible = false,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Minimum value",
        };
        // V157-2: "At most" beside it; empty means no upper limit, so "At least" alone behaves as before.
        var thresholdMaxBox = new NumericUpDown
        {
            Name = "ReferenceFinderAtMostValue",
            Minimum = 0,
            Maximum = 999,
            Increment = 5,
            FormatString = "0",
            Value = null,
            PlaceholderText = "No limit",
            Width = 144,
            IsVisible = false,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Maximum value",
        };
        var thresholdText = Ui.Text("At least", "small", "muted");
        thresholdText.VerticalAlignment = VerticalAlignment.Center;
        var thresholdMaxText = Ui.Text("At most", "small", "muted");
        thresholdMaxText.VerticalAlignment = VerticalAlignment.Center;
        thresholdMaxText.IsVisible = false;
        var thresholdRow = new StackPanel { Name = "ReferenceFinderAtLeast", Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = false };
        thresholdRow.Children.Add(thresholdText);
        thresholdRow.Children.Add(thresholdStatBox);
        thresholdRow.Children.Add(thresholdValueBox);
        thresholdRow.Children.Add(thresholdMaxText);
        thresholdRow.Children.Add(thresholdMaxBox);
        var finderSummary = Ui.Hint("");
        finderSummary.Name = "ReferenceFinderSummary";
        finderSummary.IsVisible = false;
        finderSummary.TextWrapping = TextWrapping.Wrap;
        finderSummary.VerticalAlignment = VerticalAlignment.Center;
        // V161-1: the summary line and a Copy list button share one row; the row follows the summary's visibility.
        var showCopy = FeatureCatalogue.GamePageHas("reference-finder-copy", entry);
        const string copyLabel = "Copy list";
        var copyButton = new Button
        {
            Name = "ReferenceFinderCopy",
            Content = copyLabel,
            IsVisible = false,
            MinWidth = 104, // "Copied" and "Copy list" take the same room, so the button does not jump
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Copy this list of Pokémon",
        };
        var copyText = (string?)null;
        // V162-3: a Save as CSV button beside it writes the same list as a spreadsheet file the player picks (CSV text and name set in ShowFinderHits).
        var showCsv = FeatureCatalogue.GamePageHas("reference-finder-csv", entry);
        const string csvLabel = "Save as CSV";
        var csvButton = new Button
        {
            Name = "ReferenceFinderCsv",
            Content = csvLabel,
            IsVisible = false,
            MinWidth = 112, // "Saved" and "Save as CSV" take the same room
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Save this list of Pokémon as a CSV file",
        };
        var csvText = (string?)null;
        var csvName = "Pokémon.csv";
        var finderSummaryRow = new Grid { Name = "ReferenceFinderSummaryRow", ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 8, IsVisible = false };
        finderSummaryRow.Children.Add(finderSummary);
        Grid.SetColumn(copyButton, 1);
        finderSummaryRow.Children.Add(copyButton);
        Grid.SetColumn(csvButton, 2);
        finderSummaryRow.Children.Add(csvButton);
        csvButton.Click += (_, _) => CrashNet.SafeAsync(async () =>
        {
            if (csvText is null)
            {
                return;
            }

            var path = await host.PickCsvPath(csvName);
            if (path is null)
            {
                return; // cancelled
            }

            var result = ReferenceFinder.SaveCsv(path, csvText);
            if (result.Ok)
            {
                csvButton.Content = "Saved";
            }

            host.ShowStatus(result.Message);
        });
        finderSummary.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty)
                finderSummaryRow.IsVisible = finderSummary.IsVisible;
        };
        copyButton.Click += (_, _) => CrashNet.SafeAsync(async () =>
        {
            if (copyText is null || host.Clipboard() is not { } clipboard)
            {
                return;
            }

            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateText(copyText));
            await clipboard.SetDataAsync(data);
            copyButton.Content = "Copied";
        });
        // V161-2: the last five searches as chips under the boxes; the row shows only while at least one of them can run in this game.
        var recentText = Ui.Text("Recent", "small", "muted");
        recentText.VerticalAlignment = VerticalAlignment.Center;
        recentText.MinWidth = 64; // the same label column as "and" and "At least"
        var recentChips = new WrapPanel { Name = "ReferenceFinderRecentChips", ItemSpacing = 8, LineSpacing = 8 };
        Grid.SetColumn(recentChips, 1);
        var recentRow = new Grid { Name = "ReferenceFinderRecent", ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8, IsVisible = false };
        recentRow.Children.Add(recentText);
        recentRow.Children.Add(recentChips);
        var recentChipButtons = new List<(Avalonia.Controls.Primitives.ToggleButton Chip, RecentFinderSearch Search)>();
        var finderRow = new StackPanel { Name = "ReferenceFinder", Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = showFinder };
        var findByText = Ui.Text("Find by", "small", "muted");
        findByText.VerticalAlignment = VerticalAlignment.Center;
        findByText.MinWidth = 64; // same width as the "At least" label so the two rows' boxes line up (V156-4)
        thresholdText.MinWidth = 64;
        finderRow.Children.Add(findByText);
        finderRow.Children.Add(kindBox);
        finderRow.Children.Add(valueBox);
        // V160-1: with Type picked, a second Type box keeps only species that have both ("Fire" and "Flying"); "Any second type" is the plain list.
        var showBothTypes = FeatureCatalogue.GamePageHas("reference-finder-bothtypes", entry);
        var secondTypeOptions = showBothTypes ? ReferenceFinder.Options(generation, FinderKind.Type) : [];
        var secondTypeBox = new ComboBox
        {
            Name = "ReferenceFinderSecondType",
            ItemsSource = (string[])["Any second type", .. secondTypeOptions.Select(o => o.Name)],
            SelectedIndex = 0,
            IsVisible = false,
            MinWidth = 144,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Second type to require",
        };
        // Its own row under "Find by", the label edge and box edge matching the "At least" row: one row with the Sort box ran past the card at 1100 px.
        var andText = Ui.Text("and", "small", "muted");
        andText.VerticalAlignment = VerticalAlignment.Center;
        andText.MinWidth = 64;
        var secondTypeRow = new StackPanel { Name = "ReferenceFinderSecondTypeRow", Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = false };
        secondTypeRow.Children.Add(andText);
        secondTypeRow.Children.Add(secondTypeBox);
        secondTypeBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty)
                secondTypeRow.IsVisible = secondTypeBox.IsVisible;
        };
        // V156-6: the third box said just "Number" with no word before it; the label follows the box's own visibility.
        var sortText = Ui.Text("Sort by", "small", "muted");
        sortText.VerticalAlignment = VerticalAlignment.Center;
        sortText.IsVisible = false;
        sortBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty)
                sortText.IsVisible = sortBox.IsVisible;
        };
        finderRow.Children.Add(sortText);
        finderRow.Children.Add(sortBox);
        IReadOnlyList<(int Id, string Name)> finderOptions = [];
        var resettingFinder = false;
        var settingSearchText = false;
        var finderShowAll = false;
        var changingKind = false;

        void ShowFinderHits()
        {
            matches.Children.Clear();
            finderSummary.IsVisible = false;
            copyButton.IsVisible = false;
            copyText = null;
            csvButton.IsVisible = false;
            csvText = null;
            sortBox.IsVisible = false;
            secondTypeBox.IsVisible = false;
            thresholdRow.IsVisible = false;
            if (kindBox.SelectedIndex < 1 || valueBox.SelectedIndex < 0 || valueBox.SelectedIndex >= finderOptions.Count)
            {
                MarkCurrentChip();
                return;
            }

            var kind = finderKinds[kindBox.SelectedIndex - 1];
            var (id, valueName) = finderOptions[valueBox.SelectedIndex];
            var hits = ReferenceFinder.Find(generation, kind, id);
            string? bothTypesText = null;
            secondTypeBox.IsVisible = kind == FinderKind.Type && secondTypeOptions.Count > 0;
            if (secondTypeBox.IsVisible && secondTypeBox.SelectedIndex > 0)
            {
                var (secondId, secondName) = secondTypeOptions[secondTypeBox.SelectedIndex - 1];
                if (secondId != id)
                {
                    hits = ReferenceFinder.AlsoType(generation, hits, id, secondId);
                    bothTypesText = ReferenceFinder.BothTypesSummary(valueName, secondName, hits.Count);
                }
            }

            sortBox.IsVisible = sortOptions.Count > 0 && hits.Count > 1;
            if (sortBox.IsVisible && sortBox.SelectedIndex > 0)
            {
                hits = ReferenceFinder.Sort(generation, hits, sortOptions[sortBox.SelectedIndex].Sort);
            }

            thresholdRow.IsVisible = thresholdStats.Count > 0 && hits.Count > 1;
            var thresholdNote = "";
            if (thresholdRow.IsVisible && thresholdStatBox.SelectedIndex > 0)
            {
                var (stat, statLabel) = thresholdStats[thresholdStatBox.SelectedIndex - 1];
                var minimum = (int)(thresholdValueBox.Value ?? 0);
                int? maximum = thresholdMaxBox.Value is { } m ? (int)m : null;
                hits = ReferenceFinder.AtLeast(generation, hits, stat, minimum);
                if (maximum is { } most)
                {
                    hits = ReferenceFinder.AtMost(generation, hits, stat, most);
                }

                // "Speed at most 50" when only a limit is set (the minimum is 0); otherwise the minimum leads.
                thresholdNote = maximum is null ? $", {statLabel} at least {minimum}"
                    : minimum == 0 ? $", {statLabel} at most {maximum}"
                    : $", {statLabel} at least {minimum} and at most {maximum}";

                // V157-4: the number after each name is the sorted stat; when that is not the stat being limited, say which one it is.
                if (sortBox.IsVisible && sortBox.SelectedIndex > 0 && sortOptions[sortBox.SelectedIndex].Sort != stat)
                {
                    thresholdNote += $" (numbers show {sortOptions[sortBox.SelectedIndex].Label})";
                }
            }

            finderSummary.Text = (bothTypesText ?? ReferenceFinder.Summary(kind, valueName, hits.Count)).TrimEnd('.') + thresholdNote + (hits.Count == 0 && thresholdNote.Length > 0 ? "." : "");
            finderSummary.IsVisible = true;
            copyText = showCopy ? ReferenceFinder.CopyText(hits) : null;
            copyButton.Content = copyLabel;
            copyButton.IsVisible = copyText is not null;
            // The value column is named for the stat the numbers show: the picked sort, else the limited stat.
            var valueLabel = sortBox.IsVisible && sortBox.SelectedIndex > 0 ? sortOptions[sortBox.SelectedIndex].Label
                : thresholdRow.IsVisible && thresholdStatBox.SelectedIndex > 0 ? thresholdStats[thresholdStatBox.SelectedIndex - 1].Label : null;
            csvText = showCsv ? ReferenceFinder.CsvText(hits, valueLabel) : null;
            csvName = ReferenceFinder.CsvFileName(ReferenceFinder.KindLabel(kind), bothTypesText is not null ? $"{valueName} and {secondTypeOptions[secondTypeBox.SelectedIndex - 1].Name}" : valueName);
            csvButton.Content = csvLabel;
            csvButton.IsVisible = csvText is not null;
            // A long list (the Field egg group has well over a hundred) shows its first rows and one "Show all" button, so the card stays short.
            foreach (var hit in finderShowAll ? hits : hits.Take(FinderRowsShown))
            {
                var button = SpeciesButton(ReferenceSprites(), FinderHitLabel(hit), hit.Species);
                var species = hit.Species;
                var name = hit.Name;
                button.Click += (_, _) =>
                {
                    typed = name;
                    picked = species;
                    // V154-RL: the box shows the Pokémon on screen; Search() must not run, it would reset the finder list.
                    settingSearchText = true;
                    search.Text = name;
                    settingSearchText = false;
                    RememberSearch();
                    ShowResult();
                };
                matches.Children.Add(button);
            }

            if (!finderShowAll && hits.Count > FinderRowsShown)
            {
                var all = new Button { Name = "ReferenceFinderShowAll", Content = $"Show all {hits.Count}" };
                if (ReferenceSprites() is { Available: true })
                {
                    all.MinHeight = SpeciesButtonMinHeight; // V159-RL: same row height as the icon buttons beside it
                }

                all.Click += (_, _) =>
                {
                    finderShowAll = true;
                    ShowFinderHits();
                    RememberSearch();
                };
                matches.Children.Add(all);
            }

            MarkCurrentChip();
        }

        // V161-2: the boxes as one remembered search; null while no value is picked. A second type equal to the first counts as none, as in the list.
        RecentFinderSearch? CurrentSearch()
        {
            if (kindBox.SelectedIndex < 1 || valueBox.SelectedIndex < 0 || valueBox.SelectedIndex >= finderOptions.Count)
            {
                return null;
            }

            var kind = finderKinds[kindBox.SelectedIndex - 1];
            var id = finderOptions[valueBox.SelectedIndex].Id;
            var second = secondTypeBox.IsVisible && secondTypeBox.SelectedIndex > 0 ? secondTypeOptions[secondTypeBox.SelectedIndex - 1].Id : 0;
            var sort = sortBox.IsVisible && sortBox.SelectedIndex > 0 ? sortOptions[sortBox.SelectedIndex].Sort : FinderSort.Number;
            return RecentFinderSearches.Make(kind, id, second == id ? 0 : second, sort);
        }

        // The chip of the list on screen reads chosen; a plain Find-by change leaves none chosen.
        void MarkCurrentChip()
        {
            var current = recentChipButtons.Count > 0 ? CurrentSearch() : null;
            foreach (var (chip, search) in recentChipButtons)
            {
                chip.IsChecked = RecentFinderSearches.Same(search, current);
            }
        }

        void RefreshRecentChips()
        {
            recentChips.Children.Clear();
            recentChipButtons.Clear();
            foreach (var stored in recent)
            {
                if (RecentFinderSearches.Resolve(generation, spoilers.IsChecked == true, stored) is not { } resolved)
                {
                    continue; // a search this game cannot run right now (Move with Spoilers hidden) keeps its place but shows no chip
                }

                var chip = new Avalonia.Controls.Primitives.ToggleButton { Content = resolved.Label, [Avalonia.Automation.AutomationProperties.NameProperty] = "Search again: " + resolved.Label };
                chip.Classes.Add("chip");
                chip.Click += (_, _) => RunRecent(resolved);

                // V162-2: a star beside the chip pins the search (three at most); a pinned one stays first and survives the five-search cap.
                var canPin = stored.Pinned || RecentFinderSearches.CanPin(recent, stored);
                var pin = new Button
                {
                    Name = "ReferenceFinderRecentPin",
                    Content = stored.Pinned ? "★" : "☆",
                    IsEnabled = canPin,
                    [Avalonia.Automation.AutomationProperties.NameProperty] = (stored.Pinned ? "Unpin " : "Pin ") + resolved.Label,
                };
                pin.Classes.Add("ghost");
                pin.Classes.Add("recentpin");
                if (stored.Pinned)
                {
                    pin.Classes.Add("pinned");
                }

                ToolTip.SetTip(pin, stored.Pinned ? "Unpin this search" : canPin ? "Keep this search" : $"{RecentFinderSearches.MaxPins} searches are pinned. Unpin one first.");
                pin.Click += (_, _) => TogglePinnedSearch(stored);
                // A Grid, not a StackPanel: the layout lint's equal-height and equal-gap rule reads horizontal stacks as one row of controls.
                var pair = new Grid { Name = "ReferenceFinderRecentItem", ColumnDefinitions = new ColumnDefinitions("Auto,Auto") };
                Grid.SetColumn(pin, 1);
                pair.Children.Add(chip);
                pair.Children.Add(pin);
                recentChips.Children.Add(pair);
                recentChipButtons.Add((chip, stored));
            }

            recentRow.IsVisible = recentChipButtons.Count > 0;
            MarkCurrentChip();
        }

        // Puts the boxes back to a chip's search and shows its list. The chip keeps its place: it is already in the list.
        void RunRecent(ResolvedFinderSearch search)
        {
            var kindIndex = finderKinds.ToList().IndexOf(search.Kind) + 1;
            if (kindIndex < 1)
            {
                return;
            }

            finderShowAll = false;
            resettingFinder = true;
            kindBox.SelectedIndex = kindIndex;
            valueBox.IsVisible = true;
            finderOptions = ReferenceFinder.Options(generation, search.Kind);
            valueBox.ItemsSource = finderOptions.Select(o => o.Name).ToList();
            valueBox.SelectedIndex = finderOptions.ToList().FindIndex(o => o.Id == search.Value);
            secondTypeBox.SelectedIndex = search.SecondType > 0 ? secondTypeOptions.ToList().FindIndex(o => o.Id == search.SecondType) + 1 : 0;
            sortBox.SelectedIndex = Math.Max(0, sortOptions.ToList().FindIndex(o => o.Sort == search.Sort));
            // A chip remembers kind, choice and sort only, so it runs without an At least / At most filter (V161-RL).
            thresholdStatBox.SelectedIndex = 0;
            thresholdValueBox.IsVisible = thresholdMaxBox.IsVisible = thresholdMaxText.IsVisible = false;
            thresholdMaxBox.Value = null;
            resettingFinder = false;
            ShowFinderHits();
        }

        // Remembers the search on screen (newest first, five at most); a search already first costs no write.
        void RememberSearch()
        {
            if (!showRecent || CurrentSearch() is not { } search)
            {
                return;
            }

            var next = RecentFinderSearches.Add(recent, search);
            if (next.SequenceEqual(recent))
            {
                return;
            }

            recent = [.. next];
            SaveRecentSearches();
            RefreshRecentChips();
        }

        // V162-2: pins or unpins a remembered search and keeps the list on disk.
        void TogglePinnedSearch(RecentFinderSearch search)
        {
            recent = [.. RecentFinderSearches.TogglePin(recent, search)];
            SaveRecentSearches();
            RefreshRecentChips();
            // V162-RL: the chips were rebuilt, so put keyboard focus back on the star the player just pressed (it may have moved to the front).
            var at = recentChipButtons.FindIndex(x => RecentFinderSearches.Same(x.Search, search));
            if (at >= 0 && recentChips.Children[at] is Grid pair && pair.Children.OfType<Button>().LastOrDefault() is { IsEnabled: true } star)
            {
                star.Focus(NavigationMethod.Tab);
            }
        }

        void SaveRecentSearches()
        {
            try
            {
                settings.SaveFinderRecent(romPath, recent);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
            {
                AppDiagnostics.Log.Error("recent finder searches could not be saved", ex);
            }
        }

        void RefreshFinderKinds(bool spoilersShown)
        {
            var current = kindBox.SelectedIndex > 0 ? finderKinds[kindBox.SelectedIndex - 1] : (FinderKind?)null;
            var kinds = FinderKindsFor(spoilersShown);
            if (kinds.SequenceEqual(finderKinds))
            {
                return;
            }

            finderKinds = kinds;
            resettingFinder = true;
            kindBox.ItemsSource = (string[])["Name", .. kinds.Select(FinderKindLabel)];
            var index = current is { } c ? kinds.ToList().IndexOf(c) : -1;
            kindBox.SelectedIndex = index >= 0 ? index + 1 : 0;
            resettingFinder = false;
            if (current is not null && index < 0)
            {
                // The picked kind is gone (Move with Spoilers off): fall back to Type, which refreshes the value box and the list.
                kindBox.SelectedIndex = 1;
            }

            RefreshRecentChips(); // Move and Evolution chips come and go with Spoilers
        }

        kindBox.SelectionChanged += (_, _) =>
        {
            if (resettingFinder)
            {
                return;
            }

            finderShowAll = false;
            resettingFinder = true;
            secondTypeBox.SelectedIndex = 0; // a new kind starts without the second type
            resettingFinder = false;
            valueBox.IsVisible = kindBox.SelectedIndex > 0;
            finderOptions = kindBox.SelectedIndex > 0 ? ReferenceFinder.Options(generation, finderKinds[kindBox.SelectedIndex - 1]) : [];
            valueBox.ItemsSource = finderOptions.Select(o => o.Name).ToList();
            if (kindBox.SelectedIndex > 0)
            {
                changingKind = true; // the first value picked for the new kind is not a search the player chose yet
                valueBox.SelectedIndex = 0;
                changingKind = false;
            }

            ShowFinderHits();
        };
        valueBox.SelectionChanged += (_, _) =>
        {
            if (!resettingFinder)
            {
                finderShowAll = false;
                ShowFinderHits();
                if (!changingKind)
                {
                    RememberSearch();
                }
            }
        };
        secondTypeBox.SelectionChanged += (_, _) =>
        {
            if (!resettingFinder)
            {
                finderShowAll = false;
                ShowFinderHits();
                RememberSearch();
            }
        };
        sortBox.SelectionChanged += (_, _) =>
        {
            if (!resettingFinder)
            {
                finderShowAll = false;
                ShowFinderHits();
                RememberSearch();
            }
        };
        copyButton.Click += (_, _) => RememberSearch();
        RefreshRecentChips();
        thresholdStatBox.SelectionChanged += (_, _) =>
        {
            if (resettingFinder)
            {
                return;
            }

            thresholdValueBox.IsVisible = thresholdMaxBox.IsVisible = thresholdMaxText.IsVisible = thresholdStatBox.SelectedIndex > 0;
            if (thresholdStatBox.SelectedIndex > 0)
            {
                // A sensible starting point: a total sits near 500, a single stat near 100; no upper limit until one is typed.
                // Set both quietly: the single ShowFinderHits below is the only refresh (V157-RL).
                resettingFinder = true;
                thresholdValueBox.Value = thresholdStats[thresholdStatBox.SelectedIndex - 1].Sort == FinderSort.Total ? 500 : 100;
                thresholdMaxBox.Value = null;
                resettingFinder = false;
            }

            finderShowAll = false;
            ShowFinderHits();
        };
        thresholdValueBox.ValueChanged += (_, _) =>
        {
            if (!resettingFinder && thresholdStatBox.SelectedIndex > 0)
            {
                finderShowAll = false;
                ShowFinderHits();
            }
        };
        thresholdMaxBox.ValueChanged += (_, _) =>
        {
            if (resettingFinder || thresholdStatBox.SelectedIndex <= 0)
            {
                return;
            }

            // "Speed at most 50" with the starting minimum (100, or 500 for a total) still in the box would show nothing: drop the untouched start to 0.
            var start = thresholdStats[thresholdStatBox.SelectedIndex - 1].Sort == FinderSort.Total ? 500m : 100m;
            if (thresholdMaxBox.Value is { } most && most < start && thresholdValueBox.Value == start)
            {
                resettingFinder = true;
                thresholdValueBox.Value = 0;
                resettingFinder = false;
            }

            finderShowAll = false;
            ShowFinderHits();
        };

        void ShowResult()
        {
            result.Children.Clear();
            if (typed.Length == 0)
            {
                return;
            }

            var card = picked > 0 ? PokemonReference.Card(generation, picked, spoilers.IsChecked == true) : null;
            if (card is null)
            {
                var none = Ui.Hint($"No Pokémon called '{typed}' in this game.");
                none.Name = "ReferenceNone";
                none.TextWrapping = TextWrapping.Wrap;
                result.Children.Add(none);
                return;
            }

            var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            title.Children.Add(Ui.H3(card.Name));
            foreach (var type in card.Types)
            {
                title.Children.Add(TypeLook.Chip(type));
            }

            title.Children.Add(Ui.Text($"Gen {card.Generation}   Total {card.StatTotal}", "small", "muted"));
            foreach (var part in title.Children) part.VerticalAlignment = VerticalAlignment.Center;
            result.Children.Add(title);

            // Six stat cells (five in Gen 1): small label over a strong value, then the total.
            var stats = new Avalonia.Controls.Primitives.UniformGrid { Name = "ReferenceStats", Columns = 3, ColumnSpacing = 8, RowSpacing = 8 };
            foreach (var stat in card.Stats)
            {
                stats.Children.Add(ReferenceSections.StatCell(stat.Label, stat.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }

            result.Children.Add(stats);
            if (showAbilities && AbilityFacts.Card(generation, picked) is { } abilities)
            {
                result.Children.Add(ReferenceSections.AbilityFactsSection(abilities));
            }

            if (showLevelStats && LevelStats.Card(generation, picked) is { } levelStats)
            {
                result.Children.Add(ReferenceSections.LevelStatsSection(levelStats));
            }

            if (showTraining && TrainingFacts.Card(generation, picked) is { } training)
            {
                result.Children.Add(ReferenceSections.TrainingFactsSection(training));
            }

            if (showBreeding && BreedingFacts.Card(generation, picked) is { } breeding)
            {
                result.Children.Add(ReferenceSections.BreedingFactsSection(breeding));
            }

            if (showWildItems && WildHeldItems.Card(generation, picked) is { } wildItems)
            {
                result.Children.Add(ReferenceSections.WildHeldItemsSection(wildItems));
            }

            if (showNatures && NatureChart.Card(generation, picked) is { } natures)
            {
                result.Children.Add(ReferenceSections.NatureSection(natures, natureChartOpen, open => natureChartOpen = open));
            }

            if (showMatchups && TypeMatchups.Card(generation, picked) is { } matchups)
            {
                result.Children.Add(ReferenceSections.MatchupsSection(matchups));
            }

            if (showCatchOdds && CatchOdds.Card(generation, picked) is { } odds)
            {
                result.Children.Add(ReferenceSections.CatchOddsSection(odds));
            }

            if (card.Evolutions is { } evolutions)
            {
                result.Children.Add(ReferenceSections.EvolutionSection(evolutions));
            }

            if (card.Moves is { } moves)
            {
                if (moves.Count == 0)
                {
                    var none = Ui.Text("Learns no moves by level.");
                    none.Name = "ReferenceMoves";
                    result.Children.Add(none);
                }
                else
                {
                    // V143-6: three columns like the stats and TMs (two put the second column's edge at x~555 against ~400).
                    var list = new StackPanel { Name = "ReferenceMoves", Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
                    list.Children.Add(Ui.Strong("Learns"));
                    list.Children.Add(ReferenceSections.MoveGrid(null, moves.Select(m => ($"Lv {m.Level}", m.Name)), showMoveFacts ? [.. moves.Select(m => m.Facts)] : null, showMoveAccuracy));
                    result.Children.Add(list);
                }

                if (showTeachable && TeachableMoves.For(generation, picked) is { } teach)
                {
                    result.Children.Add(ReferenceSections.TeachableSection(teach, showMoveFacts, showMoveAccuracy));
                }
            }

            var note = Ui.Hint("No encounter places are shown: those are spoilers of their own.");
            note.TextWrapping = TextWrapping.Wrap;
            result.Children.Add(note);
        }

        void Pick(int species)
        {
            picked = species;
            ShowResult();
        }

        void Search()
        {
            typed = (search.Text ?? "").Trim();
            if (kindBox.SelectedIndex != 0)
            {
                // Typing a name leaves the "Find by" list: back to Name, list hidden.
                resettingFinder = true;
                kindBox.SelectedIndex = 0;
                valueBox.IsVisible = false;
                sortBox.IsVisible = false;
                secondTypeBox.IsVisible = false;
                thresholdRow.IsVisible = false;
                finderSummary.IsVisible = false;
                resettingFinder = false;
            }

            matches.Children.Clear();
            var found = PokemonReference.Search(generation, typed, 8);
            foreach (var (species, name) in found)
            {
                var button = SpeciesButton(ReferenceSprites(), name, species);
                button.Click += (_, _) => Pick(species);
                matches.Children.Add(button);
            }

            // An exact name wins over the first prefix match ("Mew" is not "Mewtwo"); no match at all says so.
            var exact = PokemonReference.Lookup(generation, typed, false);
            picked = exact?.Species ?? (found.Count > 0 ? found[0].Species : 0);
            ShowResult();
        }

        search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty && !settingSearchText)
            {
                Search();
            }
        };
        search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && matches.Children.FirstOrDefault() is Button first)
            {
                first.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                e.Handled = true;
            }
        };
        spoilers.IsCheckedChanged += (_, _) =>
        {
            RefreshFinderKinds(spoilers.IsChecked == true);
            try
            {
                settings.SaveReferenceSpoilers(romPath, spoilers.IsChecked == true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
            {
                AppDiagnostics.Log.Error("reference setting could not be saved", ex);
                host.ShowStatus("Could not save the setting. See Settings > About > Copy diagnostics.");
            }

            ShowResult();
        };

        // First use loads the PKHeX tables; do that off the UI thread now so typing never stalls.
        _ = Task.Run(() =>
        {
            try
            {
                PokemonReference.Warm();
            }
            catch (Exception ex)
            {
                AppDiagnostics.Log.Error("reference tables could not be pre-loaded", ex);
            }
        });

        var subtitle = Ui.Hint(PokemonReference.Caption(entry.IsHack));
        var reference = Ui.Section("Pokémon reference", "ReferencePanel", subtitle, search, finderRow, secondTypeRow, thresholdRow, recentRow, finderSummaryRow, matches, spoilersRow, result);
        // V173-3: the card is a long fact table; in one of two columns it left the other column empty for most of its height.
        reference.Classes.Add("widesection");
        return reference;
    }
}
