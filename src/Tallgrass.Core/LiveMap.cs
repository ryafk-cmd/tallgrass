using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>Where a value lives: a fixed system address, or an offset into a save block the game allocates at run
/// time (Gen 3: gSaveBlock1Ptr / gSaveBlock2Ptr, numbered 1 and 2 in the order of LiveMap.BlockPointers).</summary>
public sealed record LiveLocation(uint? Address, int Block, uint Offset);

/// <summary>Money: size bytes read as BCD (Gen 1), big-endian (Gen 2) or little-endian (Gen 3), optionally XORed
/// with a key of the same size (Gen 3's SaveBlock2 encryption key).</summary>
public sealed record LiveMoney(LiveLocation At, int Size, string Encoding, LiveLocation? Xor);

/// <summary>A run of bit flags: bit n is byte (FirstBit + n) / 8, bit (FirstBit + n) % 8, counted from At.</summary>
public sealed record LiveBits(LiveLocation At, int FirstBit, int Count);

/// <summary>
/// Task V14-4a: where a game keeps its current wild foe. Kind "gb1" / "gb2" (Game Boy): a battle-mode byte (Battle; WildValues are
/// the values that mean a wild battle) and the foe's Species, Level and two DV bytes. Kind "gba": the foe is party slot 0 of the enemy
/// party (Foe, a 100-byte PK3 struct), a battle is on while the main loop's callback2 (Callback2, a 4-byte pointer) equals
/// BattleCallback (Thumb address with bit 0 set), and it is a trainer battle when TypeFlags (4 bytes) has bit 3 set.
/// Task V163-2, the foe out now in a wild or trainer battle: Game Boy keeps it in the battle struct at EnemyMon (TrainerValues are
/// the mode values of a trainer battle; a link battle has the byte at Link equal to LinkValue); GBA keeps it in the enemy party
/// slot named by gBattlerPartyIndexes (PartyIndexes, u16[4]; battler 1 is the left foe, 3 the right one in doubles).
/// Task V181-2, the player's party slot out now (plans/V181-1.md, proved live after a real switch): Game Boy keeps it in one byte
/// (PlayerSlot: Gen 1 wPlayerMonNumber, Gen 2 wCurBattleMon); GBA reads battler 0 of PartyIndexes.
/// </summary>
public sealed record LiveEncounterMap(
    string Kind,
    LiveLocation? Battle,
    int[] WildValues,
    LiveLocation? Species,
    LiveLocation? Level,
    LiveLocation? Dvs,
    LiveLocation? Foe,
    LiveLocation? Callback2,
    uint BattleCallback,
    LiveLocation? TypeFlags,
    int[]? TrainerValues = null,
    LiveLocation? EnemyMon = null,
    LiveLocation? Link = null,
    int LinkValue = 0,
    LiveLocation? PartyIndexes = null,
    LiveLocation? PlayerSlot = null);

/// <summary>
/// Task V19-2: where a Gen 3 game keeps what the comfort switches change, from its pret symbols. <see cref="AllowRunning"/> is the
/// byte holding the current map's allowRunning bit (<see cref="AllowRunningMask"/>); the text printer array (<see cref="PrinterCount"/>
/// records of <see cref="PrinterStride"/> bytes from <see cref="Printers"/>) holds each on-screen message's printer, whose Active,
/// TextSpeed and DelayCounter bytes sit at the given offsets inside a record.
/// </summary>
public sealed record LiveComfortMap(
    uint AllowRunning,
    byte AllowRunningMask,
    uint Printers,
    int PrinterCount,
    int PrinterStride,
    int ActiveOffset,
    int TextSpeedOffset,
    int DelayCounterOffset,
    LiveComfortBattle? Battle = null,
    LiveComfortIntro? Intro = null);

/// <summary>
/// Task V19-3: the battle RAM the battle comfort switches change. A battle is on while the main callback (<see cref="Callback2"/>)
/// holds <see cref="BattleCallback"/>; <see cref="TypeFlags"/> says whether it is a link battle (<see cref="LinkMask"/>, left alone).
/// <see cref="HitMarker"/> is the battle's flag word whose <see cref="NoAnimationsMask"/> bit turns the move animations off. The bar
/// records (<see cref="BarCount"/> of <see cref="BarStride"/> bytes) sit behind the pointer at <see cref="SpritesDataPointer"/>, at
/// <see cref="BarsPointerOffset"/> inside the struct it points to; inside a record the given offsets hold the bar's maximum, old value,
/// received value (damage is positive) and current animation value.
/// </summary>
public sealed record LiveComfortBattle(
    uint Callback2,
    uint BattleCallback,
    uint TypeFlags,
    uint LinkMask,
    uint HitMarker,
    uint NoAnimationsMask,
    uint SpritesDataPointer,
    int BarsPointerOffset,
    int BarCount,
    int BarStride,
    int MaxOffset,
    int OldOffset,
    int ReceivedOffset,
    int CurrentOffset);

/// <summary>Task V19-3: the intro's own main callback and the callback the game itself switches to when a key is pressed during the
/// intro (so skipping is the game's own path, not a jump into the unknown).</summary>
public sealed record LiveComfortIntro(uint Callback2, uint IntroCallback, uint EndIntroCallback);

/// <summary>
/// Task V14-1a: one game's RAM layout for the live game reader, loaded from Data/live/&lt;id&gt;.json (embedded).
/// Every address comes from pret's own symbol maps (each file names its source), never from guesses. DS (V14-1b):
/// from a real RAM dump matched byte for byte against the save the game loaded. MapNumberSize is 1 (Gen 1-3) or
/// 2 (Gen 4 zone ids, little-endian).
/// </summary>
public sealed record LiveMap(
    string Id,
    string Name,
    int Generation,
    string[] HeaderTitles,
    string[] GameCodes,
    uint[] BlockPointers,
    LiveLocation PartyCount,
    LiveLocation PartyMons,
    int PartyMonSize,
    LiveMoney Money,
    LiveBits Badges,
    LiveLocation? MapGroup,
    LiveLocation MapNumber,
    int MapNumberSize = 1,
    LiveEncounterMap? Encounter = null,
    LiveComfortMap? Comfort = null)
{
    private static readonly Lazy<IReadOnlyList<LiveMap>> Embedded = new(LoadEmbedded);

    /// <summary>Every bundled game map.</summary>
    public static IReadOnlyList<LiveMap> All => Embedded.Value;

    /// <summary>The map for a dump, matched the way Catalogue matches (game code, else header title), or null.</summary>
    public static LiveMap? For(RomInfo rom)
    {
        ArgumentNullException.ThrowIfNull(rom);
        return All.FirstOrDefault(m =>
            (rom.GameCode.Length > 0 && m.GameCodes.Contains(rom.GameCode, StringComparer.OrdinalIgnoreCase))
            || (rom.Title.Length > 0 && m.HeaderTitles.Contains(rom.Title, StringComparer.OrdinalIgnoreCase)));
    }

    /// <summary>V200-36: what the game page says for a tracked game in a language live tracking has no map for.</summary>
    public const string LanguageNoticeText = "Live tracking does not support this language yet. The game plays as normal; the party panel and Nuzlocke tracking stay off.";

    /// <summary>V200-36: <see cref="LanguageNoticeText"/> when <paramref name="gameCode"/> is a 4-letter code that no map has but whose first
    /// three letters (the game) one map has, so only the last letter (the language) is unknown, e.g. BPED (German Emerald). Null otherwise:
    /// a known code, no code (Game Boy) or a game live tracking never covers is not a language problem.</summary>
    public static string? LanguageNotice(string gameCode)
    {
        if (gameCode is not { Length: 4 } || All.Any(m => m.GameCodes.Contains(gameCode, StringComparer.OrdinalIgnoreCase)))
        {
            return null;
        }

        return All.Any(m => m.GameCodes.Any(c => c.Length == 4 && c.AsSpan(0, 3).Equals(gameCode.AsSpan(0, 3), StringComparison.OrdinalIgnoreCase)))
            ? LanguageNoticeText
            : null;
    }

    public static LiveMap Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var money = r.GetProperty("money");
        var badges = r.GetProperty("badges");
        return new LiveMap(
            r.GetProperty("id").GetString()!,
            r.GetProperty("name").GetString()!,
            r.GetProperty("generation").GetInt32(),
            Strings(r, "headerTitles"),
            Strings(r, "gameCodes"),
            r.TryGetProperty("blockPointers", out var bp) ? [.. bp.EnumerateArray().Select(Number)] : [],
            Location(r.GetProperty("partyCount")),
            Location(r.GetProperty("partyMons")),
            r.GetProperty("partyMonSize").GetInt32(),
            new LiveMoney(
                Location(money.GetProperty("at")),
                money.GetProperty("size").GetInt32(),
                money.GetProperty("encoding").GetString()!,
                money.TryGetProperty("xor", out var xor) ? Location(xor) : null),
            new LiveBits(Location(badges.GetProperty("at")), (int)Number(badges.GetProperty("firstBit")), badges.GetProperty("count").GetInt32()),
            r.TryGetProperty("mapGroup", out var group) ? Location(group) : null,
            Location(r.GetProperty("mapNumber")),
            r.GetProperty("mapNumber").TryGetProperty("size", out var mapSize) ? mapSize.GetInt32() : 1,
            r.TryGetProperty("encounter", out var enc) ? ParseEncounter(enc) : null,
            r.TryGetProperty("comfort", out var comfort) ? ParseComfort(comfort) : null);
    }

    private static LiveComfortMap ParseComfort(JsonElement e)
    {
        var running = e.GetProperty("allowRunning");
        var printers = e.GetProperty("printers");
        return new LiveComfortMap(
            Number(running.GetProperty("address")),
            (byte)Number(running.GetProperty("mask")),
            Number(printers.GetProperty("address")),
            printers.GetProperty("count").GetInt32(),
            printers.GetProperty("stride").GetInt32(),
            (int)Number(printers.GetProperty("active")),
            (int)Number(printers.GetProperty("textSpeed")),
            (int)Number(printers.GetProperty("delayCounter")),
            e.TryGetProperty("battle", out var battle) ? ParseComfortBattle(battle) : null,
            e.TryGetProperty("intro", out var intro)
                ? new LiveComfortIntro(Number(intro.GetProperty("callback2")), Number(intro.GetProperty("intro")), Number(intro.GetProperty("endIntro")))
                : null);
    }

    private static LiveComfortBattle ParseComfortBattle(JsonElement b) => new(
        Number(b.GetProperty("callback2")),
        Number(b.GetProperty("battleCallback")),
        Number(b.GetProperty("typeFlags")),
        Number(b.GetProperty("linkMask")),
        Number(b.GetProperty("hitMarker")),
        Number(b.GetProperty("noAnimations")),
        Number(b.GetProperty("spritesDataPointer")),
        (int)Number(b.GetProperty("barsPointerOffset")),
        (int)Number(b.GetProperty("barCount")),
        (int)Number(b.GetProperty("barStride")),
        (int)Number(b.GetProperty("max")),
        (int)Number(b.GetProperty("old")),
        (int)Number(b.GetProperty("received")),
        (int)Number(b.GetProperty("current")));

    private static LiveEncounterMap ParseEncounter(JsonElement e)
    {
        LiveLocation? Opt(string name) => e.TryGetProperty(name, out var v) ? Location(v) : null;
        return new LiveEncounterMap(
            e.GetProperty("kind").GetString()!,
            Opt("battle"),
            e.TryGetProperty("wildValues", out var wild) ? [.. wild.EnumerateArray().Select(v => (int)Number(v))] : [],
            Opt("species"),
            Opt("level"),
            Opt("dvs"),
            Opt("foe"),
            Opt("callback2"),
            e.TryGetProperty("battleCallback", out var cb) ? Number(cb) : 0,
            Opt("typeFlags"),
            e.TryGetProperty("trainerValues", out var trainer) ? [.. trainer.EnumerateArray().Select(v => (int)Number(v))] : null,
            Opt("enemyMon"),
            Opt("link"),
            e.TryGetProperty("linkValue", out var linkValue) ? (int)Number(linkValue) : 0,
            Opt("partyIndexes"),
            Opt("playerSlot"));
    }

    private static string[] Strings(JsonElement r, string name) =>
        r.TryGetProperty(name, out var a) ? [.. a.EnumerateArray().Select(e => e.GetString()!)] : [];

    private static LiveLocation Location(JsonElement e) =>
        e.TryGetProperty("address", out var a)
            ? new LiveLocation(Number(a), 0, 0)
            : new LiveLocation(null, e.GetProperty("block").GetInt32(), Number(e.GetProperty("offset")));

    /// <summary>A JSON number, or a string in decimal or 0x hex (addresses read best in hex).</summary>
    private static uint Number(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Number)
        {
            return e.GetUInt32();
        }

        var s = e.GetString()!;
        return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.Parse(s.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : uint.Parse(s, CultureInfo.InvariantCulture);
    }

    private static List<LiveMap> LoadEmbedded()
    {
        var asm = typeof(LiveMap).Assembly;
        var maps = new List<LiveMap>();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.Contains(".live.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = asm.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            maps.Add(Parse(reader.ReadToEnd()));
        }

        return maps;
    }
}
