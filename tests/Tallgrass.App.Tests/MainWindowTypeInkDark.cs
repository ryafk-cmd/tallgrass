using Avalonia.Controls;
using Avalonia.Media;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.ColourSafeMarksSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V142-6: the type colour as text on a Dark card is lightened to 4.5:1 (the Dark type read 3.0:1), in the chip, the ring and the
/// Collection disc, and stays the type's own colour wherever it already reads.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowTypeInkDarkTests : HeadlessTestBase
{
    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    [Fact]
    public async Task EveryTypeChipReadsAtFourPointFiveOnTheLightestDarkCard()
    {
        await Session.Dispatch(() =>
        {
            foreach (var type in AllTypes)
            {
                var colour = TypeLook.Colour(type);
                var chip = TypeLook.Chip(type, 96);
                var ring = TypeLook.Ring(type);
                var window = new Window { Width = 300, Height = 200, RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark, Content = new StackPanel { Children = { chip, ring } } };
                window.Show();
                var tinted = Contrast.Over($"#26{colour.R:X2}{colour.G:X2}{colour.B:X2}", "#202936");
                var chipInk = Hex(((SolidColorBrush)((TextBlock)chip.Child!).Foreground!).Color);
                var ringInk = Hex(((SolidColorBrush)((TextBlock)ring.Child!).Foreground!).Color);
                Assert.True(Contrast.Ratio(chipInk, tinted) >= 4.5, $"{type} chip {chipInk}");
                Assert.True(Contrast.Ratio(ringInk, "#202936") >= 4.5, $"{type} ring {ringInk}");
                if (Contrast.Ratio(Hex(colour), tinted) >= 4.5)
                {
                    Assert.Equal(Hex(colour), chipInk);   // a colour that already reads is not touched
                }

                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>V142-6 picture: all 18 chips on a Dark and a Light card, the raw type colour above and the shipped ink below; runs only when
    /// TALLGRASS_V142_6_PICS names the output folder.</summary>
    [Fact]
    public async Task TypeInkPicturesForTheDesignCheck()
    {
        var outDir = Environment.GetEnvironmentVariable("TALLGRASS_V142_6_PICS");
        if (string.IsNullOrEmpty(outDir))
        {
            return;
        }

        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var (variant, name) in new[] { (Avalonia.Styling.ThemeVariant.Dark, "dark"), (Avalonia.Styling.ThemeVariant.Light, "light") })
            {
                var before = new WrapPanel { Width = 760 };
                var after = new WrapPanel { Width = 760 };
                foreach (var type in AllTypes)
                {
                    var colour = TypeLook.Colour(type);
                    before.Children.Add(new Border
                    {
                        Width = 96, Margin = new Avalonia.Thickness(0, 0, 8, 8), CornerRadius = new Avalonia.CornerRadius(11), Padding = new Avalonia.Thickness(9, 2),
                        Background = new SolidColorBrush(Color.FromArgb(0x26, colour.R, colour.G, colour.B)),
                        Child = new TextBlock { Text = type, Foreground = new SolidColorBrush(colour), FontSize = 12, FontWeight = FontWeight.Bold },
                    });
                    var chip = TypeLook.Chip(type, 96);
                    chip.Margin = new Avalonia.Thickness(0, 0, 8, 8);
                    after.Children.Add(chip);
                }

                var window = new Window
                {
                    Width = 800, Height = 300, RequestedThemeVariant = variant,
                    Content = new StackPanel { Margin = new Avalonia.Thickness(20), Children = { new TextBlock { Text = "Before: raw type colour" }, before, new TextBlock { Text = "After: shipped ink" }, after } },
                };
                window.Show();
                SaveQaFrame(window, Path.Combine(outDir, $"type-ink-{name}.png"));
                window.Close();
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
