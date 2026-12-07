using Avalonia.Controls;
using Avalonia.Media;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-13 step 1.9 (look rule 6, plans/V200-look.md): one accent, TgAccent. Opening games never recolours the app, and the
/// game page's Play button is drawn in that one accent.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class HubLookTests : HeadlessTestBase
{
    [Fact]
    public async Task TheAccentIsTheSameBeforeAndAfterOpeningThreeGames()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = 1100, Height = 800 };
            window.Show();
            Color Accent() => window.TryFindResource("TgAccentBrush", window.ActualThemeVariant, out var brush)
                ? Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color
                : throw new Xunit.Sdk.XunitException("no TgAccentBrush");
            var before = Accent();
            Assert.Null(Tallgrass.App.Theme.HubLook.CurrentAccent(Avalonia.Application.Current!));
            for (var i = 0; i < 3; i++)
            {
                window.SelectCard(i);
                window.UpdateLayout();
                Assert.Equal(before, Accent());
                var play = Assert.IsAssignableFrom<Button>(window.GameContinueButton);
                Assert.Equal(before, Assert.IsAssignableFrom<ISolidColorBrush>(play.Background).Color);
                window.GoTo(AppPage.Home);
            }

            Assert.Equal(before, Accent());
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
