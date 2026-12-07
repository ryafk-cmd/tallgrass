using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V15-7: the Living Dex page. One summary line per generation and for the National Dex, then the rows of the chosen
/// scope (owned, caught but not held, missing). "Shiny only" and "Legal only" re-count from the already-read saves; nothing is
/// written. The strings come from <see cref="LivingDex"/> in Core.</summary>
internal sealed class LivingDexView : StackPanel
{
    private LivingDexInput? _input;
    private readonly ComboBox _scopePicker = new() { MinWidth = 200, [Avalonia.Automation.AutomationProperties.NameProperty] = "Show" };
    private readonly CheckBox _shiny = new() { Content = "Shiny only" };
    private readonly CheckBox _legal = new() { Content = "Legal only" };
    private readonly CheckBox _missing = new() { Content = "Hide owned" };
    private readonly StackPanel _summary = new() { Spacing = 12 };
    private readonly StackPanel _rows = new() { Spacing = 0 };
    private readonly bool _plannerOn;
    private readonly string _libraryRoot;
    private WantListPanel? _want;
    private readonly IReadOnlyList<DexPlannerGame> _plannerGames;
    private readonly DexPlannerPanel _planner = new();
    private readonly ToggleSwitch _showHow = new() { Name = "DexShowHow", IsChecked = false, OnContent = "Show how to get them", OffContent = "Show how to get them" };
    private readonly ToggleButton _countsChip = new() { Content = "Counts", Name = "DexModeCounts" };
    private readonly ToggleButton _planChip = new() { Content = "Plan", Name = "DexModePlan" };
    private readonly ToggleButton _findChip = new() { Content = "Find", Name = "DexModeFind" };
    private SpeciesFinderPanel? _finder;
    private Border? _progressSection;
    private Border? _showSection;
    private Border? _rowsSection;
    private DexMode _mode;
    private bool _building;
    private int _planId;

    public LivingDexView(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<byte[], PKHeX.Core.SaveFile?>? loadSave = null, Action<string>? log = null,
        bool planner = false)
    {
        Spacing = 8;
        _plannerOn = planner;
        _libraryRoot = libraryRoot;
        _plannerGames = planner ? DexPlanner.Games(games) : [];
        Children.Add(Ui.PageHeader("Living Dex",
            "Which Pokémon you hold right now across your saves and the Vault. Caught-but-gone means a game's Pokédex has it but no Pokémon is held. Nothing here changes a save."));

        // Review L9: reading every save and running legality is slow on a big library, so it happens off the UI thread.
        var loading = Ui.Loading("Loading...");
        Children.Add(loading);
        Ready = LoadAsync(libraryRoot, games, loadSave, log, loading);
    }

    /// <summary>Completes (on the UI thread) once the page shows its numbers or the reason it cannot.</summary>
    internal Task Ready { get; }

    private async Task LoadAsync(string libraryRoot, IReadOnlyList<LibraryEntry> games, Func<byte[], PKHeX.Core.SaveFile?>? loadSave, Action<string>? log, TextBlock loading)
    {
        try
        {
            _input = await Task.Run(() => LivingDexService.Load(libraryRoot, LivingDexService.Games(libraryRoot, games), loadSave, log));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or InvalidDataException or NewerSchemaException)
        {
            AppDiagnostics.Log.Error("the Living Dex could not be read", ex);
            Children.Remove(loading);
            Children.Add(new TextBlock { Text = "The Living Dex could not be read. Your saves and games are untouched; leave this page and open it again, and use Copy diagnostics in Settings if it repeats.", TextWrapping = TextWrapping.Wrap });
            return;
        }

        Children.Remove(loading);
        if (_input.Holdings.Count == 0 && _input.Caught.Count == 0)
        {
            Children.Add(Ui.EmptyCard("SquaresFour", "Nothing to count yet", "Play a game once and save in it (or add a Pokémon to the Vault), then come back.", "Go to Home", AppPage.Home));
            return;
        }

        // V146-5: "Forms" rides on the same Comfort switch as the planner, after National.
        _scopePicker.ItemsSource = _plannerOn ? [.. LivingDex.Scopes.Select(s => s.Name), DexForms.ScopeName] : LivingDex.Scopes.Select(s => s.Name).ToList();
        _scopePicker.SelectedIndex = LivingDex.Scopes.Count - 1;
        var bar = new WrapPanel();
        foreach (var control in new Control[] { _scopePicker, _shiny, _legal, _missing })
        {
            control.Margin = new Thickness(0, 0, 12, 0);
            bar.Children.Add(control);
        }

        _scopePicker.SelectionChanged += (_, _) => Rebuild();
        _shiny.IsCheckedChanged += (_, _) => Rebuild();
        _legal.IsCheckedChanged += (_, _) => Rebuild();
        _missing.IsCheckedChanged += (_, _) => Rebuild();
        // LF3-1a: the shared page layout: progress, the filters and the rows are three sections.
        _progressSection = Ui.PageSection("Progress", _summary);
        _rowsSection = Ui.PageSection("Pokemon", _rows);
        if (_plannerOn)
        {
            Children.Add(ModeBar());
            _showHow.IsVisible = false;
            _showHow.IsCheckedChanged += (_, _) => RebuildPlan();
            _planner.ReasonsWanted += RebuildPlan;
            bar.Children.Add(_showHow);
        }

        _showSection = Ui.PageSection("Show", bar);
        Children.Add(_progressSection);
        Children.Add(_showSection);
        if (_plannerOn)
        {
            // V142-3: the want list rides on the same Comfort switch as the planner; it sits above the long Pokemon list.
            var input = _input;
            _want = new WantListPanel(_libraryRoot, () => LivingDex.National(LivingDex.Build(input)), log: log);
            _want.Changed += Rebuild;
            Children.Add(_want);
        }

        Children.Add(_rowsSection);
        if (_plannerOn)
        {
            _planner.IsVisible = false;
            Children.Add(_planner);
            // V141-3b: "Where do I find it?" rides on the planner's Comfort switch; "you have it in" is the National row's own list.
            var input = _input;
            var held = new Lazy<Dictionary<int, IReadOnlyList<string>>>(() => LivingDex.National(LivingDex.Build(input, false, false)).Rows
                .Where(r => r.State == DexState.Owned).ToDictionary(r => r.Species, r => r.Where));
            _finder = new SpeciesFinderPanel(_plannerGames, species => held.Value.GetValueOrDefault(species) ?? []) { IsVisible = false };
            Children.Add(_finder);
        }

        Rebuild();
    }

    private void Rebuild()
    {
        if (_input is null)
        {
            return;
        }

        var reports = LivingDex.Build(_input, _shiny.IsChecked == true, _legal.IsChecked == true);
        var formsPicked = FormsPicked;
        var scope = _scopePicker.SelectedIndex >= 0 && _scopePicker.SelectedIndex < reports.Count ? reports[_scopePicker.SelectedIndex] : reports[^1];
        _summary.Children.Clear();
        _rows.Children.Clear();
        foreach (var r in reports)
        {
            _summary.Children.Add(Ui.ProgressRow(r.Summary, r.Scope.Total <= 0 ? 0 : (double)r.Owned / r.Scope.Total, !formsPicked && ReferenceEquals(r, scope)));
        }

        var forms = _plannerOn ? DexForms.Build(_input, _shiny.IsChecked == true, _legal.IsChecked == true) : null;
        if (forms is not null)
        {
            _summary.Children.Add(Ui.ProgressRow(forms.Summary, forms.Total <= 0 ? 0 : (double)forms.Owned / forms.Total, formsPicked));
        }

        if (formsPicked && forms is not null)
        {
            _rows.Children.Add(Ui.Text(DexForms.Note, "dim"));
            foreach (var species in forms.Rows.GroupBy(r => r.Form.Species))
            {
                if (_missing.IsChecked != true || species.Any(r => !r.Owned))
                {
                    _rows.Children.Add(FormGroup([.. species]));
                }
            }
        }
        else
        {
            foreach (var row in scope.Rows.Where(r => _missing.IsChecked != true || r.State != DexState.Owned))
            {
                var text = _want?.Wants(row.Species) == true ? row.Text + " - wanted" : row.Text;
                _rows.Children.Add(row.State == DexState.Owned ? Ui.Text(text) : Ui.Text(text, "dim"));
            }
        }

        if (_mode == DexMode.Plan)
        {
            RebuildPlan();
        }
    }

    private enum DexMode
    {
        Counts,
        Plan,
        Find,
    }

    private ToggleButton ChipOf(DexMode mode) => mode switch { DexMode.Plan => _planChip, DexMode.Find => _findChip, _ => _countsChip };

    /// <summary>Counts | Plan | Find: three chips, one always lit. Plan and Find are Comfort features (the page is built with planner true only then).</summary>
    private StackPanel ModeBar()
    {
        foreach (var chip in new[] { _countsChip, _planChip, _findChip })
        {
            chip.Classes.Add("dexchip");
            chip.Height = 40;
            chip.Padding = new Thickness(16, 0);
            chip.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            chip.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center;
        }

        _countsChip.IsCheckedChanged += (_, _) => OnChip(DexMode.Counts);
        _planChip.IsCheckedChanged += (_, _) => OnChip(DexMode.Plan);
        _findChip.IsCheckedChanged += (_, _) => OnChip(DexMode.Find);
        _building = true;
        _countsChip.IsChecked = true;
        _building = false;
        var bar = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        bar.Children.Add(_countsChip);
        bar.Children.Add(_planChip);
        bar.Children.Add(_findChip);
        return bar;
    }

    private void OnChip(DexMode mode)
    {
        if (_building)
        {
            return;
        }

        var chip = ChipOf(mode);
        if (chip.IsChecked != true)
        {
            // A chip is a choice, not a switch: pressing the lit one keeps it lit.
            if (_mode == mode)
            {
                _building = true;
                chip.IsChecked = true;
                _building = false;
            }

            return;
        }

        _building = true;
        foreach (var other in new[] { DexMode.Counts, DexMode.Plan, DexMode.Find }.Where(m => m != mode))
        {
            ChipOf(other).IsChecked = false;
        }

        _building = false;
        SetMode(mode);
    }

    private void SetMode(DexMode mode)
    {
        _mode = mode;
        var plan = mode == DexMode.Plan;
        _progressSection!.IsVisible = mode == DexMode.Counts;
        _rowsSection!.IsVisible = mode == DexMode.Counts;
        if (_want is not null)
        {
            _want.IsVisible = mode == DexMode.Counts;
        }
        _showSection!.IsVisible = mode != DexMode.Find;
        _missing.IsVisible = !plan;
        _showHow.IsVisible = plan;
        _planner.IsVisible = plan;
        _finder!.IsVisible = mode == DexMode.Find;
        if (plan)
        {
            RebuildPlan();
        }
    }

    private void RebuildPlan()
    {
        PlanReady = RebuildPlanAsync();
    }

    /// <summary>The plan is worked out off the UI thread (PKHeX encounter data for every missing Pokemon and game); an answer that arrives
    /// after a newer request is dropped.</summary>
    private async Task RebuildPlanAsync()
    {
        if (_input is null)
        {
            return;
        }

        var id = ++_planId;
        var input = _input;
        var shiny = _shiny.IsChecked == true;
        var legal = _legal.IsChecked == true;
        var showAll = _showHow.IsChecked == true;
        var reveal = showAll || _planner.AnyOpen;
        var scope = _scopePicker.SelectedIndex >= 0 && _scopePicker.SelectedIndex < LivingDex.Scopes.Count ? LivingDex.Scopes[_scopePicker.SelectedIndex] : null;
        _planner.ShowWorking();
        try
        {
            var plan = await Task.Run(() => DexPlanner.Plan(input, _plannerGames, scope, shiny, legal, reveal, () => id != _planId));
            if (id == _planId)
            {
                _planner.Render(plan, _plannerGames.Count > 0, showAll);
            }
        }
        catch (OperationCanceledException)
        {
            // a newer request replaced this one
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log.Error("the Dex planner could not be worked out", ex);
            if (id == _planId)
            {
                _planner.ShowError();
            }
        }
    }

    /// <summary>Completes once the Plan half shows its numbers (or the reason it cannot).</summary>
    internal Task PlanReady { get; private set; } = Task.CompletedTask;

    internal bool PlannerOffered => _countsChip.Parent is not null;

    internal DexPlannerPanel Planner => _planner;

    internal bool PlanShown => _mode == DexMode.Plan;

    internal SpeciesFinderPanel? Finder => _finder;

    /// <summary>V142-3: the Want list section, null when Comfort features are off.</summary>
    internal WantListPanel? Want => _want;

    internal bool FindShown => _mode == DexMode.Find;

    /// <summary>Test seam: the Counts | Plan chip.</summary>
    internal void ChooseMode(bool plan) => (plan ? _planChip : _countsChip).IsChecked = true;

    /// <summary>Test seam: the Find chip.</summary>
    internal void ChooseFind() => _findChip.IsChecked = true;

    /// <summary>Test seam: whether the Counts sections (progress, Show, rows) are on screen.</summary>
    internal bool CountsShown => _progressSection?.IsVisible == true && _rowsSection?.IsVisible == true;

    internal void SetShowHow(bool on) => _showHow.IsChecked = on;

    internal IReadOnlyList<string> SummaryLines => _summary.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal IReadOnlyList<string> RowLines => _rows.Children.OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    /// <summary>V146-5 test seam: each Forms species group's texts (heading, chips, detail lines), in order.</summary>
    internal IReadOnlyList<IReadOnlyList<string>> FormGroups =>
        [.. _rows.Children.OfType<Border>().Select(g => (IReadOnlyList<string>)[.. g.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")])];

    /// <summary>V146-5: one species on the Forms list: heading, a chip per form (owned ones carry the accent edge), then one line per
    /// shared answer, so Unown's 28 forms take four lines, not 28 copies of the same game list.</summary>
    private static Border FormGroup(IReadOnlyList<FormRow> species)
    {
        var chips = new WrapPanel();
        foreach (var row in species)
        {
            var chip = Ui.WithMargin(new Border { Child = row.Owned ? Ui.Tiny(row.Form.FormName) : Ui.Text(row.Form.FormName, "tiny", "dim") }, 0, 0, 8, 4);
            chip.Classes.Add("chip");
            if (row.Owned)
            {
                chip.Classes.Add("owned");
            }

            chips.Children.Add(chip);
        }

        var group = new StackPanel { Spacing = 4 };
        group.Children.Add(Ui.Strong(DexForms.Heading(species)));
        group.Children.Add(chips);
        foreach (var line in DexForms.WhereLines(species))
        {
            var text = Ui.Text(line, "dim");
            text.TextWrapping = TextWrapping.Wrap;
            group.Children.Add(text);
        }

        // V146-6 (LF round 24, C2/C7 2): each species sits in its own edged tile, so ~25 blocks read as a list, not one run of text.
        var tile = Ui.WithMargin(new Border { Child = group }, 0, 8, 0, 0);
        tile.Classes.Add("tile");
        tile.Classes.Add("group");
        return tile;
    }

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal void SetFilters(bool shiny, bool legal, bool hideOwned)
    {
        _shiny.IsChecked = shiny;
        _legal.IsChecked = legal;
        _missing.IsChecked = hideOwned;
    }

    internal void PickScope(int index) => _scopePicker.SelectedIndex = index;

    /// <summary>V146-5: the "Forms" entry (after National) is picked; only offered with Comfort features on.</summary>
    internal bool FormsPicked => _plannerOn && _scopePicker.SelectedIndex == LivingDex.Scopes.Count;
}
