using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>V200-13 step 1.6: the Settings page (moved out of MainWindow unchanged): the control wiring InitPages had, the load, the
/// sidebar sections and search, the Display combos, the Extras list and the About and Controls handlers. The XAML stays in
/// MainWindow.axaml, so the controller reads the window's named controls; the window keeps one-line forwarders for its tests and
/// its XAML click handlers.</summary>
internal sealed class SettingsPageController
{
    private readonly MainWindow _w;

    internal SettingsPageController(MainWindow window) => _w = window;

    private ShortcutsCard? _shortcuts;
    private bool _shortcutsShownForTests;

    /// <summary>V200-23a: the Player shortcuts card (Controls).</summary>
    internal ShortcutsCard Shortcuts => _shortcuts ??= new ShortcutsCard(_w);

    /// <summary>V200-23a test-only: shows the shortcuts card on this window although the Player does not read the map yet.</summary>
    internal bool ShortcutsShownForTests
    {
        get => _shortcutsShownForTests;
        set
        {
            _shortcutsShownForTests = value;
            ApplySettingsSearch();
        }
    }

    private HandheldLookCard? _look;
    private bool _lookShownForTests;

    /// <summary>V200-25a: the Handheld look card (Display).</summary>
    internal HandheldLookCard Look => _look ??= new HandheldLookCard(_w);

    /// <summary>V200-25a test-only: shows the handheld look card on this window although the Player does not read the look yet
    /// (no effect since 25b, when the card is shown for everyone).</summary>
    internal bool LookShownForTests
    {
        get => _lookShownForTests;
        set
        {
            _lookShownForTests = value;
            ApplySettingsSearch();
        }
    }

    /// <summary>Wires the Settings controls, in the order InitPages always had (the window's own setting rows among them). Called once.</summary>
    internal void Wire()
    {
        _w.SettingsSearchBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                ApplySettingsSearch();
            }
        };
        _w.ThemeSystemRadio.IsCheckedChanged += (_, _) => OnThemeRadio(_w.ThemeSystemRadio, ThemeChoice.System);
        _w.ThemeLightRadio.IsCheckedChanged += (_, _) => OnThemeRadio(_w.ThemeLightRadio, ThemeChoice.Light);
        _w.ThemeDarkRadio.IsCheckedChanged += (_, _) => OnThemeRadio(_w.ThemeDarkRadio, ThemeChoice.Dark);
        _w.ThemeHighContrastRadio.IsCheckedChanged += (_, _) => OnThemeRadio(_w.ThemeHighContrastRadio, ThemeChoice.HighContrast);
        _w.ApplyThemeFromPrefs();
        _w.TextNormalRadio.IsCheckedChanged += (_, _) => OnTextSizeRadio(_w.TextNormalRadio, TextSizeChoice.Normal);
        _w.TextLargeRadio.IsCheckedChanged += (_, _) => OnTextSizeRadio(_w.TextLargeRadio, TextSizeChoice.Large);
        _w.TextLargerRadio.IsCheckedChanged += (_, _) => OnTextSizeRadio(_w.TextLargerRadio, TextSizeChoice.Larger);
        _w.ApplyTextSize(_w.ReadPrefs().TextSize);
        _w.ReduceMotionCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            var on = _w.ReduceMotionCheck.IsChecked == true;
            _w.SaveSetting(() => _w.Prefs.Update(p => p with { ReduceMotion = on }));
            MainWindow.ApplyReduceMotion(on);
            _w.ApplyBackdrop();
        };
        MainWindow.ApplyReduceMotion(_w.ReadPrefs().ReduceMotion);
        _w.MicaBackdropCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            _w.SaveSetting(() => _w.Prefs.Update(p => p with { MicaBackdrop = _w.MicaBackdropCheck.IsChecked == true }));
            _w.ApplyBackdrop();
        };
        _w.ApplyBackdrop();
        _w.ColourSafeMarksCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            var on = _w.ColourSafeMarksCheck.IsChecked == true;
            _w.SaveSetting(() => _w.Prefs.Update(p => p with { ColourSafeMarks = on }));
            TypeLook.Marks = on;
        };
        TypeLook.Marks = _w.ReadPrefs().ColourSafeMarks;
        _w.IntroCardsCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            _w.SaveSetting(() => _w.Prefs.Update(p => p with { IntroCards = _w.IntroCardsCheck.IsChecked == true }));
        };
        _w.UiSoundsCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            var on = _w.UiSoundsCheck.IsChecked == true;
            _w.SaveSetting(() => _w.Prefs.Update(p => p with { UiSounds = on, UiSoundsChosen = true }));
            _w.SetUiFeedback(on, _w._uiRumbleOn);
        };
        _w.UiRumbleCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            var on = _w.UiRumbleCheck.IsChecked == true;
            _w.SaveSetting(() => _w.Prefs.Update(p => p with { UiRumble = on }));
            _w.SetUiFeedback(_w._uiSoundsOn, on);
        };
        _w.SetUiFeedback(_w.ReadPrefs().UiSounds && _w.Offered("ui-sounds"), _w.ReadPrefs().UiRumble);
        _w.GameRumbleCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            // V200-23b: player-settings.json, read by the Player at the next game start.
            var on = _w.GameRumbleCheck.IsChecked == true;
            try
            {
                new PlayerSettingsStore(_w._libraryRoot).SaveGameRumble(on);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppDiagnostics.Log.Error("player-settings.json could not be saved", ex);
                _w.ShowStatus($"Could not save that setting ({ex.Message}). Check that the library folder is not read-only or full.");
            }
        };
        _w.OnScreenKeyboardCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            _w.SaveSetting(() => _w.Prefs.Update(p => p with { OnScreenKeyboard = _w.OnScreenKeyboardCheck.IsChecked == true }));
        };
        LivingCover.SetOn(_w._libraryRoot, _w.ReadPrefs().LivingCovers);
        _w.LivingCoversCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._settingsLoading)
            {
                return;
            }

            var on = _w.LivingCoversCheck.IsChecked == true;
            _w.SaveSetting(() => _w.Prefs.Update(p => p with { LivingCovers = on }));
            LivingCover.SetOn(_w._libraryRoot, on);
            _w._coverGrid?.Refresh();
        };
        _w.InitThemePacks();
        _w.InitScreensaver();
        _w.InitAutoBackup();
        _w.InitLibraryFolder();
        _w.InitPlayLimit();
        _w.PkhexPathBox.LostFocus += (_, _) => SavePkhexPath();
        _w.StyleClassicCard.IsCheckedChanged += (_, _) => OnStyleCard(_w.StyleClassicCard, comfort: false);
        _w.StyleComfortCard.IsCheckedChanged += (_, _) => OnStyleCard(_w.StyleComfortCard, comfort: true);
        foreach (var section in SettingsSectionButtons)
        {
            section.Click += (_, _) => OpenSettingsSection((string)section.Tag!);
        }

        _w.SettingsSidebar.RenderTransform = _settingsSidebarShift;
        _w.PageScroll.ScrollChanged += (_, _) => KeepSettingsSidebarInView();

        _w.HelperToolsCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { HelperTools = _w.HelperToolsCheck.IsChecked == true }));
            }
        };
        _w.MemoryWatchCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { MemoryWatch = _w.MemoryWatchCheck.IsChecked == true }));
            }
        };
        _w.BerryTimersCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { BerryTimers = _w.BerryTimersCheck.IsChecked == true }));
            }
        };
        _w.NextGoalCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { NextGoal = _w.NextGoalCheck.IsChecked == true }));
            }
        };
        _w.BattleRecapCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { BattleRecap = _w.BattleRecapCheck.IsChecked == true }));
            }
        };
        _w.SessionSummaryCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { SessionSummary = _w.SessionSummaryCheck.IsChecked == true }));
            }
        };
        _w.WelcomeBackCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { WelcomeBackRecap = _w.WelcomeBackCheck.IsChecked == true }));
            }
        };
        _w.WeekdayEventsCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { WeekdayEvents = _w.WeekdayEventsCheck.IsChecked == true }));
            }
        };
        _w.TodayCardCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { TodayCard = _w.TodayCardCheck.IsChecked == true }));
            }
        };
        _w.BossPreviewCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { BossPreview = _w.BossPreviewCheck.IsChecked == true }));
            }
        };
        _w.MissingItemsCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { MissingItemsCard = _w.MissingItemsCheck.IsChecked == true }));
            }
        };
        _w.LegendaryChecklistCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_w._settingsLoading)
            {
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { LegendaryChecklist = _w.LegendaryChecklistCheck.IsChecked == true }));
            }
        };
        _w.InitTopBar();
        _w.WireTvMode();
        WireFilterCombo(_w.FilterGbCombo, GameSystem.GameBoy);
        WireFilterCombo(_w.FilterGbcCombo, GameSystem.GameBoyColor);
        WireFilterCombo(_w.FilterGbaCombo, GameSystem.GameBoyAdvance);
        WirePaletteCombo(_w.PaletteGbCombo, GameSystem.GameBoy);
        WirePaletteCombo(_w.PaletteGbcCombo, GameSystem.GameBoyColor);
        WireBorderCombo(_w.BorderGbCombo, GameSystem.GameBoy);
        WireBorderCombo(_w.BorderGbcCombo, GameSystem.GameBoyColor);
        WireBorderCombo(_w.BorderGbaCombo, GameSystem.GameBoyAdvance);
        WireBorderCombo(_w.BorderDsCombo, GameSystem.NintendoDS);
        WireBorderCombo(_w.Border3dsCombo, GameSystem.Nintendo3DS);
        WireSmoothingCombo(_w.SmoothDsCombo, GameSystem.NintendoDS);
        WireSmoothingCombo(_w.Smooth3dsCombo, GameSystem.Nintendo3DS);
        _w.Quality3dsCombo.ItemsSource = Quality3dsOrder.Select(DisplayFilter.Label).ToList();
        _w.Quality3dsCombo.SelectionChanged += (_, _) =>
        {
            if (!_w._settingsLoading && _w.Quality3dsCombo.SelectedIndex >= 0)
            {
                var quality = Quality3dsOrder[_w.Quality3dsCombo.SelectedIndex];
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { Display = p.Display.WithQuality3ds(quality) }));
            }
        };
        _w.ExtrasAllOnButton.Click += (_, _) =>
        {
            _w.SaveSetting(() => _w.Prefs.Apply(s => s.TurnAllExtrasOn()));
            AfterExtrasChange();
            _w.ShowStatus("Every extra is on. Hide any of them here whenever you like.");
        };
        _w.ExtrasHideAllButton.Click += (_, _) =>
        {
            _w.SaveSetting(() => _w.Prefs.Apply(s => s.HideAllExtras()));
            AfterExtrasChange();
            _w.ShowStatus("Every extra is hidden. Everything else stays as it is.");
        };
        _w.ResetClassicButton.Click += (_, _) =>
        {
            _w.SaveSetting(() => _w.Prefs.Apply(s => s.ResetToClassic()));
            LoadSettingsPage();
            _w.ShowStatus("Every helper and comfort switch is off again. Your theme, text size and screen filter choices are kept.");
        };
    }

    private string _settingsSection = "play";

    private IEnumerable<ToggleButton> SettingsSectionButtons =>
        [_w.SettingsSectionPlay, _w.SettingsSectionControls, _w.SettingsSectionDisplay, _w.SettingsSectionLibrary, _w.SettingsSectionAdvanced, _w.SettingsSectionAbout];

    private void OpenSettingsSection(string id)
    {
        _settingsSection = id;
        _w.InitLibraryFolder(); // V200-15: the Library folder row shows the current folder
        _w.SettingsSearchBox.Text = ""; // a section click leaves the search results
        ApplySettingsSearch();
        _w.ScrollPageToTop(); // V159-4: the section title shows, not the middle of the last section
    }

    /// <summary>Shows a section unless it is already the open one (which keeps its scroll place).</summary>
    internal void ShowSection(string id)
    {
        if (_settingsSection != id || _w.SettingsSearchBox.Text is { Length: > 0 })
        {
            OpenSettingsSection(id);
        }
    }

    /// <summary>Test-only: click a sidebar section by its id (play, controls, display, library, advanced, about).</summary>
    internal void OpenSettingsSectionForTest(string id) => OpenSettingsSection(id);

    private readonly TranslateTransform _settingsSidebarShift = new();

    /// <summary>V167-3 D1: the Settings section menu stays in view while the page scrolls (as Steam, the Xbox app and Windows Settings do).
    /// The sidebar lives inside the one page scroller, so it moves down by the scroll offset, never past the bottom of its own column.</summary>
    internal void KeepSettingsSidebarInView()
    {
        var shift = 0d;
        if (_w.SettingsSidebar.IsVisible && _w.SettingsSidebar.Parent is Control column && Avalonia.VisualExtensions.TranslatePoint(column, default, _w.PageHost) is { } columnTop)
        {
            var room = column.Bounds.Height - _w.SettingsSidebar.Margin.Top - _w.SettingsSidebar.Margin.Bottom - _w.SettingsSidebar.Bounds.Height;
            shift = Math.Clamp(_w.PageScroll.Offset.Y - columnTop.Y, 0, Math.Max(0, room));
        }

        _settingsSidebarShift.Y = shift;
    }

    /// <summary>Test-only: how far the Settings sidebar is moved down to stay in view.</summary>
    internal double SettingsSidebarShift => _settingsSidebarShift.Y;

    /// <summary>The two style cards act like radio buttons: clicking the lit one keeps it lit, and Comfort stays Helper when Helper was stored.</summary>
    private void OnStyleCard(ToggleButton card, bool comfort)
    {
        if (_w._settingsLoading)
        {
            return;
        }

        if (card.IsChecked != true)
        {
            _w._settingsLoading = true;
            card.IsChecked = true;
            _w._settingsLoading = false;
            return;
        }

        var current = _w.ReadPrefs().Style;
        var style = !comfort ? PlayStyle.Classic : current is PlayStyle.Comfortable or PlayStyle.Helper ? current.Value : PlayStyle.Comfortable;
        if (style != current)
        {
            _w.SaveSetting(() => _w.Prefs.Apply(s => s.Choose(style, s.Read().LastSeenVersion)));
        }

        _w._settingsLoading = true;
        (comfort ? _w.StyleClassicCard : _w.StyleComfortCard).IsChecked = false;
        _w.HelperToolsCheck.IsChecked = _w.ReadPrefs().HelperTools;
        _w._settingsLoading = false;
        ApplyStyleDependents(style);
    }

    /// <summary>V200-6: no switch depends on a play style any more, so every one is enabled and no "Choose Comfort" note shows.</summary>
    private void ApplyStyleDependents(PlayStyle? style)
    {
        _ = style;
        foreach (var check in new[] { _w.HelperToolsCheck, _w.MemoryWatchCheck, _w.BerryTimersCheck, _w.NextGoalCheck, _w.BattleRecapCheck, _w.SessionSummaryCheck, _w.WelcomeBackCheck, _w.WeekdayEventsCheck, _w.TodayCardCheck, _w.BossPreviewCheck, _w.MissingItemsCheck, _w.LegendaryChecklistCheck })
        {
            check.IsEnabled = true;
        }

        foreach (var note in new[] { _w.HelperGroupNote, _w.MemoryWatchNote, _w.BerryTimersNote, _w.NextGoalNote, _w.BattleRecapNote, _w.SessionSummaryNote, _w.WelcomeBackNote, _w.WeekdayEventsNote, _w.TodayCardNote, _w.BossPreviewNote, _w.MissingItemsNote, _w.LegendaryChecklistNote })
        {
            note.IsVisible = false;
        }

        _w.DisplayPaletteRow.IsEnabled = true;
        _w.DisplayBorderRow.IsEnabled = true;
    }

    /// <summary>V200-23b: the "Rumble in games" setting from player-settings.json; on (D4) when the file cannot be read.</summary>
    private bool ReadGameRumble()
    {
        try
        {
            return new PlayerSettingsStore(_w._libraryRoot).ReadGameRumble();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("player-settings.json could not be read", ex);
            return true;
        }
    }

    /// <summary>V200-6: Settings rows that are not shown any more: the play style, helper and reset rows (now the Extras list), the
    /// always-on cards' own switches, the switch Extras (in the list) and a row Extra's card while that Extra is off.</summary>
    internal bool SettingRowOffered(string id) => id switch
    {
        "play-style" or "helper-tools" or "reset-classic" => false,
        "berry-timers" or "next-goal" or "battle-recap" or "welcome-back" or "weekday-events" or "today-card" or "boss-preview" or "missing-items" or "legendary-checklist" => false,
        "memory-watch" or "session-summary" => false,
        "ui-sounds" or "screensaver" or "theme-packs" or "stream-overlay" or "couch-mode" => _w.Offered(id),
        "player-shortcuts" => HotkeyMap.PlayerReadsMap || _shortcutsShownForTests, // V200-23a: shown since 23b
        "handheld-look" => HandheldLook.PlayerReadsLook || _lookShownForTests, // V200-25a: shown since 25b
        _ => true,
    };

    /// <summary>V200-6: Settings > Play > Extras: one switch per Extra, in four groups.</summary>
    private void LoadExtrasList(AppPrefs prefs)
    {
        _w.ExtrasList.Children.Clear();
        foreach (var group in Extras.Groups)
        {
            var block = new StackPanel { Spacing = 8 };
            block.Children.Add(new TextBlock { Text = group, Classes = { "kicker" } });
            var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = 2 };
            foreach (var extra in Extras.All.Where(e => e.Group == group))
            {
                var toggle = new ToggleSwitch { Name = "Extra_" + extra.Id, Content = extra.Label, IsChecked = Extras.IsOn(prefs, extra.Id), [Avalonia.Automation.AutomationProperties.NameProperty] = extra.Label };
                var id = extra.Id;
                toggle.IsCheckedChanged += (_, _) =>
                {
                    if (!_w._settingsLoading)
                    {
                        var on = toggle.IsChecked == true;
                        _w.SaveSetting(() => _w.Prefs.Apply(s => s.SetExtra(id, on)));
                        AfterExtrasChange(rebuildList: false);
                    }
                };
                var cell = new StackPanel { Spacing = 0, Margin = new Avalonia.Thickness(0, 0, 16, 8) };
                cell.Children.Add(toggle);
                cell.Children.Add(new TextBlock { Text = extra.Hint, Classes = { "hint" }, TextWrapping = TextWrapping.Wrap });
                grid.Children.Add(cell);
            }

            block.Children.Add(grid);
            _w.ExtrasList.Children.Add(block);
        }
    }

    /// <summary>Test-only: the Extras switches in Settings, by id.</summary>
    internal IReadOnlyDictionary<string, ToggleSwitch> ExtrasSwitches =>
        _w.ExtrasList.GetLogicalDescendants().OfType<ToggleSwitch>().Where(t => t.Name?.StartsWith("Extra_", StringComparison.Ordinal) == true).ToDictionary(t => t.Name![6..]);

    /// <summary>V200-6: after an Extras change, the rows, hub buttons and feedback that follow an Extra catch up.</summary>
    private void AfterExtrasChange(bool rebuildList = true)
    {
        var prefs = _w.ReadPrefs();
        if (rebuildList)
        {
            _w._settingsLoading = true;
            LoadExtrasList(prefs);
            _w._settingsLoading = false;
        }

        _w.SetUiFeedback(prefs.UiSounds && Extras.IsOn(prefs, "ui-sounds"), prefs.UiRumble);
        _w.SetScreensaverMinutes(Extras.IsOn(prefs, "screensaver") ? prefs.ScreensaverMinutes : 0);
        ApplySettingsSearch();
    }

    // V19-5: the five Display combos. Items are listed in enum order, so the selected index is the enum value.
    private void WireFilterCombo(ComboBox combo, GameSystem system)
    {
        combo.ItemsSource = Enum.GetValues<HandheldFilter>().Select(DisplayFilter.Label).ToList();
        combo.SelectionChanged += (_, _) =>
        {
            if (!_w._settingsLoading && combo.SelectedIndex >= 0)
            {
                var filter = (HandheldFilter)combo.SelectedIndex;
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { Display = p.Display.WithFilter(system, filter) }));
            }
        };
    }

    // V1201-3: item 0 is "as the game draws it", then the six palettes in catalogue order.
    private void WirePaletteCombo(ComboBox combo, GameSystem system)
    {
        combo.ItemsSource = PaletteChoices();
        combo.SelectionChanged += (_, _) =>
        {
            if (!_w._settingsLoading && combo.SelectedIndex >= 0)
            {
                var name = combo.SelectedIndex == 0 ? null : GbPalettes.All[combo.SelectedIndex - 1].Name;
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { Display = p.Display.WithPalette(system, name) }));
            }
        };
    }

    internal static List<string> PaletteChoices() => new[] { GbPalettes.Label(null) }.Concat(GbPalettes.All.Select(p => p.Name)).ToList();

    internal static int PaletteIndex(string? name) => GbPalettes.Find(name) is { } p ? Array.IndexOf(GbPalettes.All.ToArray(), p) + 1 : 0;

    // V1201-4: item 0 is "None", then the four borders in catalogue order.
    private void WireBorderCombo(ComboBox combo, GameSystem system)
    {
        combo.ItemsSource = BorderChoices();
        combo.SelectionChanged += (_, _) =>
        {
            if (!_w._settingsLoading && combo.SelectedIndex >= 0)
            {
                var name = combo.SelectedIndex == 0 ? null : ScreenBorders.All[combo.SelectedIndex - 1].Name;
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { Display = p.Display.WithBorder(system, name) }));
            }
        };
    }

    internal static List<string> BorderChoices() => new[] { ScreenBorders.None }.Concat(ScreenBorders.All.Select(b => b.Name)).ToList();

    internal static int BorderIndex(string? name) => ScreenBorders.Find(name) is { } b ? Array.IndexOf(ScreenBorders.All.ToArray(), b) + 1 : 0;

    /// <summary>Task V183-5: the 3DS quality combo's order, slowest PC first (the enum keeps Balanced first as its default).</summary>
    private static readonly ThreeDsQuality[] Quality3dsOrder = [ThreeDsQuality.Performance, ThreeDsQuality.Balanced, ThreeDsQuality.Quality];

    private void WireSmoothingCombo(ComboBox combo, GameSystem system)
    {
        combo.ItemsSource = Enum.GetValues<ScreenSmoothing>().Select(DisplayFilter.Label).ToList();
        combo.SelectionChanged += (_, _) =>
        {
            if (!_w._settingsLoading && combo.SelectedIndex >= 0)
            {
                var smoothing = (ScreenSmoothing)combo.SelectedIndex;
                _w.SaveSetting(() => _w.Prefs.Update(p => p with { Display = p.Display.WithSmoothing(system, smoothing) }));
            }
        };
    }

    private void OnThemeRadio(RadioButton radio, ThemeChoice choice)
    {
        if (_w._settingsLoading || radio.IsChecked != true)
        {
            return;
        }

        _w.SaveSetting(() => _w.Prefs.Update(p => p with { Theme = choice }));
        MainWindow.ApplyTheme(choice);
    }

    /// <summary>Stores the PKHeX.exe path when the box loses focus (task V17-4e3); the Collection reads it when it opens.</summary>
    private void SavePkhexPath()
    {
        if (_w._settingsLoading)
        {
            return;
        }

        var text = _w.PkhexPathBox.Text ?? "";
        _w.SaveSetting(() => _w.Prefs.Apply(s => s.SetPkhexPath(text)));
    }

    /// <summary>Test-only: types a PKHeX.exe path into Settings and leaves the box.</summary>
    internal void SetPkhexPathForTest(string path)
    {
        _w.PkhexPathBox.Text = path;
        SavePkhexPath();
    }

    private void OnTextSizeRadio(RadioButton radio, TextSizeChoice choice)
    {
        if (_w._settingsLoading || radio.IsChecked != true)
        {
            return;
        }

        _w.SaveSetting(() => _w.Prefs.Update(p => p with { TextSize = choice }));
        _w.ApplyTextSize(choice);
    }

    /// <summary>V134-3b: one live status line under the Controller setup and Save sync rows, so those pages say what is set up right now.</summary>
    private void LoadSparseRowStatus()
    {
        var pads = _w._gamepad?.PadNames ?? [];
        _w.ControllerStatusText.Text = pads.Count == 0 ? "No controller is plugged in right now." : "Connected: " + string.Join(", ", pads) + ".";
        var sync = new SaveSyncStore(_w._libraryRoot).Read();
        _w.SaveSyncStatusText.Text = sync.Folder is null ? "Off. Nothing leaves this PC." : "On. Sync folder: " + sync.Folder;
    }

    internal void LoadSettingsPage()
    {
        _w._settingsLoading = true;
        var prefs = _w.ReadPrefs();
        _w.ThemeSystemRadio.IsChecked = prefs.Theme == ThemeChoice.System;
        _w.ThemeLightRadio.IsChecked = prefs.Theme == ThemeChoice.Light;
        _w.ThemeDarkRadio.IsChecked = prefs.Theme == ThemeChoice.Dark;
        _w.ThemeHighContrastRadio.IsChecked = prefs.Theme == ThemeChoice.HighContrast;
        _w.TextNormalRadio.IsChecked = prefs.TextSize == TextSizeChoice.Normal;
        _w.TextLargeRadio.IsChecked = prefs.TextSize == TextSizeChoice.Large;
        _w.TextLargerRadio.IsChecked = prefs.TextSize == TextSizeChoice.Larger;
        _w.StyleClassicCard.IsChecked = prefs.Style == PlayStyle.Classic;
        _w.StyleComfortCard.IsChecked = prefs.Style is PlayStyle.Comfortable or PlayStyle.Helper;
        _w.HelperToolsCheck.IsChecked = prefs.HelperTools;
        _w.MemoryWatchCheck.IsChecked = prefs.MemoryWatch;
        _w.BerryTimersCheck.IsChecked = prefs.BerryTimers;
        _w.NextGoalCheck.IsChecked = prefs.NextGoal;
        _w.BattleRecapCheck.IsChecked = prefs.BattleRecap;
        _w.SessionSummaryCheck.IsChecked = prefs.SessionSummary;
        _w.WelcomeBackCheck.IsChecked = prefs.WelcomeBackRecap;
        _w.WeekdayEventsCheck.IsChecked = prefs.WeekdayEvents;
        _w.TodayCardCheck.IsChecked = prefs.TodayCard;
        _w.BossPreviewCheck.IsChecked = prefs.BossPreview;
        _w.MissingItemsCheck.IsChecked = prefs.MissingItemsCard;
        _w.LegendaryChecklistCheck.IsChecked = prefs.LegendaryChecklist;
        _w.TvModeCheck.IsChecked = prefs.TvMode;
        _w.ReduceMotionCheck.IsChecked = prefs.ReduceMotion;
        _w.MicaBackdropCheck.IsChecked = prefs.MicaBackdrop;
        _w.ColourSafeMarksCheck.IsChecked = prefs.ColourSafeMarks;
        _w.IntroCardsCheck.IsChecked = prefs.IntroCards;
        _w.UiSoundsCheck.IsChecked = prefs.UiSounds;
        _w.UiRumbleCheck.IsChecked = prefs.UiRumble;
        _w.GameRumbleCheck.IsChecked = ReadGameRumble();
        _w.OnScreenKeyboardCheck.IsChecked = prefs.OnScreenKeyboardOn();
        _w.SetUiFeedback(prefs.UiSounds && Extras.IsOn(prefs, "ui-sounds"), prefs.UiRumble);
        LoadExtrasList(prefs);
        _w.LivingCoversCheck.IsChecked = prefs.LivingCovers;
        LivingCover.SetOn(_w._libraryRoot, prefs.LivingCovers);
        _w.LoadScreensaverSetting(prefs);
        _w.LoadAutoBackupSetting(prefs);
        _w.LoadPlayLimitSetting(prefs);
        LoadSparseRowStatus();
        _w.LoadThemePacks();
        ApplyStyleDependents(prefs.Style);
        _w.PkhexPathBox.Text = prefs.PkhexPath;
        _w.FilterGbCombo.SelectedIndex = (int)prefs.Display.GameBoy;
        _w.FilterGbcCombo.SelectedIndex = (int)prefs.Display.GameBoyColor;
        _w.FilterGbaCombo.SelectedIndex = (int)prefs.Display.GameBoyAdvance;
        _w.PaletteGbCombo.SelectedIndex = PaletteIndex(prefs.Display.PaletteGameBoy);
        _w.PaletteGbcCombo.SelectedIndex = PaletteIndex(prefs.Display.PaletteGameBoyColor);
        _w.BorderGbCombo.SelectedIndex = BorderIndex(prefs.Display.BorderGameBoy);
        _w.BorderGbcCombo.SelectedIndex = BorderIndex(prefs.Display.BorderGameBoyColor);
        _w.BorderGbaCombo.SelectedIndex = BorderIndex(prefs.Display.BorderGameBoyAdvance);
        _w.BorderDsCombo.SelectedIndex = BorderIndex(prefs.Display.BorderNintendoDS);
        _w.Border3dsCombo.SelectedIndex = BorderIndex(prefs.Display.BorderNintendo3DS);
        _w.SmoothDsCombo.SelectedIndex = (int)prefs.Display.NintendoDS;
        _w.Smooth3dsCombo.SelectedIndex = (int)prefs.Display.Nintendo3DS;
        _w.Quality3dsCombo.SelectedIndex = Array.IndexOf(Quality3dsOrder, prefs.Display.Quality3ds);
        _w.VersionText.Text = $"Tallgrass {MainWindow.CurrentVersionForNotes()}. Looks for a newer version and downloads it.";
        _w.StreamOverlayAddressText.Text = StreamOverlayServer.SavedAddress(_w._libraryRoot);
        _w.SettingsSearchBox.Text = "";
        Shortcuts.Load();
        Look.Load(prefs.Display);
        _w._settingsLoading = false;
        ApplySettingsSearch();
    }

    /// <summary>Shows the rows of the open sidebar section, or, while the search box has text, the matches from every section; a heading
    /// goes with its last row.</summary>
    internal void ApplySettingsSearch()
    {
        var searching = !string.IsNullOrWhiteSpace(_w.SettingsSearchBox.Text);
        var section = SettingsIndex.Sections.FirstOrDefault(s => s.Id == _settingsSection) ?? SettingsIndex.Sections[0];
        var found = SettingsIndex.Search(_w.SettingsSearchBox.Text);
        if (!searching)
        {
            found = [.. found.Where(s => section.SettingIds.Contains(s.Id))];
        }

        found = [.. found.Where(s => SettingRowOffered(s.Id))]; // V200-23a: a hidden row never counts as a match (headings, empty text)

        foreach (var button in SettingsSectionButtons)
        {
            button.IsChecked = !searching && (string)button.Tag! == section.Id;
        }

        _w.SettingsSectionTitle.Text = searching ? "Search results" : section.Title;
        var ids = found.Select(s => s.Id).ToHashSet();
        foreach (var row in _w.SettingsPanel.Children.OfType<Border>().Where(p => p.Tag is string))
        {
            var id = (string)row.Tag!;
            row.IsVisible = ids.Contains(id) && SettingRowOffered(id) && (id != "controller-setup-ds" || _w.ControllerSetupDsButton.IsVisible);
        }

        _w.ControllerSetupDsRow.IsVisible = ids.Contains("controller-setup-ds") && _w.ControllerSetupDsButton.IsVisible;
        _w.SettingsAllGamesHeading.IsVisible = found.Any(s => s.Scope == SettingScope.Global);
        _w.SettingsOneGameHeading.IsVisible = found.Any(s => s.Scope == SettingScope.PerGame);
        _w.SettingsEmptyText.IsVisible = found.Count == 0;
    }

    /// <summary>Test-only: the ids of the settings rows showing now.</summary>
    internal IReadOnlyList<string> VisibleSettingIds => _w.SettingsPanel.IsVisible
        ? [.. _w.SettingsPanel.Children.OfType<Border>().Where(p => p.Tag is string && p.IsVisible).Select(p => (string)p.Tag!)]
        : [];

    /// <summary>Task V1-8: the diagnostics text (versions, OS, migration/update result, latest crash, last 200 log lines).</summary>
    internal string BuildDiagnostics() =>
        DiagnosticsReport.Build(_w._logFolder, AppDiagnostics.Facts(_w._libraryRoot, _w._migration, _w._updater), DateTimeOffset.Now);

    /// <summary>V17-7c5 (L9): puts text on the clipboard; false when there is no clipboard or another program holds it (a locked
    /// clipboard throws, and an unguarded throw in an async void click handler takes the app down).</summary>
    private async Task<bool> TryCopyTextAsync(string text)
    {
        var clipboard = TopLevel.GetTopLevel(_w)?.Clipboard;
        if (clipboard is null)
        {
            return false;
        }

        try
        {
            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateText(text));
            await clipboard.SetDataAsync(data);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppDiagnostics.Log.Warn("clipboard write failed: " + ex.Message);
            return false;
        }
    }

    internal void OnCopyDiagnosticsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(async () =>
    {
        var copied = await TryCopyTextAsync(BuildDiagnostics());
        _w.ShowStatus(copied ? "Diagnostics copied. Paste them into your message to the Manager." : "Could not reach the clipboard.");
    });

    internal void OnCopyStreamOverlayClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(async () =>
    {
        var copied = await TryCopyTextAsync(StreamOverlayServer.SavedAddress(_w._libraryRoot));
        _w.ShowStatus(copied ? "Overlay address copied. Add it in OBS as a Browser source." : "Could not reach the clipboard.");
    });

    /// <summary>Task V1-4: opens the Player's own interactive "press a button for each action" window
    /// (--controller-setup) for whichever pad connects first; it saves the finished mapping into this
    /// library's controllers.json itself, the same fire-and-forget spawn StartPlayer already uses for
    /// --play — no result needs to come back to the App, since the next --play session reads the saved
    /// mapping straight from disk.</summary>
    internal void OnControllerSetupClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(MainWindow.PlayerPath(), ["--controller-setup", _w._libraryRoot]) { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("could not start controller setup: " + ex.Message);
            _w.ShowStatus($"Could not start controller setup ({ex.Message}). Reinstall Tallgrass if the Player file is missing, then try again.");
        }
    }

    /// <summary>Task D1-6: DS's own 12-button layout (adds X, Y, L, R), saved under NintendoDS only so it
    /// never overwrites the Gen 1-3 mapping from <see cref="OnControllerSetupClick"/>. Only shown once the
    /// library has a DS game (BuildShelves keeps this button's visibility in sync).</summary>
    internal void OnControllerSetupDsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(MainWindow.PlayerPath(), ["--controller-setup-ds", _w._libraryRoot]) { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("could not start DS controller setup: " + ex.Message);
            _w.ShowStatus($"Could not start DS controller setup ({ex.Message}). Reinstall Tallgrass if the Player file is missing, then try again.");
        }
    }

    // Task V1-14: makes the silent V1-6 updater visible - a button to check on demand, a banner for its state, and
    // a button to apply a downloaded release right now instead of waiting for the user to quit and relaunch.
    internal void OnUpdaterChanged() => Dispatcher.UIThread.Post(RefreshUpdateUi);

    internal void RefreshUpdateUi()
    {
        if (_w._updater is null)
        {
            return;
        }

        if (!_w._updater.HasChecked)
        {
            // Never checked yet in this window's lifetime (or a dev checkout where checking is a no-op): nothing to show.
            _w.UpdateStatusText.IsVisible = false;
            _w.RestartUpdateButton.IsVisible = false;
            return;
        }

        _w.UpdateStatusText.Text = _w._updater.State switch
        {
            UpdateState.Checking => "Checking for updates...",
            UpdateState.Downloading => $"Downloading version {_w._updater.Update?.Version}...",
            UpdateState.Ready => $"Version {_w._updater.Update?.Version} is ready - Restart to update.",
            UpdateState.Failed => $"Could not check for updates: {_w._updater.Error} Check your internet connection and try again.",
            _ => $"Up to date ({VelopackUpdateSource.CurrentVersion}).",
        };
        _w.UpdateStatusText.IsVisible = true;
        if (_w._updater.State is UpdateState.Failed or UpdateState.Idle) _w.RestartToastTimer();
        _w.RestartUpdateButton.IsVisible = _w._updater.State == UpdateState.Ready;
    }

    /// <summary>Runs a check on demand. A dev checkout (not installed) says so instead of trying and failing.</summary>
    internal Task CheckForUpdatesAsync()
    {
        if (_w._updater is null)
        {
            _w.ShowStatus("Updates are not available in this build.");
            return Task.CompletedTask;
        }

        if (!_w._updater.IsInstalled)
        {
            _w.UpdateStatusText.Text = "Updates work in the installed app.";
            _w.UpdateStatusText.IsVisible = true;
            return Task.CompletedTask;
        }

        return _w._updater.CheckAndDownloadAsync();
    }

    internal void OnCheckUpdatesClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(CheckForUpdatesAsync);

    /// <summary>Applies the downloaded update and restarts now. Refused with a plain message while a game is running
    /// or if backing up first failed; nothing to do if no update is ready.</summary>
    internal ApplyNowResult RestartToUpdate()
    {
        if (_w._updater is null)
        {
            return ApplyNowResult.NoUpdateReady;
        }

        var result = _w._updater.ApplyNow();
        switch (result)
        {
            case ApplyNowResult.PlayerRunning:
                _w.ShowStatus("Can't restart to update while a game is running. Close it first.");
                break;
            case ApplyNowResult.BackupFailed:
                _w.ShowStatus($"Could not update: {_w._updater.Error} Nothing was changed; try again later.");
                break;
        }

        return result;
    }

    internal void OnRestartUpdateClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => RestartToUpdate();
}
