using System.Text.Json.Nodes;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-25 A3: the handheld look saved in app-prefs.json (DisplayPrefs.HandheldLooks).</summary>
public sealed class HandheldLookStoreTests
{
    private static readonly HandheldLookChoice Sharp = new(ColourCorrection.On, FrameBlending.Smart, ScaleMode.SharpBilinear);

    private static AppPrefsStore NewStore() => new(Directory.CreateTempSubdirectory("tallgrass-look-").FullName);

    /// <summary>Writes <paramref name="looks"/> (raw JSON) as Display.HandheldLooks of the saved file, next to a GBA CRT filter.</summary>
    private static void WriteRawLooks(AppPrefsStore store, string looks)
    {
        store.Update(p => p with { Display = p.Display.WithFilter(GameSystem.GameBoyAdvance, HandheldFilter.Crt), PkhexPath = "kept" });
        var root = JsonNode.Parse(File.ReadAllText(store.Path))!;
        root["data"]!["Display"]!["HandheldLooks"] = JsonNode.Parse(looks);
        File.WriteAllText(store.Path, root.ToJsonString());
    }

    [Fact]
    public void RoundTrip()
    {
        var store = NewStore();
        store.Update(p => p with { Display = p.Display.WithLook(GameSystem.GameBoyAdvance, Sharp) });
        store.Update(p => p with { Display = p.Display.WithLook(GameSystem.GameBoyColor, HandheldLookChoice.Default with { Blending = FrameBlending.LcdGhosting }) });
        var read = new AppPrefsStore(Path.GetDirectoryName(store.Path)!).Read().Display;
        Assert.Equal(Sharp, read.LookFor(GameSystem.GameBoyAdvance));
        Assert.Equal(FrameBlending.LcdGhosting, read.LookFor(GameSystem.GameBoyColor).Blending);
        Assert.Equal(HandheldLookChoice.Default, read.LookFor(GameSystem.GameBoy));
        Assert.Equal(HandheldLookChoice.Default, read.LookFor(GameSystem.NintendoDS));
        Assert.Contains("\"SharpBilinear\"", File.ReadAllText(store.Path), StringComparison.Ordinal);
    }

    [Fact]
    public void OldFileGivesDefaults()
    {
        var store = NewStore();
        store.Update(p => p with { Display = p.Display.WithFilter(GameSystem.GameBoy, HandheldFilter.Lcd) });
        Assert.DoesNotContain("HandheldLooks", File.ReadAllText(store.Path), StringComparison.Ordinal);
        var read = store.Read().Display;
        Assert.Null(read.HandheldLooks);
        foreach (var system in Enum.GetValues<GameSystem>())
        {
            Assert.Equal(HandheldLookChoice.Default, read.LookFor(system));
        }

        Assert.Equal(HandheldFilter.Lcd, read.FilterFor(GameSystem.GameBoy));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("\"zoom\"")]
    [InlineData("[1, 2]")]
    [InlineData("{\"GameBoyAdvance\": 7}")]
    [InlineData("{\"GameBoyAdvance\": {\"Scale\": \"zoom\"}}")]
    [InlineData("{\"GameBoyAdvance\": {\"Scale\": true, \"Colour\": [1], \"Blending\": {}}}")]
    [InlineData("{\"GameBoyAdvance\": {\"Scale\": \"1\", \"Colour\": \"On, Off\", \"Blending\": 1.5}}")]
    public void WrongTypeKeepsOtherSettingsAndFile(string looks)
    {
        var store = NewStore();
        WriteRawLooks(store, looks);
        var read = store.Read();
        Assert.True(File.Exists(store.Path));
        Assert.False(File.Exists(store.Path + ".corrupt"));
        Assert.Equal("kept", read.PkhexPath);
        Assert.Equal(HandheldFilter.Crt, read.Display.FilterFor(GameSystem.GameBoyAdvance));
        Assert.Equal(HandheldLookChoice.Default, read.Display.LookFor(GameSystem.GameBoyAdvance));

        // A later change rewrites the field cleanly.
        var updated = store.Update(p => p with { Display = p.Display.WithLook(GameSystem.GameBoy, Sharp) }).Display;
        Assert.Equal(Sharp, updated.LookFor(GameSystem.GameBoy));
        Assert.Equal(HandheldLookChoice.Default, updated.LookFor(GameSystem.GameBoyAdvance));
    }

    [Fact]
    public void UndefinedNumberIsDefault()
    {
        var store = NewStore();
        WriteRawLooks(store, "{\"GameBoyAdvance\": {\"Colour\": 1, \"Blending\": 99, \"Scale\": -1}, \"GameBoyColor\": {\"Blending\": \"lcdghosting\"}}");
        var read = store.Read().Display;
        Assert.Equal(new HandheldLookChoice(ColourCorrection.On, FrameBlending.Off, ScaleMode.WholePixels), read.LookFor(GameSystem.GameBoyAdvance));
        Assert.Equal(FrameBlending.LcdGhosting, read.LookFor(GameSystem.GameBoyColor).Blending);
    }

    [Fact]
    public void KeptByReset()
    {
        var store = NewStore();
        store.Update(p => p with { Display = p.Display.WithLook(GameSystem.GameBoyAdvance, Sharp) });
        store.Choose(PlayStyle.Helper, "1.9.0");
        Assert.Equal(Sharp, store.Read().Display.LookFor(GameSystem.GameBoyAdvance));
        store.ResetToClassic();
        Assert.Equal(Sharp, store.Read().Display.LookFor(GameSystem.GameBoyAdvance));
    }

    [Fact]
    public void DefaultsWriteNothingNew()
    {
        var store = NewStore();
        store.Update(p => p with { Display = p.Display.WithLook(GameSystem.GameBoyAdvance, Sharp) });
        store.Update(p => p with { Display = p.Display.WithLook(GameSystem.GameBoyAdvance, HandheldLookChoice.Default) });
        Assert.DoesNotContain("HandheldLooks", File.ReadAllText(store.Path), StringComparison.Ordinal);
        var display = new DisplayPrefs();
        Assert.Equal(display, display.WithLook(GameSystem.GameBoy, HandheldLookChoice.Default));
        Assert.Equal(display, display.WithLook(GameSystem.NintendoDS, Sharp));
        Assert.Equal(display, display.WithLook(GameSystem.Nintendo3DS, Sharp));
    }
}
