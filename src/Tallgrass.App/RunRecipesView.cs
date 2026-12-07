using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V122-3: Tools > Run recipes. A recipe is a small rules file for a challenge run (V122-2). The page lists the built-in recipes
/// and the player's own, edits the four rules of an own recipe, duplicates, exports, imports and deletes, and picks the recipe a game's next
/// run uses (the Player reads it when Custom is chosen in the Nuzlocke row). A Comfort feature: Classic play style hides the page.</summary>
internal sealed class RunRecipesView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly RunRecipeStore _store;
    private readonly GameSettingsStore _settings;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly Func<Task<string?>>? _pickImport;
    private readonly Func<string, Task<string?>>? _pickExport;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly Border _detail = new();
    private readonly StackPanel _status = new();
    private string _selected = RunRecipes.Classic.Name;
    private bool _building;
    private bool _deleteArmed;
    private bool _useOpen;
    private int _gameIndex;

    public RunRecipesView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<Task<string?>>? pickImport = null, Func<string, Task<string?>>? pickExport = null)
    {
        _libraryRoot = libraryRoot;
        _store = new RunRecipeStore(libraryRoot);
        _settings = new GameSettingsStore(libraryRoot);
        _games = [.. games.Where(g => g.System != GameSystem.Nintendo3DS).OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];
        _pickImport = pickImport;
        _pickExport = pickExport;
        Spacing = 8;

        var newRecipe = new Button { Content = "New recipe", Name = "RunRecipesNew", [AutomationProperties.NameProperty] = "New recipe" };
        newRecipe.Classes.Add("primary");
        newRecipe.Click += (_, _) => AddNew();
        var import = new Button { Content = "Import", Name = "RunRecipesImport", [AutomationProperties.NameProperty] = "Import a recipe file" };
        import.Click += (_, _) => CrashNet.SafeAsync(ImportAsync);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        buttons.Children.Add(newRecipe);
        buttons.Children.Add(import);
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        head.Children.Add(Ui.PageHeader("Run recipes", "A recipe is a small rules file for a challenge run. Pick one before you start a run; share it as a file."));
        Grid.SetColumn(buttons, 1);
        head.Children.Add(buttons);
        Children.Add(head);
        Children.Add(_status);

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("5*,6*"), ColumnSpacing = 24, Margin = new Thickness(0, 8, 0, 0) };
        body.Children.Add(_list);
        _detail.Classes.Add("card");
        _detail.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(_detail, 1);
        body.Children.Add(_detail);
        Children.Add(body);
        Rebuild();
    }

    /// <summary>Every recipe the page lists, in order (built-ins first).</summary>
    internal IReadOnlyList<string> Names => [.. _store.List().Select(r => r.Name)];

    internal string Selected => _selected;

    /// <summary>The one line the page says about the last action (empty when none).</summary>
    internal string Status { get; private set; } = "";

    /// <summary>True when the last status line was a refusal.</summary>
    internal bool StatusIsProblem { get; private set; }

    internal IReadOnlyList<string> GameTitles => [.. _games.Select(g => g.Title)];

    /// <summary>Test seam: every text on the detail card.</summary>
    internal IReadOnlyList<string> DetailTexts => [.. _detail.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>Test seam: every text on the list.</summary>
    internal IReadOnlyList<string> ListTexts => [.. _list.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>The four switches of the detail card, in order (dupes clause, first encounter, level caps, no battle items).</summary>
    internal IReadOnlyList<ToggleSwitch> Switches => [.. _detail.GetLogicalDescendants().OfType<ToggleSwitch>()];

    internal Button? DetailButton(string name) => _detail.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name);

    /// <summary>V200-14 step 2.3: opened from a game's page, "Use for a game" starts on that game.</summary>
    internal void PresetGame(LibraryEntry game)
    {
        var index = _games.ToList().FindIndex(g => g.LibraryFileName == game.LibraryFileName);
        if (index >= 0)
        {
            _gameIndex = index;
            Rebuild();
        }
    }

    /// <summary>The game "Use for a game" starts on (empty with no game).</summary>
    internal string ChosenGameTitle => _games.Count > 0 ? _games[Math.Clamp(_gameIndex, 0, _games.Count - 1)].Title : "";

    internal void Select(string name)
    {
        _selected = name;
        _deleteArmed = false;
        _useOpen = false;
        Rebuild();
    }

    /// <summary>"New recipe" (then "New recipe 2" ...): a copy of the plain Classic rules, selected for editing.</summary>
    internal void AddNew()
    {
        Attempt(() =>
        {
            var made = _store.Add(_store.UniqueName("New recipe"), new RunRecipeRules());
            _selected = made.Name;
            _deleteArmed = false;
            Say($"Made \"{made.Name}\". Give it a name and switch the rules you want.", false);
            Rebuild();
        });
    }

    internal void Duplicate()
    {
        Attempt(() =>
        {
            var made = _store.Duplicate(_selected, _store.UniqueName(_selected + " copy"));
            _selected = made.Name;
            _deleteArmed = false;
            Say($"Copied to \"{made.Name}\".", false);
            Rebuild();
        });
    }

    internal void Rename(string newName)
    {
        var recipe = _store.Find(_selected);
        if (recipe is null || recipe.BuiltIn || string.Equals(newName.Trim(), recipe.Name, StringComparison.Ordinal))
        {
            return;
        }

        Attempt(() =>
        {
            _store.Update(recipe.Name, newName, recipe.Rules);
            _selected = newName.Trim();
            Say($"Renamed to \"{_selected}\".", false);
            Rebuild();
        }, Rebuild);
    }

    internal void SetRule(int index, bool on)
    {
        var recipe = _store.Find(_selected);
        if (recipe is null || recipe.BuiltIn)
        {
            return;
        }

        var r = recipe.Rules;
        var rules = index switch
        {
            0 => r with { DupesClause = on },
            1 => r with { FirstEncounterOnly = on },
            2 => r with { LevelCaps = on },
            _ => r with { NoBattleItems = on },
        };
        Attempt(() =>
        {
            _store.Update(recipe.Name, recipe.Name, rules);
            Say("Saved.", false);
            BuildList();
        });
    }

    /// <summary>First press arms the delete (the button then reads "Delete for good"); the second removes the file.</summary>
    internal void Delete()
    {
        var recipe = _store.Find(_selected);
        if (recipe is null || recipe.BuiltIn)
        {
            return;
        }

        if (!_deleteArmed)
        {
            _deleteArmed = true;
            Rebuild();
            return;
        }

        Attempt(() =>
        {
            _store.Remove(recipe.Name);
            ClearGamesUsing(recipe.Name);
            _selected = RunRecipes.Classic.Name;
            _deleteArmed = false;
            Say($"Deleted \"{recipe.Name}\".", false);
            Rebuild();
        });
    }

    internal async Task ExportAsync()
    {
        var recipe = _store.Find(_selected);
        if (recipe is null)
        {
            return;
        }

        var path = _pickExport is null ? null : await _pickExport(string.Concat(recipe.Name.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + RunRecipes.Extension);
        if (path is null)
        {
            return;
        }

        Attempt(() =>
        {
            _store.Export(recipe.Name, path);
            Say($"Exported \"{recipe.Name}\" to {path}.", false);
        });
    }

    /// <summary>Imports one .tgrecipe file. A name already in use is imported as "name 2" and the line says so; anything else wrong is refused in one plain line.</summary>
    internal async Task ImportAsync()
    {
        var path = _pickImport is null ? null : await _pickImport();
        if (path is null)
        {
            return;
        }

        Attempt(() => ImportPath(path));
    }

    internal void ImportPath(string path)
    {
        var result = _store.ImportFile(path);
        string? note = null;
        if (result.Recipe is null && TryReadName(path) is { } name && _store.Find(name) is not null)
        {
            var free = _store.UniqueName(name);
            result = _store.ImportFile(path, free);
            note = $" (\"{name}\" was already in use)";
        }

        if (result.Recipe is not { } recipe)
        {
            Say(result.Problem ?? "That file could not be imported.", true);
            return;
        }

        _selected = recipe.Name;
        _deleteArmed = false;
        Say($"Imported \"{recipe.Name}\"{note}.", false);
        Rebuild();
    }

    /// <summary>Remembers the selected recipe as the next run recipe of the game at <paramref name="gameIndex"/> (null clears it).</summary>
    internal void UseFor(int gameIndex, bool use = true)
    {
        if (gameIndex < 0 || gameIndex >= _games.Count)
        {
            return;
        }

        var game = _games[gameIndex];
        Attempt(() =>
        {
            _settings.SaveNextRunRecipe(RomOf(game), use ? _selected : null);
            _gameIndex = gameIndex;
            Say(use
                ? $"{game.Title}: its next run uses \"{_selected}\" when you pick Custom in the pause menu's Nuzlocke row."
                : $"{game.Title}: no recipe chosen any more.", false);
            Rebuild();
        });
    }

    /// <summary>The recipe a game will use for its next run, or null.</summary>
    internal string? NextRecipeOf(int gameIndex) => gameIndex >= 0 && gameIndex < _games.Count ? Safe(() => _settings.Read(RomOf(_games[gameIndex])).NextRunRecipe) : null;

    private string RomOf(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    private static string? TryReadName(string path)
    {
        try
        {
            return new FileInfo(path).Length > RunRecipes.MaxFileBytes ? null : RunRecipes.Parse(File.ReadAllText(path)).Recipe?.Name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static T? Safe<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            return default;
        }
    }

    private void ClearGamesUsing(string recipeName)
    {
        foreach (var game in _games)
        {
            if (string.Equals(Safe(() => _settings.Read(RomOf(game)).NextRunRecipe), recipeName, StringComparison.OrdinalIgnoreCase))
            {
                Safe(() => { _settings.SaveNextRunRecipe(RomOf(game), null); return true; });
            }
        }
    }

    /// <summary>Runs one action; a refusal (a plain-line ArgumentException) or a disk error becomes the status line instead of a crash.</summary>
    private void Attempt(Action action, Action? after = null)
    {
        try
        {
            action();
        }
        catch (ArgumentException ex)
        {
            Say(ex.Message, true);
            after?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("run recipes", ex);
            Say("That could not be saved. Check that the library folder can be written to.", true);
            after?.Invoke();
        }
    }

    private void Say(string text, bool problem)
    {
        Status = text;
        StatusIsProblem = problem;
        _status.Children.Clear();
        if (text.Length == 0)
        {
            return;
        }

        var line = problem ? Ui.Error(text) : Ui.Small(text);
        line.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _status.Children.Add(line);
    }

    private void Rebuild()
    {
        BuildList();
        BuildDetail();
    }

    private static string Summary(RunRecipeRules r)
    {
        var parts = new List<string>();
        if (r.DupesClause)
        {
            parts.Add("duplicates clause");
        }

        if (r.FirstEncounterOnly)
        {
            parts.Add("first encounter only");
        }

        if (r.LevelCaps)
        {
            parts.Add("level caps");
        }

        if (r.NoBattleItems)
        {
            parts.Add("no battle items");
        }

        if (parts.Count == 0)
        {
            return "No rules switched on";
        }

        var text = string.Join(", ", parts);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private void BuildList()
    {
        _list.Children.Clear();
        var recipes = _store.List(onSkipped: (path, why) => AppDiagnostics.Log.Info($"run recipes: skipped {Path.GetFileName(path)}: {why}"));
        foreach (var recipe in recipes)
        {
            _list.Children.Add(Card(recipe));
        }

        if (recipes.All(r => r.BuiltIn))
        {
            var hint = Ui.Hint("Make your own with New recipe, or Import a .tgrecipe file someone shared.");
            hint.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            hint.Name = "RunRecipesEmpty";
            _list.Children.Add(hint);
        }
    }

    private Button Card(RunRecipe recipe)
    {
        var title = Ui.Text(recipe.Name, "subtitle");
        title.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        var tag = new Border { Child = Ui.Small(recipe.BuiltIn ? "Built in" : "Mine"), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right };
        tag.Classes.Add("chip");
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        top.Children.Add(title);
        Grid.SetColumn(tag, 1);
        top.Children.Add(tag);
        var body = new StackPanel { Spacing = 4 };
        body.Children.Add(top);
        var summary = Ui.Hint(Summary(recipe.Rules));
        summary.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        body.Children.Add(summary);
        var card = new Button { Content = body, Name = "RunRecipe_" + recipe.Name, [AutomationProperties.NameProperty] = $"{recipe.Name}, {(recipe.BuiltIn ? "built in" : "mine")}. {Summary(recipe.Rules)}" };
        card.Classes.Add("hubcard");
        card.Classes.Add("recipe");
        card.Classes.Set("sel", string.Equals(recipe.Name, _selected, StringComparison.OrdinalIgnoreCase));
        card.Click += (_, _) => Select(recipe.Name);
        return card;
    }

    private void BuildDetail()
    {
        var recipe = _store.Find(_selected) ?? RunRecipes.Classic;
        _selected = recipe.Name;
        var panel = new StackPanel { Spacing = 8 };
        if (recipe.BuiltIn)
        {
            panel.Children.Add(Ui.H2(recipe.Name));
            panel.Children.Add(Ui.Hint("Built in, so it cannot be edited. Duplicate it to make your own version."));
        }
        else
        {
            var name = new TextBox { Text = recipe.Name, MaxLength = RunRecipes.MaxNameLength, Name = "RunRecipeName", [AutomationProperties.NameProperty] = "Recipe name" };
            name.LostFocus += (_, _) => Rename(name.Text ?? "");
            name.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Rename(name.Text ?? "");
                }
            };
            panel.Children.Add(name);
            panel.Children.Add(Ui.Hint("Your own recipe. Switch the rules you want; each change is saved at once."));
        }

        _building = true;
        panel.Children.Add(Rule(0, "Duplicates clause", "A species you already own does not use up a route.", recipe.Rules.DupesClause, recipe.BuiltIn));
        panel.Children.Add(Rule(1, "First encounter only", "A second new party member on a route is flagged.", recipe.Rules.FirstEncounterOnly, recipe.BuiltIn));
        panel.Children.Add(Rule(2, "Level caps", "A party member above the next boss level is flagged.", recipe.Rules.LevelCaps, recipe.BuiltIn));
        panel.Children.Add(Rule(3, "No battle items", "Shown as a reminder. Tallgrass cannot see item use.", recipe.Rules.NoBattleItems, recipe.BuiltIn));
        _building = false;

        panel.Children.Add(Buttons(recipe));
        if (_useOpen)
        {
            panel.Children.Add(UsePicker());
        }

        var foot = Ui.Small(recipe.BuiltIn
            ? "Built in, not a file. Export writes a .tgrecipe copy you can share."
            : $"Saved as {RunRecipeStore.FolderName}/{Path.GetFileName(_store.PathFor(recipe.Name))} in your library folder.");
        foot.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        panel.Children.Add(foot);
        _detail.Child = panel;
    }

    private Grid Rule(int index, string title, string hint, bool on, bool locked)
    {
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Strong(title));
        var line = Ui.Hint(hint);
        line.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        text.Children.Add(line);
        var toggle = new ToggleSwitch { Classes = { "bare" }, IsChecked = on, IsEnabled = !locked, OnContent = null, OffContent = null, Name = "RunRecipeRule" + index, VerticalAlignment = VerticalAlignment.Center, [AutomationProperties.NameProperty] = title };
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (!_building)
            {
                SetRule(index, toggle.IsChecked == true);
            }
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16, Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(text);
        Grid.SetColumn(toggle, 1);
        row.Children.Add(toggle);
        return row;
    }

    private StackPanel Buttons(RunRecipe recipe)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
        var use = new Button { Content = "Use for a game…", Name = "RunRecipeUse", [AutomationProperties.NameProperty] = "Use this recipe for a game" };
        use.Classes.Add("primary");
        use.Click += (_, _) =>
        {
            _useOpen = !_useOpen;
            BuildDetail();
        };
        var export = new Button { Content = "Export", Name = "RunRecipeExport", [AutomationProperties.NameProperty] = "Export this recipe as a file" };
        export.Click += (_, _) => CrashNet.SafeAsync(ExportAsync);
        var copy = new Button { Content = "Duplicate", Name = "RunRecipeDuplicate", [AutomationProperties.NameProperty] = "Duplicate this recipe" };
        copy.Click += (_, _) => Duplicate();
        export.Classes.Add("onzone");
        copy.Classes.Add("onzone");
        row.Children.Add(use);
        row.Children.Add(export);
        row.Children.Add(copy);
        if (!recipe.BuiltIn)
        {
            var delete = new Button { Content = _deleteArmed ? "Delete for good" : "Delete", Name = "RunRecipeDelete", [AutomationProperties.NameProperty] = _deleteArmed ? "Confirm: delete this recipe" : "Delete this recipe" };
            delete.Classes.Add("onzone");
            delete.Click += (_, _) => Delete();
            row.Children.Add(delete);
        }

        return row;
    }

    private StackPanel UsePicker()
    {
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        if (_games.Count == 0)
        {
            panel.Children.Add(Ui.Hint("No game yet. Add one on Home, then come back."));
            return panel;
        }

        var picker = new ComboBox { ItemsSource = GameTitles, SelectedIndex = Math.Clamp(_gameIndex, 0, _games.Count - 1), HorizontalAlignment = HorizontalAlignment.Stretch, Name = "RunRecipeGame", [AutomationProperties.NameProperty] = "Game" };
        var set = NextRecipeOf(picker.SelectedIndex);
        var now = Ui.Small(set is null ? "No recipe chosen for this game." : $"Chosen now: {set}");
        picker.SelectionChanged += (_, _) =>
        {
            _gameIndex = Math.Max(0, picker.SelectedIndex);
            now.Text = NextRecipeOf(_gameIndex) is { } r ? $"Chosen now: {r}" : "No recipe chosen for this game.";
        };
        var apply = new Button { Content = "Use it", Name = "RunRecipeApply", [AutomationProperties.NameProperty] = "Use this recipe for the game" };
        apply.Classes.Add("primary");
        apply.Click += (_, _) => UseFor(picker.SelectedIndex);
        var clear = new Button { Content = "Clear", Name = "RunRecipeClear", [AutomationProperties.NameProperty] = "Clear the recipe for the game" };
        clear.Classes.Add("onzone");
        clear.Click += (_, _) => UseFor(picker.SelectedIndex, use: false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(apply);
        buttons.Children.Add(clear);
        panel.Children.Add(picker);
        panel.Children.Add(now);
        panel.Children.Add(buttons);
        return panel;
    }
}
