using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;
using static Tallgrass.App.Tests.MainWindowComfortSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V200-6 test 11: the switch diet in the real window. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowExtrasTests : HeadlessTestBase
{
    [Fact]
    public async Task SwitchDietNewLibraryHasNoPlayStyleCardAndSettingsShowsOneExtrasListWithTurnAllOn()
    {
        await Session.Dispatch(() =>
        {
            // A brand-new library with a game: no "How do you like to play?" card.
            var library = NewLibraryWithOneRedGame();
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.DoesNotContain("How do you like to play?", window.HomeCardLines);

            // Settings > Play: one Extras list, every Extra listed once and off, the old play-style and helper rows hidden.
            window.GoTo(AppPage.Settings);
            var switches = window.ExtrasSwitches;
            Assert.Equal(Extras.All.Select(e => e.Id).Order(), switches.Keys.Order());
            Assert.All(switches.Values, s => Assert.False(s.IsChecked));
            Assert.True(window.FindControl<Border>("ExtrasRow")!.IsVisible);
            Assert.False(window.FindControl<Control>("PlayStyleRow")!.IsVisible);

            var allOn = window.FindControl<Button>("ExtrasAllOnButton")!;
            Assert.Equal("Turn all on", allOn.Content);
            Click(allOn);
            var prefs = new AppPrefsStore(library).Read();
            Assert.All(Extras.All, e => Assert.True(Extras.IsOn(prefs, e.Id), e.Id));
            Assert.All(window.ExtrasSwitches.Values, s => Assert.True(s.IsChecked));

            // One switch off is saved on its own and leaves the others on.
            window.ExtrasSwitches["year-in-review"].IsChecked = false;
            prefs = new AppPrefsStore(library).Read();
            Assert.False(Extras.IsOn(prefs, "year-in-review"));
            Assert.True(Extras.IsOn(prefs, "ribbon-checklist"));

            Click(window.FindControl<Button>("ExtrasHideAllButton")!);
            prefs = new AppPrefsStore(library).Read();
            Assert.All(Extras.All, e => Assert.False(Extras.IsOn(prefs, e.Id), e.Id));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SwitchDietPinsAndQuickJumpWorkWithComfortFeaturesOff()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            new AppPrefsStore(library).Save(AppPrefs.For(PlayStyle.Classic, "1.7.0") with { SwitchDiet = 1 });
            var window = new MainWindow(library, _ => { });
            window.Show();
            Assert.False(new AppPrefsStore(library).Read().ComfortFeatures);

            window.SelectCard(0);
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "GamePinButton");
            window.TogglePin(window.CoverGrid!.CardViews[0].Card.Entry);
            Assert.Single(window.CoverGrid!.PinnedViews);

            window.GoTo(AppPage.Home);
            window.KeyPressQwerty(Avalonia.Input.PhysicalKey.K, Avalonia.Input.RawInputModifiers.Control);
            Assert.True(window.IsQuickJumpOpen);
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
