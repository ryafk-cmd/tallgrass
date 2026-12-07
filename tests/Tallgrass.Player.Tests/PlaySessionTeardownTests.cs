using Tallgrass.Player.Sdl;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-29c seam 4: the order PlaySession stops and frees things in, through a recording fake of the steps.</summary>
public sealed class PlaySessionTeardownTests
{
    private const string FullOrder = "stream-overlay,ds-link,printer,look-textures,has-frame-texture,frame-texture,slot-pictures,ui,renderer,window";

    private static TeardownSteps Recording(List<string> calls, bool hasTexture = true, string? throwAt = null)
    {
        void Step(string name)
        {
            calls.Add(name);
            if (name == throwAt)
            {
                throw new InvalidOperationException(name);
            }
        }

        return new TeardownSteps
        {
            StopStreamOverlay = () => Step("stream-overlay"),
            DisposeDsLink = () => Step("ds-link"),
            DisposePrinter = () => Step("printer"),
            DestroyLookTextures = () => Step("look-textures"),
            HasFrameTexture = () => { Step("has-frame-texture"); return hasTexture; },
            DestroyFrameTexture = () => Step("frame-texture"),
            DestroySlotPictures = () => Step("slot-pictures"),
            DisposeUi = () => Step("ui"),
            DestroyRenderer = () => Step("renderer"),
            DestroyWindow = () => Step("window"),
        };
    }

    [Fact]
    public void ServersThenTexturesThenUiThenTheRendererBeforeItsWindow()
    {
        var calls = new List<string>();
        PlayTeardown.Run(Recording(calls));

        Assert.Equal(FullOrder, string.Join(",", calls));
    }

    [Fact]
    public void NoFrameTextureIsDestroyedWhenNoneWasMade()
    {
        var calls = new List<string>();
        PlayTeardown.Run(Recording(calls, hasTexture: false));

        Assert.Equal("stream-overlay,ds-link,printer,look-textures,has-frame-texture,slot-pictures,ui,renderer,window", string.Join(",", calls));
        Assert.DoesNotContain("frame-texture", calls);
    }

    [Fact]
    public void TheTextureCheckRunsAfterTheLookTexturesAreGone()
    {
        var calls = new List<string>();
        PlayTeardown.Run(Recording(calls));

        Assert.True(calls.IndexOf("has-frame-texture") > calls.IndexOf("look-textures"));
    }

    [Fact]
    public void AThrowingStepStopsTheLaterSteps()
    {
        var calls = new List<string>();

        Assert.Throws<InvalidOperationException>(() => PlayTeardown.Run(Recording(calls, throwAt: "printer")));
        Assert.Equal("stream-overlay,ds-link,printer", string.Join(",", calls));
    }
}
