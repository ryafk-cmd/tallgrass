using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

[Collection(HeadlessSessionGroup.Name)]
public sealed partial class GamePageFlyoutTests : HeadlessTestBase
{
    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    [InlineData(ThemeChoice.HighContrast)]
    public async Task GameOptionsFlyoutThemeMatchesWindowTheme(ThemeChoice choice)
    {
        await Session.Dispatch(() =>
        {
            var library = NewLibraryWithOneRedGame();
            new AppPrefsStore(library).Update(p => p with { Theme = choice });
            var window = new MainWindow(library, _ => { });
            window.Show();

            var expectedTheme = choice switch
            {
                ThemeChoice.Light => ThemeVariant.Light,
                ThemeChoice.Dark => ThemeVariant.Dark,
                _ => TgThemeVariants.HighContrast,
            };

            Assert.Equal(expectedTheme, window.ActualThemeVariant);

            window.SelectCard(0);
            var btn = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "GameOptionsButton");
            Assert.NotNull(btn);

            var flyout = Assert.IsType<ScopedMenuFlyout>(btn.Flyout);
            flyout.ShowAt(btn);
            Assert.True(flyout.IsOpen);

            var popup = flyout.Popup;
            var scope = popup?.Child as ThemeVariantScope;
            Assert.NotNull(scope);
            var presenter = scope.Child as MenuFlyoutPresenter;
            Assert.NotNull(presenter);

            Assert.Equal(expectedTheme, presenter.ActualThemeVariant);

            flyout.Hide();
            window.Close();
            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            Directory.Delete(Path.GetDirectoryName(library)!, true);
            return Task.CompletedTask; // V200-19 LF5 H2: was an async lambda (async void via Dispatch(Action)): an assert failure was not seen
        }, CancellationToken.None);
    }
}
