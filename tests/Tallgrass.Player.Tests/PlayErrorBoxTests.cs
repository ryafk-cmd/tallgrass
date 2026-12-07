using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-27 review fix 1 (decision 10, plans/V200-27.md section 5): when the safety copy could not be made, the Player's
/// --show-errors box (the one the App's launch passes) shows exactly the decision 10 sentence: no "FAILED: " prefix, no extra text.</summary>
public class PlayErrorBoxTests
{
    [Fact]
    public void FailedSafetyCopyShowsExactlyTheDecisionTenText()
    {
        // both PS sites (migration and SAVE_RAM read-back) end with this result
        var (title, body) = Program.PlayErrorBox("FAILED: " + DsSaveMigration.FailedText);

        Assert.Equal("Tallgrass could not start this game", title);
        Assert.Equal("Tallgrass couldn't make a safety copy of this game's save, so it didn't start it. Nothing was changed.", body);
    }

    [Fact]
    public void OtherFailuresKeepTheirTextAndTheDiagnosticsHint()
    {
        var (_, body) = Program.PlayErrorBox("FAILED: retro_load_game failed");

        Assert.Equal("FAILED: retro_load_game failed\n\nDetails are in the Tallgrass log folder (Settings > Copy diagnostics).", body);
    }
}
