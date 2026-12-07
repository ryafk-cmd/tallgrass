namespace Tallgrass.Core;

/// <summary>Which libretro core plays which system, the core options it needs, and which ROM files inside a .zip
/// belong to it (task D1-2). mGBA covers Game Boy / Color / Advance; the locally built melonDS core
/// (tools/win/build-melonds.ps1) covers DS; the locally built Azahar core (tools/win/build-azahar.ps1, V13-2) covers 3DS,
/// which the App shows from V13-5a.</summary>
public static class SystemCores
{
    public const string MgbaFileName = "mgba_libretro.dll";
    public const string MelonDsFileName = "melonds_libretro.dll";

    /// <summary>Task V200-27: melonDS DS (v1.4.0, built offline in V200-27-B1), the DS core that replaces the legacy melonDS.</summary>
    public const string MelonDsDsFileName = "melondsds_libretro.dll";

    /// <summary>Task V200-27: true = DS plays on melonDS DS (flipped in B9.5 after the pass rule held on the patched core:
    /// startup 353/354 MB vs 393, pacing 0.00 % in 3 rounds). TALLGRASS_DS_CORE=legacy still picks the old core; DS links
    /// stay on legacy (LinkRoute.DsLinkOnNewCore).</summary>
    public const bool DsDefaultIsNew = true;

    /// <summary>Environment variable that picks the DS core: "legacy" or "melondsds" (the Player sets it from --ds-core).</summary>
    public const string DsCoreVariable = "TALLGRASS_DS_CORE";
    public const string AzaharFileName = "azahar_libretro.dll";

    /// <summary>Task V18-2: the Game Boy Printer runs Game Boy and Game Boy Color games on gambatte (its network link port takes our printer).</summary>
    public const string GambatteFileName = "gambatte_libretro.dll";

    private static readonly IReadOnlyDictionary<string, string> NoOptions = new Dictionary<string, string>();

    /// <summary>The core DLL's file name for a system, or null when no core plays it yet.</summary>
    public static string? CoreFileName(GameSystem system) => system switch
    {
        GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance => MgbaFileName,
        GameSystem.NintendoDS => DsCoreFileName(),
        GameSystem.Nintendo3DS => AzaharFileName,
        _ => null,
    };

    /// <summary>Task V200-27: the DS core's file name. TALLGRASS_DS_CORE = legacy or melondsds wins; otherwise
    /// <see cref="DsDefaultIsNew"/> decides.</summary>
    public static string DsCoreFileName() => DsCoreFileName(Environment.GetEnvironmentVariable(DsCoreVariable));

    /// <summary>The DS core's file name for a choice ("legacy", "melondsds", anything else = the default).</summary>
    public static string DsCoreFileName(string? choice) => choice?.Trim().ToLowerInvariant() switch
    {
        "legacy" => MelonDsFileName,
        "melondsds" => MelonDsDsFileName,
        _ => DsDefaultIsNew ? MelonDsDsFileName : MelonDsFileName,
    };

    /// <summary>Task V200-27: true unless the core file is melonDS DS. Gates every legacy-only DS path (old options, NdsSaveSync,
    /// the quit wait, the RTC variable); an unknown core keeps today's legacy behaviour.</summary>
    public static bool IsLegacyDsCore(string corePath) =>
        !string.Equals(Path.GetFileName(corePath), MelonDsDsFileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the system's core renders on the GPU (libretro SET_HW_RENDER, OpenGL 4.3 core): Azahar has
    /// no software renderer, so the Player must offer it a GL context.</summary>
    public static bool UsesHardwareRender(GameSystem system) => system == GameSystem.Nintendo3DS;

    /// <summary>True when the core loads the game from a file on disk rather than from bytes (need_fullpath):
    /// 3DS dumps are gigabytes, so they are never read into memory (ThreeDsGameFile).</summary>
    public static bool LoadsFromDisk(GameSystem system) => system == GameSystem.Nintendo3DS;

    /// <summary>Core options (LibretroCore.Variables) a system's core must get before its game loads. For DS they follow the
    /// core file (<paramref name="corePath"/>; null = the one <see cref="DsCoreFileName"/> picks).</summary>
    public static IReadOnlyDictionary<string, string> CoreOptions(GameSystem system, string? corePath = null) =>
        system switch
        {
            GameSystem.NintendoDS => IsLegacyDsCore(corePath ?? DsCoreFileName()) ? MelonDsCoreOptions.Variables : MelonDsDsCoreOptions.Variables,
            GameSystem.Nintendo3DS => AzaharCoreOptions.Variables,
            _ => NoOptions,
        };

    /// <summary>True for a ROM file name a core can play (.gb/.gbc/.gba/.nds), used to pick the entry inside a .zip.</summary>
    public static bool IsPlayableRomName(string name) =>
        name.EndsWith(".gb", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".gbc", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".nds", StringComparison.OrdinalIgnoreCase);

    /// <summary>The core for romPath's system: first in coresDirs that has the file. Null when the system has no
    /// core, or none of the folders has it (callers report which file they looked for).</summary>
    public static string? ResolveCorePath(GameSystem system, params string[] coresDirs)
    {
        var file = CoreFileName(system);
        if (file is null)
        {
            return null;
        }

        return coresDirs.Select(d => Path.Combine(d, file)).FirstOrDefault(File.Exists);
    }
}
