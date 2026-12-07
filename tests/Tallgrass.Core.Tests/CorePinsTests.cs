using System.Text.RegularExpressions;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-22: core-pins.json (each core's source commit) and how the diagnostics text reads it.</summary>
public sealed class CorePinsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tallgrass-corepins-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string OnePin = """
        { "cores": [ { "name": "mGBA", "file": "mgba_libretro.dll", "repo": "https://github.com/libretro/mgba",
          "commit": "7a12d6d4b9acb14c0ae62c9166b6a2f3d08007f6", "version": "0.11-212-7a12d6d", "sha256": "ab", "built": "2026-09-24",
          "how": "libretro buildbot" } ] }
        """;

    [Fact]
    public void LoadsThePinsFileNextToTheCores()
    {
        var cores = Directory.CreateDirectory(Path.Combine(_dir, "cores")).FullName;
        File.WriteAllText(Path.Combine(cores, CorePins.FileName), OnePin);

        var pin = Assert.Single(CorePins.Load(cores));
        Assert.Equal("mgba_libretro.dll", pin.File);
        Assert.Equal("7a12d6d4b9acb14c0ae62c9166b6a2f3d08007f6", pin.Commit);
        Assert.Equal("2026-09-24", pin.Built);
    }

    [Fact]
    public void DevCheckoutFallsBackToTheReposToolsFolder()
    {
        var cores = Directory.CreateDirectory(Path.Combine(_dir, "cores")).FullName;
        var tools = Directory.CreateDirectory(Path.Combine(_dir, "tools")).FullName;
        File.WriteAllText(Path.Combine(tools, CorePins.FileName), OnePin);

        Assert.Equal(Path.Combine(tools, CorePins.FileName), CorePins.FindFile(cores));
        Assert.Single(CorePins.Load(cores));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{ not json")]
    [InlineData("[1, 2]")]
    [InlineData("{ \"cores\": 5 }")]
    [InlineData("{ \"cores\": [ 5, { \"name\": \"x\" }, { \"file\": 3, \"commit\": \"abc\" } ] }")]
    public void AMissingOrBrokenFileMeansNoPinsNotACrash(string? content)
    {
        var cores = Directory.CreateDirectory(Path.Combine(_dir, "cores")).FullName;
        if (content is not null)
        {
            File.WriteAllText(Path.Combine(cores, CorePins.FileName), content);
        }

        Assert.Empty(CorePins.Load(cores));
    }

    [Fact]
    public void LineSaysNameVersionTwelveCharacterCommitAndBuildDate()
    {
        var pin = new CorePin("mGBA", "mgba_libretro.dll", "r", "7a12d6d4b9acb14c0ae62c9166b6a2f3d08007f6", "0.11-212-7a12d6d", "ab", "2026-09-24", "h");
        Assert.Equal("mGBA 0.11-212-7a12d6d, commit 7a12d6d4b9ac, built 2026-09-24", CorePins.Line(pin, null));
        Assert.Equal("mGBA 0.12, commit 7a12d6d4b9ac, built 2026-09-24", CorePins.Line(pin, "mGBA 0.12"));
        Assert.Equal("x 1, commit abc, built unknown", CorePins.Line(pin with { Name = "x", Version = "1", Commit = "abc", Built = "" }, null));
    }

    [Fact]
    public void TheReposPinsFileCoversAllSixShippedCoresWithFullCommitsAndHashes()
    {
        string? file = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && file is null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tools", CorePins.FileName);
            file = File.Exists(candidate) ? candidate : null;
        }

        Assert.NotNull(file);
        var cores = Directory.CreateDirectory(Path.Combine(_dir, "cores")).FullName;
        File.Copy(file!, Path.Combine(cores, CorePins.FileName));
        var pins = CorePins.Load(cores);

        // V200-27: both DS cores are pinned (the legacy one stays for rollback and the link fallback); Shipped lists the one in use.
        var pinned = CorePins.Shipped.Select(s => s.File).Concat([SystemCores.MelonDsFileName, SystemCores.MelonDsDsFileName]).Distinct();
        Assert.Equal(pinned.Order(), pins.Select(p => p.File).Order());
        Assert.All(pins, p =>
        {
            Assert.Matches(new Regex("^[0-9a-f]{40}$"), p.Commit);
            Assert.Matches(new Regex("^[0-9a-f]{64}$"), p.Sha256);
            Assert.Matches(new Regex(@"^\d{4}-\d\d-\d\d$"), p.Built);
            Assert.StartsWith("https://github.com/", p.Repo, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(p.Name));
            Assert.False(string.IsNullOrWhiteSpace(p.Version));
            Assert.False(string.IsNullOrWhiteSpace(p.How));
        });
    }

    /// <summary>V200-27d (GPL-3.0): the melonDS DS pin row lists the source patches its dll was built with ("patches", empty
    /// for an unpatched build); each one is a carried patch file in tools/docker/melondsds, and the release script ships
    /// exactly the files the row names (since V200-27d D4: the ROM one-copy patch).</summary>
    [Fact]
    public void TheMelonDsDsPinNamesItsPatchesAndTheReleaseShipsThem()
    {
        string? root = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && root is null; dir = dir.Parent)
        {
            root = File.Exists(Path.Combine(dir.FullName, "tools", CorePins.FileName)) ? dir.FullName : null;
        }

        Assert.NotNull(root);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root!, "tools", CorePins.FileName)));
        var row = doc.RootElement.GetProperty("cores").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "melonDS DS");
        Assert.True(row.TryGetProperty("patches", out var patches), "melonDS DS pin row has no \"patches\" array");
        Assert.Equal(System.Text.Json.JsonValueKind.Array, patches.ValueKind);
        var named = patches.EnumerateArray().Select(e => e.GetString() ?? "").ToList();
        foreach (var p in named)
        {
            Assert.Matches(new Regex(@"^tools/docker/melondsds/[A-Za-z0-9._-]+\.patch$"), p);
            Assert.True(File.Exists(Path.Combine(root!, p)), $"pinned patch {p} missing");
        }

        // V200-27d D4: build.ps1 applies every *.patch in tools/docker/melondsds, so the pinned (patched) dll was built with
        // all of them and the row must name each one, the ROM one-copy patch included.
        var carried = Directory.GetFiles(Path.Combine(root!, "tools", "docker", "melondsds"), "*.patch")
            .Select(f => "tools/docker/melondsds/" + Path.GetFileName(f)).Order(StringComparer.Ordinal).ToList();
        Assert.Contains("tools/docker/melondsds/melondsds-rom-one-copy.patch", carried);
        Assert.Equal(carried, named.Order(StringComparer.Ordinal).ToList());

        var release = File.ReadAllText(Path.Combine(root!, "tools", "win", "build-release.ps1"));
        Assert.Contains("$_.name -eq 'melonDS DS'", release, StringComparison.Ordinal);
        Assert.Contains(".patches", release, StringComparison.Ordinal);
        Assert.DoesNotContain(@"tools\docker\melondsds\*.patch", release, StringComparison.Ordinal);
    }

    /// <summary>V200-22 S3: each dll in a dev checkout's cores folder is the pinned build: it reports exactly the pin's name and
    /// version (CoreInfo, so the source build carries the same version text as the buildbot dll it replaced) and hashes to the
    /// pin. Skipped where the repo's cores folder is absent (not a Windows dev checkout).</summary>
    [Fact]
    public void EachDevCheckoutCoreReportsThePinnedVersionAndHash()
    {
        string? cores = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && cores is null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "cores");
            cores = File.Exists(Path.Combine(dir.FullName, "tools", CorePins.FileName)) && Directory.Exists(candidate) ? candidate : null;
        }

        if (cores is null || !OperatingSystem.IsWindows())
        {
            return;
        }

        // V200-27 B2: the melonDS DS dll is git-ignored; a dev checkout without it fails loudly here instead of passing.
        Assert.True(File.Exists(Path.Combine(cores, SystemCores.MelonDsDsFileName)), $"missing {Path.Combine(cores, SystemCores.MelonDsDsFileName)} (V200-27: copy the B1 build into cores)");
        foreach (var pin in CorePins.Load(cores).Where(p => File.Exists(Path.Combine(cores, p.File))))
        {
            var path = Path.Combine(cores, pin.File);
            Assert.Equal($"{pin.Name} {pin.Version}", CoreInfo.Describe(path));
            using var stream = File.OpenRead(path);
            Assert.Equal(pin.Sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream)));
        }
    }
}
