using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V131-3: the GIF writer (decoded again by a small reader written from the GIF89a spec), the clip numbers and the keys.</summary>
public class ClipCaptureTests
{
    private static byte[] Solid(int w, int h, byte r, byte g, byte b)
    {
        var f = new byte[w * h * 3];
        for (var p = 0; p < w * h; p++)
        {
            f[p * 3] = r;
            f[(p * 3) + 1] = g;
            f[(p * 3) + 2] = b;
        }

        return f;
    }

    /// <summary>Decodes every frame of a GIF this encoder wrote into full RGB pictures (transparent pixels keep the picture before).</summary>
    private static (List<byte[]> Frames, int Width, int Height, int Delay, bool Loops) Decode(byte[] gif)
    {
        Assert.Equal("GIF89a", System.Text.Encoding.ASCII.GetString(gif, 0, 6));
        var width = gif[6] | (gif[7] << 8);
        var height = gif[8] | (gif[9] << 8);
        var flags = gif[10];
        var tableSize = 1 << ((flags & 7) + 1);
        var at = 13;
        var palette = gif[at..(at + (tableSize * 3))];
        at += tableSize * 3;
        var frames = new List<byte[]>();
        var canvas = new byte[width * height * 3];
        var transparent = -1;
        var delay = 0;
        var loops = false;
        while (gif[at] != 0x3B)
        {
            if (gif[at] == 0x21)
            {
                var label = gif[at + 1];
                if (label == 0xF9)
                {
                    transparent = (gif[at + 3] & 1) != 0 ? gif[at + 6] : -1;
                    delay = gif[at + 4] | (gif[at + 5] << 8);
                }

                if (label == 0xFF)
                {
                    loops = true;
                }

                at += 2;
                while (gif[at] != 0)
                {
                    at += gif[at] + 1;
                }

                at++;
                continue;
            }

            Assert.Equal(0x2C, gif[at]);
            Assert.Equal(width, gif[at + 5] | (gif[at + 6] << 8));
            var minCode = gif[at + 10];
            at += 11;
            var data = new List<byte>();
            while (gif[at] != 0)
            {
                data.AddRange(gif[(at + 1)..(at + 1 + gif[at])]);
                at += gif[at] + 1;
            }

            at++;
            var indices = Unlzw([.. data], minCode, width * height);
            for (var p = 0; p < indices.Count; p++)
            {
                if (indices[p] == transparent)
                {
                    continue;
                }

                canvas[p * 3] = palette[indices[p] * 3];
                canvas[(p * 3) + 1] = palette[(indices[p] * 3) + 1];
                canvas[(p * 3) + 2] = palette[(indices[p] * 3) + 2];
            }

            frames.Add((byte[])canvas.Clone());
        }

        return (frames, width, height, delay, loops);
    }

    private static List<int> Unlzw(byte[] data, int minCode, int expected)
    {
        var clear = 1 << minCode;
        var end = clear + 1;
        var codeSize = minCode + 1;
        var dict = new List<int[]>();
        void Reset()
        {
            dict.Clear();
            for (var i = 0; i < clear; i++)
            {
                dict.Add([i]);
            }

            dict.Add([]);
            dict.Add([]);
            codeSize = minCode + 1;
        }

        Reset();
        var output = new List<int>();
        var bit = 0;
        int[]? previous = null;
        while (output.Count < expected)
        {
            var code = 0;
            for (var i = 0; i < codeSize; i++)
            {
                code |= ((data[(bit + i) >> 3] >> ((bit + i) & 7)) & 1) << i;
            }

            bit += codeSize;
            if (code == clear)
            {
                Reset();
                previous = null;
                continue;
            }

            if (code == end)
            {
                break;
            }

            int[] entry;
            if (code < dict.Count)
            {
                entry = dict[code];
            }
            else
            {
                Assert.NotNull(previous);
                entry = [.. previous!, previous![0]];
            }

            output.AddRange(entry);
            if (previous is not null && dict.Count < 4096)
            {
                dict.Add([.. previous, entry[0]]);
            }

            previous = entry;
            if (dict.Count == (1 << codeSize) && codeSize < 12)
            {
                codeSize++;
            }
        }

        return output;
    }

    [Fact]
    public void FewColoursKeepTheirExactColoursAndFramesRoundTrip()
    {
        const int w = 16, h = 8;
        var a = Solid(w, h, 15, 56, 15);
        var b = (byte[])a.Clone();
        for (var p = 0; p < 20; p++)
        {
            b[p * 3] = 155;
            b[(p * 3) + 1] = 188;
            b[(p * 3) + 2] = 15;
        }

        var gif = GifEncoder.Encode([a, b, a], w, h, 10);
        var (frames, dw, dh, delay, loops) = Decode(gif);
        Assert.Equal((w, h, 10, true), (dw, dh, delay, loops));
        Assert.Equal(3, frames.Count);
        Assert.Equal(a, frames[0]);
        Assert.Equal(b, frames[1]);
        Assert.Equal(a, frames[2]);
    }

    [Fact]
    public void ManyColoursStayCloseAndLongRunsPassTheLzwTableLimit()
    {
        // 4096+ different pixels in a row force at least one LZW clear code; the picture has far more than 255 colours.
        const int w = 160, h = 144;
        var f = new byte[w * h * 3];
        var rng = new Random(7);
        for (var p = 0; p < w * h; p++)
        {
            f[p * 3] = (byte)((p % w) * 255 / w);
            f[(p * 3) + 1] = (byte)((p / w) * 255 / h);
            f[(p * 3) + 2] = (byte)rng.Next(256);
        }

        var gif = GifEncoder.Encode([f, f], w, h, 10);
        var (frames, _, _, _, _) = Decode(gif);
        Assert.Equal(2, frames.Count);
        long error = 0;
        for (var i = 0; i < f.Length; i++)
        {
            error += Math.Abs(f[i] - frames[0][i]);
        }

        Assert.True(error / (double)f.Length < 40, $"average error {error / (double)f.Length}");
        Assert.Equal(frames[0], frames[1]);
    }

    [Fact]
    public void AnUnchangedFrameCostsAlmostNothing()
    {
        const int w = 160, h = 144;
        var a = Solid(w, h, 1, 2, 3);
        var oneFrame = GifEncoder.Encode([a], w, h, 10).Length;
        var ten = GifEncoder.Encode([.. Enumerable.Repeat(a, 10)], w, h, 10).Length;
        Assert.True(ten < oneFrame + (9 * 300), $"{oneFrame} vs {ten}");
    }

    [Fact]
    public void BadInputIsRefused()
    {
        Assert.Throws<ArgumentException>(() => GifEncoder.Encode([], 4, 4, 10));
        Assert.Throws<ArgumentException>(() => GifEncoder.Encode([new byte[5]], 4, 4, 10));
    }

    [Fact]
    public void ClipNumbersAreCapped()
    {
        Assert.Equal(150, ClipCapture.SnapshotCount(15));
        Assert.Equal(300, ClipCapture.SnapshotCount(999));
        Assert.Equal(1, ClipCapture.SnapshotCount(0, 6000));
        Assert.Equal(10, ClipCapture.DelayCentiseconds());
        Assert.Equal(1, ClipCapture.ShrinkStep(240));
        Assert.Equal(2, ClipCapture.ShrinkStep(960));
    }

    [Fact]
    public void ShrinkKeepsEveryNthPixel()
    {
        var rgb = new byte[4 * 4 * 3];
        for (var p = 0; p < 16; p++)
        {
            rgb[p * 3] = (byte)p;
        }

        var small = ClipCapture.Shrink(rgb, 4, 4, 2, out var w, out var h);
        Assert.Equal((2, 2), (w, h));
        Assert.Equal(new byte[] { 0, 0, 0, 2, 0, 0, 8, 0, 0, 10, 0, 0 }, small);
    }

    [Theory]
    [InlineData(GameSystem.GameBoy, true, true)]
    [InlineData(GameSystem.GameBoyColor, true, true)]
    [InlineData(GameSystem.GameBoyAdvance, true, true)]
    [InlineData(GameSystem.GameBoyAdvance, false, false)]
    [InlineData(GameSystem.NintendoDS, true, false)]
    public void ClipsNeedRewindOnAndAGameBoyFamilySystem(GameSystem system, bool rewindOn, bool expected) =>
        Assert.Equal(expected, ClipCapture.Available(system, rewindOn));

    [Fact]
    public void RecentGivesTheNewestSnapshotsOldestFirst()
    {
        var ring = new RewindBuffer();
        for (byte i = 1; i <= 5; i++)
        {
            ring.Add([i]);
        }

        Assert.Equal(new byte[] { 4, 5 }, ring.Recent(2).Select(s => s[0]));
        Assert.Equal(5, ring.Recent(99).Count);
        Assert.Empty(ring.Recent(0));
        Assert.Equal(5, ring.Count);
    }

    [Fact]
    public void ClipKeyIsNotAFunctionKeyOrAnotherPlayerShortcut()
    {
        // F1 to F12 are scancodes 58 to 69 (the Player's save-state, fullscreen and layout keys); F3 was the first, wrong choice.
        var clipKey = PlayerShortcuts.ScancodeC;
        Assert.False(clipKey is >= 58 and <= 69);
        var others = new[]
        {
            PlayerShortcuts.ScancodeR, PlayerShortcuts.ScancodeN, PlayerShortcuts.ScancodeP, PlayerShortcuts.ScancodeZ, PlayerShortcuts.ScancodeX,
            PlayerShortcuts.ScancodeSpace, PlayerShortcuts.ScancodeTab, PlayerShortcuts.ScancodeGrave, PlayerShortcuts.ScancodeBackslash,
            PlayerShortcuts.ScancodeLeftBracket, PlayerShortcuts.ScancodeRightBracket,
            4, 20, 22, 26, // the game's A, Q, S, W keys
        };
        Assert.DoesNotContain(PlayerShortcuts.ScancodeC, others);
    }

    [Fact]
    public void ClipKeyAndLegendLineAndFileName()
    {
        Assert.True(PlayerShortcuts.SavesClip(PlayerShortcuts.ScancodeC));
        Assert.False(PlayerShortcuts.SavesClip(PlayerShortcuts.ScancodeR));
        Assert.Contains(ControlsLegend.For(GameSystem.GameBoy, true), l => l.Action == "Save a clip (GIF)" && l.Keyboard == "C");
        Assert.DoesNotContain(ControlsLegend.For(GameSystem.GameBoy, false), l => l.Action.Contains("clip"));
        Assert.Equal("Red 2026-10-11 16-00-00.gif", ScreenshotsFolder.FileName("Red", new DateTime(2026, 10, 11, 16, 0, 0), "gif"));
        Assert.EndsWith(".png", ScreenshotsFolder.FileName("Red", DateTime.Now));
    }
}
