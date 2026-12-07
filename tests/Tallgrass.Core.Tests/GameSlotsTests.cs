using Xunit;
using Tallgrass.Core;

namespace Tallgrass.Core.Tests;

public sealed class GameSlotsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tg-slots-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private void Put(string name, DateTimeOffset? at = null, bool picture = true)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(Path.Combine(_folder, name + ".state"), [1, 2, 3]);
        if (picture)
        {
            File.WriteAllBytes(Path.Combine(_folder, name + ".png"), [4]);
        }

        if (at is { } t)
        {
            File.WriteAllText(Path.Combine(_folder, name + ".meta"), t.ToString("O"));
        }
    }

    [Fact]
    public void AFolderThatDoesNotExistShowsNothingAndIsNotCreated()
    {
        Assert.Empty(GameSlots.Numbered(_folder, DateTimeOffset.Now));
        Assert.Null(GameSlots.Auto(_folder, DateTimeOffset.Now));
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void SlotsComeBackInOrderWithLabelsPicturesAndWhen()
    {
        var now = DateTimeOffset.Now;
        Put("slot2", now.AddHours(-3));
        Put("slot0", now.AddMinutes(-10), picture: false);
        Put("quick", now.AddDays(-2));
        Put("auto", now.AddSeconds(-30));
        var slots = GameSlots.Numbered(_folder, now);
        Assert.Equal([0, 2, SaveStateManager.QuickSlot], slots.Select(s => s.Slot));
        Assert.Equal(["Slot 1", "Slot 3", "Quick save"], slots.Select(s => s.Label));
        Assert.Equal(["10 minutes ago", "3 hours ago", "2 days ago"], slots.Select(s => s.When));
        Assert.Null(slots[0].ThumbnailPath);
        Assert.NotNull(slots[1].ThumbnailPath);
        var auto = GameSlots.Auto(_folder, now)!;
        Assert.True(auto.IsAuto);
        Assert.Equal("just now", auto.When);
    }

    [Fact]
    public void ASlotCarriesItsOwnNameWhenALabelFileSitsBesideTheState()
    {
        var now = DateTimeOffset.Now;
        Put("slot0", now.AddMinutes(-5));
        Put("slot1", now.AddMinutes(-6));
        File.WriteAllText(Path.Combine(_folder, "slot0.label"), "Route 101 · Treecko Lv 7 · 2 badges\n");
        var slots = GameSlots.Numbered(_folder, now);
        Assert.Equal("Route 101 · Treecko Lv 7 · 2 badges", slots[0].Name);
        Assert.Equal("Route 101 · Treecko Lv 7 · 2 badges", slots[0].Title);
        Assert.Null(slots[1].Name);
        Assert.Equal("Slot 2", slots[1].Title);
    }

    [Fact]
    public void AStateWithNoDateSaysEarlier()
    {
        Put("slot1");
        Assert.Equal("earlier", GameSlots.Numbered(_folder, DateTimeOffset.Now).Single().When);
    }

    [Fact]
    public void GridListsEveryCellWithPicturesForFilledOnes()
    {
        var now = DateTimeOffset.Now;
        Put("slot0", now.AddMinutes(-10));
        Put("slot3", now.AddHours(-2), picture: false);
        Put("slot9", now.AddDays(-1));
        Put("quick", now);
        File.WriteAllText(Path.Combine(_folder, "slot9.label"), "Route 3");

        var grid = GameSlots.Grid(_folder, now, 10);

        Assert.Equal(Enumerable.Range(0, 10), grid.Select(c => c.Slot));
        Assert.Equal(Enumerable.Range(1, 10).Select(n => $"Slot {n}"), grid.Select(c => c.Label));
        Assert.Equal([0, 3, 9], grid.Where(c => !c.IsEmpty).Select(c => c.Slot));
        Assert.Equal(Path.Combine(_folder, "slot0.png"), grid[0].State!.ThumbnailPath);
        Assert.Null(grid[3].State!.ThumbnailPath);
        Assert.Equal("Route 3", grid[9].State!.Title);
        Assert.Equal("1 day ago", grid[9].State!.When);
        Assert.True(grid[1].IsEmpty);
        Assert.Empty(GameSlots.Grid(_folder, now, 0));
    }

    [Fact]
    public void NumberedStillListsSlotCountSlots()
    {
        var now = DateTimeOffset.Now;
        for (var i = 0; i < 10; i++)
        {
            Put($"slot{i}", now);
        }

        var numbered = GameSlots.Numbered(_folder, now);

        Assert.Equal(Enumerable.Range(0, SaveStateManager.SlotCount), numbered.Select(s => s.Slot));
        Assert.False(Directory.Exists(Path.Combine(_folder, "nothing")));
        Assert.Equal(4, GameSlots.Grid(Path.Combine(_folder, "nothing"), now, 4).Count(c => c.IsEmpty));
        Assert.False(Directory.Exists(Path.Combine(_folder, "nothing")));
    }

    [Fact]
    public void ALauncherUsesTheSlotStartWhenAskedAndTheNormalOneOtherwise()
    {
        var entry = new LibraryEntry(GameSystem.GameBoy, "G", "", "USA/Europe", 1, "g.gb", "sha", DateTimeOffset.UtcNow, "g.gb");
        var normal = 0;
        var slotsSeen = new List<int>();
        var launcher = new GameLauncher(_ => { normal++; return () => true; }, debounce: TimeSpan.Zero)
        {
            StartFromSlot = (_, s) => { slotsSeen.Add(s); return () => false; },
        };
        Assert.Equal(LaunchOutcome.Started, launcher.Launch(entry, 2).Outcome);
        Assert.Equal(LaunchOutcome.Started, launcher.Launch(entry).Outcome);
        Assert.Equal([2], slotsSeen);
        Assert.Equal(1, normal);
    }
}
