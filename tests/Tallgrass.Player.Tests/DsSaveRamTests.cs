using Tallgrass.Core;
using Tallgrass.Player.Libretro;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>V200-27 B5 test 25 (plans/V200-27.md section 5): on the real melonDS DS dll with real Platinum and the D1-4 fixture save, a
/// state load at the start (before the first frame) and mid-session leaves SAVE_RAM equal to the state's cart save, and the battery
/// flush writes it. Needs git-ignored inputs (cores\melondsds_libretro.dll, test-games): fails loudly when they are missing.</summary>
public class DsSaveRamTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-dsram-pt-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Tallgrass.sln not found above " + AppContext.BaseDirectory);
    }

    private sealed class Session : IDisposable
    {
        public readonly LibretroCore Core = new();

        public Session(string dll, string zip, byte[] rom, string scratch, byte[]? save)
        {
            Directory.CreateDirectory(scratch);
            RomFile.ApplyCoreOptions(Core, GameSystem.NintendoDS, dll);
            Core.Load(dll, scratch);
            Assert.True(RomFile.LoadInto(Core, GameSystem.NintendoDS, zip, rom), "retro_load_game failed");
            var size = Core.GetSaveRam().Length;
            Assert.True(size > 0, "melonDS DS reports no SAVE_RAM");
            Cart = DsSaveRam.Buffer(save, size);
            Core.SetSaveRam(Cart);
            Assert.Equal(Cart, Core.GetSaveRam());
        }

        public byte[] Cart { get; }

        public void Frames(int n)
        {
            for (var i = 0; i < n; i++)
            {
                Core.Run();
            }
        }

        public void Dispose() => Core.Dispose();
    }

    [Fact]
    public void StateLoadSyncsBuffer()
    {
        var root = RepoRoot();
        var dll = Path.Combine(root, "cores", SystemCores.MelonDsDsFileName);
        var fixture = Path.Combine(root, "test-games", "fixtures", "platinum-d1-4.sav");
        var zip = Directory.Exists(Path.Combine(root, "test-games"))
            ? Directory.EnumerateFiles(Path.Combine(root, "test-games"), "*.zip").Order(StringComparer.Ordinal).FirstOrDefault(f => Path.GetFileName(f).Contains("Platinum", StringComparison.Ordinal))
            : null;
        Assert.True(File.Exists(dll), "git-ignored input missing: " + dll);
        Assert.True(File.Exists(fixture), "git-ignored input missing: " + fixture);
        Assert.True(zip is not null, "git-ignored input missing: a Platinum zip in test-games");
        var rom = RomFile.Read(zip!) ?? throw new InvalidOperationException("no .nds in " + zip);
        var saved = File.ReadAllBytes(fixture);

        // A state made with the fixture save in the cart.
        byte[] withSave;
        byte[] savedCart;
        using (var one = new Session(dll, zip!, rom, Path.Combine(_root, "s1"), saved))
        {
            one.Frames(300);
            withSave = one.Core.Serialize();
            savedCart = one.Cart;
            Assert.Equal(savedCart, one.Core.GetSaveRam());
        }

        // Mid-session: a new game (0xFF cart) runs, then the state loads: SAVE_RAM becomes the state's cart save.
        byte[] blankState;
        using (var two = new Session(dll, zip!, rom, Path.Combine(_root, "s2"), null))
        {
            Assert.NotEqual(savedCart, two.Cart);
            two.Frames(120);
            blankState = two.Core.Serialize();
            Assert.True(two.Core.Unserialize(withSave));
            two.Frames(120);
            Assert.Equal(savedCart, two.Core.GetSaveRam());
        }

        // At start (before the first frame), as PlaySession loads a resume or slot state; then the battery flush writes it.
        var sav = Path.Combine(_root, "lib", "Pt.sav");
        using (var three = new Session(dll, zip!, rom, Path.Combine(_root, "s3"), null))
        {
            var clock = DateTimeOffset.UnixEpoch;
            using var battery = new BatterySaveManager(three.Core, sav, clock: () => clock, quietFlush: true, waitForStart: true);
            battery.StartFrom(three.Cart);
            Assert.True(three.Core.Unserialize(withSave));
            three.Frames(120);
            Assert.Equal(savedCart, three.Core.GetSaveRam());
            Assert.True(battery.FlushNow());
            Assert.Equal(savedCart, File.ReadAllBytes(sav));

            // and back to the blank cart mid-session: the next flush writes that too
            Assert.True(three.Core.Unserialize(blankState));
            three.Frames(120);
            Assert.Equal(three.Cart, three.Core.GetSaveRam());
            Assert.True(battery.FlushNow());
            Assert.Equal(three.Cart, File.ReadAllBytes(sav));
        }
    }
}
