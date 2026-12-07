using Avalonia.Controls;
using Avalonia.Headless;
using Xunit;
using static Tallgrass.App.Tests.ProfilesViewSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;
using static Tallgrass.App.Tests.MainWindowProfilesPictureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task LF3-1a: pictures of the real Profiles page (the app run for the other pictures sets TALLGRASS_LIBRARY, which turns
/// profiles off), on a scratch ProfileStore with two profiles. Written to test-results/visual/lf3-1a-profiles-*.png (copied into artifacts/LF3-1a/after by hand); nothing is compared.
/// Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowProfilesPictureTests : HeadlessTestBase
{
    [Fact]
    public async Task TheProfilesPageIsPicturedWithTwoProfiles()
    {
        await Session.Dispatch(() =>
        {
            var (store, _) = NewProfileStore();
            var view = NewProfiles(store);
            view.SetNewName("Sam");
            view.AddProfile();
            var outDir = QaOutDir();
            foreach (var (look, variant) in new[] { ("dark", Avalonia.Styling.ThemeVariant.Dark), ("light", Avalonia.Styling.ThemeVariant.Light) })
            {
                foreach (var width in ProfilePictureWidths)
                {
                    var host = new StackPanel { Margin = new Avalonia.Thickness(24) };
                    host.Children.Add(view);
                    var window = new Window { Width = width, Height = 800, Content = new ScrollViewer { Content = host } };
                    window.RequestedThemeVariant = variant;
                    window.Show();
                    var file = Path.Combine(outDir, $"lf3-1a-profiles-{look}-{width}.png");
                    SaveQaFrame(window, file);
                    host.Children.Clear();
                    window.Close();
                    Assert.True(new FileInfo(file).Length > 8000);
                }
            }
        }, CancellationToken.None);
    }
}

/// <summary>Helpers of MainWindowProfilesPictureTests that other test classes also use (imported with using static).</summary>
internal static class MainWindowProfilesPictureSupport
{
    internal static readonly int[] ProfilePictureWidths = [1100, 1500];
}
