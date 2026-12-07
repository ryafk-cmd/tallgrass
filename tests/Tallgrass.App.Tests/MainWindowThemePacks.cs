using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V119-9: Settings > Display lists theme packs; a good pack is chosen and re-skins the app, a bad one is listed but unusable.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowThemePacksTests : HeadlessTestBase
{
    [Fact]
    public async Task ThemePackTilesChooseAGoodPackRejectABadOneAndGoBackToBuiltIn()
    {
        await Session.Dispatch(() =>
        {
            var library = QaSampleLibrary(ThemeChoice.Dark);
            var good = Path.Combine(ThemePacks.Folder(library), "sunset");
            var bad = Path.Combine(ThemePacks.Folder(library), "broken");
            Directory.CreateDirectory(good);
            Directory.CreateDirectory(bad);
            File.WriteAllText(Path.Combine(good, ThemePacks.FileName), """{ "name": "Sunset", "base": "dark", "colors": { "TgColorBack": "#1A1020", "TgColorText": "#FFF1E6", "TgColorAccent": "#FF8A4C" } }""");
            File.WriteAllText(Path.Combine(bad, ThemePacks.FileName), """{ "colors": { "TgColorAccent": "orange" } }""");
            var store = new AppPrefsStore(library);
            store.SetExtra("theme-packs", true); // V200-6: the theme-pack row shows only while its Extra is on
            var window = new MainWindow(library, _ => { });
            try
            {
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("display");
                var tiles = window.ThemePackTileButtons.ToList();
                Assert.Equal(3, tiles.Count);
                Assert.Null(ThemePackLook.Active);
                var tile = (string folder) => tiles.First(t => (string)t.Tag! == folder);
                var click = (ToggleButton t) => t.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                click(tile("broken"));
                Assert.Equal("", store.Read().ThemePackFolder);
                Assert.Null(ThemePackLook.Active);

                click(tile("sunset"));
                Assert.Equal("sunset", store.Read().ThemePackFolder);
                Assert.Equal("sunset", ThemePackLook.Active!.Folder);
                Assert.True(Application.Current!.TryGetResource("TgAccentBrush", Avalonia.Styling.ThemeVariant.Dark, out var found));
                Assert.Equal(Color.Parse("#FF8A4C"), Assert.IsType<SolidColorBrush>(found).Color);

                click(tile(""));
                Assert.Equal("", store.Read().ThemePackFolder);
                Assert.Null(ThemePackLook.Active);
                Assert.Empty(Application.Current.Resources.ThemeDictionaries);
            }
            finally
            {
                ThemePackLook.Apply(Application.Current!, null);
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
