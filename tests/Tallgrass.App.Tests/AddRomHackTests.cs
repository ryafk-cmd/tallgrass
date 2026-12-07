using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowSupport;
using static Tallgrass.App.Tests.CoverCardViewSupport;

namespace Tallgrass.App.Tests;

/// <summary>V200-7: adding a ROM hack through a patch and the hack tiles (split out of MainWindowTests). Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class AddRomHackTests : HeadlessTestBase
{
    [Fact]
    public async Task AddARomHackAppliesTheUpsPatchToItsBaseAndShelvesAHackTile()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-hack-").FullName;
            var libraryDir = Path.Combine(dir, "library");
            Directory.CreateDirectory(Path.Combine(libraryDir, "GameBoy"));
            var rom = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(rom, 0x134);
            rom[0x104] = 0xCE; rom[0x105] = 0xED; rom[0x106] = 0x66; rom[0x107] = 0x66;
            File.WriteAllBytes(Path.Combine(libraryDir, "GameBoy", "red.gb"), rom);
            var baseEntry = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Version", "", "USA/Europe", 1, Path.Combine("GameBoy", "red.gb"),
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, "red.gb");
            VersionedJson.Write(Path.Combine(libraryDir, "library.json"), new List<LibraryEntry> { baseEntry });

            new AppPrefsStore(libraryDir).Choose(PlayStyle.Comfortable, ""); // V126-2: the import hint is a Comfort feature
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                Assert.Single(window.CoverGrid!.CardViews);

                // UPS: byte 0x100 becomes 0x55. Built by hand: UPS1, sizes, one changed run, 0 terminator, CRC32s.
                var patch = new List<byte>("UPS1"u8.ToArray());
                void Var(ulong v) { while (true) { var x = (byte)(v & 0x7F); v >>= 7; if (v == 0) { patch.Add((byte)(0x80 | x)); return; } patch.Add(x); v--; } }
                Var((ulong)rom.Length); Var((ulong)rom.Length); Var(0x100);
                patch.Add((byte)(rom[0x100] ^ 0x55)); patch.Add(0);
                var target = (byte[])rom.Clone(); target[0x100] = 0x55;
                var tail = new byte[8];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(tail, RomHashes.Crc32(rom));
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(4), RomHashes.Crc32(target));
                patch.AddRange(tail);
                var crc = new byte[4];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(crc, RomHashes.Crc32(patch.ToArray()));
                patch.AddRange(crc);
                var patchPath = Path.Combine(dir, "Pokemon Red Plus (1.0).ups");
                File.WriteAllBytes(patchPath, patch.ToArray());

                await window.ImportPathsAsync([patchPath]);

                Assert.Contains("Added Pokémon Red Plus 1.0.", window.StatusMessage); // V122-8: the status line names the hack only; its base game shows on the game page (asserted below)
                Assert.EndsWith(" Run Check this hack on its page.", window.StatusMessage); // V126-2: Comfort players are pointed at the Game page card
                Assert.Equal(2, window.CoverGrid!.CardViews.Count);
                Assert.True(window.CoverGrid!.AddHackButton.IsEffectivelyVisible); // V200-14: on the Hacks shelf heading (the Tools page is gone)

                // V12-3 / V17-6c3b: the hack's game page names its base game, the official game's does not; a never-played card is the accent wash.
                var cards = window.CoverGrid!.CardViews;
                var hackIndex = cards.ToList().FindIndex(v => v.Card.Entry.IsHack);
                var officialIndex = 1 - hackIndex;
                window.SelectCard(hackIndex);
                Assert.Contains("Based on Pokémon Red", window.GameDetailLines);
                LoadCovers(cards);
                Assert.Equal(CoverPicture.Designed, cards[hackIndex].Picture);
                window.SelectCard(officialIndex);
                Assert.DoesNotContain(window.GameDetailLines, x => x.StartsWith("Based on", StringComparison.Ordinal));
                Assert.Equal(CoverPicture.Designed, cards[officialIndex].Picture);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task APatchForADifferentVersionAsksToApplyAnywayForEveryPlayer()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-anyway-").FullName;
            var libraryDir = Path.Combine(dir, "library");
            Directory.CreateDirectory(Path.Combine(libraryDir, "GameBoy"));
            var rom = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(rom, 0x134);
            rom[0x104] = 0xCE; rom[0x105] = 0xED; rom[0x106] = 0x66; rom[0x107] = 0x66;
            File.WriteAllBytes(Path.Combine(libraryDir, "GameBoy", "red.gb"), rom);
            var baseEntry = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Version", "", "USA/Europe", 1, Path.Combine("GameBoy", "red.gb"),
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, "red.gb");
            VersionedJson.Write(Path.Combine(libraryDir, "library.json"), new List<LibraryEntry> { baseEntry });

            // The patch was made for a Red one byte different from the player's, so its base CRC32 matches no game.
            var other = (byte[])rom.Clone();
            other[0x200] = 0x11;
            var patchPath = Path.Combine(dir, "Pokemon Red Plus (1.0).ups");
            File.WriteAllBytes(patchPath, OneByteUps(other, 0x100, 0x55));

            var prefs = new AppPrefsStore(libraryDir);
            prefs.Choose(PlayStyle.Classic, "");
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                var asked = 0;
                var answer = false;
                window.ApplyAnywayChooser = m =>
                {
                    asked++;
                    Assert.Equal("Pokémon Red Version", m.Base.Title);
                    return answer;
                };

                // V200-6: "apply anyway" is always on, so Classic is asked too; Cancel: nothing added, the refusal names the checksum.
                await window.ImportPathsAsync([patchPath]);
                Assert.Equal(1, asked);
                Assert.Contains("CRC32", window.StatusMessage);
                Assert.Single(window.CoverGrid!.CardViews);

                // Comfort, Cancel: asked again, nothing added, the refusal names the checksum.
                prefs.Choose(PlayStyle.Comfortable, "");
                await window.ImportPathsAsync([patchPath]);
                Assert.Equal(2, asked);
                Assert.Contains("CRC32", window.StatusMessage);
                Assert.Single(window.CoverGrid!.CardViews);

                // Comfort, Apply anyway: the hack is shelved and the status line warns.
                answer = true;
                await window.ImportPathsAsync([patchPath]);
                Assert.Equal(3, asked);
                Assert.Contains("different version", window.StatusMessage);
                Assert.Equal(2, window.CoverGrid!.CardViews.Count);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ABspPatchsMenuIsAskedThroughAddARomHackForClassicAndComfortPlayers()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-bspmenu-").FullName;
            var libraryDir = Path.Combine(dir, "library");
            Directory.CreateDirectory(Path.Combine(libraryDir, "GameBoy"));
            var rom = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(rom, 0x134);
            rom[0x104] = 0xCE; rom[0x105] = 0xED; rom[0x106] = 0x66; rom[0x107] = 0x66;
            File.WriteAllBytes(Path.Combine(libraryDir, "GameBoy", "red.gb"), rom);
            var baseEntry = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Version", "", "USA/Europe", 1, Path.Combine("GameBoy", "red.gb"),
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, "red.gb");
            VersionedJson.Write(Path.Combine(libraryDir, "library.json"), new List<LibraryEntry> { baseEntry });

            // BSP: print "Pick a build:", menu v0 = [Release ROM, Debug ROM], seek 0x100, write 0x40, exit 0.
            var code = new List<byte>();
            void Word(uint x) => code.AddRange(BitConverter.GetBytes(x));
            code.Add(0x68); Word(23); // print
            code.Add(0x6a); code.Add(0); Word(59); // menu v0, list
            code.Add(0x60); Word(0x100); // seek
            code.Add(0x18); code.Add(0x40); // writebyte 0x40
            code.Add(0x06); Word(0); // exit 0
            Assert.Equal(23, code.Count);
            code.AddRange("Pick a build:\0Release ROM\0Debug ROM\0"u8.ToArray());
            Assert.Equal(59, code.Count);
            Word(37); Word(49); Word(0xffffffff);
            var patchPath = Path.Combine(dir, "Red Prism Mini.bsp");
            File.WriteAllBytes(patchPath, code.ToArray());

            var prefs = new AppPrefsStore(libraryDir);
            prefs.Choose(PlayStyle.Classic, "");
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                var asked = new List<string>();
                int? answer = null;
                window.BspMenuChooser = (name, text, options) =>
                {
                    asked.Add($"{name}|{text}|{string.Join("/", options)}");
                    return answer;
                };

                // Classic, Cancel: asked (the patch's own question, not a helper), nothing added.
                await window.ImportPathsAsync([patchPath]);
                Assert.Equal(["Red Prism Mini.bsp|Pick a build:|Release ROM/Debug ROM"], asked);
                Assert.Contains("no choice was made", window.StatusMessage);
                Assert.Single(window.CoverGrid!.CardViews);

                // Comfort, Release ROM: asked again and the hack is shelved.
                prefs.Choose(PlayStyle.Comfortable, "");
                answer = 0;
                await window.ImportPathsAsync([patchPath]);
                Assert.Equal(2, asked.Count);
                Assert.Equal(2, window.CoverGrid!.CardViews.Count);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    /// <summary>A UPS patch that sets byte <paramref name="at"/> of <paramref name="rom"/> to <paramref name="value"/>.</summary>
    private static byte[] OneByteUps(byte[] rom, int at, byte value)
    {
        var patch = new List<byte>("UPS1"u8.ToArray());
        void Var(ulong v) { while (true) { var x = (byte)(v & 0x7F); v >>= 7; if (v == 0) { patch.Add((byte)(0x80 | x)); return; } patch.Add(x); v--; } }
        Var((ulong)rom.Length); Var((ulong)rom.Length); Var((ulong)at);
        patch.Add((byte)(rom[at] ^ value)); patch.Add(0);
        var target = (byte[])rom.Clone(); target[at] = value;
        var tail = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(tail, RomHashes.Crc32(rom));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(4), RomHashes.Crc32(target));
        patch.AddRange(tail);
        var crc = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(crc, RomHashes.Crc32(patch.ToArray()));
        patch.AddRange(crc);
        return patch.ToArray();
    }

    [Fact]
    public async Task HackTileUpdatesFromANewerPatchAndRollsBackFromItsMenu()
    {
        await Session.Dispatch(async () =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-hackupdate-").FullName;
            var libraryDir = Path.Combine(dir, "library");
            Directory.CreateDirectory(Path.Combine(libraryDir, "GameBoy"));
            var rom = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(rom, 0x134);
            rom[0x104] = 0xCE; rom[0x105] = 0xED; rom[0x106] = 0x66; rom[0x107] = 0x66;
            File.WriteAllBytes(Path.Combine(libraryDir, "GameBoy", "red.gb"), rom);
            var baseEntry = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Version", "", "USA/Europe", 1, Path.Combine("GameBoy", "red.gb"),
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, "red.gb");
            VersionedJson.Write(Path.Combine(libraryDir, "library.json"), new List<LibraryEntry> { baseEntry });
            var v1Path = Path.Combine(dir, "Pokemon Red Plus (1.0).ups");
            File.WriteAllBytes(v1Path, OneByteUps(rom, 0x100, 0x55));
            var v2Path = Path.Combine(dir, "Pokemon Red Plus (2.0).ups");
            File.WriteAllBytes(v2Path, OneByteUps(rom, 0x101, 0x66));

            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                await window.ImportPathsAsync([v1Path]);
                var v1 = new LibraryImporter(libraryDir).ReadManifest().Single(e => e.IsHack);
                File.WriteAllBytes(LibrarySavePaths.BatterySavePath(libraryDir, v1), [1, 2, 3]);
                string? asked = null;
                window.SaveCarryChooser = (_, why) => { asked = why; return true; };

                MenuItem[] MenuOf(string title)
                {
                    var card = window.CoverGrid!.CardViews.Single(v => v.Card.Entry.Title == title);
                    return card.ContextMenu?.ItemsSource?.Cast<MenuItem>().ToArray() ?? [];
                }

                // V200-6: pins and shelves are always on, so every tile menu starts with "Pin to Home" and "Add to shelf".
                Assert.Equal(["Pin to Home", "Add to shelf", "Change cover...", "Match art from a folder...", "Reset cover", "Remove from library..."], MenuOf("Pokémon Red Version").Select(m => (string)m.Header!)); // official games have nothing to update
                Assert.Equal(["Pin to Home", "Add to shelf", "Update this hack...", "Change cover...", "Match art from a folder...", "Reset cover", "Remove from library..."], MenuOf("Pokémon Red Plus 1.0").Select(m => (string)m.Header!));

                await window.UpdateHackAsync(v1, v2Path);

                Assert.Contains("Updated Pokémon Red Plus 1.0 to Pokémon Red Plus 2.0", window.StatusMessage);
                Assert.Contains("not known", asked);
                Assert.Equal(2, window.CoverGrid!.CardViews.Count); // base + the new version; 1.0 is kept but not shown
                var v2 = new LibraryImporter(libraryDir).ReadManifest().Single(e => e.PreviousSha256 == v1.Sha256);
                Assert.Equal([1, 2, 3], File.ReadAllBytes(LibrarySavePaths.BatterySavePath(libraryDir, v2)));
                var menu = MenuOf("Pokémon Red Plus 2.0");
                Assert.Equal(["Pin to Home", "Add to shelf", "Update this hack...", "Roll back to Pokémon Red Plus 1.0", "Change cover...", "Match art from a folder...", "Reset cover", "Remove from library..."], menu.Select(m => (string)m.Header!));

                menu[3].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));

                Assert.Contains("Rolled back to Pokémon Red Plus 1.0", window.StatusMessage);
                Assert.Equal(["Pin to Home", "Add to shelf", "Update this hack...", "Change cover...", "Match art from a folder...", "Reset cover", "Remove from library..."], MenuOf("Pokémon Red Plus 1.0").Select(m => (string)m.Header!));
                Assert.Equal(2, window.CoverGrid!.CardViews.Count);
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RandomizeWithoutTheRandomizerExplainsWhatToSupplyAndFindsJavaThroughJavaHome()
    {
        await Session.Dispatch(async () =>
        {
            var libraryDir = NewLibraryWithOneRedGame();
            var folder = Path.Combine(Path.GetDirectoryName(libraryDir)!, "Randomizer");
            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(libraryDir, "logs"))
            {
                RandomizerFolder = folder,
                RandomizeChooser = (games, presets) => Task.FromResult<(LibraryEntry, RandomizerPreset)?>((games[0], presets[0])),
            };
            window.Show();
            try
            {
                await window.RandomizeAsync();
                Assert.Contains("PokeRandoZX.jar", window.StatusMessage);
                Assert.Contains(folder, window.StatusMessage);

                if (!OperatingSystem.IsWindows())
                {
                    return 0;
                }

                // The jar, a preset and a java.exe under JAVA_HOME make it ready (the run itself is covered by RandomizerLauncherTests).
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "PokeRandoZX.jar"), [0x50, 0x4B]);
                File.WriteAllBytes(Path.Combine(folder, "Random starters.rnqs"), [1]);
                var javaHome = Path.Combine(Path.GetDirectoryName(libraryDir)!, "java");
                Directory.CreateDirectory(Path.Combine(javaHome, "bin"));
                File.WriteAllText(Path.Combine(javaHome, "bin", "java.exe"), "");
                var saved = Environment.GetEnvironmentVariable("JAVA_HOME");
                try
                {
                    Environment.SetEnvironmentVariable("JAVA_HOME", javaHome);
                    Assert.True(RandomizerLauncher.Locate(folder).Ready);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("JAVA_HOME", saved);
                }
            }
            finally
            {
                window.Close();
            }
            return 0; // a value makes this the awaited overload (a plain async lambda is async void)
        }, CancellationToken.None);
    }

    [Fact]
    public async Task HackFacetChipsComeFromTheCatalogueTagsAndFilterTheShelf()
    {
        await Session.Dispatch(() =>
        {
            var dir = Directory.CreateTempSubdirectory("tallgrass-app-test-facets-").FullName;
            var libraryDir = Path.Combine(dir, "library");
            Directory.CreateDirectory(Path.Combine(libraryDir, "GameBoy"));
            var rom = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(rom, 0x134);
            File.WriteAllBytes(Path.Combine(libraryDir, "GameBoy", "red.gb"), rom);
            File.WriteAllBytes(Path.Combine(libraryDir, "GameBoy", "plus.gb"), rom);
            var red = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Version", "", "USA/Europe", 1, Path.Combine("GameBoy", "red.gb"),
                "AA", DateTimeOffset.UtcNow, "red.gb");
            var plus = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Plus", "", "USA/Europe", 1, Path.Combine("GameBoy", "plus.gb"),
                "BB", DateTimeOffset.UtcNow, "plus.gb", IsHack: true, BaseSha256: "AA", HackId: "redplus");
            VersionedJson.Write(Path.Combine(libraryDir, "library.json"), new List<LibraryEntry> { red, plus });
            File.WriteAllText(Path.Combine(libraryDir, "hacks.json"), """
                [{ "id": "redplus", "name": "Pokemon Red Plus", "patchFormat": "ips", "patchSha1": "0000000000000000000000000000000000000009",
                   "tags": ["QoL", "complete"], "baseGame": { "name": "Pokemon - Red Version (USA, Europe)", "crc32": "9F7FDD53", "sha1": "" } }]
                """);

            var window = new MainWindow(libraryDir, _ => { }, migration: null, logFolder: Path.Combine(dir, "logs"));
            window.Show();
            try
            {
                Assert.Contains("QoL: Quality of life", window.ChipLabels);
                Assert.Contains("State: Complete", window.ChipLabels);
                Assert.DoesNotContain(window.ChipLabels, l => l.Contains("unknown", StringComparison.Ordinal)); // one hack: nothing unknown to offer
                Assert.Equal(2, window.CoverGrid!.CardViews.Count);

                window.ClickChip("QoL: Quality of life");
                Assert.Single(window.CoverGrid!.CardViews);
                window.ClickChip("QoL: Quality of life");
                Assert.Equal(2, window.CoverGrid!.CardViews.Count);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }
}
