using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V126-3: save state names from the live reader (Gen 3/4 only), stored beside the state.</summary>
public class StateLabelTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-statelabel-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static LiveSnapshot Snap(string id, int group, int number, int badges = 2) =>
        new(id, [new LivePartyMon(252, "Treecko", 7, 20, 20, [1], ["Pound"])], badges, badges, 0, group, number);

    private sealed class FakeCore : ICoreState
    {
        public byte[] Serialize() => [1, 2, 3];
        public bool Unserialize(byte[] state) => true;
        public byte[] CaptureThumbnailPng() => [9];
    }

    [Fact]
    public void Gen3NamesPlaceLeadAndBadges()
    {
        Assert.Equal("Route 101 · Treecko Lv 7 · 2 badges", StateLabel.For(Snap("pokeemerald", 0, 16)));
        Assert.Equal("Route 101 · Treecko Lv 7 · 1 badge", StateLabel.For(Snap("pokeemerald", 0, 16, 1)));
    }

    [Fact]
    public void Gen1Gen2AndUnreadableMomentsGiveNoName()
    {
        Assert.Null(StateLabel.For(Snap("pokered", 0, 0)));
        Assert.Null(StateLabel.For(Snap("pokecrystal", 1, 1)));
        Assert.Null(StateLabel.For(null));
        Assert.Null(StateLabel.For(new LiveSnapshot("pokeemerald", [], 0, 0, 0, 0, 16)));
    }

    [Fact]
    public void AHackWithoutNamesUsesTheMapIdText() =>
        Assert.StartsWith("Map 16 · ", StateLabel.For(Snap("pokeemerald", 0, 16), useNames: false));

    [Fact]
    public void ManagerKeepsTheNameBesideTheStateAndClearsItOnAnUnnamedSave()
    {
        var manager = new SaveStateManager(_root);
        manager.Save(new FakeCore(), 0, "Route 101 · Treecko Lv 7 · 2 badges");
        Assert.Equal("Route 101 · Treecko Lv 7 · 2 badges", manager.LabelOf(0));
        Assert.Equal("Route 101 · Treecko Lv 7 · 2 badges", SaveStateManager.ReadLabel(_root, 0));
        Assert.Null(manager.LabelOf(1));

        manager.Save(new FakeCore(), 0);
        Assert.Null(manager.LabelOf(0));
        Assert.True(manager.HasSlot(0), "the state itself still saved");
    }
}
