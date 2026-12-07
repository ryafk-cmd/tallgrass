using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Tallgrass.Core;
using Tallgrass.Platform.Windows;

namespace Tallgrass.App;

/// <summary>V200-14 step 2.8: the Game hub's Game settings tab cards, moved out of MainWindow unchanged (MainWindow.Overrides.cs,
/// .Performance.cs, .MemoryWatch.cs and .Cheats.cs). The XAML stays in MainWindow.axaml; the cards are built in code and read the window's state.</summary>
/// <remarks>
/// Task V120-4: the Game page's "This game's controls and screen" card (plans/V120-1.md section 2). A Core feature that does
/// nothing until the player sets a row: every row starts on "Same as all games", and a row put back there stores no field, so the
/// global Settings are never touched. The Player reads the values when the game starts.
/// Task V125-7: the Game page's "Game performance" card (Comfort, absent in Classic). Two per-game choices (3D resolution on 3DS,
/// frame skip) and, only when the last play session of this game dropped frames, one plain suggestion the player applies or undoes.
/// Nothing changes by itself.
/// Task V136-3: the Game page's "Memory watch" card. A Comfort feature behind its own switch: shown only while the Settings > Advanced switch is on and the
/// play style is not Classic (<see cref="AppPrefs.MemoryWatchOn"/>); with Classic nothing is read from memory-watch/. The list is edited
/// here (add, rename, remove, up to 8); the live values are the WATCH tab of the Player's HUD rail.
/// Task V1201-5 (plans/V1201-2.md section 3): the Game page's "Cheat codes" card for Game Boy, Color and Advance games. A Comfort
/// feature: with Classic play style the card is not built and nothing is read from game-cheats/. Codes live in game-cheats/&lt;game id&gt;.json
/// in the library root and travel with the library backup. Runtime only: nothing here opens a save or a state file.
/// </remarks>
internal sealed class GameSettingsTabView
{
    private readonly MainWindow _w;

    internal GameSettingsTabView(MainWindow window) => _w = window;

    private const string SameAsAll = "Same as all games";
    private const int OverrideValueWidth = 280;
    private const int OverrideButtonInset = 16;
    private const int OverrideFieldInset = 12; // a combo's own left padding: where its text starts
    private const int OverrideLabelWidth = 160;

    internal void AddOverridesCard(LibraryEntry entry, string romPath)
    {
        var store = new GameSettingsStore(_w._libraryRoot);
        GameSettings current;
        try
        {
            current = store.Read(romPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game settings could not be read", ex);
            current = new GameSettings();
        }

        var display = _w.ReadPrefs().Display;
        var rows = new List<Control> { Ui.Hint("Leave a row on 'Same as all games' to keep your Settings.") };

        // Controller: one mapping per game, any pad. The setup window is the Player's own; --for-game keeps controllers.json untouched.
        var customController = current.ControllerOverride is { Count: > 0 };
        var controllerValue = Ui.Hint(customController ? "Custom for this game" : SameAsAll);
        controllerValue.Name = "OverrideControllerValue";
        // V130-2 (V125-4c): the action sits in the value column as a boxed 280 px button like the combos under it; the current state is a hint line below.
        var setup = new Button { Content = customController ? "Set up again" : "Set up for this game", Name = "OverrideSetupButton", Width = OverrideValueWidth, HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(OverrideFieldInset, 8) }; // V130-5: text starts where the combos' text does; centred vertically (lint text-centre was 3.7 px high at 1920)
        setup.Click += (_, _) => StartGameControllerSetup(romPath);
        var controllerButtons = new List<Control> { controllerValue };
        if (customController)
        {
            var reset = new Button { Content = "Reset to all games", Name = "OverrideControllerReset" };
            reset.Classes.Add("ghost");
            reset.Margin = new Thickness(OverrideFieldInset - OverrideButtonInset, 0, 0, 0); // ghost text lands where the button's own text starts
            reset.Click += (_, _) =>
            {
                SaveOverrideReset(store, romPath, controller: true);
                _w.ShowGameDetails(entry);
            };
            controllerButtons.Add(reset);
        }

        var controllerBelow = new StackPanel { Spacing = 4, Margin = new Thickness(OverrideLabelWidth + 12 + OverrideFieldInset, 0, 0, 0) }; // the state line and the ghost text start where the button's own text does
        foreach (var c in controllerButtons)
        {
            controllerBelow.Children.Add(c);
        }

        var controllerRow = OverrideRow("Controller", setup);
        ((StackPanel)controllerRow).Children.Add(controllerBelow);
        rows.Add(controllerRow);

        // V125-4: input options for players with limited hand use. Both start Off; a latch is an accessibility aid, not an advantage, so challenges leave it available.
        var oneHanded = new ComboBox
        {
            Name = "OverrideOneHandedCombo",
            Width = OverrideValueWidth,
            ItemsSource = new[] { "Off", OneHandedLayouts.Label(OneHandedSide.Left), OneHandedLayouts.Label(OneHandedSide.Right) },
            SelectedIndex = current.OneHandedLayout is { } hand ? (int)hand + 1 : 0,
        };
        var holdToggle = new ComboBox
        {
            Name = "OverrideHoldToggleCombo",
            Width = OverrideValueWidth,
            ItemsSource = new[] { "Off", "On" },
            SelectedIndex = current.HoldToToggle ? 1 : 0,
        };
        oneHanded.SelectionChanged += (_, _) => ApplyAccessibleInput(store, romPath, oneHanded, holdToggle);
        holdToggle.SelectionChanged += (_, _) => ApplyAccessibleInput(store, romPath, oneHanded, holdToggle);
        rows.Add(OverrideRow("One-handed play", oneHanded));
        rows.Add(OverrideRow("Hold to toggle", holdToggle));
        rows.Add(Ui.Hint("One-handed keeps every button on one half of the keyboard or pad and replaces the controller choice above (a pad has no L, R, X or Y). Hold to toggle: press once to keep a button on, again to let go."));

        // V126-5: grinding helpers. Comfort (hidden in Classic), off by default, paused by a Nuzlocke or challenge; hold to run only where B runs.
        if (FeatureCatalogue.GamePageHas("turbo-input", entry) && _w.Offered("turbo-input"))
        {
            var turbo = new ComboBox
            {
                Name = "OverrideTurboCombo",
                Width = OverrideValueWidth,
                ItemsSource = Enum.GetValues<TurboChoice>().Select(TurboRules.Label).ToList(),
                SelectedIndex = (int)current.TurboButtons,
            };
            var holdRun = new ComboBox
            {
                Name = "OverrideHoldRunCombo",
                Width = OverrideValueWidth,
                ItemsSource = new[] { "Off", "On" },
                SelectedIndex = current.HoldToRun ? 1 : 0,
            };
            turbo.SelectionChanged += (_, _) => ApplyTurbo(store, romPath, turbo, holdRun);
            holdRun.SelectionChanged += (_, _) => ApplyTurbo(store, romPath, turbo, holdRun);
            rows.Add(OverrideRow("Auto-fire", turbo));
            var hint = "Auto-fire repeats the chosen button while you hold it. ";
            if (TurboRules.SupportsRun(entry.System))
            {
                rows.Add(OverrideRow("Hold to run", holdRun));
                hint += "Hold to run adds B after a direction is held; it also backs out of menus. ";
            }

            rows.Add(Ui.Hint(hint + TurboRules.PausedNote));
        }

        // V126-5b: one macro per game, run from the backslash key. Comfort (hidden in Classic); only text that reads correctly is stored.
        if (FeatureCatalogue.GamePageHas("macro-input", entry) && _w.Offered("macro-input"))
        {
            var macroBox = new TextBox
            {
                Name = "OverrideMacroBox",
                Width = OverrideValueWidth,
                MaxLength = MacroRules.MaxTextLength,
                PlaceholderText = "A:4 wait:30 Down+A",
                Text = current.MacroText ?? "",
                [AutomationProperties.NameProperty] = "Macro steps",
            };
            var macroHint = Ui.Hint(MacroHintText(MacroRules.Parse(current.MacroText, entry.System).Error));
            macroHint.Name = "OverrideMacroHint";
            macroBox.LostFocus += (_, _) => ApplyMacro(store, romPath, entry.System, macroBox, macroHint);
            macroBox.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    ApplyMacro(store, romPath, entry.System, macroBox, macroHint);
                }
            };
            rows.Add(OverrideRow("Macro", macroBox));
            rows.Add(macroHint);
        }

        if (GameOverrides.HasFilter(entry.System))
        {
            var combo = OverrideCombo("OverrideFilterCombo", $"Same as Settings ({DisplayFilter.Label(display.FilterFor(entry.System))})",
                Enum.GetValues<HandheldFilter>().Select(DisplayFilter.Label), current.FilterOverride is { } f ? (int)f : null);
            combo.SelectionChanged += (_, _) => ApplyOverrideChoice(store, romPath, combo, filter: true);
            rows.Add(OverrideRow("Screen filter", combo));
        }

        if (GbPalettes.HasPalette(entry.System) && CanChoosePalette(romPath))
        {
            // V1201-3: index 0 = Settings, 1 = as the game draws it ("None"), 2.. = the six palettes.
            var wanted = current.PaletteOverride;
            var settingsLabel = GbPalettes.Find(display.PaletteFor(entry.System))?.Name ?? "None"; // short: the combo has a fixed width
            var palette = new ComboBox
            {
                Name = "OverridePaletteCombo",
                Width = OverrideValueWidth,
                ItemsSource = new[] { $"Same as Settings ({settingsLabel})" }.Concat(SettingsPageController.PaletteChoices()).ToList(),
                SelectedIndex = wanted is null ? 0 : SettingsPageController.PaletteIndex(wanted) + 1,
            };
            palette.SelectionChanged += (_, _) => ApplyPaletteChoice(store, romPath, palette);
            rows.Add(OverrideRow("Screen colours", palette));
            rows.Add(Ui.Hint("A palette starts the game in its original Game Boy mode: Super Game Boy colours and borders are off, and save states made the other way will not load."));
        }

        if (entry.System is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance or GameSystem.NintendoDS or GameSystem.Nintendo3DS)
        {
            // V1201-4: index 0 = Settings, 1 = None, 2.. = the four borders.
            var wantedBorder = current.BorderOverride;
            var border = new ComboBox
            {
                Name = "OverrideBorderCombo",
                Width = OverrideValueWidth,
                ItemsSource = new[] { $"Same as Settings ({ScreenBorders.Label(display.BorderFor(entry.System))})" }.Concat(SettingsPageController.BorderChoices()).ToList(),
                SelectedIndex = wantedBorder is null ? 0 : SettingsPageController.BorderIndex(wantedBorder) + 1,
            };
            border.SelectionChanged += (_, _) => ApplyBorderChoice(store, romPath, border);
            rows.Add(OverrideRow("Screen border", border));
        }

        if (GameOverrides.HasScreens(entry.System))
        {
            var smoothing = OverrideCombo("OverrideSmoothingCombo", $"Same as Settings ({DisplayFilter.Label(display.SmoothingFor(entry.System))})",
                Enum.GetValues<ScreenSmoothing>().Select(DisplayFilter.Label), current.SmoothingOverride is { } s ? (int)s : null);
            smoothing.SelectionChanged += (_, _) => ApplyOverrideChoice(store, romPath, smoothing, smoothing: true);
            rows.Add(OverrideRow("Screen smoothing", smoothing));

            var layout = OverrideCombo("OverrideLayoutCombo", SameAsAll,
                Enum.GetValues<DsLayoutChoice>().Select(GameOverrides.Label), current.DsLayoutOverride is { } l ? (int)l : null);
            layout.SelectionChanged += (_, _) => ApplyOverrideChoice(store, romPath, layout, layout: true);
            rows.Add(OverrideRow("Screen layout", layout));
        }

        // V129-2: a hint closes the rows above it, so it gets room below (16 px to the next row, not the 8 px that separates two rows of one group).
        foreach (var hint in rows.OfType<TextBlock>())
        {
            hint.Margin = new Thickness(0, 0, 0, 8);
        }

        rows.Add(Ui.Hint("Applies the next time you start this game."));
        _w.GameHub._gameLower!.Children.Add(Ui.Section("This game's controls and screen", "OverridesPanel", [.. rows]));
    }

    /// <summary>A "label, value or choice, buttons" line; every control is focusable, so the pad's Up/Down walk reaches it.</summary>
    private static StackPanel OverrideRow(string label, Control value, params Control[] buttons)
    {
        var name = Ui.Text(label);
        name.Width = OverrideLabelWidth;
        name.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        head.Children.Add(name);
        value.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(value);
        row.Children.Add(head);
        if (buttons.Length == 0)
        {
            return row;
        }

        // Ghost buttons sit on their own line with their text on the label column: the negative margin cancels the button's own
        // left padding (V127-5, review item 2: the text was 16 px right of the label when the line wrapped).
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(-OverrideButtonInset, 0, 0, 0) };
        foreach (var button in buttons)
        {
            button.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(button);
        }

        row.Children.Add(line);
        return row;
    }

    /// <summary>A choice list whose first item is "same as" (index 0 = no override) and the rest are the real options in enum order.</summary>
    private static ComboBox OverrideCombo(string name, string sameLabel, IEnumerable<string> options, int? selected) => new()
    {
        Name = name,
        Width = OverrideValueWidth,
        ItemsSource = new[] { sameLabel }.Concat(options).ToList(),
        SelectedIndex = selected is { } i ? i + 1 : 0,
    };

    /// <summary>Saves the combo's choice: index 0 clears the row, any other index sets it (enum value = index - 1).</summary>
    private void ApplyOverrideChoice(GameSettingsStore store, string romPath, ComboBox combo, bool filter = false, bool smoothing = false, bool layout = false)
    {
        var index = combo.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        try
        {
            if (index == 0)
            {
                store.ResetOverrides(romPath, filter: filter, smoothing: smoothing, layout: layout);
            }
            else if (filter)
            {
                store.SaveOverrides(romPath, filter: (HandheldFilter)(index - 1));
            }
            else if (smoothing)
            {
                store.SaveOverrides(romPath, smoothing: (ScreenSmoothing)(index - 1));
            }
            else
            {
                store.SaveOverrides(romPath, layout: (DsLayoutChoice)(index - 1));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game overrides could not be saved", ex);
            _w.ShowStatus("Could not save this game's setting. Check the library folder is writable, then try again.");
        }
    }

    /// <summary>V125-4: saves both input choices together (the store keeps them in one write).</summary>
    private void ApplyAccessibleInput(GameSettingsStore store, string romPath, ComboBox oneHanded, ComboBox holdToggle)
    {
        if (oneHanded.SelectedIndex < 0 || holdToggle.SelectedIndex < 0)
        {
            return;
        }

        try
        {
            store.SaveAccessibleInput(romPath, holdToggle.SelectedIndex == 1, oneHanded.SelectedIndex == 0 ? null : (OneHandedSide)(oneHanded.SelectedIndex - 1));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game input options could not be saved", ex);
            _w.ShowStatus("Could not save this game's setting. Check the library folder is writable, then try again.");
        }
    }

    private void ApplyTurbo(GameSettingsStore store, string romPath, ComboBox turbo, ComboBox holdRun)
    {
        if (turbo.SelectedIndex < 0 || holdRun.SelectedIndex < 0)
        {
            return;
        }

        try
        {
            store.SaveTurbo(romPath, (TurboChoice)turbo.SelectedIndex, holdRun.SelectedIndex == 1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game turbo options could not be saved", ex);
            _w.ShowStatus("Could not save this game's setting. Check the library folder is writable, then try again.");
        }
    }

    private static string MacroHintText(string? error) => error
        ?? "Steps are buttons joined by + with frames after a colon, e.g. A:4 wait:30 Down+A. Press your macro key (\\ unless changed) in the game to run or stop it. " + MacroRules.PausedNote;

    private void ApplyMacro(GameSettingsStore store, string romPath, GameSystem system, TextBox box, TextBlock hint)
    {
        var (_, error) = MacroRules.Parse(box.Text, system);
        hint.Text = MacroHintText(error);
        if (error is not null)
        {
            return; // wrong text is shown, never stored
        }

        try
        {
            store.SaveMacro(romPath, box.Text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game macro could not be saved", ex);
            _w.ShowStatus("Could not save this game's setting. Check the library folder is writable, then try again.");
        }
    }

    /// <summary>V1201-3: false for a Game Boy Color only cartridge (it cannot run in the original model) or a file that cannot be read.</summary>
    private static bool CanChoosePalette(string romPath)
    {
        try
        {
            return RomInfo.ReadRom(romPath) is { } rom && GbPalettes.CanRunInOriginalModel(rom.Bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>V1201-4: index 0 clears the row, 1 = None, 2.. = a border (catalogue order).</summary>
    private void ApplyBorderChoice(GameSettingsStore store, string romPath, ComboBox combo)
    {
        var index = combo.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        try
        {
            if (index == 0)
            {
                store.ResetOverrides(romPath, border: true);
            }
            else
            {
                store.SaveOverrides(romPath, border: index == 1 ? ScreenBorders.None : ScreenBorders.All[index - 2].Name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game overrides could not be saved", ex);
            _w.ShowStatus("Could not save this game's setting. Check the library folder is writable, then try again.");
        }
    }

    /// <summary>V1201-3: index 0 clears the row, 1 = as the game draws it, 2.. = a palette (catalogue order).</summary>
    private void ApplyPaletteChoice(GameSettingsStore store, string romPath, ComboBox combo)
    {
        var index = combo.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        try
        {
            if (index == 0)
            {
                store.ResetOverrides(romPath, palette: true);
            }
            else
            {
                store.SaveOverrides(romPath, palette: index == 1 ? GbPalettes.None : GbPalettes.All[index - 2].Name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game overrides could not be saved", ex);
            _w.ShowStatus("Could not save this game's setting. Check the library folder is writable, then try again.");
        }
    }

    private void SaveOverrideReset(GameSettingsStore store, string romPath, bool controller)
    {
        try
        {
            store.ResetOverrides(romPath, controller: controller);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game overrides could not be reset", ex);
            _w.ShowStatus("Could not reset this game's setting. Check the library folder is writable, then try again.");
        }
    }

    /// <summary>Starts the Player's controller setup for this game only: the mapping goes into the game's settings, never controllers.json.</summary>
    private void StartGameControllerSetup(string romPath)
    {
        try
        {
            Process.Start(new ProcessStartInfo(MainWindow.PlayerPath(), ["--controller-setup", _w._libraryRoot, "--for-game", romPath]) { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("could not start controller setup for this game: " + ex.Message);
            _w.ShowStatus($"Could not start controller setup ({ex.Message}). Reinstall Tallgrass if the Player file is missing, then try again.");
        }
    }

    private static readonly string[] ResolutionLabels = ["Standard (1x)", "Sharper (2x)", "Sharpest (3x)"];

    internal void AddPerformanceCard(LibraryEntry entry, string romPath)
    {
        var store = new GameSettingsStore(_w._libraryRoot);
        GameSettings current;
        try
        {
            current = store.Read(romPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("game settings could not be read", ex);
            current = new GameSettings();
        }

        // V183-5: the card shows what the game runs with (its own choices over the 3DS quality preset) and stores only differences.
        var display = _w.Prefs.Current.Display;
        var preset = GameOverrides.PresetPerformance(display, entry.System);
        var effective = GameOverrides.EffectivePerformance(display, current, entry.System);
        var rows = new List<Control>();
        ComboBox? resolution = null;
        if (entry.System == GameSystem.Nintendo3DS)
        {
            resolution = new ComboBox
            {
                Name = "PerfResolutionCombo",
                Width = OverrideValueWidth,
                ItemsSource = ResolutionLabels,
                SelectedIndex = effective.ResolutionFactor - 1,
            };
            rows.Add(OverrideRow("3D resolution", resolution));
        }

        var frameSkip = new ComboBox
        {
            Name = "PerfFrameSkipCombo",
            Width = OverrideValueWidth,
            ItemsSource = new[] { "Off", "On" },
            SelectedIndex = effective.FrameSkip ? 1 : 0,
        };
        rows.Add(OverrideRow("Frame skip", frameSkip));

        void Save()
        {
            if (frameSkip.SelectedIndex < 0 || (resolution is not null && resolution.SelectedIndex < 0))
            {
                return;
            }

            try
            {
                var factor = resolution is null ? 1 : resolution.SelectedIndex + 1;
                store.SavePerformance(romPath, new PerformanceSettings(factor, frameSkip.SelectedIndex == 1), preset);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
            {
                AppDiagnostics.Log.Error("game performance could not be saved", ex);
                _w.ShowStatus("Could not save this game's setting. Check the library folder is writable, then try again.");
            }
        }

        frameSkip.SelectionChanged += (_, _) => Save();
        if (resolution is not null)
        {
            resolution.SelectionChanged += (_, _) => Save();
        }

        rows.Add(Ui.Hint(resolution is null
            ? "Frame skip leaves some frames undrawn when the game falls behind, so it keeps its speed. Applies next start."
            : "Starts from Settings > Display > 3DS quality; a choice here is for this game only. Sharper needs a stronger PC. Frame skip leaves some frames undrawn when the game falls behind. Applies next start."));

        // The suggestion: only from this game's last session, only while its settings are as they were then.
        var advice = AdviceFor(entry, romPath, store, effective);
        var adviceText = Ui.Text(advice.Summary);
        adviceText.Name = "PerfAdviceText";
        adviceText.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var adviceRows = new List<Control> { adviceText };

        if (advice.Fix is PerformanceFix.LowerResolution or PerformanceFix.TurnOnFrameSkip)
        {
            var apply = new Button { Content = "Apply", Name = "PerfApplyButton" };
            apply.Classes.Add("primary");
            var undo = new Button { Content = "Undo", Name = "PerfUndoButton", IsVisible = false };
            undo.Classes.Add("ghost");
            var before = (Resolution: resolution?.SelectedIndex ?? 0, FrameSkip: frameSkip.SelectedIndex);
            apply.Click += (_, _) =>
            {
                before = (resolution?.SelectedIndex ?? 0, frameSkip.SelectedIndex);
                if (advice.Fix == PerformanceFix.LowerResolution && resolution is not null && advice.NewResolutionFactor is { } to)
                {
                    resolution.SelectedIndex = AzaharCoreOptions.ClampFactor(to) - 1;
                }
                else
                {
                    frameSkip.SelectedIndex = 1;
                }

                apply.IsVisible = false;
                undo.IsVisible = true;
            };
            undo.Click += (_, _) =>
            {
                if (resolution is not null)
                {
                    resolution.SelectedIndex = before.Resolution;
                }

                frameSkip.SelectedIndex = before.FrameSkip;
                undo.IsVisible = false;
                apply.IsVisible = true;
            };
            adviceRows.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12, Children = { apply, undo } });
        }

        // V126-6: the suggestion is a callout (kicker, text, filled Apply), not a fourth grey line under the explanation.
        rows.Add(Ui.Callout("Suggestion", [.. adviceRows]));

        _w.GameHub._gameLower!.Children.Add(Ui.Section("Game performance", "PerformancePanel", [.. rows]));
    }

    private PerformanceAdvice AdviceFor(LibraryEntry entry, string romPath, GameSettingsStore store, PerformanceSettings current)
    {
        var last = LastSession.Read(_w._logFolder);
        if (last is null || !string.Equals(last.GameFile, Path.GetFileName(romPath), StringComparison.OrdinalIgnoreCase))
        {
            return new PerformanceAdvice(PerformanceFix.None, "No play session of this game to look at yet. Play it and come back for a suggestion.");
        }

        var settingsFile = store.PathFor(romPath);
        if (File.Exists(settingsFile) && File.GetLastWriteTimeUtc(settingsFile) > last.WrittenUtc)
        {
            return new PerformanceAdvice(PerformanceFix.None, "You changed these settings after your last play. Play again for a fresh suggestion.");
        }

        if (last.Drops.DroppedFrames == 0)
        {
            return new PerformanceAdvice(PerformanceFix.None, "Your last play had no dropped frames.");
        }

        var machine = MachineProfile.Parse(HardwareInfo.Describe());
        return PerformanceAdvisor.Advise(entry.System, last.Drops, last.FramesRun, machine, current);
    }

    private static readonly string[] WatchWidthLabels = ["1 byte", "2 bytes", "4 bytes"];
    private static readonly int[] WatchWidthBytes = [1, 2, 4];
    private static readonly string[] WatchFormatLabels = ["Hex", "Number", "Plus or minus"];

    private static bool IsWatchIoError(Exception ex) => ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException;

    internal void AddMemoryWatchCard(LibraryEntry entry, string romPath)
    {
        var rows = new StackPanel { Spacing = 4, Name = "MemoryWatchRows" };
        var message = Ui.Hint("");
        message.Name = "MemoryWatchMessage";
        message.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        message.IsVisible = false;
        var nameBox = new TextBox { Name = "MemoryWatchNameBox", MaxLength = MemoryWatchStore.MaxLabelLength, PlaceholderText = "Money, Lead HP", [Avalonia.Automation.AutomationProperties.NameProperty] = "Value name" };
        var addressBox = new TextBox { Name = "MemoryWatchAddressBox", MaxLength = 12, PlaceholderText = "0xC0A4", [Avalonia.Automation.AutomationProperties.NameProperty] = "Address in hex" };
        var widthBox = new ComboBox { Name = "MemoryWatchWidthCombo", ItemsSource = WatchWidthLabels, SelectedIndex = 0 };
        var formatBox = new ComboBox { Name = "MemoryWatchFormatCombo", ItemsSource = WatchFormatLabels, SelectedIndex = 0 };
        var add = new Button { Content = "Add to the watch", Name = "MemoryWatchAddButton", HorizontalAlignment = HorizontalAlignment.Left };
        add.Classes.Add("primary");

        void Say(string? text)
        {
            message.Text = text ?? "";
            message.IsVisible = !string.IsNullOrEmpty(text);
        }

        void Refresh()
        {
            rows.Children.Clear();
            IReadOnlyList<WatchEntry> list = [];
            try
            {
                list = new MemoryWatchStore(_w._libraryRoot).Read(romPath, m => AppDiagnostics.Log.Error("memory watch list was damaged: " + m, null));
            }
            catch (Exception ex) when (IsWatchIoError(ex))
            {
                AppDiagnostics.Log.Error("memory watch list could not be read", ex);
            }

            if (list.Count == 0)
            {
                var empty = Ui.Hint("Nothing watched yet. Add a name and an address below, then open the WATCH tab of the Party panel while you play.");
                empty.Name = "MemoryWatchEmpty";
                empty.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                rows.Children.Add(empty);
            }

            foreach (var item in list)
            {
                rows.Children.Add(WatchRow(item, romPath, Refresh, Say));
            }

            var full = list.Count >= MemoryWatchStore.MaxEntries;
            add.IsEnabled = !full;
            if (full)
            {
                Say($"A game can watch up to {MemoryWatchStore.MaxEntries} values. Remove one to add more.");
            }
        }

        add.Click += (_, _) =>
        {
            Say(null);
            if (!MemoryWatchSupport.TryParseAddress(addressBox.Text, out var address))
            {
                Say("Type the address in hex, like 0xC0A4.");
                return;
            }

            try
            {
                new MemoryWatchStore(_w._libraryRoot).Add(romPath, entry.System, nameBox.Text ?? "", address,
                    WatchWidthBytes[Math.Max(0, widthBox.SelectedIndex)], (WatchFormat)Math.Max(0, formatBox.SelectedIndex),
                    m => AppDiagnostics.Log.Error("memory watch list was damaged: " + m, null));
                nameBox.Text = "";
                addressBox.Text = "";
            }
            catch (ArgumentException ex)
            {
                Say(ex.Message);
                return;
            }
            catch (Exception ex) when (IsWatchIoError(ex))
            {
                AppDiagnostics.Log.Error("memory watch list could not be saved", ex);
                Say("Could not save the list. Check the library folder is writable, then try again.");
                return;
            }

            Refresh();
        };

        var subtitle = Ui.Hint("Read-only: it never changes the game or your save. Live values show on the WATCH tab of the Party panel (pause menu). Only on this PC.");
        subtitle.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var form = new StackPanel
        {
            Spacing = 8,
            Children = { Ui.FormRow("Name", nameBox), Ui.FormRow("Address", addressBox), Ui.FormRow("Width", widthBox), Ui.FormRow("Show as", formatBox), add },
        };
        Refresh();
        _w.GameHub._gameLower!.Children.Add(Ui.Section("Memory watch", "MemoryWatchPanel", subtitle, rows, form, message));
    }

    /// <summary>One watched value: its name (edit it and press Enter or leave the box to rename), where it lives and how wide, and Remove.</summary>
    private Grid WatchRow(WatchEntry item, string romPath, Action refresh, Action<string?> say)
    {
        var label = new TextBox { Text = item.Label, MaxLength = MemoryWatchStore.MaxLabelLength, Name = "MemoryWatchRowName", [Avalonia.Automation.AutomationProperties.NameProperty] = "Name of " + item.Label };
        var where = Ui.Tiny($"{MemoryWatchSupport.FormatAddress(item.Address)} · {item.Size} {(item.Size == 1 ? "byte" : "bytes")} · {WatchFormatLabels[(int)item.Format]}");
        where.Classes.Add("muted");
        where.VerticalAlignment = VerticalAlignment.Center;
        var remove = new Button { Content = "Remove", Name = "MemoryWatchRemoveButton", [Avalonia.Automation.AutomationProperties.NameProperty] = "Remove " + item.Label };
        remove.Classes.Add("ghost");

        void Rename()
        {
            var text = label.Text ?? "";
            if (text.Trim() == item.Label)
            {
                return;
            }

            try
            {
                if (!new MemoryWatchStore(_w._libraryRoot).Rename(romPath, item.Id, text, m => AppDiagnostics.Log.Error("memory watch list was damaged: " + m, null)))
                {
                    say("That value was already gone.");
                }
                else
                {
                    say(null);
                    item.Label = text.Trim();
                }
            }
            catch (ArgumentException ex)
            {
                say(ex.Message);
                label.Text = item.Label;
            }
            catch (Exception ex) when (IsWatchIoError(ex))
            {
                AppDiagnostics.Log.Error("memory watch list could not be saved", ex);
                say("Could not save the list. Check the library folder is writable, then try again.");
            }
        }

        label.LostFocus += (_, _) => Rename();
        label.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Rename();
                e.Handled = true;
            }
        };
        remove.Click += (_, _) =>
        {
            try
            {
                new MemoryWatchStore(_w._libraryRoot).Remove(romPath, item.Id, m => AppDiagnostics.Log.Error("memory watch list was damaged: " + m, null));
                say(null);
            }
            catch (Exception ex) when (IsWatchIoError(ex))
            {
                AppDiagnostics.Log.Error("memory watch list could not be saved", ex);
                say("Could not save the list. Check the library folder is writable, then try again.");
                return;
            }

            refresh();
        };

        // Two lines: the name box and Remove on top, where the value lives underneath (a narrow game page clipped it beside the box).
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 12, RowSpacing = 4, Name = "MemoryWatchRow" };
        Grid.SetColumn(remove, 1);
        Grid.SetRow(where, 1);
        Grid.SetColumnSpan(where, 2);
        grid.Children.Add(label);
        grid.Children.Add(remove);
        grid.Children.Add(where);
        return grid;
    }

    internal void AddCheatsCard(LibraryEntry entry, string romPath)
    {
        var rows = new StackPanel { Spacing = 4, Name = "CheatsRows" };
        var add = new Button { Content = "Add a code", Name = "AddCheatButton" };
        add.Classes.Add("primary");
        var allOff = new Button { Content = "Turn all off", Name = "CheatsAllOffButton" };
        allOff.Classes.Add("ghost");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { add, allOff } };
        var warning = Ui.Hint("");
        warning.Name = "CheatsWarning";
        warning.Classes.Add("warn");
        warning.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        warning.IsVisible = false;
        var limit = Ui.Hint("");
        limit.Name = "CheatsLimit";
        limit.IsVisible = false;
        var rule = Ui.Hint("Cheats are off for good when you close the game. Saves you make in the game while a cheat is on may keep its effect.");
        rule.Name = "CheatsRule";
        rule.TextWrapping = Avalonia.Media.TextWrapping.Wrap;

        void Refresh()
        {
            rows.Children.Clear();
            IReadOnlyList<GameCheat> cheats = [];
            string? full = null;
            try
            {
                var store = new GameCheatsStore(_w._libraryRoot);
                cheats = store.Read(romPath, message => AppDiagnostics.Log.Error("game cheats were damaged: " + message, null));
                full = store.LimitProblem(romPath);
            }
            catch (Exception ex) when (MainWindow.IsNotesIoError(ex))
            {
                AppDiagnostics.Log.Error("game cheats could not be read", ex);
            }

            if (cheats.Count == 0)
            {
                var empty = Ui.Hint("No codes yet. Add a GameShark, Game Genie or Action Replay code.");
                empty.Name = "CheatsEmpty";
                empty.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                rows.Children.Add(empty);
            }

            foreach (var cheat in cheats)
            {
                rows.Children.Add(CheatRow(cheat, () => _ = EditCheatAsync(entry, romPath, cheat, Refresh), on =>
                {
                    SetCheatEnabled(romPath, cheat.Id, on);
                    Refresh();
                }));
            }

            var onCount = cheats.Count(c => c.Enabled);
            allOff.IsEnabled = onCount > 0;
            warning.Text = onCount == 0 ? "" : $"{onCount} {(onCount == 1 ? "cheat is" : "cheats are")} on. {CheatRules.PausedNote}";
            warning.IsVisible = onCount > 0;
            add.IsEnabled = full is null;
            limit.Text = full ?? "";
            limit.IsVisible = full is not null;
        }

        add.Click += (_, _) => _ = EditCheatAsync(entry, romPath, null, Refresh);
        allOff.Click += (_, _) =>
        {
            TurnAllCheatsOff(romPath);
            Refresh();
        };
        var subtitle = Ui.Hint("Your own codes. They change the game as you play and never touch your save.");
        Refresh();
        _w.GameHub._gameLower!.Children.Add(Ui.Section("Cheat codes", "CheatsPanel", subtitle, rows, buttons, warning, limit, rule));
    }

    private static Grid CheatRow(GameCheat cheat, Action open, Action<bool> setEnabled)
    {
        var name = Ui.Text(cheat.Name);
        name.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        var code = cheat.CoreCode.Replace('+', ' ');
        var shown = code.Length > 12 ? code[..12] + "…" : code;
        var meta = Ui.Tiny($"{CheatParse.TypeName(cheat.Type)} · {shown} · added {GameSlots.When(DateTimeOffset.UtcNow - cheat.CreatedUtc)}");
        meta.Classes.Add("muted");
        var row = new Button
        {
            Name = "CheatRow",
            Content = new StackPanel { Spacing = 4, Children = { name, meta } },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 8),
            Margin = new Thickness(-12, 0, 0, 0), // the text lines up with the card heading; the hover and focus ring reach 12 px past it
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Code: " + cheat.Name,
        };
        row.Classes.Add("ghost");
        row.Click += (_, _) => open();
        var toggle = new ToggleSwitch
        {
            Name = "CheatSwitch",
            IsChecked = cheat.Enabled,
            VerticalAlignment = VerticalAlignment.Center,
            [Avalonia.Automation.AutomationProperties.NameProperty] = "Switch on: " + cheat.Name,
        };
        toggle.IsCheckedChanged += (_, _) => setEnabled(toggle.IsChecked == true);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        grid.Children.Add(row);
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        return grid;
    }

    internal void SetCheatEnabled(string romPath, Guid id, bool enabled)
    {
        try
        {
            new GameCheatsStore(_w._libraryRoot).SetEnabled(romPath, id, enabled);
        }
        catch (Exception ex) when (MainWindow.IsNotesIoError(ex))
        {
            AppDiagnostics.Log.Error("cheat switch could not be saved", ex);
            _w.ShowStatus("Could not save the switch. See Settings > About > Copy diagnostics.");
        }
    }

    internal void TurnAllCheatsOff(string romPath)
    {
        try
        {
            new GameCheatsStore(_w._libraryRoot).TurnAllOff(romPath);
        }
        catch (Exception ex) when (MainWindow.IsNotesIoError(ex))
        {
            AppDiagnostics.Log.Error("cheats could not be turned off", ex);
            _w.ShowStatus("Could not save the switch. See Settings > About > Copy diagnostics.");
        }
    }

    private async Task EditCheatAsync(LibraryEntry entry, string romPath, GameCheat? existing, Action refresh)
    {
        try
        {
            var dialog = new CheatWindow(entry.System, existing);
            _w.AttachDialogPad(dialog);
            var edit = await dialog.ShowDialog<CheatEdit?>(_w);
            ApplyCheatEdit(entry.System, romPath, existing, edit);
        }
        catch (Exception ex)
        {
            // fire-and-forget caller: an uncaught error here would vanish and leave the list stale
            AppDiagnostics.Log.Error("cheat dialog failed", ex);
        }

        refresh();
    }

    /// <summary>Saves a dialog result: add, change or delete. A failed save leaves the file as it was and says so.</summary>
    internal void ApplyCheatEdit(GameSystem system, string romPath, GameCheat? existing, CheatEdit? edit)
    {
        if (edit is null)
        {
            return;
        }

        try
        {
            var store = new GameCheatsStore(_w._libraryRoot);
            Action<string> damaged = message => AppDiagnostics.Log.Error("game cheats were damaged: " + message, null);
            if (existing is null)
            {
                store.Add(romPath, system, edit.Name, edit.Code, edit.Type, null, damaged);
            }
            else if (edit.Delete)
            {
                store.Remove(romPath, existing.Id, damaged);
            }
            else if (!store.Update(romPath, system, existing.Id, edit.Name, edit.Code, edit.Type, damaged))
            {
                _w.ShowStatus("That code was already gone, so nothing was changed.");
            }
        }
        catch (Exception ex) when (MainWindow.IsNotesIoError(ex) || ex is ArgumentException)
        {
            AppDiagnostics.Log.Error("cheat could not be saved", ex);
            _w.ShowStatus(ex is ArgumentException ? ex.Message : "Could not save the code. See Settings > About > Copy diagnostics.");
        }
    }
}
