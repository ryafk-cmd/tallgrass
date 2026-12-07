using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-G6 (B2): every button is semibold already, so the primary action must be one step heavier (Bold) to read as the primary.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class FontWeightTests : HeadlessTestBase
{
    [Theory]
    [InlineData("cta")]
    [InlineData("primary")]
    public async Task PrimaryButtonLabelIsHeavierThanAPlainButton(string role)
    {
        await Session.Dispatch(() =>
        {
            var button = new Button { Content = "Continue playing" };
            button.Classes.Add(role);
            var plain = new Button { Content = "Options" };
            var panel = new StackPanel();
            panel.Children.Add(button);
            panel.Children.Add(plain);
            var window = new Window { Content = panel, Width = 400, Height = 300 };
            window.Show();
            var label = button.GetVisualDescendants().OfType<TextBlock>().First();
            var plainLabel = plain.GetVisualDescendants().OfType<TextBlock>().First();
            Assert.Equal(FontWeight.Bold, label.FontWeight);
            Assert.Equal(FontWeight.SemiBold, plainLabel.FontWeight);
            window.Close();
        }, CancellationToken.None);
    }
}

/// <summary>Task V115-G6: a tall game-page picture so the Game clock card (below the 720/900 px crops of the QA pictures) is seen.</summary>
public sealed partial class FontWeightTests
{
    [Fact]
    public async Task TallGamePagePicturesShowTheGameClockCard()
    {
        var outDir = Path.Combine(Path.GetDirectoryName(QaOutDir())!, "..", "artifacts", "V115-G6");
        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                foreach (var width in QaSizes.Select(s => s.Width))
                {
                    var window = new MainWindow(QaSampleLibrary(theme), _ => { }) { Width = width, Height = 1500 };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    window.SelectCard(1);
                    Assert.Contains(window.GetVisualDescendants().OfType<Control>(), c => c.Name == "ClockPanel");
                    SaveQaFrame(window, Path.Combine(outDir, $"after-game-clock-{width}-{theme.ToString().ToLowerInvariant()}.png"));
                    var heroPlay = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "GameContinueButton");
                    Assert.Equal(FontWeight.Bold, heroPlay.GetVisualDescendants().OfType<TextBlock>().First().FontWeight);
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
        }, CancellationToken.None);
    }
}
