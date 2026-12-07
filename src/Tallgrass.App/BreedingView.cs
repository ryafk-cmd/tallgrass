using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using PKHeX.Core;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V143-4b: Collection > Breeding tracker. The player sets a goal (an optional species, a nature, the lowest IV wanted per stat)
/// and sees every Pokemon in the saves and the Vault that counts for it, closest first, with what each one lacks, plus each part of the goal
/// that none of them has. The goal is kept in breeding/goal.json (<see cref="BreedingGoal"/>), saved once typing pauses; saves are only
/// read. The pool and each Pokemon's PKHeX view are read once, off the UI thread; a goal change re-ranks the cached list.</summary>
internal sealed class BreedingView : StackPanel
{
    private const int MaxRows = 12;

    private readonly string _libraryRoot;
    private readonly BreedingGoal _goal;
    private readonly TextBox _species = new()
    {
        Name = "BreedingSpecies",
        PlaceholderText = "Any species, e.g. Charmander",
        MaxLength = 24,
        [AutomationProperties.NameProperty] = "Species to breed",
    };

    private readonly ComboBox _nature = new() { Name = "BreedingNature", HorizontalAlignment = HorizontalAlignment.Stretch, [AutomationProperties.NameProperty] = "Nature" };
    private readonly TextBox[] _ivs = new TextBox[6];
    private readonly TextBlock _goalLine = Ui.Small("");
    private readonly StackPanel _result = new() { Spacing = 8 };
    private IReadOnlyList<TeamPoolMon>? _pool;
    private Dictionary<string, PKM?> _read = new(StringComparer.Ordinal);
    private bool _loading = true;
    private string? _loadError;
    private bool _quiet;
    private bool _unsaved;
    private const int SaveDebounceMs = 600;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(SaveDebounceMs) };
    private readonly SpriteImages? _sprites;
    private readonly StackPanel _daycare = new() { Spacing = 8 };
    private readonly IReadOnlyList<(string Title, GameVersion? Version)> _games;
    private readonly ComboBox _pairGame = new() { Name = "BreedingPairGame", MinWidth = 240, [AutomationProperties.NameProperty] = "Game to breed in" };
    private readonly StackPanel _pairBody = new() { Spacing = 8 };
    private readonly Border _pairCard;
    private readonly TextBlock _eggTitle = Ui.H3("Egg moves");
    private readonly StackPanel _eggBody = new() { Spacing = 8 };
    private readonly Border _eggCard;

    /// <param name="games">V146-4b: the library's games the pair finder offers (Gen 3 to 7 by version since V147-5; a null version is a game it does not cover).</param>
    public BreedingView(string libraryRoot, Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load, SpriteImages? sprites = null,
        Func<IReadOnlyList<(string Game, DaycareReport Report)>>? daycare = null, IReadOnlyList<(string Title, GameVersion? Version)>? games = null)
    {
        _libraryRoot = libraryRoot;
        _sprites = sprites;
        _games = games ?? [];
        _goal = BreedingGoal.Load(libraryRoot, AppDiagnostics.Log.Info);
        _saveTimer.Tick += (_, _) => CrashNet.Safe(SaveGoal);
        Spacing = 8;
        Children.Add(Ui.PageHeader("Breeding tracker",
            "Set the nature and IVs you are breeding for and see which of your Pokémon, in your saves and the Vault, are closest and what is still missing. It only reads; it never changes a save."));
        Children.Add(GoalCard());
        Children.Add(_result);
        _pairCard = PairCard();
        Children.Add(_pairCard);
        _eggCard = Ui.PageSection(_eggTitle, _eggBody);
        _eggCard.IsVisible = false;
        Children.Add(_eggCard);
        Children.Add(_daycare);
        Fill();
        Render();
        Ready = Task.WhenAll(LoadAsync(load), daycare is null ? Task.CompletedTask : LoadDaycareAsync(daycare));
    }

    /// <summary>Test seam (V145-4): every text in the Daycare section; empty when no Gen 2 to 4 save was read.</summary>
    internal IReadOnlyList<string> DaycareTexts => [.. _daycare.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>Completes (on the UI thread) once the page shows its ranking or the reason it cannot.</summary>
    internal Task Ready { get; }

    /// <summary>Test seam: the goal the page holds now.</summary>
    internal BreedingGoal Goal => _goal;

    /// <summary>Test seam: the ranked Pokemon's lines as shown, closest first.</summary>
    internal IReadOnlyList<string> RankedTexts { get; private set; } = [];

    /// <summary>Test seam: every text on the result area.</summary>
    internal IReadOnlyList<string> ResultTexts => [.. _result.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    /// <summary>Test seam: type a species, pick a nature (null = any) and the IVs (HP to Spe; null = any) as a player would.</summary>
    internal void SetGoal(string species, string? nature, params int?[] ivs)
    {
        _species.Text = species;
        _nature.SelectedIndex = nature is null ? 0 : BreedingGoal.NatureIndex(nature) + 1;
        for (var i = 0; i < 6; i++)
        {
            _ivs[i].Text = i < ivs.Length && ivs[i] is { } v ? v.ToString(CultureInfo.InvariantCulture) : "";
        }

        Changed(); // TextChanged is posted, not synchronous, in the headless tests
    }

    private Border GoalCard()
    {
        _species.HorizontalAlignment = HorizontalAlignment.Stretch;
        _nature.Items.Add("Any nature");
        for (var n = 0; n <= 24; n++)
        {
            _nature.Items.Add(BreedingGoal.NatureName(n));
        }

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 16 };
        top.Children.Add(Field("Species", _species));
        var natureField = Field("Nature", _nature);
        Grid.SetColumn(natureField, 1);
        top.Children.Add(natureField);

        var ivRow = new UniformGrid { Columns = 6, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Avalonia.Thickness(0, 0, -8, 0) };
        for (var i = 0; i < 6; i++)
        {
            var box = new TextBox
            {
                Name = "BreedingIv" + BreedingGoal.StatNames[i],
                PlaceholderText = "any",
                MaxLength = 2,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Avalonia.Thickness(0, 0, 8, 0),
                [AutomationProperties.NameProperty] = $"Lowest {BreedingGoal.StatNames[i]} IV wanted",
            };
            box.TextChanged += (_, _) => Changed();
            _ivs[i] = box;
            ivRow.Children.Add(Field(BreedingGoal.StatNames[i], box));
        }

        _species.TextChanged += (_, _) => Changed();
        _nature.SelectionChanged += (_, _) => Changed();
        _goalLine.TextWrapping = TextWrapping.Wrap;

        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Ui.H3("Your goal"));
        panel.Children.Add(top);
        panel.Children.Add(Ui.Tiny("Lowest IV wanted per stat, 0 to 31. Leave a box empty for any value."));
        panel.Children.Add(ivRow);
        panel.Children.Add(_goalLine);
        return Ui.PageCard(panel);
    }

    private static StackPanel Field(string label, Control input)
    {
        var field = new StackPanel { Spacing = 4 };
        field.Children.Add(Ui.Text(label, "small", "dimmer"));
        field.Children.Add(input);
        return field;
    }

    /// <summary>Puts the saved goal into the boxes without saving it again.</summary>
    private void Fill()
    {
        _quiet = true;
        _species.Text = _goal.Species > 0 ? SpeciesFinder.NameOf(_goal.Species) : "";
        _nature.SelectedIndex = _goal.Nature + 1;
        for (var i = 0; i < 6; i++)
        {
            _ivs[i].Text = _goal.Ivs[i] is { } v ? v.ToString(CultureInfo.InvariantCulture) : "";
        }

        _quiet = false;
        _goalLine.Text = GoalLine(null);
    }

    /// <summary>Reads the boxes into the goal; saves it when it changed; re-ranks.</summary>
    private void Changed()
    {
        if (_quiet)
        {
            return;
        }

        var before = _goal.ToJson();
        var typed = (_species.Text ?? "").Trim();
        var species = SpeciesFinder.Resolve(typed);
        _goal.SetSpecies(species);
        _goal.SetNature(Math.Max(_nature.SelectedIndex, 0) - 1);
        var bad = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            var text = (_ivs[i].Text ?? "").Trim();
            if (text.Length == 0)
            {
                _goal.SetIv(i, null);
            }
            else if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var v) || !_goal.SetIv(i, v))
            {
                _goal.SetIv(i, null);
                bad.Add(BreedingGoal.StatNames[i]);
            }
        }

        string? problem = null;
        if (typed.Length > 0 && species == 0)
        {
            problem = $"No species called \"{typed}\"; counting every species for now.";
        }
        else if (bad.Count > 0)
        {
            problem = $"{string.Join(", ", bad)}: an IV is a number from 0 to 31; that box is not counted.";
        }

        if (_goal.ToJson() != before)
        {
            _unsaved = true;
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        _goalLine.Text = GoalLine(problem);
        Render();
    }

    /// <summary>V144-1: the goal is written once typing pauses, and when the page closes, not on every keystroke.</summary>
    internal void SaveGoal()
    {
        _saveTimer.Stop();
        if (!_unsaved)
        {
            return;
        }

        _unsaved = false;
        try
        {
            _goal.Save(_libraryRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("the breeding goal could not be saved", ex);
            _goalLine.Text = "Your goal could not be saved, so it lasts until you close Tallgrass. Your saves are untouched.";
        }
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        SaveGoal();
        base.OnDetachedFromVisualTree(e);
    }

    private string GoalLine(string? problem) =>
        problem ?? (_goal.IsEmpty ? "Pick a nature or type an IV to start." : "Goal: " + _goal.Text + ". Kept between visits.");

    private async Task LoadAsync(Func<(IReadOnlyList<TeamPoolMon> Pool, Func<TeamPoolMon, PKM?> Read)> load)
    {
        try
        {
            (_pool, _read) = await Task.Run(() =>
            {
                var (pool, read) = load();
                var cache = new Dictionary<string, PKM?>(StringComparer.Ordinal);
                foreach (var mon in pool.Where(m => m.Species > 0))
                {
                    cache.TryAdd(mon.Key, read(mon));
                }

                return (pool, cache);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the breeding tracker pool could not be read", ex);
            _loadError = "Your Pokémon could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats.";
        }

        _loading = false;
        Render();
    }

    /// <summary>V145-4b: the daycare of each Gen 2 to 4 save, read off the UI thread; nothing is shown when no such save could be read.</summary>
    private async Task LoadDaycareAsync(Func<IReadOnlyList<(string Game, DaycareReport Report)>> daycare)
    {
        IReadOnlyList<(string Game, DaycareReport Report)> games;
        try
        {
            games = await Task.Run(daycare);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the daycare could not be read", ex);
            return;
        }

        if (games.Count == 0)
        {
            return;
        }

        var rows = new List<Control>();
        foreach (var (game, report) in games.Where(g => g.Report.Parents.Count > 0))
        {
            // V145-6: each game on its own plate with 8 px between rows; one flat list ran two games' parents together.
            var block = new StackPanel { Spacing = 8 };
            block.Children.Add(Ui.Strong(game));
            block.Children.AddRange(report.Parents.Select(DaycareRow));
            block.Children.Add(EggLine(report));
            var plate = new Border { Child = block };
            plate.Classes.AddRange(["card", "gamesection", "plate", "daycaregame"]);
            rows.Add(plate);
        }

        var empty = games.Where(g => g.Report.Parents.Count == 0).Select(g => g.Game).ToList();
        if (empty.Count > 0)
        {
            var line = Ui.Small((rows.Count == 0 ? "Nobody is at the daycare in " : "Nobody is at the daycare in your other saves: ") + string.Join(", ", empty) + ".");
            line.TextWrapping = TextWrapping.Wrap;
            rows.Add(line);
        }

        _daycare.Children.Add(Ui.PageSection("Daycare", [.. rows]));
    }

    private Control DaycareRow(DaycareParent p)
    {
        // V145-6: the levels gained sit as a chip beside the name, not floated to the far edge of the card.
        var left = new StackPanel { Spacing = 4 };
        var nick = p.Nickname.Trim();
        var name = Ui.Text(nick.Length == 0 || nick.Equals(p.Name, StringComparison.OrdinalIgnoreCase) ? p.Name : $"{nick} ({p.Name})");
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Avalonia.Thickness(0, 0, 8, 0);
        var gained = new Border { Child = Ui.Tiny(p.LevelsGained switch { 0 => "No levels yet", 1 => "+1 level", var n => $"+{n} levels" }),
            VerticalAlignment = VerticalAlignment.Center };
        gained.Classes.Add("chip");
        var top = new WrapPanel();
        top.Children.Add(name);
        top.Children.Add(gained);
        left.Children.Add(top);
        left.Children.Add(Ui.Text($"Left at Lv {p.DepositLevel}, now Lv {p.LevelNow}", "tiny", "dimmer"));
        return SpriteImages.WithIcon(_sprites, left, p.Species, keepSlot: true); // V166-RL: one text edge
    }

    private static Control EggLine(DaycareReport r)
    {
        var text = r.Parents.Count < 2 ? "Leave a second Pokémon to get an egg."
            : r.EggSpecies == 0 ? "These two cannot make an egg together."
            : "Likely egg: " + SpeciesFinder.NameOf(r.EggSpecies) + (r.EggAltSpecies == 0 ? ""
                : r.EggAltItem.Length > 0 ? $", or {SpeciesFinder.NameOf(r.EggAltSpecies)} if a parent holds the {r.EggAltItem}"
                : $" or {SpeciesFinder.NameOf(r.EggAltSpecies)}") + ".";
        var line = Ui.Small(text);
        line.TextWrapping = TextWrapping.Wrap;
        line.VerticalAlignment = VerticalAlignment.Center;
        if (!r.EggWaiting)
        {
            return line;
        }

        var chip = new Border { Child = Ui.Tiny("Egg waiting"), VerticalAlignment = VerticalAlignment.Center };
        chip.Classes.Add("chip");
        var both = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        Grid.SetColumn(line, 1);
        both.Children.Add(chip);
        both.Children.Add(line);
        return both;
    }

    /// <summary>Test seam (V146-4b): every text in the pair finder card; empty while the card is hidden.</summary>
    internal IReadOnlyList<string> PairTexts => _pairCard.IsVisible ? [.. _pairBody.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")] : [];

    /// <summary>Test seam (V146-4b): pick the pair finder's game by its title as a player would.</summary>
    internal void PickPairGame(string title) => _pairGame.SelectedIndex = _games.Select(g => g.Title).ToList().IndexOf(title);

    /// <summary>V146-4b: the pair finder: a heading with the game picker, then the ranked pairs for that game's breeding rules.</summary>
    private Border PairCard()
    {
        foreach (var (game, _) in _games)
        {
            _pairGame.Items.Add(game);
        }

        _pairGame.SelectedIndex = _games.Count > 0 ? 0 : -1;
        _pairGame.SelectionChanged += (_, _) => RenderPairs();
        _pairGame.VerticalAlignment = VerticalAlignment.Center;
        var title = Ui.H3("Best pairs to breed");
        title.VerticalAlignment = VerticalAlignment.Center;
        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        Grid.SetColumn(_pairGame, 1);
        heading.Children.Add(title);
        heading.Children.Add(_pairGame);
        var card = Ui.PageSection(heading, _pairBody);
        card.IsVisible = false;
        return card;
    }

    private void RenderPairs()
    {
        _pairBody.Children.Clear();
        _eggBody.Children.Clear();
        _pairCard.IsVisible = _games.Count > 0 && _loadError is null && !_loading && _pool is { Count: > 0 } && !_goal.IsEmpty;
        _eggCard.IsVisible = false;
        if (!_pairCard.IsVisible || _pairGame.SelectedIndex < 0)
        {
            return;
        }

        var (gameTitle, version) = _games[_pairGame.SelectedIndex];
        if (version is not { } game || BreedingRules.For(game) is null)
        {
            ++_eggRun; // the pair card already says the game is not covered; a pending egg move answer is dropped
            var later = Ui.Text($"{BreedingRules.NotCovered}: the pair finder knows the breeding rules of the official Gen 3 to 7 games only and cannot tell which one {gameTitle} is, so it has no pairs for it.");
            later.TextWrapping = TextWrapping.Wrap;
            _pairBody.Children.Add(later);
            return;
        }

        // V147-1: ranking every pair of the library is slow on a big library, so it runs off the UI thread (the FillAsync pattern);
        // a newer goal or game drops this answer.
        _pairBody.Children.Add(Ui.Loading("Ranking pairs..."));
        PairsReady = RankPairsAsync(++_pairRun, _goal, _pool!, _read, game);
        RenderEggMoves(game);
    }

    /// <summary>Test seam (V147-4): every text in the Egg moves card; empty while the card is hidden.</summary>
    internal IReadOnlyList<string> EggMoveTexts => _eggCard.IsVisible ? [.. _eggCard.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")] : [];

    /// <summary>Test seam (V147-4): completes when the latest egg move plan has been shown.</summary>
    internal Task EggMovesReady { get; private set; } = Task.CompletedTask;

    private int _eggRun;

    /// <summary>V147-4: the goal species' egg moves in the pair finder's game and which of the player's males could pass each one. It shares the
    /// pair finder's game picker and shows only when the goal names a species; the plan runs off the UI thread like the pair ranking.</summary>
    private void RenderEggMoves(GameVersion game)
    {
        var run = ++_eggRun;
        if (_goal.Species <= 0)
        {
            return;
        }

        _eggTitle.Text = "Egg moves for " + SpeciesFinder.NameOf(_goal.Species);
        _eggCard.IsVisible = true;
        _eggBody.Children.Add(Ui.Loading("Finding egg moves..."));
        EggMovesReady = PlanEggMovesAsync(run, _goal.Species, _pool!, _read, game);
    }

    private async Task PlanEggMovesAsync(int run, int species, IReadOnlyList<TeamPoolMon> pool, IReadOnlyDictionary<string, PKM?> read, GameVersion game)
    {
        var result = await Task.Run(() => EggMovePlanner.Plan(species, pool, m => read.GetValueOrDefault(m.Key), game));
        if (run != _eggRun || result.Rules is not { } rules)
        {
            return;
        }

        _eggBody.Children.Clear();
        ShowEggMoves(result, rules);
    }

    private void ShowEggMoves(EggMoveResult result, BreedingRules rules)
    {
        if (result.Problem is { } problem)
        {
            _eggBody.Children.Add(Ui.SmallWrapped(problem + "."));
            return;
        }

        var egg = SpeciesFinder.NameOf(result.EggSpecies);
        if (result.Moves.Count == 0)
        {
            _eggBody.Children.Add(Ui.SmallWrapped($"{egg} has no egg moves in {rules.Name}."));
            return;
        }

        var ready = result.Moves.Count(m => m.Ready);
        var intro = Ui.Text(string.Join(" ", [
            $"Moves a {egg} egg can hatch knowing in {rules.Name}, {ready} of {result.Moves.Count} ready now.",
            rules.Generation >= 6
                ? "Either parent passes them: the mother, or a male that shares an egg group with her, knowing the move when the egg is made."
                : "Only the father passes them: a male that shares an egg group with the mother and knows the move when the egg is made.",
            .. result.Incense is { } item ? [$"A parent must hold the {item} for the egg to be {egg}."] : Array.Empty<string>()]), "small", "dimmer");
        intro.TextWrapping = TextWrapping.Wrap;
        _eggBody.Children.Add(intro);
        _eggBody.Children.AddRange(result.Moves.Select(m => EggMoveRow(m, rules)));
        if (result.Moves.Any(m => !m.Ready && m.CanLearn.Count == 0 && m.Breeders.Count == 0))
        {
            var chain = Ui.Text($"Chain: no father learns these by level up in {rules.Name}. Use a male that hatched knowing the move, or learned it from a TM or move tutor.", "small", "dimmer");
            chain.TextWrapping = TextWrapping.Wrap;
            _eggBody.Children.Add(chain);
        }
    }

    private Grid EggMoveRow(EggMovePlan m, BreedingRules rules)
    {
        // The father's icon left (the first breeder's when none is owned), the move and who passes it, then a chip with the next step on the right.
        var who = rules.Generation >= 6 ? "Parent: " : "Father: "; // V147-5: from Gen 6 a mother passes egg moves too
        var (detail, chip, icon) = m switch
        {
            { Ready: true } => (who + string.Join(" or ", m.Knows.Select(f => f.Mon.Text)) + ". Knows it now.", "Ready", m.Knows[0].Mon.Species),
            { CanLearn.Count: > 0 } => (who + string.Join(" or ", m.CanLearn.Select(f => $"{f.Mon.Text}, learns it at Lv {f.Level}")) + ". Level it up first.",
                "Level up", m.CanLearn[0].Mon.Species),
            { Breeders.Count: > 0 } => ("None of your males can pass it. Get a male " + string.Join(" or ", m.Breeders.Select(b => $"{SpeciesFinder.NameOf(b.Species)} (learns it at Lv {b.Level})")) + ".",
                "Find", m.Breeders[0].Species),
            _ => ("No father learns it by level up (see Chain below).", "Chain", 0), // V148-1: the long reason is said once, under the rows
        };
        var left = new StackPanel { Spacing = 4 };
        left.Children.Add(Ui.Strong(m.Name));
        var line = Ui.Text(detail, "tiny", "dimmer");
        line.TextWrapping = TextWrapping.Wrap;
        left.Children.Add(line);
        // V148-1: each next step has its own glyph and look (Ready accent edge, Find inset fill, Chain warn edge), so Find and Chain no longer read alike.
        var glyph = Ui.Icon(chip switch { "Ready" => "Check", "Level up" => "ArrowFatLinesUp", "Find" => "MagnifyingGlass", _ => "LinkSimple" }, 12);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        var label = Ui.Tiny(chip);
        label.VerticalAlignment = VerticalAlignment.Center;
        var tag = new Border { Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { glyph, label } }, VerticalAlignment = VerticalAlignment.Top };
        tag.Classes.Add("chip");
        tag.Classes.Add(chip switch { "Ready" => "owned", "Find" => "find", "Chain" => "chain", _ => "levelup" });

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16, Margin = new Avalonia.Thickness(0, 4) };
        Grid.SetColumn(tag, 1);
        row.Children.Add(SpriteImages.WithIcon(_sprites, left, icon, VerticalAlignment.Top, keepSlot: true));
        row.Children.Add(tag);
        return row;
    }

    /// <summary>Test seam (V147-1): completes when the latest pair ranking has been shown.</summary>
    internal Task PairsReady { get; private set; } = Task.CompletedTask;

    private int _pairRun;

    private async Task RankPairsAsync(int run, BreedingGoal goal, IReadOnlyList<TeamPoolMon> pool, IReadOnlyDictionary<string, PKM?> read, GameVersion game)
    {
        var result = await Task.Run(() => BreedingPairs.Rank(goal, pool, m => read.GetValueOrDefault(m.Key), game));
        if (run != _pairRun || result.Rules is not { } rules)
        {
            return;
        }

        _pairBody.Children.Clear();
        ShowPairs(result, rules);
    }

    private void ShowPairs(BreedingPairResult result, BreedingRules rules)
    {
        // Notes every pair shares (the ball, the game's IV rule) are said once here, not on every row.
        var shared = result.Pairs.Count == 0 ? [] : result.Pairs.Skip(1).Aggregate((IEnumerable<string>)result.Pairs[0].Notes, (acc, p) => acc.Intersect(p.Notes)).ToList();
        var intro = Ui.Text(string.Join(". ", [$"Pairs of your Pokémon ranked by the chance one egg has your nature and every IV you want, with {rules.Name}'s rules and what each parent should hold", .. shared]) + ".", "small", "dimmer");
        intro.TextWrapping = TextWrapping.Wrap;
        _pairBody.Children.Add(intro);
        if (result.Pairs.Count == 0)
        {
            var who = _goal.Species > 0 ? $"a {SpeciesFinder.NameOf(_goal.Species)} family Pokémon and a partner" : "two Pokémon";
            var none = Ui.Text($"No pair fits: your {rules.Name} era Pokémon do not include {who} that can make an egg together. Pokémon from a later generation cannot go back.");
            none.TextWrapping = TextWrapping.Wrap;
            _pairBody.Children.Add(none);
            return;
        }

        var wanted = _goal.Ivs.Count(v => v is not null);
        _pairBody.Children.AddRange(result.Pairs.Select(p => PairRow(p, wanted, shared)));
    }

    private Grid PairRow(BreedingPair p, int wanted, IReadOnlyCollection<string> shared)
    {
        // Egg icon left, both parents with what each holds, then the egg and the notes; the chance per egg is the verdict on the right.
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16, Margin = new Avalonia.Thickness(0, 4) };
        var left = new StackPanel { Spacing = 4 };
        left.Children.Add(ParentLine(p.EggParent.Text, p.EggParentItem));
        left.Children.Add(ParentLine("with " + p.Partner.Text, p.PartnerItem));
        var egg = $"Egg: {SpeciesFinder.NameOf(p.EggSpecies)}" + (wanted > 0 ? $", meets {p.ExpectedMet.ToString("0.0", CultureInfo.InvariantCulture)} of {wanted} wanted IVs on average" : "");
        var notes = Ui.Text(string.Join(". ", [egg, .. p.Notes.Except(shared)]) + ".", "tiny", "dimmer");
        notes.TextWrapping = TextWrapping.Wrap;
        left.Children.Add(notes);

        var right = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Top };
        var chance = Ui.Strong(Percent(p.GoalChance));
        chance.HorizontalAlignment = HorizontalAlignment.Right;
        var per = Ui.Tiny("per egg");
        per.HorizontalAlignment = HorizontalAlignment.Right;
        right.Children.Add(chance);
        right.Children.Add(per);
        Grid.SetColumn(right, 1);
        row.Children.Add(SpriteImages.WithIcon(_sprites, left, p.EggSpecies, VerticalAlignment.Top, keepSlot: true)); // V166-RL
        row.Children.Add(right);
        return row;
    }

    private static WrapPanel ParentLine(string text, string item)
    {
        var name = Ui.Text(text);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Avalonia.Thickness(0, 0, 8, 0);
        var line = new WrapPanel();
        line.Children.Add(name);
        // V146-9: a parent with nothing to hold gets an empty chip slot, so every pair row is the same height.
        var chip = new Border { Child = Ui.Tiny(item.Length > 0 ? "Hold " + item : ""), VerticalAlignment = VerticalAlignment.Center };
        chip.Classes.Add("chip");
        if (item.Length == 0)
        {
            chip.Classes.Add("ghost");
        }

        line.Children.Add(chip);
        return line;
    }

    internal static string Percent(double p) =>
        p <= 0 ? "0%" : p < 0.001 ? "under 0.1%" : (p * 100).ToString(p < 0.1 ? "0.0#" : "0.#", CultureInfo.InvariantCulture) + "%";

    private void Render()
    {
        RenderPairs();
        _result.Children.Clear();
        RankedTexts = [];
        if (_loadError is not null)
        {
            _result.Children.Add(Ui.Error(_loadError));
            return;
        }

        if (_loading)
        {
            _result.Children.Add(Ui.Loading("Reading your saves and the Vault..."));
            return;
        }

        if (_pool is null || _pool.Count == 0)
        {
            _result.Children.Add(Ui.EmptyState("Footprints", "No Pokémon yet",
                "Catch some Pokémon and save, or add files to the Vault, then come back. The tracker reads your saves and the Vault."));
            return;
        }

        if (_goal.IsEmpty)
        {
            _result.Children.Add(Ui.EmptyState("Footprints", "Set a goal",
                $"Pick a nature or the IVs you want above. {_pool.Count.ToString("N0", CultureInfo.InvariantCulture)} Pokémon from your saves and the Vault are ready to compare."));
            return;
        }

        var ranking = BreedingTracker.Rank(_goal, _pool, m => _read.GetValueOrDefault(m.Key));
        var meets = ranking.Candidates.Count(c => c.Meets);
        _result.Children.Add(Ui.StatRow(
            Ui.StatTile(meets.ToString(CultureInfo.InvariantCulture), meets == 1 ? "meets the whole goal" : "meet the whole goal"),
            Ui.StatTile(ranking.Candidates.Count.ToString(CultureInfo.InvariantCulture), "Pokémon compared"),
            Ui.StatTile(ranking.NobodyHas.Count.ToString(CultureInfo.InvariantCulture), "goal parts nobody has")));

        if (ranking.Candidates.Count == 0)
        {
            var who = _goal.Species > 0 ? $"no {SpeciesFinder.NameOf(_goal.Species)} family Pokémon or Ditto" : "no Gen 3 or later Pokémon";
            _result.Children.Add(Ui.EmptyState("MagnifyingGlass", "Nobody to compare",
                $"Your saves and the Vault hold {who} to compare with this goal. Catch one, or clear the species to compare every Pokémon."));
        }
        else
        {
            var rows = ranking.Candidates.Take(MaxRows).Select(c => (Control)Row(c)).ToList();
            if (ranking.Candidates.Count > MaxRows)
            {
                rows.Add(Ui.Small($"and {ranking.Candidates.Count - MaxRows} more further from the goal"));
            }

            RankedTexts = [.. ranking.Candidates.Take(MaxRows).Select(c => c.Mon.Text)];
            _result.Children.Add(Ui.PageSection("Closest first", [.. rows]));
        }

        if (ranking.NobodyHas.Count > 0)
        {
            var still = Ui.Text("None of these has: " + string.Join(", ", ranking.NobodyHas) + ". Catch or breed one in to carry it over.");
            still.TextWrapping = TextWrapping.Wrap;
            _result.Children.Add(Ui.PageSection("Still missing", still));
        }

        if (ranking.Skipped > 0)
        {
            _result.Children.Add(Ui.Hint($"{ranking.Skipped} {(ranking.Skipped == 1 ? "Pokémon is" : "Pokémon are")} not compared: Gen 1 and 2 Pokémon have no natures and 0-15 DVs, and a file that could not be read is left out."));
        }
    }

    private Grid Row(BreedingCandidate c)
    {
        // V143-4c: what is missing wraps under the stats at full width (a right column orphaned "wants 31"); the right
        // column keeps one short verdict on the name line, and 4 px above and below puts two-line rows 16 px apart.
        // V143-6: the species' box icon sits left of the text (C8 3 in V143-4: text-only rows).
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16, Margin = new Avalonia.Thickness(0, 4) };
        var left = new StackPanel { Spacing = 4 };
        var name = Ui.Text(c.Mon.Text);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        left.Children.Add(name);
        left.Children.Add(Ui.Text(c.Stats, "tiny", "dimmer"));
        if (!c.Meets)
        {
            var missing = Ui.Small("Missing: " + string.Join("; ", c.Missing));
            missing.TextWrapping = TextWrapping.Wrap;
            left.Children.Add(missing);
        }

        var right = c.Meets ? Ui.Strong("Meets the goal") : Ui.Small(c.Missing.Count == 1 ? "1 part to go" : $"{c.Missing.Count} parts to go");
        right.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(right, 1);
        // Top, not centred: with the stats and what is missing under the name, the icon sits beside the name.
        row.Children.Add(SpriteImages.WithIcon(_sprites, left, c.Mon.Species, VerticalAlignment.Top, keepSlot: true)); // V166-3: one text edge
        row.Children.Add(right);
        return row;
    }
}
