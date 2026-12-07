using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-QA5, check C5 of research_notes/ui-research/07-design-qa.md: every QA-1 screen (13 screens, 1100, 1280, 1500 and 1920
/// wide, Dark and Light, plus the TGU-12 key screens in HighContrast at 1100) is compared with its committed baseline in tests/Tallgrass.App.Tests/Visual/. A screen fails when more
/// than 0.1 % of its pixels differ (any channel over 8) or any 16x16 block differs over 25 %. A failing screen writes
/// test-results/visual/&lt;picture&gt;-received.png and -diff.png; tools/win/visual-approve.ps1 copies the received pictures over the
/// baselines (a task that changes a screen on purpose approves the new pictures in the same commit and names them).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowQaVisualTests : HeadlessTestBase
{
    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task QaVisualEveryScreenMatchesItsBaseline()
    {
        var outDir = QaOutDir();
        var baselines = QaVisualDiff.BaselineDir();
        var problems = new List<string>();
        var seen = 0;
        void Check(string picture, MainWindow window)
        {
            seen++;
            var received = new QaPixels(CaptureQaFrame(window));
            var receivedPng = Path.Combine(outDir, picture + "-received.png");
            var diffPng = Path.Combine(outDir, picture + "-diff.png");
            var baselinePath = Path.Combine(baselines, picture + ".png");
            if (!File.Exists(baselinePath))
            {
                QaVisualDiff.Save(received, receivedPng);
                problems.Add($"{picture}: no baseline (run tools/win/visual-approve.ps1 {picture})");
                return;
            }

            using var baselineBitmap = new Bitmap(baselinePath);
            var result = QaVisualDiff.Compare(new QaPixels(baselineBitmap), received);
            if (result.Failed)
            {
                QaVisualDiff.Save(received, receivedPng);
                QaVisualDiff.Save(result.DiffPicture!, diffPng);
                problems.Add($"{picture}: {result.Summary} (see {Path.GetFileName(diffPng)})");
            }
            else
            {
                File.Delete(receivedPng);
                File.Delete(diffPng);
            }
        }

        await Session.Dispatch(() => ForEachQaScreen((picture, window, _, _) => Check(picture, window)), CancellationToken.None);
        await Session.Dispatch(() => ForEachHighContrastQaScreen(Check), CancellationToken.None);

        Assert.Equal(QaScreens.Length * QaSizes.Length * 2 + QaHighContrastScreens.Length, seen);
        Assert.True(problems.Count == 0, "Visual regression (test-results/visual/*-diff.png):\n" + string.Join("\n", problems));
    }

    [Fact]
    public void QaVisualDiffPassesIdenticalAndNoiseAndFailsAOnePixelPaddingShift()
    {
        const int w = 200, h = 120;
        var baseline = Synthetic(w, h, panelLeft: 40);
        Assert.False(QaVisualDiff.Compare(baseline, Synthetic(w, h, panelLeft: 40)).Failed);

        // A few stray pixels (under 0.1 % of 24000 = 24 pixels, and far under a block) are anti-aliasing noise.
        var noisy = Synthetic(w, h, panelLeft: 40);
        for (var i = 0; i < 10; i++) noisy.Bgra[(i * 7 * w + i * 13) * 4 + 2] ^= 0x80;
        Assert.False(QaVisualDiff.Compare(baseline, noisy).Failed);

        // A theme padding that moved by 1 px shifts the whole panel edge: a column of changed pixels, well over 0.1 %.
        var shifted = QaVisualDiff.Compare(baseline, Synthetic(w, h, panelLeft: 41));
        Assert.True(shifted.Failed, shifted.Summary);
        Assert.NotNull(shifted.DiffPicture);

        // A different size is a failure, not a crash.
        Assert.True(QaVisualDiff.Compare(baseline, Synthetic(w + 4, h, panelLeft: 40)).Failed);

        // A small patch (a lost icon) fails through the block rule although it is under 0.1 % of the screen.
        var big = Synthetic(2000, 1200, panelLeft: 400);
        var patched = Synthetic(2000, 1200, panelLeft: 400);
        for (var y = 100; y < 112; y++)
        {
            for (var x = 100; x < 112; x++) patched.Bgra[(y * 2000 + x) * 4] ^= 0xFF;
        }

        var block = QaVisualDiff.Compare(big, patched);
        Assert.True(block.Failed, block.Summary);
        Assert.Contains("block", block.Summary, StringComparison.Ordinal);
    }

    private static QaPixels Synthetic(int w, int h, int panelLeft)
    {
        var bgra = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                var inPanel = x >= panelLeft && y >= h / 4;
                bgra[i] = (byte)(inPanel ? 0x40 : 0x10);
                bgra[i + 1] = (byte)(inPanel ? 0x30 : 0x0C);
                bgra[i + 2] = (byte)(inPanel ? 0x28 : 0x08);
                bgra[i + 3] = 255;
            }
        }

        return new QaPixels(w, h, bgra);
    }
}

/// <summary>The C5 pixel diff: own code on the C1 pictures (Verify.Avalonia is ruled out, it needs xunit v3).</summary>
internal static class QaVisualDiff
{
    /// <summary>A channel moves by more than this for the pixel to count as different.</summary>
    internal const int ChannelTolerance = 8;
    /// <summary>A screen fails when more than this share of its pixels differ.</summary>
    internal const double MaxDifferingShare = 0.001;
    internal const int Block = 16;
    /// <summary>A 16x16 block fails when more than this share of it differs.</summary>
    internal const double MaxBlockShare = 0.25;

    internal readonly record struct Result(bool Failed, string Summary, QaPixels? DiffPicture);

    internal static Result Compare(QaPixels baseline, QaPixels received)
    {
        if (baseline.Width != received.Width || baseline.Height != received.Height)
        {
            return new Result(true, $"size {received.Width}x{received.Height} but the baseline is {baseline.Width}x{baseline.Height}", null);
        }

        var w = baseline.Width;
        var h = baseline.Height;
        var diff = new byte[w * h * 4];
        var differing = 0;
        var blocksX = (w + Block - 1) / Block;
        var blocksY = (h + Block - 1) / Block;
        var blockCounts = new int[blocksX * blocksY];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                var changed = false;
                for (var c = 0; c < 3; c++)
                {
                    if (Math.Abs(baseline.Bgra[i + c] - received.Bgra[i + c]) > ChannelTolerance) changed = true;
                }

                if (changed)
                {
                    differing++;
                    blockCounts[(y / Block) * blocksX + x / Block]++;
                    diff[i + 2] = 255; // red on the diff picture
                    diff[i + 3] = 255;
                }
                else
                {
                    // the received picture dimmed to a quarter, so the red marks stand out
                    diff[i] = (byte)(received.Bgra[i] / 4);
                    diff[i + 1] = (byte)(received.Bgra[i + 1] / 4);
                    diff[i + 2] = (byte)(received.Bgra[i + 2] / 4);
                    diff[i + 3] = 255;
                }
            }
        }

        var share = differing / (double)(w * h);
        var worstBlock = 0;
        var worstAt = 0;
        for (var b = 0; b < blockCounts.Length; b++)
        {
            if (blockCounts[b] > worstBlock)
            {
                worstBlock = blockCounts[b];
                worstAt = b;
            }
        }

        var worstShare = worstBlock / (double)(Block * Block);
        var reasons = new List<string>();
        if (share > MaxDifferingShare)
        {
            reasons.Add($"{differing} px differ ({share:P2}, limit {MaxDifferingShare:P1})");
        }

        if (worstShare > MaxBlockShare)
        {
            reasons.Add($"block at x={(worstAt % blocksX) * Block}, y={(worstAt / blocksX) * Block} differs {worstShare:P0} (limit {MaxBlockShare:P0})");
        }

        return new Result(reasons.Count > 0, reasons.Count > 0 ? string.Join("; ", reasons) : $"{differing} px differ", new QaPixels(w, h, diff));
    }

    internal static void Save(QaPixels pixels, string path)
    {
        using var bitmap = new WriteableBitmap(new PixelSize(pixels.Width, pixels.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var frame = bitmap.Lock())
        {
            for (var y = 0; y < pixels.Height; y++)
            {
                Marshal.Copy(pixels.Bgra, y * pixels.Width * 4, frame.Address + y * frame.RowBytes, pixels.Width * 4);
            }
        }

        using var file = File.Create(path);
        bitmap.Save(file, new PngBitmapEncoderOptions());
    }

    /// <summary>tests/Tallgrass.App.Tests/Visual under the repo root (created on first use).</summary>
    internal static string BaselineDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
            {
                return Directory.CreateDirectory(Path.Combine(dir.FullName, "tests", "Tallgrass.App.Tests", "Visual")).FullName;
            }
        }

        throw new DirectoryNotFoundException("repo root (Tallgrass.sln) not found");
    }
}
