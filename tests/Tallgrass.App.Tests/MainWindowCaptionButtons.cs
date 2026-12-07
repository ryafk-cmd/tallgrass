using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>ESC-9: the full-screen caption button Avalonia 12 draws on an extended window sat over the clock and the Search box.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowCaptionButtonsTests : HeadlessTestBase
{
    private static IEnumerable<Style> AllStyles(IEnumerable<IStyle> styles)
    {
        foreach (var s in styles)
        {
            if (s is Style one)
            {
                yield return one;
                foreach (var nested in AllStyles(one.Children)) yield return nested;
            }
            else if (s is Styles many)
            {
                foreach (var nested in AllStyles(many)) yield return nested;
            }
            else if (s is StyleInclude include && include.Loaded is Styles loaded)
            {
                foreach (var nested in AllStyles(loaded)) yield return nested;
            }
        }
    }

    [Fact]
    public async Task FullScreenCaptionButtonIsHiddenByAnAppWideStyle()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(NewLibraryWithOneRedGame(), _ => { });
            window.Show();
            try
            {
                var hide = AllStyles(Application.Current!.Styles)
                    .Where(s => s.Selector?.ToString()?.Contains("PART_FullScreenButton") == true)
                    .SelectMany(s => s.Setters.OfType<Setter>())
                    .FirstOrDefault(s => s.Property == Visual.IsVisibleProperty);
                Assert.NotNull(hide);
                Assert.Equal(false, hide!.Value);
                // Wherever the window draws the button (headless draws none), it must not be visible.
                foreach (var b in window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "PART_FullScreenButton"))
                    Assert.False(b.IsVisible);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }
}
