using PKHeX.Core;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.VaultViewSupport;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V119-4: Export save, Import save and Open save folder on the Game page. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowSaveTransferTests : HeadlessTestBase
{
    private static byte[] RedSave(string ot, ushort tid)
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = ot, TID16 = tid };
        sav.SetPartySlotAtIndex(Mon(sav, 25, 30, 33), 0);
        var bytes = sav.Write().ToArray();
        bytes[0x30C1] = 0xFF; // empty current-box list terminator, so SaveUtil detects the synthetic save (knowledge/ui-map.md)
        bytes[0x260A] = 51; // wCurMap, as in GamePagePartyTests
        return bytes;
    }

    [Fact]
    public async Task GamePageExportsAndImportsASaveWithABackupAndRefusesAFileThatIsNotASave()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var entry = new LibraryImporter(libraryDir).ReadManifest().Single();
            var live = LibrarySavePaths.BatterySavePath(libraryDir, entry);
            var scratch = Path.Combine(Path.GetTempPath(), "tallgrass-xfer-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            var revealed = new List<string>();
            var window = new MainWindow(libraryDir, _ => { });
            window.Show();
            window.RevealFile = revealed.Add;
            window.SelectCard(0);
            Assert.Contains("Export save", window.GameOptionLabels);
            Assert.Contains("Import save", window.GameOptionLabels);
            Assert.Contains("Open save folder", window.GameOptionLabels);

            // No save yet: export says why, import can bring one in with nothing to back up.
            Assert.Contains("no save yet", window.ExportSaveAsync(entry).GetAwaiter().GetResult(), StringComparison.Ordinal);
            var first = Path.Combine(scratch, "first.sav");
            File.WriteAllBytes(first, RedSave("ONE", 1));
            window.SaveImportPicker = () => Task.FromResult<string?>(first);
            Assert.Contains("There was no save to back up", window.ImportSaveAsync(entry).GetAwaiter().GetResult(), StringComparison.Ordinal);
            Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(live));

            // Export copies it to the picked file and shows it; cancelling writes nothing.
            var exported = Path.Combine(scratch, "out.sav");
            window.SaveExportPicker = _ => Task.FromResult<string?>(null);
            Assert.Contains("no file chosen", window.ExportSaveAsync(entry).GetAwaiter().GetResult(), StringComparison.Ordinal);
            Assert.False(File.Exists(exported));
            window.SaveExportPicker = name =>
            {
                Assert.EndsWith("save.sav", name, StringComparison.Ordinal);
                return Task.FromResult<string?>(exported);
            };
            Assert.Contains("save copied to", window.ExportSaveAsync(entry).GetAwaiter().GetResult(), StringComparison.Ordinal);
            Assert.Equal(File.ReadAllBytes(live), File.ReadAllBytes(exported));
            Assert.Equal([exported], revealed);

            // A second import keeps the first save in the game's save history before replacing it.
            var second = Path.Combine(scratch, "second.sav");
            File.WriteAllBytes(second, RedSave("TWO", 2));
            window.SaveImportPicker = () => Task.FromResult<string?>(second);
            Assert.Contains("kept in the game's save history", window.ImportSaveAsync(entry).GetAwaiter().GetResult(), StringComparison.Ordinal);
            Assert.Equal(File.ReadAllBytes(second), File.ReadAllBytes(live));
            var kept = new SaveHistory(LibrarySavePaths.HistoryFolder(libraryDir, entry)).ListVersions();
            Assert.Contains(kept, v => v.Sha256 == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(first))));

            // A file that is not a save changes nothing.
            var junk = Path.Combine(scratch, "junk.sav");
            File.WriteAllBytes(junk, new byte[0x8000]);
            window.SaveImportPicker = () => Task.FromResult<string?>(junk);
            var refused = window.ImportSaveAsync(entry).GetAwaiter().GetResult();
            Assert.Contains("nothing was imported", refused, StringComparison.Ordinal);
            Assert.Equal(File.ReadAllBytes(second), File.ReadAllBytes(live));

            revealed.Clear();
            Assert.Contains("showing the save", window.OpenSaveFolder(entry), StringComparison.Ordinal);
            Assert.Equal([live], revealed);
            window.Close();
            Directory.Delete(scratch, true);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
