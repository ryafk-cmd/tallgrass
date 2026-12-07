using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V113-7: the Soul Link page. Pick two saved Nuzlocke runs, link their catches (suggested one-to-one by route, or by hand) and
/// see which partner to box for good when one side has fainted. It only reads the two runs' Nuzlocke files and writes its own pairing file
/// (<see cref="SoulLinkStore"/>); it never touches a game or a save. Off until the person switches it on.</summary>
internal sealed class SoulLinkView : StackPanel
{
    private readonly string _libraryRoot;
    private readonly Func<bool>? _isOn;
    private readonly Action<bool>? _setOn;
    private readonly SoulLinkStore _store;

    private readonly ToggleSwitch _on = new() { Content = "Use Soul Link", IsChecked = false };
    private readonly StackPanel _body = new() { Spacing = 0, IsVisible = false };
    private readonly ComboBox _runOne = new() { MinWidth = 280, PlaceholderText = "First run", [AutomationProperties.NameProperty] = "First run" };
    private readonly ComboBox _runTwo = new() { MinWidth = 280, PlaceholderText = "Second run", [AutomationProperties.NameProperty] = "Second run" };
    private readonly TextBlock _note = Ui.Text("");
    private readonly StackPanel _pairing = new() { Spacing = 0, IsVisible = false };
    private readonly TextBlock _notices = Ui.Strong("");
    private readonly ListBox _pairList = new() { MaxHeight = 200, [AutomationProperties.NameProperty] = "Linked pairs" };
    private readonly Button _unlink = new() { Content = "Unlink the selected pair", IsEnabled = false };
    private readonly ListBox _suggestionList = new() { MaxHeight = 160, [AutomationProperties.NameProperty] = "Suggested links" };
    private readonly Button _linkSuggestion = new() { Content = "Link the selected suggestion", IsEnabled = false };
    private readonly ComboBox _monOne = new() { MinWidth = 280, PlaceholderText = "A catch in the first run", [AutomationProperties.NameProperty] = "Catch in the first run" };
    private readonly ComboBox _monTwo = new() { MinWidth = 280, PlaceholderText = "A catch in the second run", [AutomationProperties.NameProperty] = "Catch in the second run" };
    private readonly Button _linkManual = new() { Content = "Link these two", IsEnabled = false };
    private readonly Button _end = new() { Content = "Stop linking these two runs" };
    private readonly StackPanel _confirmRow = new() { Spacing = 8, IsVisible = false };
    private readonly TextBlock _confirmText = Ui.Text("");
    private readonly Button _confirm = new() { Content = "Stop linking" };
    private readonly Button _cancel = new() { Content = "Cancel" };
    private readonly TextBlock _status = Ui.Text("");

    private IReadOnlyList<SoulLinkRun> _runs = [];
    private SoulLinkRun? _a;
    private SoulLinkRun? _b;
    private SoulLinkState? _link;
    private IReadOnlyList<SoulLinkSuggestion> _suggestions = [];
    private readonly Func<SoulLinkRunsMemory?>? _recall;
    private readonly Action<string, string>? _remember;
    private IReadOnlyList<NuzlockeMon> _candidatesA = [];
    private IReadOnlyList<NuzlockeMon> _candidatesB = [];

    public SoulLinkView(string libraryRoot, Func<bool>? isOn = null, Action<bool>? setOn = null,
        Func<SoulLinkRunsMemory?>? recall = null, Action<string, string>? remember = null)
    {
        _recall = recall;
        _remember = remember;
        _libraryRoot = libraryRoot;
        _isOn = isOn;
        _setOn = setOn;
        _store = new SoulLinkStore(libraryRoot);

        Spacing = 8;
        Children.Add(Ui.PageHeader("Soul Link",
            "Play two Nuzlocke runs together: link the catch from each run's route, and when one of a pair faints this page tells you to box the other for good. "
            + "It only reads the two runs' Nuzlocke notes and keeps its own pairing; your games and saves are never touched.", experimental: true));
        // LF3-1c: every part is a PageSection (h3 plus rows at the shared 8 px rhythm); _body and _pairing only stack them.
        // V134-3: a ToggleSwitch like the other switches on the Tools and Settings pages, with the long sentence as a hint under it.
        Children.Add(Ui.PageSection("Switch", _on, Ui.Hint("A faint in one run tells you to box the partner in the other.")));
        _on.IsChecked = _isOn?.Invoke() == true;

        _body.Children.Add(Ui.PageSection("The two runs", BuildRunTable(), _note));

        _pairing.Children.Add(Ui.PageSection("Linked pairs", _notices, Ui.Card(_pairList), _unlink));
        _pairing.Children.Add(Ui.PageSection("Suggested links",
            Ui.Hint("The same route in both runs, one catch each side. Nothing is linked until you confirm it."),
            Ui.Card(_suggestionList), _linkSuggestion));
        _confirmRow.Children.Add(_confirmText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_confirm);
        buttons.Children.Add(_cancel);
        _confirmRow.Children.Add(buttons);
        _pairing.Children.Add(Ui.PageSection("Link by hand",
            Ui.Hint("For two different games, or a route the list could not match."),
            _monOne, _monTwo, _linkManual, _end, _confirmRow));
        _body.Children.Add(_pairing);
        _status.Margin = new Thickness(0, 8, 0, 0);
        _body.Children.Add(_status);
        Children.Add(_body);

        _on.IsCheckedChanged += (_, _) => OnToggled();
        _runOne.SelectionChanged += (_, _) => Reload();
        _runTwo.SelectionChanged += (_, _) => Reload();
        _pairList.SelectionChanged += (_, _) => UpdateButtons();
        _suggestionList.SelectionChanged += (_, _) => UpdateButtons();
        _monOne.SelectionChanged += (_, _) => UpdateButtons();
        _monTwo.SelectionChanged += (_, _) => UpdateButtons();
        _unlink.Click += (_, _) => UnlinkSelected();
        _linkSuggestion.Click += (_, _) => LinkSuggestion();
        _linkManual.Click += (_, _) => LinkByHand();
        _end.Click += (_, _) => AskToEnd();
        _confirm.Click += (_, _) => ConfirmEnd();
        _cancel.Click += (_, _) => CancelEnd();

        ShowBody();
    }

    /// <summary>LF2-8: the two runs as two linked cards (run picker in each, the link glyph between), not two stacked dropdowns.</summary>
    private Grid BuildRunTable()
    {
        var link = Ui.Icon("LinkSimple", 32);
        link.VerticalAlignment = VerticalAlignment.Center;
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), ColumnSpacing = 16 };
        var right = RunCard("SECOND RUN", _runTwo);
        Grid.SetColumn(link, 1);
        Grid.SetColumn(right, 2);
        table.Children.Add(RunCard("FIRST RUN", _runOne));
        table.Children.Add(link);
        table.Children.Add(right);
        return table;
    }

    private static Border RunCard(string caption, ComboBox picker)
    {
        picker.MinWidth = 0;
        picker.HorizontalAlignment = HorizontalAlignment.Stretch;
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Ui.Icon("GameController", 20), Ui.Hint(caption) } };
        return Ui.Card(new StackPanel { Spacing = 12, Children = { head, picker } });
    }

    private void OnToggled()
    {
        _setOn?.Invoke(_on.IsChecked == true);
        ShowBody();
    }

    private void ShowBody()
    {
        _body.IsVisible = _on.IsChecked == true;
        if (!_body.IsVisible)
        {
            return;
        }

        _runs = SoulLink.Runs(_libraryRoot);
        var labels = _runs.Select(r => r.Label).ToList();
        _runOne.ItemsSource = labels;
        _runTwo.ItemsSource = labels;
        _status.Text = "";
        // V116-1: reopen on the last pair of runs; a run that is gone leaves the pickers empty.
        if (_recall?.Invoke() is { } last)
        {
            var one = _runs.ToList().FindIndex(r => string.Equals(r.GameId, last.RunA, StringComparison.Ordinal));
            var two = _runs.ToList().FindIndex(r => string.Equals(r.GameId, last.RunB, StringComparison.Ordinal));
            if (one >= 0 && two >= 0 && one != two)
            {
                _runOne.SelectedIndex = one;
                _runTwo.SelectedIndex = two;
            }
        }

        Reload();
        ApplyPreset();
    }

    private void Reload()
    {
        _status.Text = "";
        CancelEnd();
        _a = _b = null;
        _link = null;
        _suggestions = [];
        _candidatesA = _candidatesB = [];
        _pairing.IsVisible = false;
        _pairList.ItemsSource = _suggestionList.ItemsSource = _monOne.ItemsSource = _monTwo.ItemsSource = new List<string>();
        _notices.Text = "";

        if (_runs.Count == 0)
        {
            _note.Text = "No Nuzlocke run is saved yet. Turn Nuzlocke on in a game's pause menu and play a little, then come back.";
            return;
        }

        var one = Pick(_runOne);
        var two = Pick(_runTwo);
        if (one is null || two is null)
        {
            _note.Text = "Pick the two runs to link.";
            return;
        }

        if (SoulLink.Refusal(one.State, two.State) is { } refusal)
        {
            _note.Text = refusal;
            return;
        }

        if (_recall?.Invoke() is not { } last || last.RunA != one.GameId || last.RunB != two.GameId)
        {
            _remember?.Invoke(one.GameId, two.GameId);
        }

        _link = _store.Read(one.GameId, two.GameId, _ => _status.Text = "The saved pairing file for these two runs was damaged and has been set aside; the page starts with no pairs.");
        (_a, _b) = string.Equals(_link.RunA, one.GameId, StringComparison.Ordinal) ? (one, two) : (two, one);
        _pairing.IsVisible = true;
        RefreshPairing();
    }

    private SoulLinkRun? Pick(ComboBox box) => box.SelectedIndex >= 0 && box.SelectedIndex < _runs.Count ? _runs[box.SelectedIndex] : null;

    private void RefreshPairing()
    {
        if (_a is null || _b is null || _link is null)
        {
            return;
        }

        var notices = SoulLink.Notices(_link, _a.State, _b.State);
        _notices.Text = string.Join("  ", notices.Where(n => n.PartnerStillAlive).Select(n => n.Text));
        _note.Text = $"{_link.Pairs.Count} linked, {notices.Count} with a faint. Linked: {_a.Label} and {_b.Label}.";
        _pairList.ItemsSource = SoulLink.PairLines(_link, _a.State, _b.State).ToList();
        _suggestions = SoulLink.Suggest(_link, _a.State, _b.State);
        _suggestionList.ItemsSource = _suggestions.Select(s => $"{s.RouteLabel}: {s.MonA.SpeciesName} ({_a.Label}) + {s.MonB.SpeciesName} ({_b.Label})").ToList();
        _candidatesA = SoulLink.Candidates(_link, _a.State, sideA: true);
        _candidatesB = SoulLink.Candidates(_link, _b.State, sideA: false);
        _monOne.ItemsSource = _candidatesA.Select(m => SoulLink.MonLabel(m, _a.State)).ToList();
        _monTwo.ItemsSource = _candidatesB.Select(m => SoulLink.MonLabel(m, _b.State)).ToList();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _unlink.IsEnabled = _link is not null && _pairList.SelectedIndex >= 0 && _pairList.SelectedIndex < _link.Pairs.Count;
        _linkSuggestion.IsEnabled = _suggestionList.SelectedIndex >= 0 && _suggestionList.SelectedIndex < _suggestions.Count;
        _linkManual.IsEnabled = _monOne.SelectedIndex >= 0 && _monOne.SelectedIndex < _candidatesA.Count
            && _monTwo.SelectedIndex >= 0 && _monTwo.SelectedIndex < _candidatesB.Count;
    }

    /// <summary>Writes the pairing; false (and a status line) when the file cannot be written.</summary>
    private bool Save()
    {
        if (_link is null)
        {
            return false;
        }

        try
        {
            _store.Save(_link);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("the Soul Link pairing could not be saved", ex);
            _status.Text = "The pairing could not be saved. Nothing changed in your games; use Copy diagnostics in Settings if it repeats.";
            return false;
        }
    }

    internal void LinkSuggestion()
    {
        if (_link is null || _a is null || _b is null || _suggestionList.SelectedIndex < 0 || _suggestionList.SelectedIndex >= _suggestions.Count)
        {
            return;
        }

        var s = _suggestions[_suggestionList.SelectedIndex];
        Confirm(s.MonA.Id, s.MonB.Id, s.RouteLabel);
    }

    internal void LinkByHand()
    {
        if (_link is null || _monOne.SelectedIndex < 0 || _monOne.SelectedIndex >= _candidatesA.Count
            || _monTwo.SelectedIndex < 0 || _monTwo.SelectedIndex >= _candidatesB.Count)
        {
            return;
        }

        Confirm(_candidatesA[_monOne.SelectedIndex].Id, _candidatesB[_monTwo.SelectedIndex].Id, "");
    }

    private void Confirm(int monIdA, int monIdB, string route)
    {
        if (_link is null || _a is null || _b is null)
        {
            return;
        }

        if (SoulLink.Confirm(_link, _a.State, _b.State, monIdA, monIdB, route) is { } why)
        {
            _status.Text = why;
            return;
        }

        if (!Save())
        {
            _link.Pairs.RemoveAt(_link.Pairs.Count - 1);
            return;
        }

        _status.Text = "Linked.";
        RefreshPairing();
    }

    internal void UnlinkSelected()
    {
        if (_link is null || _pairList.SelectedIndex < 0 || _pairList.SelectedIndex >= _link.Pairs.Count)
        {
            return;
        }

        var pair = _link.Pairs[_pairList.SelectedIndex];
        SoulLink.Unlink(_link, pair.MonIdA, pair.MonIdB);
        if (!Save())
        {
            _link.Pairs.Add(pair);
            return;
        }

        _status.Text = "Unlinked.";
        RefreshPairing();
    }

    private void AskToEnd()
    {
        if (_a is null || _b is null)
        {
            return;
        }

        _confirmText.Text = $"Stop linking {_a.Label} and {_b.Label}? Their {_link?.Pairs.Count ?? 0} linked pairs are forgotten. Both Nuzlocke runs and your games stay as they are.";
        _confirmRow.IsVisible = true;
        _end.IsEnabled = false;
        _status.Text = "";
        _cancel.Focus();
    }

    private void CancelEnd()
    {
        _confirmRow.IsVisible = false;
        _end.IsEnabled = true;
    }

    internal void ConfirmEnd()
    {
        if (!_confirmRow.IsVisible || _a is null || _b is null)
        {
            return;
        }

        try
        {
            _store.End(_a.GameId, _b.GameId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("the Soul Link pairing could not be ended", ex);
            _status.Text = "The pairing could not be removed. Use Copy diagnostics in Settings if it repeats.";
            CancelEnd();
            return;
        }

        CancelEnd();
        Reload();
        _status.Text = "No longer linked.";
    }

    internal bool IsOn => _on.IsChecked == true;

    internal bool BodyVisible => _body.IsVisible;

    internal void SetOn(bool on) => _on.IsChecked = on;

    internal IReadOnlyList<string> RunLabels => _runOne.ItemsSource?.Cast<string>().ToList() ?? [];

    /// <summary>V200-14 step 2.3: opened from a game's page, that game's Nuzlocke run is the first side (the Player keys a run
    /// "&lt;map id&gt;-&lt;ROM file name&gt;"); a game with no run picks nothing.</summary>
    internal void PresetGame(LibraryEntry game)
    {
        _preset = game; // kept for when the switch is turned on
        if (_body.IsVisible)
        {
            ApplyPreset();
        }
    }

    private LibraryEntry? _preset;

    private void ApplyPreset()
    {
        if (_preset is not { } game)
        {
            return;
        }

        var suffix = "-" + Path.GetFileNameWithoutExtension(game.LibraryFileName);
        var index = _runs.ToList().FindIndex(r => r.GameId.EndsWith(suffix, StringComparison.Ordinal));
        if (index < 0)
        {
            return;
        }

        _runOne.SelectedIndex = index;
        if (_runTwo.SelectedIndex == index)
        {
            _runTwo.SelectedIndex = -1;
        }

        Reload();
    }

    /// <summary>The first side's run (empty when none is picked).</summary>
    internal string FirstRunLabel => Pick(_runOne)?.Label ?? "";

    internal void SelectRuns(int one, int two)
    {
        _runOne.SelectedIndex = one;
        _runTwo.SelectedIndex = two;
        Reload(); // SelectionChanged is raised later than a headless test reads
    }

    internal bool PairingVisible => _pairing.IsVisible;

    internal string NoteText => _note.Text ?? "";

    internal string NoticeText => _notices.Text ?? "";

    internal string StatusText => _status.Text ?? "";

    internal IReadOnlyList<string> PairLines => _pairList.ItemsSource?.Cast<string>().ToList() ?? [];

    internal IReadOnlyList<string> SuggestionLines => _suggestionList.ItemsSource?.Cast<string>().ToList() ?? [];

    internal IReadOnlyList<string> FirstCatches => _monOne.ItemsSource?.Cast<string>().ToList() ?? [];

    internal IReadOnlyList<string> SecondCatches => _monTwo.ItemsSource?.Cast<string>().ToList() ?? [];

    internal void SelectSuggestion(int index)
    {
        _suggestionList.SelectedIndex = index;
        UpdateButtons();
    }

    internal void SelectPair(int index)
    {
        _pairList.SelectedIndex = index;
        UpdateButtons();
    }

    internal void SelectCatches(int first, int second)
    {
        _monOne.SelectedIndex = first;
        _monTwo.SelectedIndex = second;
        UpdateButtons();
    }

    internal void AskEnd() => AskToEnd();

    internal void CancelEndAsk() => CancelEnd();

    internal bool Confirming => _confirmRow.IsVisible;

    internal string ConfirmText => _confirmRow.IsVisible ? _confirmText.Text ?? "" : "";

    internal bool CanUnlink => _unlink.IsEnabled;

    internal bool CanLinkSuggestion => _linkSuggestion.IsEnabled;

    internal bool CanLinkByHand => _linkManual.IsEnabled;

    internal IReadOnlyList<string> AllTexts => this.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    internal IReadOnlyList<Control> Focusables =>
        [.. this.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ComboBox or ListBox or CheckBox)];
}
