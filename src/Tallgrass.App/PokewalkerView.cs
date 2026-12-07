using Avalonia.Controls;
using Avalonia.Layout;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V18-3: the Pokewalker page (HeartGold and SoulSilver saves only). Pick a game, a Pokemon and an open course and send
/// it for a walk; later bring it home and its steps (Tallgrass play time) turn into EXP, watts, Pokemon and items in the save.
/// Every save write is a Vault-style safe write (backup first) and never happens while a game is open.</summary>
internal sealed class PokewalkerView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly IReadOnlyList<LibraryEntry> _games;
    private readonly Func<bool>? _gameRunning;
    private readonly Func<byte[], PKHeX.Core.SaveFile?>? _loadSave;
    private readonly Action<string> _log;
    private readonly Func<DateTimeOffset> _now;
    private readonly ComboBox _gamePicker = new() { MinWidth = 260, [Avalonia.Automation.AutomationProperties.NameProperty] = "Game" };
    private readonly StackPanel _body = new() { Spacing = 0 };
    private readonly TextBlock _status = Ui.StatusLine();

    public PokewalkerView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<bool>? gameRunning = null, Action<string>? log = null,
        Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null, Func<DateTimeOffset>? now = null)
    {
        _libraryRoot = libraryRoot;
        _gameRunning = gameRunning;
        _loadSave = loadSave;
        _log = log ?? (_ => { });
        _now = now ?? (() => DateTimeOffset.Now);
        _games = [.. games.Where(g => PokewalkerService.AppliesTo(g) && File.Exists(SavePath(g))).OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];

        Spacing = 8;
        Children.Add(Ui.PageHeader("Pokewalker",
            "Send a Pokémon from your HeartGold or SoulSilver save for a walk. While it is out, the time you play any game counts as steps "
            + $"({PokewalkerService.StepsPerHour:N0} an hour). Bringing it home gives it 1 EXP a step (one level at most), adds watts "
            + $"(1 per {PokewalkerService.StepsPerWatt} steps), a Pokémon search every {PokewalkerService.StepsPerRadarSearch} steps and an item roll every "
            + $"{PokewalkerService.StepsPerItemRoll:N0} steps, from the real walker's course tables. Close the game first; the save is backed up before anything changes.", experimental: true));
        if (_games.Count == 0)
        {
            // LF3-3: a preview of the page once a HeartGold or SoulSilver save is there (the names are its own sections).
            Children.Add(Ui.EmptyPreview("Footprints", "No walker to send yet", "No HeartGold or SoulSilver game with a save yet. Play one and save in the game, then come back.",
                "What this page will show", ["Your game", "Who goes", "Where to", "On a walk: steps so far, bring it home"],
                "Go to Home", Ui.GoToPage(AppPage.Home)));
            return;
        }

        _gamePicker.ItemsSource = _games.Select(g => g.Title).ToList();
        _gamePicker.SelectionChanged += (_, _) => Build();
        // LF3-1c: the game picker is one PageSection; the stroll below is more of them.
        Children.Add(Ui.PageSection("Your game", _gamePicker, _status));
        Children.Add(_body);
        _gamePicker.SelectedIndex = 0;
    }

    /// <summary>What the page last said in its status line (tests read it).</summary>
    internal string StatusText => _status.Text ?? "";

    /// <summary>V200-14 step 2.3: opened from a HeartGold or SoulSilver page, the page starts on that game (when it has a save).</summary>
    internal void PresetGame(LibraryEntry game)
    {
        var index = _games.ToList().FindIndex(g => g.LibraryFileName == game.LibraryFileName);
        if (index >= 0)
        {
            _gamePicker.SelectedIndex = index;
        }
    }

    /// <summary>The game picked (empty when none).</summary>
    internal string ChosenTitle => Current?.Title ?? "";

    private LibraryEntry? Current => _gamePicker.SelectedIndex >= 0 && _gamePicker.SelectedIndex < _games.Count ? _games[_gamePicker.SelectedIndex] : null;

    private string RomPath(LibraryEntry game) => Path.Combine(_libraryRoot, game.LibraryFileName);

    private string SavePath(LibraryEntry game) => LibrarySavePaths.BatterySavePath(RomPath(game));

    private void Say(string text)
    {
        _status.Text = text;
        _status.IsVisible = text.Length > 0;
    }

    private void Build()
    {
        _body.Children.Clear();
        if (Current is not { } game)
        {
            return;
        }

        var rom = RomPath(game);
        PKHeX.Core.SAV4HGSS? sav;
        try
        {
            sav = PokewalkerService.ReadSave(rom, _loadSave);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log($"Pokewalker: could not read the save of {game.Title}: {ex.Message}");
            sav = null;
        }

        if (sav is null)
        {
            _body.Children.Add(Ui.PageCard(Ui.Error("Tallgrass could not read this game's save.")));
            return;
        }

        var store = new PokewalkerStore(_libraryRoot);
        if (store.Read(store.KeyFor(rom)) is { } record)
        {
            BuildOut(rom, record);
        }
        else
        {
            BuildStart(rom, sav);
        }
    }

    private void BuildOut(string rom, PokewalkerStrollRecord record)
    {
        var course = record.Course >= 0 && record.Course < PokewalkerData.Courses.Count ? PokewalkerData.Courses[record.Course].Name : "a course";
        var steps = PokewalkerService.StepsSoFar(_libraryRoot, rom, record);
        var stroll = new List<Control>
        {
            Ui.Strong($"{record.Name} is out on {course}."),
            Ui.Hint($"Set off {record.Start[..Math.Min(16, record.Start.Length)].Replace('T', ' ')}. Steps so far: {steps:N0}."),
        };
        var home = Ui.CompactButton("Bring it home");
        home.Name = "PokewalkerReturnButton";
        home.HorizontalAlignment = HorizontalAlignment.Left;
        home.Click += (_, _) =>
        {
            var r = PokewalkerService.Return(_libraryRoot, rom, _now(), _loadSave, _log, _gameRunning);
            _log("Pokewalker: " + r.Message);
            Build();
            Say(r.Ok ? r.Message + (r.Backup is { } b ? $" (backup {b})" : "") : "⚠ " + r.Message);
        };
        var off = Ui.CompactButton("Call it off");
        off.Name = "PokewalkerCancelButton";
        off.HorizontalAlignment = HorizontalAlignment.Left;
        off.Click += (_, _) =>
        {
            var r = PokewalkerService.Cancel(_libraryRoot, rom);
            Build();
            Say(r.Ok ? r.Message : "⚠ " + r.Message);
        };
        stroll.Add(home);
        stroll.Add(Ui.Hint("Calling it off changes nothing in the save; the steps are lost."));
        stroll.Add(off);
        _body.Children.Add(Ui.PageSection("On a walk", [.. stroll]));
    }

    private void BuildStart(string rom, PKHeX.Core.SAV4HGSS sav)
    {
        var unlocked = PokewalkerService.UnlockedCourses(sav);
        var courses = PokewalkerData.Courses.Where(c => c.Id < unlocked.Length && unlocked[c.Id]).ToList();
        var pokemon = PokewalkerService.Candidates(sav);
        if (courses.Count == 0 || pokemon.Count == 0)
        {
            _body.Children.Add(Ui.EmptyNote("Footprints", pokemon.Count == 0
                ? "No Pokémon in this save can go for a walk yet."
                : "No Pokewalker course is open on this save yet (get the Pokewalker in the game first)."));
            return;
        }

        var pokemonPicker = new ComboBox { MinWidth = 320, ItemsSource = pokemon.Select(p => p.Label).ToList(), SelectedIndex = 0, [Avalonia.Automation.AutomationProperties.NameProperty] = "Pokemon" };
        pokemonPicker.Name = "PokewalkerPokemonPicker";
        var coursePicker = new ComboBox { MinWidth = 320, ItemsSource = courses.Select(c => $"{c.Name} ({c.Location})").ToList(), SelectedIndex = 0, [Avalonia.Automation.AutomationProperties.NameProperty] = "Course" };
        coursePicker.Name = "PokewalkerCoursePicker";
        var hint = Ui.Hint("");
        void Describe() => hint.Text = coursePicker.SelectedIndex >= 0 && coursePicker.SelectedIndex < courses.Count
            ? "Might meet: " + string.Join(", ", courses[coursePicker.SelectedIndex].Groups.SelectMany(g => g).Select(m => m.Name).Distinct()) + "."
            : "";
        coursePicker.SelectionChanged += (_, _) => Describe();
        Describe();
        var start = Ui.CompactButton("Send it for a walk");
        start.Name = "PokewalkerStartButton";
        start.HorizontalAlignment = HorizontalAlignment.Left;
        start.Click += (_, _) =>
        {
            if (pokemonPicker.SelectedIndex < 0 || coursePicker.SelectedIndex < 0)
            {
                return;
            }

            var p = pokemon[pokemonPicker.SelectedIndex];
            var r = PokewalkerService.Start(_libraryRoot, rom, p.Box, p.Slot, courses[coursePicker.SelectedIndex].Id, _now(), _loadSave, _gameRunning);
            _log("Pokewalker: " + r.Message);
            Build();
            Say(r.Ok ? r.Message : "⚠ " + r.Message);
        };
        _body.Children.Add(Ui.PageSection("Who goes", pokemonPicker));
        _body.Children.Add(Ui.PageSection("Where to", coursePicker, hint, start));
    }
}
