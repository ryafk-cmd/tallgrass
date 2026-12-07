using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V114-8 (V200-14 step 2.6: on Home now): the "Add Hack Studio hacks" action shows only when a Studio folder holds a checked hack;
/// pressing it patches the base game from the library, names the Studio on the new hack, and refuses a result that is not the
/// game the Studio finished. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class StudioHacksViewTests : HeadlessTestBase
{
    private static byte[] StudioBaseRom()
    {
        var header = new byte[0x8000];
        System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(header, 0x134);
        header[0x104] = 0xCE; header[0x105] = 0xED; header[0x106] = 0x66; header[0x107] = 0x66;
        return header;
    }

    /// <summary>V122-8: a library whose Red is an official (non-hack) base game, as a known dump would import. NewLibraryWithOneRedGame's
    /// fake header is not a known dump, so it shelves as a hack and cannot be a patch base.</summary>
    private static string NewLibraryWithOfficialRed()
    {
        var libraryDir = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-app-studio-lib-").FullName, "library");
        Directory.CreateDirectory(Path.Combine(libraryDir, "GameBoy"));
        var rom = StudioBaseRom();
        File.WriteAllBytes(Path.Combine(libraryDir, "GameBoy", "red.gb"), rom);
        var baseEntry = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Version", "", "USA/Europe", 1, Path.Combine("GameBoy", "red.gb"),
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, "red.gb");
        VersionedJson.Write(Path.Combine(libraryDir, "library.json"), new List<LibraryEntry> { baseEntry });
        return libraryDir;
    }

    private static string WriteStudioFolder(bool honestTarget)
    {
        var folder = Directory.CreateTempSubdirectory("tallgrass-app-studio-").FullName;
        var baseRom = StudioBaseRom();
        byte[] patch = [.. "PATCH"u8.ToArray(), 0, 0x02, 0x00, 0, 1, 0x42, .. "EOF"u8.ToArray()];
        File.WriteAllBytes(Path.Combine(folder, "demo-1.0.ips"), patch);
        var patched = (byte[])baseRom.Clone();
        patched[0x200] = 0x42;
        var record = new Dictionary<string, object>
        {
            ["id"] = "demo", ["name"] = "Demo Hack", ["version"] = "1.0", ["system"] = "GB", ["patchFormat"] = "ips",
            ["patchSha1"] = RomHashes.Sha1Hex(patch),
            ["baseGame"] = new Dictionary<string, string>
            {
                ["name"] = "Pokemon - Red Version (USA, Europe)",
                ["crc32"] = RomHashes.Crc32(baseRom).ToString("X8", CultureInfo.InvariantCulture),
                ["sha1"] = RomHashes.Sha1Hex(baseRom),
            },
            ["targetSha1"] = honestTarget ? RomHashes.Sha1Hex(patched) : new string('B', 40),
        };
        File.WriteAllText(Path.Combine(folder, StudioHacks.ManifestName), JsonSerializer.Serialize(new[] { record }));
        return folder;
    }

    [Fact]
    public async Task StudioHacksButtonIsHiddenWithoutAStudioFolder()
    {
        await Session.Dispatch(() =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(libraryDir, "logs"));
            window.StudioFolder = null;
            window.Show();
            window.GoTo(AppPage.Home);

            Assert.False(window.FindControl<MenuItem>("StudioHacksMenuItem")!.IsVisible); // V200-14 step 2.6: Home, not Tools
            Assert.True(window.FindControl<MenuItem>("AddHackMenuItem")!.IsVisible);
            Assert.False(window.CoverGrid!.StudioHacksButton.IsVisible);
            Assert.Empty(window.StudioSet.Hacks);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task StudioHacksButtonAddsTheHackWithItsProvenance()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOfficialRed();
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(libraryDir, "logs"));
            window.StudioFolder = WriteStudioFolder(honestTarget: true);
            window.Show();
            window.GoTo(AppPage.Home);

            Assert.True(window.FindControl<MenuItem>("StudioHacksMenuItem")!.IsVisible); // V200-14 step 2.6: Home, not Tools
            Assert.True(window.CoverGrid!.StudioHacksButton.IsVisible);
            Assert.Contains("Demo Hack 1.0", window.StudioHacksHintText);

            await window.AddStudioHacksAsync();

            var hack = Assert.Single(new LibraryImporter(libraryDir).ReadManifest(), e => e.IsHack);
            Assert.Equal("demo", hack.HackId);
            Assert.Contains("Added", window.FindControl<TextBlock>("StatusText")!.Text);
            var info = HackTileInfo.For(hack, new LibraryImporter(libraryDir).ReadManifest(),
                HackCatalogue.ForLibrary(libraryDir).With(StudioHacks.Load(window.StudioFolder).Records));
            Assert.Contains("From the Hack Studio", info!.Lines);
            // The new hack fills the Hacks shelf, whose heading carries "Add a ROM hack" and "Studio hacks".
            Assert.True(window.CoverGrid!.AddHackButton.IsEffectivelyVisible);
            Assert.True(window.CoverGrid!.StudioHacksButton.IsEffectivelyVisible);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task StudioHacksButtonRefusesAResultThatIsNotTheFinishedGame()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOfficialRed();
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(libraryDir, "logs"));
            window.StudioFolder = WriteStudioFolder(honestTarget: false);
            window.Show();
            window.GoTo(AppPage.Home);

            await window.AddStudioHacksAsync();

            Assert.DoesNotContain(new LibraryImporter(libraryDir).ReadManifest(), e => e.IsHack);
            Assert.Contains("nothing was added", window.FindControl<TextBlock>("StatusText")!.Text);
            window.Close();
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }
}
