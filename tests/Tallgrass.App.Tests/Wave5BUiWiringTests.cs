using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowComfortSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Wave 5B UI wiring tests: Game Hub Overview Nuzlocke/Soul Link strip (B12), NuzlockeRunView custom clauses + graveyard killer/box, and Vault cross-gen lineage strip.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class Wave5BUiWiringTests : HeadlessTestBase
{
    private const string EmeraldGameId = "pokeemerald-emerald";

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public async Task GameHubNuzlockeStripIsHiddenWhenExtrasOffAndWorksWhenExtrasOn()
    {
        await Session.Dispatch(() =>
        {
            var (library, _) = NewLibraryWithEmerald(hack: false);
            var entry = new LibraryImporter(library).ReadManifest().Single();
            var window = new MainWindow(library, _ => { });
            try
            {
                window.Show();
                window.SelectCard(0);
                // Default install (Extras OFF / Classic): strip must not appear at all.
                Assert.Null(window.GetLogicalDescendants().OfType<WrapPanel>().FirstOrDefault(p => p.Name == "GameNuzlockeStrip"));
            }
            finally
            {
                window.Close();
            }

            // Turn Extras ON: with no run yet, Start Nuzlocke appears and creates + opens the run in 1 click.
            new AppPrefsStore(library).TurnAllExtrasOn();
            var withExtras = new MainWindow(library, _ => { });
            try
            {
                withExtras.Show();
                withExtras.SelectCard(0);
                Assert.NotNull(withExtras.GetLogicalDescendants().OfType<WrapPanel>().FirstOrDefault(p => p.Name == "GameNuzlockeStrip"));
                var startButton = withExtras.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "GameNuzlockeStartButton");
                Click(startButton);

                Assert.Equal(AppPage.NuzlockeRun, withExtras.CurrentPage);
                Assert.NotNull(withExtras.NuzlockeRunPage?.Run);
                Assert.True(withExtras.NuzlockeRunPage!.Run!.Active);
            }
            finally
            {
                withExtras.Close();
            }

            // With an active run + Soul Link, Overview shows alive/fainted summary, Open run, and Soul Link pill.
            var runStore = new NuzlockeStore(library);
            var existingId = NuzlockeRunView.RunIdFor(runStore, entry)!;
            var state = runStore.Read(existingId)!;
            state.Mons =
            [
                new NuzlockeMon { Id = 1, Species = 252, SpeciesName = "Treecko", Level = 10, Alive = true, Route = "0:16" },
                new NuzlockeMon { Id = 2, Species = 263, SpeciesName = "Zigzagoon", Level = 8, Alive = false, Route = "0:17", Killer = "Slaking" },
            ];
            runStore.Save(state);

            var partnerId = "pokefirered-firered";
            runStore.Save(new NuzlockeState { GameId = partnerId, Active = true });
            var link = new SoulLinkState { RunA = existingId, RunB = partnerId };
            link.Pairs.Add(new SoulLinkPair { MonIdA = 1, MonIdB = 1 });
            new SoulLinkStore(library).Save(link);

            var activeWin = new MainWindow(library, _ => { });
            try
            {
                activeWin.Show();
                activeWin.SelectCard(0);
                var summary = activeWin.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "GameNuzlockeSummary");
                Assert.Equal("Nuzlocke: 1 alive · 1 fainted", summary.Text);

                var soulLinkBtn = activeWin.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "GameSoulLinkButton");
                Assert.Contains("Soul Link", soulLinkBtn.Content?.ToString());

                var openBtn = activeWin.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "GameNuzlockeOpenButton");
                Click(openBtn);
                Assert.Equal(AppPage.NuzlockeRun, activeWin.CurrentPage);
            }
            finally
            {
                activeWin.Close();
            }

            return Task.FromResult(0);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task NuzlockeRunViewPersistsCustomClausesShowsKillerAndMovesToGraveyardBox()
    {
        await Session.Dispatch(async () =>
        {
            var (library, entry) = NuzlockeRunViewTests.EmeraldWithRun();
            var store = new NuzlockeStore(library);
            var state = store.Read(EmeraldGameId)!;
            state.Mons.Single(m => m.Id == 2).Alive = false;
            state.Mons.Single(m => m.Id == 2).DiedAtLevel = 7;
            state.Mons.Single(m => m.Id == 2).Killer = "Slaking";
            state.Mons.Single(m => m.Id == 2).Cause = "Facade crit";
            store.Save(state);

            // Create a synthetic Gen 3 Emerald save with both Treecko (#252) and Zigzagoon (#263) in the party.
            var savePath = LibrarySavePaths.BatterySavePath(library, entry);
            Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
            var raw = new byte[0x20000];
            for (var i = 0; i < 14; i++)
            {
                var off = i * 0x1000;
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(off + 0xFF4), (ushort)i);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(off + 0xFF8), 0x08012025u);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(off + 0xFFC), 1u);
            }

            var sav = new SAV3E(raw);
            sav.SetPartySlotAtIndex(new PK3 { Species = 252, CurrentLevel = 9, OriginalTrainerName = "MAY", PID = 252009, TID16 = 12345 }, 0);
            sav.SetPartySlotAtIndex(new PK3 { Species = 263, CurrentLevel = 7, OriginalTrainerName = "MAY", PID = 263007, TID16 = 12345 }, 1);
            await File.WriteAllBytesAsync(savePath, sav.Write().ToArray());

            var running = false;
            var page = new NuzlockeRunView(library, entry, () => running);

            // 1. Custom Nuzlocke clauses expose and persist ShinyClause, GiftStaticClause, EvolutionFamilyDupes.
            var shinyToggle = page.GetLogicalDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "NuzlockeRuleShinyClause");
            shinyToggle.IsChecked = true;
            var giftToggle = page.GetLogicalDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "NuzlockeRuleGiftStaticClause");
            giftToggle.IsChecked = true;
            var evoToggle = page.GetLogicalDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "NuzlockeRuleEvolutionFamilyDupes");
            evoToggle.IsChecked = true;

            var persisted = store.Read(EmeraldGameId)!;
            Assert.Equal("Custom", persisted.Rules.Preset);
            Assert.True(persisted.Rules.ShinyClause);
            Assert.True(persisted.Rules.GiftStaticClause);
            Assert.True(persisted.Rules.EvolutionFamilyDupes);

            // 2. Graveyard row shows Killer and Cause cleanly.
            var killerText = page.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "NuzlockeRunFallenKiller2");
            Assert.Equal("Fainted · vs Slaking (Facade crit)", killerText.Text);

            // 3. Move to Graveyard box button is disabled when game is running, and works when closed.
            running = true;
            page.CheckGame();
            var moveDisabled = page.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "NuzlockeRunMoveGraveyard2");
            Assert.False(moveDisabled.IsEnabled);

            running = false;
            page.CheckGame();
            var moveEnabled = page.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "NuzlockeRunMoveGraveyard2");
            Assert.True(moveEnabled.IsEnabled);
            Click(moveEnabled);
            await page.GraveyardMoveTask;

            Assert.False(page.StatusIsProblem);
            Assert.Contains("Backup saved:", page.Status);

            var updatedSave = SaveUtil.GetSaveFile(await File.ReadAllBytesAsync(savePath));
            Assert.NotNull(updatedSave);
            Assert.Equal(1, updatedSave!.PartyCount);
            Assert.Equal(252, updatedSave.PartyData[0].Species);
            return 0;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task VaultViewShowsCrossGenJourneyAndMultiGenerationBadge()
    {
        await Session.Dispatch(() =>
        {
            var library = Path.Combine(Path.GetTempPath(), "tg-w5b-vault-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(library);
            var entry = new VaultEntry
            {
                Id = "sceptile-1",
                FileName = "sceptile-1.pk4",
                Species = 254,
                SpeciesName = "Sceptile",
                Nickname = "Leafy",
                Level = 58,
                Generation = 4,
                FromGame = "Platinum",
                Journey =
                [
                    new LineageHop("Emerald", 3, LineageHopKind.Origin, "2026-11-20T00:00:00Z"),
                    new LineageHop("Emerald", 3, LineageHopKind.Champion, "2026-11-21T00:00:00Z", "Hoenn Champion"),
                    new LineageHop("Vault", 3, LineageHopKind.VaultDeposit, "2026-11-22T00:00:00Z"),
                    new LineageHop("Platinum", 4, LineageHopKind.VaultWithdraw, "2026-11-23T00:00:00Z"),
                ],
            };
            var vaultStore = new VaultStore(library);
            Directory.CreateDirectory(vaultStore.FolderPath);
            var pk = new PK4 { Species = 254, CurrentLevel = 58, OriginalTrainerName = "MAY" };
            File.WriteAllBytes(Path.Combine(vaultStore.FolderPath, entry.FileName), pk.Data.ToArray());
            vaultStore.SaveIndex(new VaultIndex { Entries = [entry] });

            var view = new VaultView(library, [], () => false);
            Assert.False(view.LineageVisible);
            Assert.Empty(view.LineageTexts);

            view.ClickRef(new VaultItemRef(entry.Id));
            Assert.True(view.LineageVisible);
            var texts = view.LineageTexts;
            Assert.Contains("2 generations", texts);
            Assert.Contains("Journey: Emerald (Hoenn Champion) → Vault → Platinum", texts);
            return Task.FromResult(0);
        }, CancellationToken.None);
    }
}
