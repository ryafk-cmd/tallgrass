using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Wave 3 (Souldew B9 / look rule 11): Gen 5 battle front pictures read offline from the player's own Black, White,
/// Black 2 or White 2 ROM. Synthetic tests run everywhere; real-ROM tests check Ryan's dumps in test-games and return early
/// when absent (e.g. clean checkout or isolated worktree).</summary>
public sealed class Gen5PokemonSpritesTests
{
    private static string Repo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? "";
    }

    private static string? Zip(string startsWith)
    {
        var folder = Path.Combine(Repo(), "test-games");
        return Directory.Exists(folder) ? Directory.GetFiles(folder, startsWith + "*.zip").FirstOrDefault() : null;
    }

    private static byte[]? RomFromZip(string startsWith)
    {
        if (Zip(startsWith) is not { } zip)
        {
            return null;
        }

        using var archive = ZipFile.OpenRead(zip);
        var entry = archive.Entries.First(e => e.Name.EndsWith(".nds", StringComparison.OrdinalIgnoreCase));
        using var ms = new MemoryStream();
        using (var s = entry.Open())
        {
            s.CopyTo(ms);
        }

        return ms.ToArray();
    }

    [Fact]
    public void DecompressLz10HandlesLiteralsBackRefsAndOverlappingRle()
    {
        // "AB" + copy(disp=2, len=6 -> "ABABAB") + 'C' + copy(disp=1, len=4 -> "CCCC") = 13 bytes: "ABABABABCCCCC"
        byte[] stream =
        [
            0x10, 13, 0, 0,
            0b0010_1000, // lit, lit, ref, lit, ref
            (byte)'A', (byte)'B',
            (byte)(((6 - 3) << 4) | 0), 1, // len=6, disp=2
            (byte)'C',
            (byte)(((4 - 3) << 4) | 0), 0, // len=4, disp=1 (overlapping RLE)
        ];

        var decoded = Gen5PokemonSprites.DecompressLz(stream);
        Assert.NotNull(decoded);
        Assert.Equal("ABABABABCCCCC"u8.ToArray(), decoded);
    }

    [Fact]
    public void DecompressLz11HandlesAllThreeLengthModesAndExtendedHeader()
    {
        // Mode 1 (ind >= 2): len = ind + 1. Use 'X', then ind=4 -> len=5, disp=1 => "XXXXXX" (6 bytes)
        // Mode 2 (ind == 0): len = ((b1&F)<<4 | b2>>4) + 0x11. Use 0x00, 0x20, 0x00 -> len=2+17=19, disp=1 => +19 'X's (total 25)
        // Mode 3 (ind == 1): len = ((b1&F)<<12 | b2<<4 | b3>>4) + 0x111. Use 0x10, 0x00, 0x10, 0x00 -> len=1+273=274, disp=1 => +274 'X's (total 299)
        const int expectedLen = 299;
        var stream = new List<byte>
        {
            0x11, 0, 0, 0, // extended 32-bit size header
            expectedLen & 0xFF, (expectedLen >> 8) & 0xFF, 0, 0,
            0b0111_0000, // lit, ref(short), ref(med), ref(long)
            (byte)'X',
            0x40, 0x00,             // ind=4 -> len=5, disp=1
            0x00, 0x20, 0x00,       // ind=0 -> len=19, disp=1
            0x10, 0x00, 0x10, 0x00, // ind=1 -> len=274, disp=1
        };

        var decoded = Gen5PokemonSprites.DecompressLz(stream.ToArray());
        Assert.NotNull(decoded);
        Assert.Equal(expectedLen, decoded.Length);
        Assert.All(decoded, b => Assert.Equal((byte)'X', b));
    }

    [Fact]
    public void DecompressLzRefusesMalformedAndTruncatedStreams()
    {
        Assert.Null(Gen5PokemonSprites.DecompressLz([]));
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x11, 4, 0])); // truncated header
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x12, 4, 0, 0, 0, 1, 2, 3, 4])); // unknown magic
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x10, 0, 0, 0])); // zero size
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x11, 0, 0, 0, 0, 0, 0, 0])); // zero extended size
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x10, 0xFF, 0xFF, 0xFF, 0x00])); // > MaxDecompressedSize
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x11, 0xFF, 0xFF, 0xFF, 0x00])); // > MaxDecompressedSize
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x10, 4, 0, 0, 0x00, 1, 2])); // truncated literals
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x10, 4, 0, 0, 0x80, 0x00, 0x00])); // disp=1 at dst=0
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x11, 4, 0, 0, 0x80, 0x20, 0x00])); // disp=1 at dst=0
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x11, 4, 0, 0, 0x00, 1, 2])); // truncated literals
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x11, 20, 0, 0, 0x40, 1, 0x00, 0x00])); // truncated ind=0 ref
        Assert.Null(Gen5PokemonSprites.DecompressLz([0x11, 44, 1, 0, 0x40, 1, 0x10, 0x00, 0x00])); // truncated ind=1 ref (300 = 0x012C)
    }

    [Fact]
    public void CutTrimsTo64Or80OrKeeps96()
    {
        static byte[] Frame(int x0, int y0, int x1, int y1)
        {
            var rgba = new byte[96 * 96 * 4];
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    rgba[(y * 96 + x) * 4] = (byte)x;
                    rgba[(y * 96 + x) * 4 + 3] = 255;
                }
            }

            return rgba;
        }

        var (small, smallSide) = Gen5PokemonSprites.Cut(Frame(24, 30, 63, 79)); // 40 x 50 -> fits in 64
        Assert.Equal(64, smallSide);
        Assert.Equal(40 * 50, Enumerable.Range(0, 64 * 64).Count(i => small[i * 4 + 3] != 0));

        var (med, medSide) = Gen5PokemonSprites.Cut(Frame(10, 12, 85, 87)); // 76 x 76 -> fits in 80
        Assert.Equal(80, medSide);
        Assert.Equal(76 * 76, Enumerable.Range(0, 80 * 80).Count(i => med[i * 4 + 3] != 0));

        var (big, bigSide) = Gen5PokemonSprites.Cut(Frame(2, 2, 93, 93)); // 92 x 92 -> stays 96
        Assert.Equal(96, bigSide);
        Assert.Equal(96 * 96 * 4, big.Length);

        Assert.Equal(96, Gen5PokemonSprites.Cut(new byte[96 * 96 * 4]).Size); // empty -> stays 96
    }

    [Fact]
    public void SyntheticGen5RomDecodesAllFourOamBlocksNormalAndShinyAndIntegratesWithSpriteLibrary()
    {
        // Build NCGR with one distinct pixel in each of the 4 OAM blocks:
        // Block 0 (0..63, 0..63): tile 0, pixel (0,0) -> (0, 0) colour 1
        // Block 1 (64..95, 0..63): tile 64, pixel (0,0) -> (64, 0) colour 2
        // Block 2 (0..63, 64..95): tile 96, pixel (0,0) -> (0, 64) colour 3
        // Block 3 (64..95, 64..95): tile 128, pixel (0,0) -> (64, 64) colour 4
        var oamPixels = new byte[96 * 96 / 2];
        oamPixels[0 * 32] = 1;
        oamPixels[64 * 32] = 2;
        oamPixels[96 * 32] = 3;
        oamPixels[128 * 32] = 4;

        // Small centered sprite (fits in 64x64): tile 27 (tx=3, ty=3 -> x=24..31, y=24..31)
        var smallPixels = new byte[96 * 96 / 2];
        smallPixels[27 * 32] = 0x11;

        var ncgrOamLz11 = PackLz11Literals(MakeNcgr(oamPixels));
        var ncgrSmallLz11 = PackLz11Literals(MakeNcgr(smallPixels));
        var ncgrSmallLz10 = PackLz10Literals(MakeNcgr(smallPixels));
        var normalPal = MakeNclr([0x0000, 0x001F, 0x03E0, 0x7C00, 0x7FFF]); // transparent, red, green, blue, white
        var shinyPal = MakeNclr([0x0000, 0x7C00, 0x001F, 0x03E0, 0x03FF]);  // swapped colours

        var files = new Dictionary<int, byte[]>
        {
            // Species 1 (Bulbasaur - required by Load probe)
            [1 * 20 + 0] = ncgrSmallLz11,
            [1 * 20 + 18] = normalPal,
            [1 * 20 + 19] = shinyPal,
            // Species 495 (Snivy - tests 4-block OAM layout at 96x96 since (0,0) to (64,64) spans 65x65 -> fits in 80x80!)
            [495 * 20 + 0] = ncgrOamLz11,
            [495 * 20 + 18] = normalPal,
            [495 * 20 + 19] = shinyPal,
            // Species 498 (Tepig - tests LZ10 compression + female-only fallback where +0 is absent and +1 is present)
            [498 * 20 + 1] = ncgrSmallLz10,
            [498 * 20 + 18] = normalPal,
            [498 * 20 + 19] = shinyPal,
            // Species 649 (Genesect - upper boundary of Gen 5)
            [649 * 20 + 0] = ncgrSmallLz11,
            [649 * 20 + 18] = normalPal,
            [649 * 20 + 19] = shinyPal,
        };

        var rom = BuildSyntheticNdsRom("a/0/0/4", BuildNarc((Gen5PokemonSprites.LastSpecies + 1) * 20, files));

        Assert.Null(NdsPokemonSprites.Load(rom)); // Gen 4 loader rejects Gen 5
        var sprites = Gen5PokemonSprites.Load(rom);
        Assert.NotNull(sprites);
        Assert.Null(sprites.Front(0));
        Assert.Null(sprites.Front(650));

        // Verify 4-block OAM decoding directly (before Cut)
        var rawFrame = Gen5PokemonSprites.DecodeFrame(oamPixels, [0u, 0x0000FFu, 0x00FF00u, 0xFF0000u, 0xFFFFFFu]);
        Assert.Equal((byte)255, rawFrame[(0 * 96 + 0) * 4 + 0]);   // block 0 red
        Assert.Equal((byte)255, rawFrame[(0 * 96 + 64) * 4 + 1]);  // block 1 green
        Assert.Equal((byte)255, rawFrame[(64 * 96 + 0) * 4 + 2]);  // block 2 blue
        Assert.Equal((byte)255, rawFrame[(64 * 96 + 64) * 4 + 0]); // block 3 white

        // Verify species 495 (65x65 bounding box -> cut to 80x80) normal vs shiny
        var snivy = sprites.Front(495);
        var snivyShiny = sprites.Front(495, shiny: true);
        Assert.NotNull(snivy);
        Assert.NotNull(snivyShiny);
        Assert.Equal(80, snivy.Value.Size);
        Assert.Equal(snivy.Value.Rgba.Where((_, i) => i % 4 == 3), snivyShiny.Value.Rgba.Where((_, i) => i % 4 == 3));
        Assert.NotEqual(snivy.Value.Rgba, snivyShiny.Value.Rgba);

        // Verify species 498 (LZ10 + female fallback) & 649 (Genesect)
        Assert.Equal(64, sprites.Front(498)!.Value.Size);
        Assert.Equal(64, sprites.Front(649)!.Value.Size);

        // Verify SpriteLibrary integration + caching (works without test-games/)
        var root = Path.Combine(Path.GetTempPath(), "tg-gen5-synth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var romPath = Path.Combine(root, "black.nds");
            File.WriteAllBytes(romPath, rom);
            var cache = Path.Combine(root, "cache");
            var lib = new SpriteLibrary(cache, [], [(romPath, "GEN5SYNTH0123456789A")]);

            var png495 = lib.Png(SpriteKind.Front, 495);
            var png649Shiny = lib.Png(SpriteKind.FrontShiny, 649);
            Assert.NotNull(png495);
            Assert.Equal(0x89, png495[0]);
            Assert.NotNull(png649Shiny);
            Assert.Equal(0x89, png649Shiny[0]);
            Assert.True(File.Exists(Path.Combine(cache, "GEN5SYNTH0123456", "ds-front-495.png")));
            Assert.True(File.Exists(Path.Combine(cache, "GEN5SYNTH0123456", "ds-shiny-649.png")));
            Assert.Null(lib.Png(SpriteKind.Front, 650));
            Assert.Null(lib.Png(SpriteKind.Icon, 495));

            // Cache serves PNG even after ROM is deleted
            File.Delete(romPath);
            var cachedLib = new SpriteLibrary(cache, [], [(romPath, "GEN5SYNTH0123456789A")]);
            Assert.Equal(png495, cachedLib.Png(SpriteKind.Front, 495));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void JunkAndMalformedRomsReturnNull()
    {
        Assert.Null(Gen5PokemonSprites.Load([]));
        Assert.Null(Gen5PokemonSprites.Load(new byte[0x4000]));

        // Valid NARC count but corrupted Bulbasaur NCGR
        var badNarc = BuildNarc((Gen5PokemonSprites.LastSpecies + 1) * 20, new Dictionary<int, byte[]>
        {
            [20] = [0x11, 0x30, 0x12, 0x00, 0xFF], // truncated LZ11
            [38] = MakeNclr([0x0000, 0x001F]),
        });
        var badRom = BuildSyntheticNdsRom("a/0/0/4", badNarc);
        Assert.Null(Gen5PokemonSprites.Load(badRom));
    }

    [Theory]
    [InlineData("Pokemon - Black Version (")]
    [InlineData("Pokemon - White Version (")]
    [InlineData("Pokemon - Black Version 2")]
    [InlineData("Pokemon - White Version 2")]
    public void RealGen5RomDecodesKeyAndAllSpecies(string prefix)
    {
        if (RomFromZip(prefix) is not { } rom)
        {
            return; // Ryan's own folder; absent in clean checkout / worktree
        }

        var sprites = Gen5PokemonSprites.Load(rom);
        Assert.NotNull(sprites);
        Assert.Null(sprites.Front(0));
        Assert.Null(sprites.Front(650));

        // Verify all 649 species decode non-empty RGBA with transparent corners
        for (var species = 1; species <= Gen5PokemonSprites.LastSpecies; species++)
        {
            var (rgba, size) = sprites.Front(species) ?? throw new Xunit.Sdk.XunitException($"{prefix}: no front for {species}");
            Assert.True(size is 64 or 80 or 96, $"{prefix} {species}: side {size}");
            var opaque = Enumerable.Range(0, size * size).Count(i => rgba[i * 4 + 3] != 0);
            Assert.InRange(opaque, size * size / 80, size * size * 7 / 8);
            Assert.True(rgba[3] == 0 && rgba[^1] == 0, $"{prefix} {species}: a corner is not transparent");
        }

        // Key species distinctness & shiny check (Pikachu, Snivy, Tepig, Oshawott, Reshiram, Genesect)
        int[] keySpecies = [25, 495, 498, 501, 643, 649];
        var decoded = keySpecies.Select(s => sprites.Front(s)!.Value).ToArray();
        for (var i = 0; i < decoded.Length; i++)
        {
            for (var j = i + 1; j < decoded.Length; j++)
            {
                Assert.NotEqual(decoded[i].Rgba, decoded[j].Rgba);
            }
        }

        var snivy = sprites.Front(495)!.Value;
        var snivyShiny = sprites.Front(495, shiny: true)!.Value;
        Assert.Equal(64, snivy.Size);
        Assert.Equal(snivy.Rgba.Where((_, i) => i % 4 == 3), snivyShiny.Rgba.Where((_, i) => i % 4 == 3));
        Assert.NotEqual(snivy.Rgba, snivyShiny.Rgba);

        var reshiram = sprites.Front(643)!.Value;
        Assert.Equal(96, reshiram.Size);
    }

    [Fact]
    public void AGen4RomIsNotAGen5Source()
    {
        if (RomFromZip("Pokemon - Platinum") is not { } rom)
        {
            return;
        }

        Assert.Null(Gen5PokemonSprites.Load(rom));
    }

    [Fact]
    public void LibraryServesGen5FrontsFromRealBlackRomAndCachesThem()
    {
        if (Zip("Pokemon - Black Version (") is not { } zip)
        {
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), "tg-sprites-gen5-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lib = new SpriteLibrary(Path.Combine(root, "cache"), [], [(zip, "FEDCBA98765432100000")]);
            var snivy = lib.Png(SpriteKind.Front, 495);
            var genesectShiny = lib.Png(SpriteKind.FrontShiny, 649);
            Assert.NotNull(snivy);
            Assert.Equal(0x89, snivy[0]);
            Assert.NotNull(genesectShiny);
            Assert.Equal(0x89, genesectShiny[0]);
            Assert.True(File.Exists(Path.Combine(root, "cache", "FEDCBA9876543210", "ds-front-495.png")));
            Assert.True(File.Exists(Path.Combine(root, "cache", "FEDCBA9876543210", "ds-shiny-649.png")));
            Assert.Null(lib.Png(SpriteKind.Front, 650));

            // Second library over the same cache reads from disk without the ROM
            var again = new SpriteLibrary(Path.Combine(root, "cache"), [], [(Path.Combine(root, "missing.zip"), "FEDCBA98765432100000")]);
            Assert.Equal(snivy, again.Png(SpriteKind.Front, 495));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    private static byte[] MakeNcgr(byte[] pixels)
    {
        var ncgr = new byte[0x30 + pixels.Length];
        "RGCN"u8.CopyTo(ncgr);
        BinaryPrimitives.WriteUInt16LittleEndian(ncgr.AsSpan(0x0C), 0x10);
        "RAHC"u8.CopyTo(ncgr.AsSpan(0x10));
        BinaryPrimitives.WriteUInt16LittleEndian(ncgr.AsSpan(0x18), 12);
        BinaryPrimitives.WriteUInt16LittleEndian(ncgr.AsSpan(0x1A), 12);
        BinaryPrimitives.WriteUInt32LittleEndian(ncgr.AsSpan(0x1C), 3); // 4 bpp
        BinaryPrimitives.WriteUInt32LittleEndian(ncgr.AsSpan(0x28), (uint)pixels.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(ncgr.AsSpan(0x2C), 24);
        pixels.CopyTo(ncgr, 0x30);
        return ncgr;
    }

    private static byte[] MakeNclr(ushort[] colours)
    {
        var nclr = new byte[72];
        "RLCN"u8.CopyTo(nclr);
        BinaryPrimitives.WriteUInt16LittleEndian(nclr.AsSpan(0x0C), 0x10);
        "TTLP"u8.CopyTo(nclr.AsSpan(0x10));
        BinaryPrimitives.WriteUInt32LittleEndian(nclr.AsSpan(0x24), 16); // palette data offset from ttlp+8 -> 0x28
        for (var i = 0; i < colours.Length && i < 16; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(nclr.AsSpan(0x28 + i * 2), colours[i]);
        }

        return nclr;
    }

    private static byte[] PackLz10Literals(byte[] data) => PackLzLiterals(0x10, data);

    private static byte[] PackLz11Literals(byte[] data) => PackLzLiterals(0x11, data);

    private static byte[] PackLzLiterals(byte magic, byte[] data)
    {
        var outBytes = new List<byte>(data.Length + data.Length / 8 + 8)
        {
            magic,
            (byte)(data.Length & 0xFF),
            (byte)((data.Length >> 8) & 0xFF),
            (byte)((data.Length >> 16) & 0xFF),
        };
        for (var i = 0; i < data.Length; i += 8)
        {
            outBytes.Add(0); // 8 literal flags
            var chunk = Math.Min(8, data.Length - i);
            for (var j = 0; j < chunk; j++)
            {
                outBytes.Add(data[i + j]);
            }
        }

        return [.. outBytes];
    }

    private static byte[] BuildNarc(int count, Dictionary<int, byte[]> files)
    {
        var btafSize = 12 + count * 8;
        const int btnfSize = 16;
        var dataLen = files.Values.Sum(v => v.Length);
        var gmifSize = 8 + dataLen;
        var total = 16 + btafSize + btnfSize + gmifSize;
        var narc = new byte[total];

        "NARC"u8.CopyTo(narc);
        BinaryPrimitives.WriteUInt32LittleEndian(narc.AsSpan(8), (uint)total);
        BinaryPrimitives.WriteUInt16LittleEndian(narc.AsSpan(12), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(narc.AsSpan(14), 3);

        var btaf = 16;
        "BTAF"u8.CopyTo(narc.AsSpan(btaf));
        BinaryPrimitives.WriteUInt32LittleEndian(narc.AsSpan(btaf + 4), (uint)btafSize);
        BinaryPrimitives.WriteUInt32LittleEndian(narc.AsSpan(btaf + 8), (uint)count);

        var btnf = btaf + btafSize;
        "BTNF"u8.CopyTo(narc.AsSpan(btnf));
        BinaryPrimitives.WriteUInt32LittleEndian(narc.AsSpan(btnf + 4), btnfSize);

        var gmif = btnf + btnfSize;
        "GMIF"u8.CopyTo(narc.AsSpan(gmif));
        BinaryPrimitives.WriteUInt32LittleEndian(narc.AsSpan(gmif + 4), (uint)gmifSize);

        var cursor = 0;
        for (var i = 0; i < count; i++)
        {
            var start = cursor;
            if (files.TryGetValue(i, out var payload))
            {
                payload.CopyTo(narc, gmif + 8 + cursor);
                cursor += payload.Length;
            }

            BinaryPrimitives.WriteUInt32LittleEndian(narc.AsSpan(btaf + 12 + i * 8), (uint)start);
            BinaryPrimitives.WriteUInt32LittleEndian(narc.AsSpan(btaf + 16 + i * 8), (uint)cursor);
        }

        return narc;
    }

    private static byte[] BuildSyntheticNdsRom(string path, byte[] filePayload)
    {
        // Build a minimal NitroFS for nested path like "a/0/0/4"
        var parts = path.Split('/');
        var dirCount = parts.Length; // root + intermediate dirs
        var fntEntries = dirCount * 8;
        var subtables = new List<byte>();
        var offsets = new int[dirCount];

        for (var d = 0; d < dirCount; d++)
        {
            offsets[d] = fntEntries + subtables.Count;
            var name = Encoding.ASCII.GetBytes(parts[d]);
            if (d < dirCount - 1)
            {
                subtables.Add((byte)(0x80 | name.Length));
                subtables.AddRange(name);
                var childDirId = (ushort)(0xF000 | (d + 1));
                subtables.Add((byte)(childDirId & 0xFF));
                subtables.Add((byte)(childDirId >> 8));
            }
            else
            {
                subtables.Add((byte)name.Length);
                subtables.AddRange(name);
            }

            subtables.Add(0); // end of subtable
        }

        const int fntOffset = 0x200;
        var fntSize = fntEntries + subtables.Count;
        var fatOffset = (fntOffset + fntSize + 3) & ~3;
        const int fatSize = 8;
        var fileOffset = (fatOffset + fatSize + 3) & ~3;
        var rom = new byte[fileOffset + filePayload.Length];

        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x40), fntOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x44), (uint)fntSize);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x48), (uint)fatOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x4C), fatSize);

        for (var d = 0; d < dirCount; d++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(fntOffset + d * 8), (uint)offsets[d]);
            BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(fntOffset + d * 8 + 4), 0); // first fileId = 0
        }

        subtables.CopyTo(rom, fntOffset + fntEntries);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(fatOffset), (uint)fileOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(fatOffset + 4), (uint)(fileOffset + filePayload.Length));
        filePayload.CopyTo(rom, fileOffset);
        return rom;
    }
}
