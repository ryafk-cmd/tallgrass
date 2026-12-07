using PKHeX.Core;
using Xunit;
using Xunit.Abstractions;

namespace Tallgrass.Core.Tests;

/// <summary>Task V135-2: spike for the item finder. Does PKHeX give one "item, count, pocket" list for every generation Tallgrass reads?
/// Blank saves built in memory; a bag item, a PC item (where the generation has a PC item list) and a held item are written, the save is
/// written out and re-read from the bytes, then flattened into (pocket, item name, count) rows. See plans/V135-2.md.</summary>
public class ItemFinderSpikeTests(ITestOutputHelper output)
{
    /// <summary>One representative game per save layout Tallgrass reads: Gen 1 to Gen 7.</summary>
    public static TheoryData<GameVersion, bool, bool> Versions => new()
    {
        // version, has a PC item list, has a held item on Pokemon
        { GameVersion.RD, true, false },
        { GameVersion.GD, true, true },
        { GameVersion.C, true, true },
        { GameVersion.R, true, true },
        { GameVersion.E, true, true },
        { GameVersion.FR, true, true },
        { GameVersion.D, false, true },
        { GameVersion.Pt, false, true },
        { GameVersion.HG, false, true },
        { GameVersion.B, false, true },
        { GameVersion.B2, false, true },
        { GameVersion.X, false, true },
        { GameVersion.AS, false, true },
        { GameVersion.SN, false, true },
        { GameVersion.US, false, true },
    };

    /// <summary>The shape V135-3 will index: one row per stack, wherever it sits.</summary>
    private sealed record Row(string Where, string Pocket, string Item, int Count);

    private static List<Row> Flatten(SaveFile sav)
    {
        var names = GameInfo.Strings.GetItemStrings(sav.Context, sav.Version);
        var rows = new List<Row>();
        foreach (var pouch in sav.Inventory.Pouches)
        {
            foreach (var slot in pouch.Items)
            {
                if (slot.Count > 0 && slot.Index > 0 && slot.Index < names.Length)
                {
                    rows.Add(new Row(pouch.Type == InventoryType.PCItems ? "pc" : "bag", pouch.Type.ToString(), names[slot.Index], slot.Count));
                }
            }
        }

        foreach (var pk in sav.PartyData.Concat(sav.BoxData))
        {
            if (pk.Species != 0 && pk.Format >= 2 && pk.HeldItem > 0)
            {
                var held = GameInfo.Strings.GetItemStrings(pk.Context, GameVersion.Any);
                if (pk.HeldItem < held.Length)
                {
                    rows.Add(new Row("held", "Held", held[pk.HeldItem], 1));
                }
            }
        }

        return rows;
    }


    [Theory]
    [MemberData(nameof(Versions))]
    public void EveryGenerationListsBagPcAndHeldItems(GameVersion version, bool hasPcItems, bool hasHeld)
    {
        var sav = BlankSaveFile.Get(version, "TALL");
        var names = GameInfo.Strings.GetItemStrings(sav.Context, sav.Version);
        var potion = Array.IndexOf(names, "Potion");
        var antidote = Array.IndexOf(names, "Antidote");
        Assert.True(potion > 0 && antidote > 0, $"{version}: Potion/Antidote not in the item list");

        var bag = sav.Inventory;
        output.WriteLine($"{version} pockets: " + string.Join(", ", bag.Pouches.Select(p => $"{p.Type}({p.Items.Length})")));
        var main = bag.Pouches.First(p => p.Type == InventoryType.Items);
        main.Items[0].Index = potion;
        main.Items[0].Count = 7;
        InventoryPouch? pc = bag.Pouches.FirstOrDefault(p => p.Type == InventoryType.PCItems);
        Assert.Equal(hasPcItems, pc is not null);
        if (pc is not null)
        {
            pc.Items[0].Index = antidote;
            pc.Items[0].Count = 3;
        }


        bag.CopyTo(sav);

        if (hasHeld)
        {
            var pk = sav.BlankPKM;
            pk.Species = 25;
            pk.CurrentLevel = 5;
            pk.HeldItem = Array.IndexOf(GameInfo.Strings.GetItemStrings(pk.Context, GameVersion.Any), "Potion");
            pk.ResetPartyStats();
            sav.SetPartySlotAtIndex(pk, 0);
        }

        var rows = Flatten(sav);
        output.WriteLine($"{version}: " + string.Join("; ", rows.Select(r => $"{r.Where}/{r.Pocket} {r.Item} x{r.Count}")));

        Assert.Contains(rows, r => r is { Where: "bag", Pocket: "Items", Item: "Potion", Count: 7 });
        if (hasPcItems)
        {
            Assert.Contains(rows, r => r is { Where: "pc", Item: "Antidote", Count: 3 });
        }

        bag.CopyTo(sav);

        if (hasHeld)
        {
            Assert.Contains(rows, r => r is { Where: "held", Item: "Potion" });
        }
    }

    private static string Repo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? "";
    }

    /// <summary>A real save Ryan supplied (git-ignored, so skipped when absent; the FireRed .sav in test-games is all 0xFF, a never-played file PKHeX rejects): loaded the way the Library loads them, not built blank.</summary>
    [Theory]
    [InlineData("fixtures/platinum-d1-4.sav", 4)]
    public void RealSavesListTheirBagThroughSaveUtil(string file, int generation)
    {
        var path = Path.Combine(Repo(), "test-games", file);
        if (!File.Exists(path))
        {
            return;
        }

        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var sav));
        Assert.Equal(generation, sav.Generation);
        var rows = Flatten(sav);
        output.WriteLine($"{file}: {sav.Inventory.Pouches.Count} pouches, {rows.Count} rows; " + string.Join("; ", rows.Take(8).Select(r => $"{r.Where}/{r.Pocket} {r.Item} x{r.Count}")));
        Assert.NotEmpty(sav.Inventory.Pouches);
        Assert.All(rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Item)));
    }
}
