using Avalonia.Controls;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-10d: the hidden Style gallery opens, every vendored glyph resolves, and both themes are drawn to
/// artifacts/v115/10/ for the eye (06-ai-design-loop.md step 5).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class StyleGalleryTests : HeadlessTestBase
{
    [Fact]
    public async Task StyleGalleryOpensResolvesEveryGlyphAndDrawsBothThemes()
    {
        var outDir = Path.Combine(Path.GetDirectoryName(QaOutDir())!, "..", "artifacts", "v115", "10");
        Directory.CreateDirectory(outDir);
        await Session.Dispatch(() =>
        {
            var app = Avalonia.Application.Current!;
            foreach (var theme in new[] { ThemeChoice.Dark, ThemeChoice.Light })
            {
                Ui.ApplyTheme(app, theme);
                var gallery = new StyleGalleryWindow { Width = 1100, Height = 2400 };
                gallery.Show();
                foreach (var (name, hasFill) in StyleGalleryWindow.Glyphs)
                {
                    Assert.True(app.TryGetResource("TgIcon" + name, app.ActualThemeVariant, out var regular) && regular is not null, name);
                    if (hasFill)
                    {
                        Assert.True(app.TryGetResource("TgIcon" + name + "Fill", app.ActualThemeVariant, out var fill) && fill is not null, name + "Fill");
                    }
                }

                var path = Path.Combine(outDir, $"gallery-{theme.ToString().ToLowerInvariant()}.png");
                SaveQaFrame(gallery, path);
                Assert.True(new FileInfo(path).Length > 20000, path);
                gallery.Close();
            }

            Ui.ApplyTheme(app, ThemeChoice.Dark);
        }, CancellationToken.None);
    }
}
