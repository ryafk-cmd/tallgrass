using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task OPS-14 (editor audit TGU-M1): Fluent draws a TextBox placeholder at Opacity 0.5 (2.06:1 Light, 2.79:1 Dark); the theme draws it in Dim at full opacity.
/// A pixel scan of the rendered placeholder against its field reads at least 4.5:1 in Light, Dark and HighContrast. Writes test-results/placeholder-contrast.txt.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowPlaceholderContrastTests : HeadlessTestBase
{
    [Fact]
    public async Task TextBoxPlaceholderTextReadsAtFourPointFiveToOneInEveryTheme()
    {
        var lines = new List<string>();
        var failures = new List<string>();
        await Session.Dispatch(() =>
        {
            foreach (var choice in new[] { ThemeChoice.Light, ThemeChoice.Dark, ThemeChoice.HighContrast })
            {
                var box = new TextBox { PlaceholderText = "Search games", Width = 320 };
                var window = new Window { Width = 480, Height = 160, Content = new StackPanel { Margin = new Thickness(24), Children = { box } } };
                Ui.ApplyTheme(Avalonia.Application.Current!, choice);
                window.Show();
                var mark = box.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "PART_Placeholder");
                var pixels = new QaPixels(CaptureQaFrame(window));
                var origin = mark.TranslatePoint(new Point(0, 0), window)!.Value;
                var area = pixels.Clamp(new Rect(origin.X, origin.Y, mark.Bounds.Width, mark.Bounds.Height));
                var under = pixels.Mode(area);
                var ink = under;
                var best = 0;
                for (var y = area.Y; y < area.Bottom; y++)
                {
                    for (var x = area.X; x < area.Right; x++)
                    {
                        var d = QaPixels.Delta(pixels.At(x, y), under);
                        if (d > best) { best = d; ink = pixels.At(x, y); }
                    }
                }

                var ratio = Contrast.Ratio(QaPixels.Hex(ink), QaPixels.Hex(under));
                lines.Add($"{choice}: placeholder ink {QaPixels.Hex(ink)} on {QaPixels.Hex(under)} = {ratio:0.00}:1, opacity {mark.Opacity}");
                if (ratio < 4.5) failures.Add(lines[^1]);
                window.Close();
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
        }, CancellationToken.None);

        var dir = Path.GetDirectoryName(QaOutDir())!;
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "placeholder-contrast.txt"), lines);
        Assert.True(failures.Count == 0, "Placeholder below 4.5:1:\n" + string.Join("\n", failures));
    }
}
