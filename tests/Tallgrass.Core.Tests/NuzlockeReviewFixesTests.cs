using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200-32 and V200-34 review fixes: the pause menu's Undo row says what it will take back in a few words and gets the room
/// its short name leaves; the in-game toast is centred on the game picture, not on the whole window with the side column.</summary>
public sealed class NuzlockeReviewFixesTests
{
    private static NuzlockeState RunWithStarter()
    {
        var state = new NuzlockeState { GameId = "pokeemerald-test", Rules = NuzlockeRules.Classic };
        var tracker = new NuzlockeTracker(state, generation: 3, confirmReads: 1);
        tracker.Update(new LiveSnapshot("test", [new LivePartyMon(252, "Treecko", 9, 20, 30, [33], ["Pound"])], 0, 0, 100, 0, 16));
        return state;
    }

    private static string UndoValue(NuzlockeFixSetting fixes) => fixes.UndoLabel["Undo: ".Length..];

    [Fact]
    public void TheUndoRowNamesTheLastFixInAFewWords()
    {
        var state = RunWithStarter();
        var fixes = new NuzlockeFixSetting(3);
        fixes.Refresh(state, "0:17", "pokeemerald", foeSpecies: 4, foeLevel: 5);

        Assert.True(fixes.Request(MenuRow.NuzlockeAddCatch));
        fixes.ApplyPending();
        Assert.Equal("Undo: Charmander caught", fixes.UndoLabel);

        Assert.True(fixes.Request(MenuRow.NuzlockeMarkDead));
        fixes.ApplyPending();
        Assert.Equal("Undo: Treecko fainted", fixes.UndoLabel);

        fixes.Refresh(state, "0:19", "pokeemerald", null, null);
        fixes.ToggleRoute();
        Assert.True(fixes.Request(MenuRow.NuzlockeMarkRoute));
        fixes.ApplyPending();
        Assert.Equal($"Undo: {NuzlockePanelModel.RouteName("0:19", "pokeemerald")} failed", fixes.UndoLabel);
    }

    [Fact]
    public void TheUndoValueStaysShortForTheLongestNameAndPlace()
    {
        var longestSpecies = Enumerable.Range(1, NuzlockeFixes.SpeciesCount(3)).Select(NuzlockeFixes.SpeciesName).MaxBy(n => n.Length)!;
        var longestPlace = MapNames.All("pokeemerald").MaxBy(n => n.Value.Length).Key;
        var state = new NuzlockeState { GameId = "pokeemerald-test", Rules = NuzlockeRules.Classic };
        var fixes = new NuzlockeFixSetting(3);
        var species = Enumerable.Range(1, NuzlockeFixes.SpeciesCount(3)).First(s => NuzlockeFixes.SpeciesName(s) == longestSpecies);
        fixes.Refresh(state, longestPlace, "pokeemerald", foeSpecies: species, foeLevel: 5);
        Assert.True(fixes.Request(MenuRow.NuzlockeAddCatch));
        fixes.ApplyPending();
        var caught = UndoValue(fixes);
        Assert.Equal($"{longestSpecies} caught", caught);

        // A route with no catch, marked failed, under the longest place name: the place is clipped as on the Mark row.
        var other = MapNames.All("pokeemerald").Where(n => n.Key != longestPlace).MaxBy(n => n.Value.Length).Key;
        fixes.Refresh(state, other, "pokeemerald", null, null);
        fixes.ToggleRoute();
        Assert.True(fixes.Request(MenuRow.NuzlockeMarkRoute));
        fixes.ApplyPending();
        var route = UndoValue(fixes);
        Assert.EndsWith(" failed", route, StringComparison.Ordinal);

        // The old text ("Added Charmander on Route 101") lost its end in half a row; the new one is at most 25 characters.
        Assert.All(new[] { caught, route }, v => Assert.True(v.Length <= 25, $"'{v}' is {v.Length} characters"));
    }

    [Theory]
    [InlineData(400, 40, 10, 350)]  // "Undo" is short: the value gets the rest of the row
    [InlineData(400, 300, 10, 200)] // a long name keeps the value to half the row, as before
    [InlineData(400, 150, 10, 240)]
    public void ARowValueGetsTheRoomItsNameLeaves(int room, int nameWidth, int gap, int expected) =>
        Assert.Equal(expected, PausePanelLayout.ValueRoom(room, nameWidth, gap));

    [Theory]
    [InlineData(1100, 720)]
    [InlineData(1280, 800)]
    [InlineData(1500, 720)]
    public void TheToastIsCentredOnTheGamePictureNotTheWindow(int width, int height)
    {
        var panel = HudRail.Width(width, height, expanded: true);
        Assert.True(panel > 0);
        var scale = 3;
        const string toast = "May I catch this? No: duplicate";
        var left = HudRail.ToastLeft(width, panel, scale, toast.Length);
        var centrePx = (left + (toast.Length * 8 / 2f)) * scale;
        Assert.Equal((width - panel) / 2f, centrePx, 1);

        // No side column: the window centre, as before.
        Assert.Equal((width / (float)scale - (toast.Length * 8)) / 2, HudRail.ToastLeft(width, 0, scale, toast.Length));
    }
}
