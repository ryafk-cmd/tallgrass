using Avalonia.Controls;
using Avalonia.Input;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V119-5: Quick jump. Ctrl+K (or Y on a controller) opens one search plate over the window; it finds games, pages, settings and
/// Vault Pokemon and goes there. A Comfort feature: with Classic play style (ComfortFeatures off) neither Ctrl+K nor Y does anything.</summary>
public partial class MainWindow
{
    private QuickJumpView? _quickJump;

    internal bool IsQuickJumpOpen => _quickJump is not null;

    internal QuickJumpView? QuickJump => _quickJump;

    /// <summary>Opens the plate. False when Classic play style is on or the TV screen is showing (it has its own controls).</summary>
    internal bool OpenQuickJump()
    {
        if (_quickJump is not null)
        {
            return true;
        }

        var comfort = Offered("quick-jump");
        if (!comfort || _tvView is not null)
        {
            return false;
        }

        var entries = AllEntries();
        var vault = new List<VaultEntry>();
        try
        {
            vault.AddRange(new VaultStore(_libraryRoot).ReadIndex().Entries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // No readable Vault index: Quick jump simply lists no Vault Pokemon.
        }

        var index = QuickJumpIndex.Build(entries, e => LibraryCards.ConsoleLabel(e.System), vault,
            id => PageOffered(id, _shell.PageOffered(PageOf(id)), entries) && Offered(id), // V200-6: an Extra page (Prints, Pokewalker, Soul Link...) only while its Extra is on
            SettingRowOffered); // V200-25a review: a hidden Settings row is no Quick jump hit (Settings search drops it too)
        _quickJump = new QuickJumpView(index, OpenQuickJumpItem);
        QuickJumpPlate.Children.Clear();
        QuickJumpPlate.Children.Add(_quickJump);
        QuickJumpHost.IsVisible = true;
        _quickJump.FocusBox();
        return true;
    }

    internal void CloseQuickJump()
    {
        if (_quickJump is null)
        {
            return;
        }

        _quickJump = null;
        QuickJumpPlate.Children.Clear();
        QuickJumpHost.IsVisible = false;
    }

    private void OnQuickJumpScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        CloseQuickJump();
        e.Handled = true;
    }

    /// <summary>Keys while the plate is open (and Ctrl+K to open it). Typing is left alone so it reaches the search box.</summary>
    private bool QuickJumpKey(KeyEventArgs e)
    {
        if (e.Key == Key.K && e.KeyModifiers == KeyModifiers.Control)
        {
            return OpenQuickJump();
        }

        if (_quickJump is not { } view)
        {
            return false;
        }

        switch (e.Key)
        {
            case Key.Down:
                view.Step(1);
                return true;
            case Key.Up:
                view.Step(-1);
                return true;
            case Key.Enter or Key.Return:
                view.OpenSelected();
                return true;
            case Key.Escape:
                CloseQuickJump();
                return true;
            case Key.Tab:
                view.CycleFilter(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The controller while the plate is open: D-pad up and down choose, A opens, B closes, the shoulders change the group. True when
    /// the action was Quick jump's (including Y, which opens the plate).</summary>
    private bool QuickJumpApply(NavAction action)
    {
        if (_quickJump is not { } view)
        {
            return action == NavAction.Search && OpenQuickJump();
        }

        switch (action)
        {
            case NavAction.Up:
                view.Step(-1);
                break;
            case NavAction.Down:
                view.Step(1);
                break;
            case NavAction.Accept:
                view.OpenSelected();
                break;
            case NavAction.Back or NavAction.Search:
                CloseQuickJump();
                break;
            case NavAction.PreviousHub:
                view.CycleFilter(-1);
                break;
            case NavAction.NextHub:
                view.CycleFilter(1);
                break;
        }

        return true;
    }

    private void OpenQuickJumpItem(QuickJumpItem item)
    {
        CloseQuickJump();
        switch (item.Kind)
        {
            case QuickJumpKind.Game:
                Navigate(AppPage.Home);
                if (AllEntries().FirstOrDefault(e => e.LibraryFileName == item.Key) is { } entry)
                {
                    if (_coverGrid is not null)
                    {
                        _coverGrid.SelectEntry(entry);
                    }
                    else
                    {
                        _controller.Select(entry);
                        ShowGameDetails(entry, bringIntoView: true);
                    }
                }

                break;
            case QuickJumpKind.Page:
                OpenQuickJumpPage(PageOf(item.Key), item.Title);
                break;
            case QuickJumpKind.Setting:
                Navigate(AppPage.Settings);
                SettingsSearchBox.Text = item.Title;
                break;
            default:
                Navigate(AppPage.Vault);
                break;
        }
    }

    /// <summary>V200-14 step 2.7 (migration table, "Quick jump page ids"): a Game hub sub-page opens with the last opened game (the one
    /// the current sub-page came from, else the open game page), so Back returns to that game. With no game, a page that lived under
    /// Tools lands on Home's game picker with a hint; the Pokémon-area ones (Journal, Transfer...) open as before.</summary>
    private void OpenQuickJumpPage(AppPage page, string title)
    {
        if (ShellNavigator.UnderGameHub(page) && (_shell.HubGame ?? GamePageEntry) is { } game)
        {
            OpenFromGame(game, page);
        }
        else if (ShellNavigator.UnderGameHub(page) && ShellNavigator.HubOf(page) == AppPage.Home)
        {
            Navigate(AppPage.Home);
            ShowStatus($"Pick a game, then open {title} from its page.");
        }
        else
        {
            Navigate(page);
        }
    }

    /// <summary>V144-1: a page row is offered only when Navigate would open it (Comfort pages need Comfort play style; Pokewalker needs
    /// a HeartGold or SoulSilver game).</summary>
    internal static bool PageOffered(string id, bool comfort, IEnumerable<LibraryEntry> entries) =>
        (comfort || !ShellNavigator.ComfortOnly(PageOf(id))) && (id != "pokewalker" || entries.Any(PokewalkerService.AppliesTo));

    private static AppPage PageOf(string id) => QuickJumpIndex.PageId(id) switch
    {
        "hub:home" => AppPage.Home,
        "hub:pokemon" => AppPage.Pokemon,
        "hub:settings" => AppPage.Settings,
        "journal" => AppPage.Journal,
        "vault" => AppPage.Vault,
        "living-dex" => AppPage.LivingDex,
        "trainer-card" => AppPage.TrainerCard,
        "team-builder" => AppPage.TeamBuilder,
        "event-gallery" => AppPage.EventGallery,
        "transfer" => AppPage.Transfer,
        "screenshot-gallery" => AppPage.Screenshots,
        "year-in-review" => AppPage.Year,
        "save-compare" => AppPage.SaveCompare,
        "item-finder" => AppPage.ItemFinder,
        "breeding-tracker" => AppPage.Breeding,
        "vault-duplicates" => AppPage.Duplicates,
        "pokemon-compare" => AppPage.PokemonCompare,
        "box-tidy" => AppPage.BoxTidy,
        "evolve-ready" => AppPage.Evolve,
        "friendship-tracker" => AppPage.Friendship,
        "ev-planner" => AppPage.EvPlanner,
        "ball-tracker" => AppPage.Balls,
        "link-room" => AppPage.LinkRoom,
        "prints" => AppPage.Prints,
        "soul-link" => AppPage.SoulLink,
        "run-recipes" => AppPage.RunRecipes,
        "couch-tournament" => AppPage.Tournament,
        "library-care" => AppPage.LibraryCare,
        "profiles" => AppPage.Profiles,
        "pokewalker" => AppPage.Pokewalker,
        _ => AppPage.Home,
    };
}
