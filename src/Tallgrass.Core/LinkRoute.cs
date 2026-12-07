namespace Tallgrass.Core;

/// <summary>How two games are joined by Tallgrass's link cable (task V16-2, routes picked by the V16-1 spike).</summary>
public enum LinkKind
{
    /// <summary>The two games cannot link; <see cref="LinkPlan.Refusal"/> says why.</summary>
    None,

    /// <summary>Game Boy / Game Boy Color: one SameBoy core runs both Game Boys with its own cable (gb_link_2p).</summary>
    GameBoyDual,

    /// <summary>Game Boy Advance: two gpSP cores in lockstep, Tallgrass's <see cref="LinkPair"/> carrying their packets.</summary>
    GbaNetpacket,

    /// <summary>Nintendo DS (task V118-3): two game windows, each a melonDS core with Tallgrass's loopback local wireless
    /// (core option melonds_tallgrass_mp_slot, plans/V118-1.md), so the games meet in the Union Room / wireless menus.</summary>
    DsLocalWireless,
}

/// <summary>The route for one pair of games: the kind, the core file it needs, or the plain-English reason it can't link.</summary>
public sealed record LinkPlan(LinkKind Kind, string? CoreFileName, string? Refusal);

public static class LinkRoute
{
    public const string SameBoyFileName = "sameboy_libretro.dll";
    public const string GpspFileName = "gpsp_libretro.dll";
    public const string MelonDsFileName = SystemCores.MelonDsFileName;

    /// <summary>SameBoy's retro_load_game_special type for two linked Game Boys.</summary>
    public const uint GameBoyLink2P = 0x101;

    /// <summary>SameBoy's save RAM ids in two-Game-Boy mode (RETRO_MEMORY_GAMEBOY_1_SRAM / _2_SRAM).</summary>
    public const uint GameBoy1SaveRam = 1 << 8;
    public const uint GameBoy2SaveRam = 3 << 8;

    /// <summary>SameBoy's RTC ids in two-Game-Boy mode (Gen 2's clock).</summary>
    public const uint GameBoy1Rtc = (2 << 8) | 1;
    public const uint GameBoy2Rtc = (4 << 8) | 1;

    /// <summary>Core options for each route (knowledge/link.md).</summary>
    public static IReadOnlyDictionary<string, string> CoreOptions(LinkKind kind) => kind switch
    {
        LinkKind.GameBoyDual => new Dictionary<string, string> { ["sameboy_link"] = "enabled", ["sameboy_screen_layout"] = "left-right" },
        // mul_poke = the Pokemon R/S/E/FR/LG link-cable protocol ("auto" may pick the wireless adapter for Emerald);
        // builtin = gpSP's own open-source BIOS, so no Nintendo BIOS is ever needed.
        LinkKind.GbaNetpacket => new Dictionary<string, string> { ["gpsp_serial"] = "mul_poke", ["gpsp_bios"] = "builtin" },
        _ => new Dictionary<string, string>(),
    };

    /// <summary>The patched melonDS core's loopback local wireless slot option (tools/docker/melonds/tallgrass-mp-loopback.patch):
    /// slot n binds 127.0.0.1:7064+n and sends to the other slots. Unset = the core's old broadcast path (golden runs).</summary>
    public const string DsSlotOption = "melonds_tallgrass_mp_slot";

    /// <summary>The core options for one side of a DS pair (side 0 or 1). Side 1 also gets a random MAC: both firmwares would
    /// otherwise be 00:09:BF:11:22:33 and each game drops frames from its own MAC (knowledge/ds-trade.md). Side 0 keeps the
    /// fixed MAC, so the two never share a seed second and no start delay is needed.</summary>
    public static IReadOnlyDictionary<string, string> DsSideOptions(int side) => side switch
    {
        0 => new Dictionary<string, string> { [DsSlotOption] = "0" },
        1 => new Dictionary<string, string> { [DsSlotOption] = "1", ["melonds_randomize_mac_address"] = "enabled" },
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "a DS pair has sides 0 and 1"),
    };

    /// <summary>Task V200-27 (B8): true = a DS pair links on melonDS DS through <see cref="DsLinkRelay"/>; false = the fallback,
    /// the legacy melonDS core with its loopback slot (<see cref="DsSideOptions"/>). Starts false (challenge blocker 1): it flips
    /// to true only in a commit that records a PASS trade log; until then the legacy dll stays packaged for link sessions.
    /// R3 passed the trade (logs/V200-27-B8-trade-try2.txt) and flipped it; the review set it back to false because B9's startup
    /// memory (+482 MB a window) and pacing (12.15% drops in one round) stop rules tripped. Only a Manager yes flips it again.</summary>
    public static bool DsLinkOnNewCore => false;

    /// <summary>Checks only: <c>TALLGRASS_DS_LINK</c> = <c>relay</c> or <c>legacy</c> picks the route for one run (the B8 trade
    /// check proves the relay before the flag flips), like <see cref="SystemCores.DsCoreVariable"/>.</summary>
    public const string DsLinkVariable = "TALLGRASS_DS_LINK";

    /// <summary>The route this run uses: the variable when set to relay or legacy, else <see cref="DsLinkOnNewCore"/>.</summary>
    public static bool DsLinkUsesRelay() => DsLinkUsesRelay(Environment.GetEnvironmentVariable(DsLinkVariable));

    public static bool DsLinkUsesRelay(string? choice) => choice?.Trim().ToLowerInvariant() switch
    {
        "relay" => true,
        "legacy" => false,
        _ => DsLinkOnNewCore,
    };

    /// <summary>melonDS DS's MAC option. Both windows' firmware MACs are equal by default (Tallgrass's option map), and each game
    /// drops frames from its own MAC, so side B gets a second fixed MAC.</summary>
    public const string DsMacOption = "melonds_mac_address_mode";

    /// <summary>The melonDS DS core options for one side of a relay pair: side 1 gets 00:09:BF:11:22:34.</summary>
    public static IReadOnlyDictionary<string, string> DsRelaySideOptions(int side) => side switch
    {
        0 => new Dictionary<string, string>(),
        1 => new Dictionary<string, string> { [DsMacOption] = "00:09:BF:11:22:34" },
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "a DS pair has sides 0 and 1"),
    };

    /// <summary>The DS core file a link pair runs on (<see cref="DsLinkOnNewCore"/>).</summary>
    public static string DsLinkCoreFileName(bool newCore) => newCore ? SystemCores.MelonDsDsFileName : MelonDsFileName;

    /// <summary>The route for two library games; also refuses a Gen 4 DS game with a Gen 5 one (generation 0 = unknown, not refused).</summary>
    public static LinkPlan For(LinkGame a, LinkGame b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var plan = For(a.System, b.System);
        return plan.Kind == LinkKind.DsLocalWireless && a.Generation is 4 or 5 && b.Generation is 4 or 5 && a.Generation != b.Generation
            ? new LinkPlan(LinkKind.None, null, DsGenerationRefusal)
            : plan;
    }

    public const string DsGenerationRefusal = "A Gen 4 DS game and a Gen 5 DS game can't trade with each other over DS wireless.";

    public static LinkPlan For(GameSystem a, GameSystem b)
    {
        static bool IsGb(GameSystem s) => s is GameSystem.GameBoy or GameSystem.GameBoyColor;
        if (IsGb(a) && IsGb(b))
        {
            return new LinkPlan(LinkKind.GameBoyDual, SameBoyFileName, null);
        }

        if (a == GameSystem.GameBoyAdvance && b == GameSystem.GameBoyAdvance)
        {
            return new LinkPlan(LinkKind.GbaNetpacket, GpspFileName, null);
        }

        if ((IsGb(a) && b == GameSystem.GameBoyAdvance) || (IsGb(b) && a == GameSystem.GameBoyAdvance))
        {
            return new LinkPlan(LinkKind.None, null, "A Game Boy game and a Game Boy Advance game use different link cables, so they can't trade with each other.");
        }

        if (a == GameSystem.NintendoDS && b == GameSystem.NintendoDS)
        {
            return new LinkPlan(LinkKind.DsLocalWireless, DsLinkCoreFileName(DsLinkUsesRelay()), null);
        }

        return new LinkPlan(LinkKind.None, null, "The Link Room joins two Game Boy, Game Boy Color, Game Boy Advance or DS games of the same kind; 3DS games can't link here yet.");
    }
}
