using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V125-3: the High contrast choice in Settings > Appearance puts the HighContrast palette in force on every screen.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class HighContrastTests : HeadlessTestBase
{
    [Fact]
    public void HighContrastIsAThemeChoiceThatIsKeptAndSelectsTheHighContrastVariant()
    {
        var root = Directory.CreateTempSubdirectory("tallgrass-hc-").FullName;
        var store = new AppPrefsStore(root);
        store.Save(AppPrefs.For(PlayStyle.Classic, "1.25.0") with { Theme = ThemeChoice.HighContrast });
        Assert.Equal(ThemeChoice.HighContrast, new AppPrefsStore(root).Read().Theme);
        // A play style or Reset to classic keeps the look, like Light and Dark.
        store.Choose(PlayStyle.Comfortable, "1.25.0");
        Assert.Equal(ThemeChoice.HighContrast, store.Read().Theme);
        store.ResetToClassic();
        Assert.Equal(ThemeChoice.HighContrast, store.Read().Theme);
        Directory.Delete(root, true);
    }

    [Fact]
    public async Task HighContrastRadioAppliesThePalette()
    {
        await Session.Dispatch(() =>
        {
            var window = new MainWindow(QaSampleLibrary(ThemeChoice.Dark), _ => { }) { Width = 1280, Height = 800 };
            window.UseVersionForTest("1.25.0");
            window.Show();
            window.GoTo(AppPage.Settings);
            window.OpenSettingsSectionForTest("display");
            var radio = window.FindControl<RadioButton>("ThemeHighContrastRadio")!;
            Assert.False(radio.IsChecked);
            radio.IsChecked = true;
            Assert.Equal(TgThemeVariants.HighContrast, window.ActualThemeVariant);
            Assert.True(window.TryFindResource("TgColorText", window.ActualThemeVariant, out var text) && text is Avalonia.Media.Color c && c == Avalonia.Media.Colors.White);
            Assert.Equal(TgThemeVariants.HighContrast, Avalonia.Application.Current!.RequestedThemeVariant);
            window.Close();
            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
        }, CancellationToken.None);
    }

    /// <summary>Every QA screen in High contrast: each visible text reads at 4.5:1 or better in the picture itself (ink against the
    /// most common colour behind it), and the pictures go to artifacts/V125-3 when TALLGRASS_PICS is set.</summary>
    [Fact]
    public async Task EveryScreenInHighContrastKeepsItsTextAtFourPointFiveToOne()
    {
        var pics = Environment.GetEnvironmentVariable("TALLGRASS_PICS") is { Length: > 0 };
        var outDir = Path.Combine(Path.GetDirectoryName(QaOutDir())!, "..", "artifacts", "V125-3", "after");
        if (pics) Directory.CreateDirectory(outDir);
        var failures = new List<string>();
        await Session.Dispatch(() =>
        {
            // V200-19 LF4 G1: pictures of a page mid-fade read dim; page fades are off in tests unless a test left them on.
            Assert.False(PageFade.IsOn, "page fades are on: a test before this one left PageFade.Enabled set");
            foreach (var (name, answered, open) in QaScreens)
            {
                var library = QaSampleLibrary(answered ? ThemeChoice.HighContrast : null);
                foreach (var (width, height) in new[] { QaSizes[0], QaSizes[1] })
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height };
                    window.UseVersionForTest("1.7.0");
                    window.FreezeClockForTest("9:41 AM");
                    window.Show();
                    Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.HighContrast);
                    open(window);
                    Assert.Equal(TgThemeVariants.HighContrast, window.ActualThemeVariant);
                    var frame = CaptureQaFrame(window);
                    if (pics) SaveQaFrame(window, Path.Combine(outDir, $"{name}-{width}.png"));
                    var pixels = new QaPixels(frame);
                    foreach (var block in window.GetVisualDescendants().OfType<TextBlock>())
                    {
                        // WCAG 1.4.3 exempts inactive components, so a disabled control's text (Classic players' greyed comfort rows) is not scanned.
                        if (!block.IsEffectivelyVisible || !block.IsEffectivelyEnabled || string.IsNullOrWhiteSpace(block.Text) || block.Bounds.Width < 4 || block.Bounds.Height < 4)
                        {
                            continue;
                        }

                        var origin = block.TranslatePoint(new Point(0, 0), window);
                        if (origin is not { } o)
                        {
                            continue;
                        }

                        // Text partly or wholly scrolled out of its ScrollViewer is cut off on screen; the pixels there are the next thing down, not this text.
                        if (block.GetVisualAncestors().OfType<ScrollViewer>().Any(sv =>
                                sv.TranslatePoint(new Point(0, 0), window) is { } svo
                                && (o.Y < svo.Y - 0.5 || o.Y + block.Bounds.Height > svo.Y + sv.Bounds.Height + 0.5)))
                        {
                            continue;
                        }

                        var area = pixels.Clamp(new Rect(o.X, o.Y, block.Bounds.Width, block.Bounds.Height));
                        if (area.Width < 4 || area.Height < 4)
                        {
                            continue;
                        }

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

                        if (best == 0)
                        {
                            continue; // nothing drawn there (clipped or scrolled away)
                        }

                        var ratio = Contrast.Ratio(QaPixels.Hex(ink), QaPixels.Hex(under));
                        if (ratio < 4.5)
                        {
                            failures.Add($"{name}-{width}: \"{block.Text![..Math.Min(30, block.Text.Length)]}\" {ratio:0.00} {QaPixels.Hex(ink)} on {QaPixels.Hex(under)}");
                        }
                    }

                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
        }, CancellationToken.None);

        Assert.True(failures.Count == 0, $"{failures.Count} texts below 4.5:1 in High contrast:\n" + string.Join("\n", failures.Take(40)));
    }
}
