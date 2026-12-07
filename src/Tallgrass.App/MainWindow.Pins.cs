using Avalonia.Controls;
using Avalonia.Layout;
using Tallgrass.App.Theme;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V119-2: pinned games and the Ready badge. Both are Comfort features: with Classic play style (ComfortFeatures off) there is no
/// star, no badge, no Pinned row and no Pin menu item, and nothing is read from Shelves.json.</summary>
public partial class MainWindow
{
    internal bool PinsOn => Offered("pins");

    private PinStore Pins => new(_libraryRoot);

    /// <summary>Every <c>cores</c> folder from the app's folder up (installed: next to the app; dev checkout: the repo's), as the About page looks.</summary>
    private static List<string> CoreFolders()
    {
        var dirs = new List<string>();
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            dirs.Add(Path.Combine(dir.FullName, "cores"));
        }

        return dirs;
    }

    private GameReadiness ReadinessOf(LibraryEntry entry) => GameReadiness.For(entry, _libraryRoot, CoreFolders());

    private void ConfigureCardBadges(CoverGridView grid)
    {
        grid.PinnedOf = games =>
        {
            if (!PinsOn)
            {
                return [];
            }

            try
            {
                return Pins.PinnedEntries(games);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
            {
                AppDiagnostics.Log.Error("pinned games could not be read", ex);
                return [];
            }
        };
        // A card shows only "Ready" or a blocking reason: "No save yet" is a hint and the card's own saved line already says "not played yet".
        grid.ReadinessOf = entry => PinsOn && ReadinessOf(entry) is { State: not ReadinessState.NoSave } ready ? ready.Text : null;
    }

    /// <summary>The right-click menu of a cover card: Pin or Unpin and the shelf menu (when pins are on), the hack update items (hacks only),
    /// then "Remove from library..." (V179-2, always).</summary>
    private ContextMenu BuildCardMenu(LibraryEntry entry)
    {
        var items = new List<Control>();
        if (PinsOn)
        {
            var pin = new MenuItem { Header = IsPinned(entry) ? "Unpin" : "Pin to Home", Name = "CardPinItem" };
            pin.Click += (_, _) => TogglePin(entry);
            items.Add(pin);
            if (Home.BuildShelfMenu(entry) is { } shelfMenu)
            {
                items.Add(shelfMenu);
            }
        }

        if (entry.IsHack && entry.BaseSha256 is not null && BuildHackMenu(entry) is { } hack)
        {
            // BuildHackMenu sets ItemsSource, so its items are read from there (Items.Clear() throws on a bound menu); the hack menu is dropped.
            items.AddRange(hack.Items.OfType<Control>().ToList());
        }

        // V200-10 (Delta board target 2): changing a cover is one gesture away on the tile itself.
        var change = new MenuItem { Header = "Change cover...", Name = "CardChangeCoverItem" };
        change.Click += (_, _) => CrashNet.SafeAsync(async () => ShowStatus(await ChooseCoverAsync(entry, showGamePage: false)));
        items.Add(change);
        var folder = new MenuItem { Header = "Match art from a folder...", Name = "CardMatchArtItem" };
        folder.Click += (_, _) => CrashNet.SafeAsync(MatchArtFolderAsync);
        items.Add(folder);
        // the menu is built once per card, so Reset is always listed and says when there is nothing to reset
        var reset = new MenuItem { Header = "Reset cover", Name = "CardResetCoverItem" };
        reset.Click += (_, _) =>
        {
            var had = CustomCover.Exists(_libraryRoot, entry) || CustomArt.HasHero(_libraryRoot, entry);
            ResetCover(entry);
            ShowStatus(had ? "Cover reset: Tallgrass's own cover shows again." : "This game has no picture of yours to reset.");
        };
        items.Add(reset);

        items.Add(BuildRemoveItem(entry, "CardRemoveItem"));
        return new ContextMenu { ItemsSource = items };
    }

    private bool IsPinned(LibraryEntry entry)
    {
        try
        {
            return Pins.IsPinned(entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("pinned games could not be read", ex);
            return false;
        }
    }

    internal void TogglePin(LibraryEntry entry)
    {
        try
        {
            Pins.Toggle(entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NewerSchemaException or CorruptManifestException)
        {
            AppDiagnostics.Log.Error("pin could not be saved", ex);
            ShowStatus("Could not save the pin. See Settings > About > Copy diagnostics.");
            return;
        }

        _coverGrid?.Refresh();
        if (_gamePinButton is { } button && GameHub._gameHero?.Entry == entry)
        {
            SetPinButton(button, entry);
        }
    }

    private Button? _gamePinButton;

    private static void SetPinButton(Button button, bool pinned) =>
        button.Content = pinned ? "★ Pinned" : "☆ Pin";

    private void SetPinButton(Button button, LibraryEntry entry)
    {
        var pinned = IsPinned(entry);
        SetPinButton(button, pinned);
        Avalonia.Automation.AutomationProperties.SetName(button, pinned ? "Unpin this game" : "Pin this game to Home");
    }

    /// <summary>The Pin button for the Game page's button row, or null in Classic.</summary>
    internal Button? BuildGamePinButton(LibraryEntry entry)
    {
        _gamePinButton = null;
        if (!PinsOn || !FeatureCatalogue.GamePageHas("pins", entry))
        {
            return null;
        }

        var button = new Button { Name = "GamePinButton", VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Avalonia.Thickness(24, 0) };
        SetPinButton(button, entry);
        button.Click += (_, _) => TogglePin(entry);
        _gamePinButton = button;
        return button;
    }

    /// <summary>The Ready chip for the Game page's chip row, or null in Classic.</summary>
    internal Border? BuildReadyChip(LibraryEntry entry)
    {
        if (!PinsOn || !FeatureCatalogue.GamePageHas("ready-badge", entry))
        {
            return null;
        }

        var chip = new Border { Child = Ui.Tiny(ReadinessOf(entry).Text), Name = "GameReadyChip" };
        chip.Classes.Add("chip");
        return chip;
    }
}
