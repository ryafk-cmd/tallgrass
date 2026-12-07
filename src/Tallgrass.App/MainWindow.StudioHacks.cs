using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V114-8: hacks the Hack Studio finished, offered on Home (V200-14 step 2.6: the Hacks shelf heading and All games More). The button exists only when the Studio's
/// folder is beside this install and holds at least one hack whose patch checks out; a normal user never sees it.</summary>
public partial class MainWindow
{
    /// <summary>Where the Hack Studio leaves finished hacks (a test seam; null = none).</summary>
    internal string? StudioFolder { get; set; } = StudioHacks.DefaultFolder();

    internal StudioHackSet StudioSet { get; private set; } = StudioHackSet.None;

    /// <summary>The library's catalogue plus the Studio's hacks, so they are recognised by their patch and named on their page.</summary>
    internal HackCatalogue LibraryCatalogue() => HackCatalogue.ForLibrary(_libraryRoot).With(StudioHacks.Load(StudioFolder).Records);

    private void RefreshStudioHacks()
    {
        StudioSet = StudioHacks.Load(StudioFolder);
        ShowStudioHacks();
    }

    /// <summary>What the Studio hacks action adds ("" when there is nothing to add).</summary>
    internal string StudioHacksHintText => StudioSet.Hacks.Count == 0
        ? ""
        : "Finished in the Hack Studio, built on your own copy of the base game: "
          + string.Join(", ", StudioSet.Hacks.Select(h => h.Record.DisplayTitle)) + ".";

    /// <summary>V200-14 step 2.6: Home's "Studio hacks" (Hacks shelf heading and the All games More menu) shows only when there is one to add.</summary>
    internal void ShowStudioHacks()
    {
        var any = StudioSet.Hacks.Count > 0;
        StudioHacksMenuItem.IsVisible = any;
        Avalonia.Controls.ToolTip.SetTip(StudioHacksMenuItem, any ? StudioHacksHintText : null);
        if (_coverGrid is not null)
        {
            _coverGrid.StudioHacksButton.IsVisible = any;
            Avalonia.Controls.ToolTip.SetTip(_coverGrid.StudioHacksButton, any ? StudioHacksHintText : null);
        }
    }

    internal void OnStudioHacksClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CrashNet.SafeAsync(AddStudioHacksAsync);

    /// <summary>Patches every listed Studio hack onto its base game (checksum-checked, never forced) and reports one line each.
    /// Internal so tests can drive it without a click.</summary>
    internal async Task AddStudioHacksAsync()
    {
        var hacks = StudioSet.Hacks;
        if (hacks.Count == 0)
        {
            return;
        }

        ShowStatus("Adding Hack Studio hacks...");
        var catalogue = HackCatalogue.ForLibrary(_libraryRoot);
        var results = await Task.Run(() => hacks.Select(h => StudioHacks.Add(_libraryRoot, h, catalogue, BaseChooser ?? ChooseBaseOnUiThread)).ToList());
        foreach (var r in results)
        {
            AppDiagnostics.Log.Info("studio hack: " + r.Status + " " + r.Message);
        }

        if (results.Any(r => r.Status == HackPatchStatus.Patched))
        {
            (_controller, _) = LoadController();
            Home.BuildShelves();
        }

        ShowStatus(string.Join(" ", results.Select(r => r.Message)));
    }
}
