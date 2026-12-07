using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V142-3: the Want list section of the Living Dex (Comfort, want-list). Type a name or number, press a match to add it; a lit
/// pill is on the list and pressing it takes it off. Every change is saved to want-list.json in the library at once. "Export have and want
/// list" writes a CSV and a text file to the library's Exports folder (<see cref="HaveWantExport"/>). Nothing is uploaded.</summary>
internal sealed class WantListPanel : StackPanel
{
    private readonly string _libraryRoot;
    private readonly Func<DexScopeReport> _national;
    private readonly Func<DateTimeOffset> _now;
    private readonly WantList _list;
    private readonly TextBox _box = new()
    {
        Name = "WantBox",
        PlaceholderText = "Add a Pokémon: name or number",
        MaxLength = 24,
        MinWidth = 280,
        [Avalonia.Automation.AutomationProperties.NameProperty] = "Add a Pokémon to the want list",
    };

    private readonly WrapPanel _matches = new() { Name = "WantMatches", ItemSpacing = 8, LineSpacing = 8 };
    private readonly WrapPanel _wanted = new() { Name = "WantPills", ItemSpacing = 8, LineSpacing = 8 };
    private readonly TextBlock _empty = Ui.Text("Nothing on the list yet.", "dim");
    private readonly Button _export = new() { Content = "Export have and want list", Name = "WantExportButton" };
    private readonly Button _sheet = new() { Content = "Make a printable sheet", Name = "DexSheetButton" };
    private readonly TextBlock _note = Ui.Text("", "dim");

    public WantListPanel(string libraryRoot, Func<DexScopeReport> national, Func<DateTimeOffset>? now = null, Action<string>? log = null)
    {
        Spacing = 8;
        _libraryRoot = libraryRoot;
        _national = national;
        _now = now ?? (() => DateTimeOffset.Now);
        _list = WantList.Load(libraryRoot, log);
        _note.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _note.IsVisible = false;
        _export.HorizontalAlignment = HorizontalAlignment.Left;
        Avalonia.Automation.AutomationProperties.SetName(_export, "Export have and want list");
        ToolTip.SetTip(_export, "Write what you hold and what you want to a spreadsheet file and a text file in your library's Exports folder, to send to a trade partner. Nothing is uploaded.");
        _export.Click += (_, _) => Export();
        Avalonia.Automation.AutomationProperties.SetName(_sheet, "Make a printable Living Dex sheet");
        ToolTip.SetTip(_sheet, "Write one page with a tick box for every Pokémon, by generation, with what you hold and want marked, and open it in your browser to print. Nothing is uploaded.");
        _sheet.Click += (_, _) => MakeSheet();
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        actions.Children.Add(_export);
        actions.Children.Add(_sheet);
        var intro = Ui.Text("Mark the Pokémon you are after. The export lists what you hold and what you want, for a trade partner; the printable sheet is a tick list of every Pokémon. Kept in your library; nothing is uploaded.", "dim");
        intro.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        Children.Add(Ui.PageSection("Want list", intro, _box, _matches, _wanted, _empty, actions, _note));
        if (_list.Unreadable)
        {
            ShowNote("The saved want list could not be read, so it starts empty. The old file is kept beside it as want-list.json.unreadable when you add one.");
        }

        _box.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                Search();
            }
        };
        _box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _matches.Children.FirstOrDefault() is ToggleButton first)
            {
                Add((int)first.Tag!);
                e.Handled = true;
            }
        };
        Search();
        RenderWanted();
    }

    /// <summary>Raised after the list changed and was saved, so the Living Dex rows can mark the wanted ones.</summary>
    public event Action? Changed;

    internal bool Wants(int species) => _list.Contains(species);

    private void Search()
    {
        _matches.Children.Clear();
        var typed = (_box.Text ?? "").Trim();
        var exact = SpeciesFinder.Resolve(typed);
        var found = SpeciesFinder.Suggest(typed, 6).ToList();
        if (exact > 0)
        {
            found.Remove(exact);
            found.Insert(0, exact);
        }

        foreach (var species in found.Where(s => !_list.Contains(s)))
        {
            var chip = Chip(species, "Plus", false);
            chip.Name = "WantMatch";
            ToolTip.SetTip(chip, $"Add {WantList.Name(species)} to the want list");
            chip.Click += (_, _) => Add(species);
            _matches.Children.Add(chip);
        }

        _matches.IsVisible = _matches.Children.Count > 0;
    }

    private void RenderWanted()
    {
        _wanted.Children.Clear();
        foreach (var species in _list.Species)
        {
            var chip = Chip(species, "X", true);
            chip.Name = "WantPill";
            ToolTip.SetTip(chip, $"Take {WantList.Name(species)} off the want list");
            chip.Click += (_, _) => Remove(species);
            _wanted.Children.Add(chip);
        }

        _wanted.IsVisible = _wanted.Children.Count > 0;
        _empty.IsVisible = !_wanted.IsVisible;
    }

    /// <summary>A 32 px pill like the Living Dex's Counts | Plan | Find chips: the name, then a plus (add) or a cross (take off).</summary>
    private static ToggleButton Chip(int species, string icon, bool lit)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(new TextBlock { Text = WantList.Label(species), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(Ui.Icon(icon, 12));
        var chip = new ToggleButton { Content = content, Tag = species, Height = 32, Padding = new Thickness(12, 0), IsChecked = lit };
        chip.Classes.Add("chip");
        chip.Classes.Add("dexchip");
        chip.VerticalContentAlignment = VerticalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(chip, WantList.Label(species));
        return chip;
    }

    private void Add(int species)
    {
        if (_list.Add(species))
        {
            Save();
        }

        _box.Text = "";
    }

    private void Remove(int species)
    {
        if (_list.Remove(species))
        {
            Save();
        }

        Search();
    }

    private void Save()
    {
        try
        {
            _list.Save(_libraryRoot);
            _note.IsVisible = false; // an old problem or export answer no longer describes the list
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.Log.Error("the want list could not be saved", ex);
            ShowNote($"The want list could not be saved ({ex.Message}). Check that the library folder is not read-only and has free space.");
        }

        RenderWanted();
        Changed?.Invoke();
    }

    private void Export()
    {
        var result = HaveWantExport.Export(_libraryRoot, _national(), _list, _now());
        // As on the Vault page: the answer names the files, not the whole path.
        ShowNote(result.CsvFile is null
            ? result.Message
            : result.Message.Replace($" to {Path.ChangeExtension(result.CsvFile, null)}.csv and .txt.",
                $". Saved as {Path.GetFileName(result.CsvFile)} and {Path.GetFileName(result.TextFile)} in the library's Exports folder.", StringComparison.Ordinal));
    }

    /// <summary>V143-3: writes the printable sheet (<see cref="DexSheet"/>) and opens it in the player's browser to print.</summary>
    private void MakeSheet()
    {
        var result = DexSheet.Export(_libraryRoot, _national(), _list, _now());
        if (result.File is null)
        {
            ShowNote(result.Message);
            return;
        }

        try
        {
            OpenFile(result.File);
            ShowNote(result.Message.Replace("Open it in your browser and print it.", "It opened in your browser: press Ctrl+P there to print.", StringComparison.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppDiagnostics.Log.Error("the printable sheet could not be opened", ex);
            ShowNote(result.Message.Replace("Open it in your browser", "It could not be opened here; open it from that folder in your browser", StringComparison.Ordinal));
        }
    }

    /// <summary>Opens a written file with the program Windows uses for it (the browser for .html). Tests replace it.</summary>
    internal Action<string> OpenFile { get; set; } = path =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    private void ShowNote(string text)
    {
        _note.Text = text;
        _note.IsVisible = true;
    }

    // ---- test hooks ----

    internal void Type(string text) => _box.Text = text;

    internal IReadOnlyList<string> Matches => [.. _matches.Children.OfType<ToggleButton>().Select(Label)];

    internal IReadOnlyList<string> Wanted => [.. _wanted.Children.OfType<ToggleButton>().Select(Label)];

    internal void PressMatch(int index) => _matches.Children.OfType<ToggleButton>().ElementAt(index).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    internal void PressWanted(int index) => _wanted.Children.OfType<ToggleButton>().ElementAt(index).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    internal void PressExport() => Export();

    internal void PressSheet() => _sheet.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    internal string Note => _note.IsVisible ? _note.Text ?? "" : "";

    private static string Label(ToggleButton chip) => chip.Tag is int species ? WantList.Label(species) : "";

    internal bool Shown => this.GetVisualParent() is not null && IsVisible;
}
