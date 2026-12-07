using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.PrintsViewSupport;
using static Tallgrass.App.Tests.MainWindowStructureSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V18-3: the Pokewalker page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class PokewalkerViewTests : HeadlessTestBase
{
    /// <summary>A library with one HeartGold entry (game code IPKE) and a battery save with one box Pokemon and course 0 open.</summary>
    internal static string NewLibraryWithHeartGold()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-hg-").FullName;
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON HG").CopyTo(header, 0x00);
        System.Text.Encoding.ASCII.GetBytes("IPKE").CopyTo(header, 0x0C);
        header[0x15C] = 0x56; header[0x15D] = 0xCF;
        var source = Path.Combine(dir, "heartgold.nds.src");
        File.WriteAllBytes(source, header);
        var libraryDir = Path.Combine(dir, "library");
        var importer = new LibraryImporter(libraryDir);
        importer.Import(source, _ => false);
        var entry = importer.ReadManifest().Single();

        var sav = new SAV4HGSS(new byte[0x80000]) { OT = "ASH", TID16 = 1234, SID16 = 4321, Version = GameVersion.HG, Language = (int)LanguageID.English };
        var flags = new bool[SAV4HGSS.PokewalkerCourseFlagCount];
        flags[0] = true;
        sav.SetPokewalkerCoursesUnlocked(flags);
        var pk = sav.BlankPKM;
        pk.Species = 16;
        pk.CurrentLevel = 10;
        pk.EXP = Experience.GetEXP(10, pk.PersonalInfo.EXPGrowth);
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.SID16 = sav.SID16;
        pk.PID = 0xABCDEF01;
        pk.ResetPartyStats();
        sav.SetBoxSlotAtIndex(pk, 0, 0);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(libraryDir, entry), sav.Write().ToArray());
        return libraryDir;
    }

    [Fact]
    public async Task ThePokewalkerPageOnlyShowsForHeartGoldAndSendsAndBringsHomeAPokemon()
    {
        await Session.Dispatch(() =>
        {
            // V200-14 step 2.7: the Tools page is gone; a HeartGold or SoulSilver page's Connect tab opens the Pokewalker
            // (GameHubActionsTests, ContextualActionsTests).
            var library = NewLibraryWithHeartGold();
            new AppPrefsStore(library).SetExtra("pokewalker", true); // V200-6: the Pokewalker is an Extra, off for a new library
            var now = new DateTimeOffset(2026, 10, 3, 9, 0, 0, TimeSpan.Zero);
            var window = new MainWindow(library, _ => { })
            {
                _gameRunningOverride = () => false,
                _pokewalkerLoadSave = b => new SAV4HGSS(b),
                _pokewalkerNow = () => now,
            };
            window.Show();
            window.GoTo(AppPage.Pokewalker);
            Assert.Equal("Back to Home", window.FindControl<Button>("BackButton")!.Content);
            var start = PrintsButton(window, "PokewalkerStartButton")!;
            Assert.NotNull(start);
            Click(start);
            Assert.Contains("set off on", window.PokewalkerPage!.StatusText, StringComparison.Ordinal);
            Assert.NotNull(PrintsButton(window, "PokewalkerReturnButton"));
            Assert.Null(PrintsButton(window, "PokewalkerStartButton"));

            now = now.AddHours(1);
            Click(PrintsButton(window, "PokewalkerReturnButton")!);
            Assert.NotEmpty(window.PokewalkerPage.StatusText);
            Assert.DoesNotContain("⚠", window.PokewalkerPage.StatusText, StringComparison.Ordinal);
            Assert.NotNull(PrintsButton(window, "PokewalkerStartButton"));
            window.Close();
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
