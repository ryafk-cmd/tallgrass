namespace Tallgrass.Player.Sdl;

/// <summary>V200-29c seam 4: the session's stop-and-free steps, as PlaySession fills them (each is the statement its finally ran).</summary>
internal sealed class TeardownSteps
{
    public required Action StopStreamOverlay { get; init; }

    public required Action DisposeDsLink { get; init; }

    public required Action DisposePrinter { get; init; }

    public required Action DestroyLookTextures { get; init; }

    /// <summary>Read when its turn comes: is there a game texture to destroy (0 = never made)?</summary>
    public required Func<bool> HasFrameTexture { get; init; }

    public required Action DestroyFrameTexture { get; init; }

    public required Action DestroySlotPictures { get; init; }

    public required Action DisposeUi { get; init; }

    public required Action DestroyRenderer { get; init; }

    public required Action DestroyWindow { get; init; }
}

/// <summary>V200-29c seam 4: the teardown ORDER. The servers and the link stop first, then every texture, the UI painter, and the
/// renderer before its window. A step that throws stops the later ones, as in PlaySession's finally before.</summary>
internal static class PlayTeardown
{
    internal static void Run(TeardownSteps steps)
    {
        steps.StopStreamOverlay();
        steps.DisposeDsLink();
        steps.DisposePrinter();
        steps.DestroyLookTextures();
        if (steps.HasFrameTexture())
        {
            steps.DestroyFrameTexture();
        }

        steps.DestroySlotPictures();
        steps.DisposeUi();
        steps.DestroyRenderer();
        steps.DestroyWindow();
    }
}
