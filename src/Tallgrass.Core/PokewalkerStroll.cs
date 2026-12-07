using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V18-3: one Pokemon out on a stroll. PKHeX has no field for "the Pokemon on the walker", so the Pokemon stays in
/// its save slot and this record (the Tallgrass side of the walk) says who it is, where it walks and since when.</summary>
public sealed class PokewalkerStrollRecord
{
    public string GameId { get; set; } = "";
    public int Course { get; set; }
    public int Box { get; set; }
    public int Slot { get; set; }
    public int Species { get; set; }
    public string Name { get; set; } = "";
    public uint Pid { get; set; }
    public int Tid { get; set; }
    public int Sid { get; set; }
    public int[] Picked { get; set; } = [0, 0, 0];
    public string Start { get; set; } = "";

    /// <summary>True once the save was paid but deleting this record failed; a later Return only clears it.</summary>
    public bool Settled { get; set; }
}

/// <summary>What a returned stroll brought home, in plain words for the page.</summary>
public sealed record PokewalkerResult(bool Ok, string Message, int Steps = 0, int ExpGained = 0, bool LeveledUp = false, int Watts = 0,
    IReadOnlyList<string>? Caught = null, IReadOnlyList<string>? Items = null, string? Backup = null);

/// <summary>The stroll record of one game: &lt;library&gt;/pokewalker/&lt;game&gt;.json (listed in <see cref="LibraryBackup.TallgrassDataFolders"/>).</summary>
public sealed class PokewalkerStore(string libraryRoot)
{
    public const string FolderName = "pokewalker";

    private readonly MilestoneStore keys = new(libraryRoot);

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string KeyFor(string romPath) => keys.KeyFor(romPath);

    public string PathFor(string gameId)
    {
        var safe = new string([.. gameId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return Path.Combine(FolderPath, (safe.Length == 0 ? "game" : safe) + ".json");
    }

    public PokewalkerStrollRecord? Read(string gameId, Action<string>? onQuarantined = null)
    {
        var path = PathFor(gameId);
        return File.Exists(path) ? ManifestRecovery.ReadOrQuarantine<PokewalkerStrollRecord?>(path, null, onQuarantined) : null;
    }

    public void Save(PokewalkerStrollRecord record)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(PathFor(record.GameId), record);
    }

    public void Delete(string gameId)
    {
        var path = PathFor(gameId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}

/// <summary>Task V18-3: Pokewalker strolls for HeartGold/SoulSilver saves, save-edit only (melonDS has no infrared for the cart).
/// A stroll starts from a box or party Pokemon and a chosen unlocked course; when it returns, the steps are Tallgrass play time
/// at <see cref="StepsPerHour"/>, and the walker's own rules turn them into EXP (one point a step, at most one level), watts (20
/// steps each), Pokemon found (one radar search per <see cref="StepsPerRadarSearch"/> steps) and items (one dowsing roll per
/// <see cref="StepsPerItemRoll"/>), from the course tables in <see cref="PokewalkerData"/>. Every save write goes through
/// <see cref="VaultService"/>'s save-safety path (game-open check, library gate, backup first, read-back).</summary>
public static class PokewalkerService
{
    public const int StepsPerHour = 3000;
    public const int MaxSteps = 99_999;
    public const int StepsPerWatt = 20;
    public const int StepsPerRadarSearch = 500;
    public const int StepsPerItemRoll = 1000;
    public const int MaxCatches = 3;
    public const int MaxItems = 3;

    /// <summary>Met location the real walker's Pokemon carry ("Pokewalker").</summary>
    private const int PokewalkerMetLocation = 233;

    public static bool IsSupported(SaveFile sav) => sav is SAV4HGSS;

    /// <summary>True for the HeartGold and SoulSilver library entries (game codes IPK*, IPG*), which is where the Pokewalker page applies.</summary>
    public static bool AppliesTo(LibraryEntry entry) =>
        entry.System == GameSystem.NintendoDS && (entry.GameCode.StartsWith("IPK", StringComparison.Ordinal) || entry.GameCode.StartsWith("IPG", StringComparison.Ordinal));

    /// <summary>A Pokemon that can go for a walk: where it is and how the page names it.</summary>
    public sealed record Candidate(int Box, int Slot, string Label);

    /// <summary>The party first, then every box slot with a Pokemon in it (Eggs cannot walk).</summary>
    public static IReadOnlyList<Candidate> Candidates(SAV4HGSS sav)
    {
        var list = new List<Candidate>();
        for (var s = 0; s < sav.PartyCount; s++)
        {
            Add(list, sav.GetPartySlotAtIndex(s), VaultService.Party, s, $"Party {s + 1}");
        }

        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                Add(list, sav.GetBoxSlotAtIndex(b, s), b, s, $"Box {b + 1}, slot {s + 1}");
            }
        }

        return list;

        static void Add(List<Candidate> into, PKM pk, int box, int slot, string where)
        {
            if (pk.Species != 0 && !pk.IsEgg)
            {
                into.Add(new Candidate(box, slot, $"{where}: {SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English)} Lv{pk.CurrentLevel}"));
            }
        }
    }

    /// <summary>Steps for <paramref name="played"/> of play time: <see cref="StepsPerHour"/> an hour, at most <see cref="MaxSteps"/>.</summary>
    public static int StepsFor(TimeSpan played) => (int)Math.Min(MaxSteps, Math.Max(0, Math.Floor(played.TotalHours * StepsPerHour)));

    /// <summary>Journal play time of the game since <paramref name="since"/> (sessions clipped at the start).</summary>
    public static TimeSpan PlayedSince(string libraryRoot, string romPath, DateTimeOffset since)
    {
        var journal = new JournalStore(libraryRoot);
        var state = journal.Read(journal.KeyFor(romPath));
        var total = TimeSpan.Zero;
        foreach (var s in state.Sessions)
        {
            if (s.StartTime is not { } a || s.EndTime is not { } b || b <= since)
            {
                continue;
            }

            total += b - (a > since ? a : since);
        }

        return total;
    }

    /// <summary>Reads the game's battery save as an HGSS save (null when it is missing or not HeartGold/SoulSilver).</summary>
    public static SAV4HGSS? ReadSave(string romPath, Func<byte[], SaveFile?>? loadSave = null) =>
        VaultService.Load(LibrarySavePaths.BatterySavePath(romPath), loadSave)?.Save as SAV4HGSS;

    /// <summary>Steps the stroll has earned so far (what Return would use if it came home now).</summary>
    public static int StepsSoFar(string libraryRoot, string romPath, PokewalkerStrollRecord record) =>
        JournalSession.Parse(record.Start) is { } start ? StepsFor(PlayedSince(libraryRoot, romPath, start)) : 0;

    /// <summary>Which courses this save has open (all 27 flags, in <c>PokewalkerCourse4</c> order).</summary>
    public static bool[] UnlockedCourses(SAV4HGSS sav)
    {
        var flags = new bool[SAV4HGSS.PokewalkerCourseFlagCount];
        sav.GetPokewalkerCoursesUnlocked(flags);
        return flags;
    }

    /// <summary>Sends the Pokemon at <paramref name="box"/>/<paramref name="slot"/> (box <see cref="VaultService.Party"/> = party) on
    /// <paramref name="course"/>. Writes only Tallgrass's own record, never the save, but still refuses while a game is open.</summary>
    public static PokewalkerResult Start(string libraryRoot, string romPath, int box, int slot, int course, DateTimeOffset now,
        Func<byte[], SaveFile?>? loadSave = null, Func<bool>? gameRunning = null, Random? rng = null)
    {
        if (VaultService.GameOpen(gameRunning, romPath))
        {
            return Fail(VaultService.GameRunningMessage);
        }

        var store = new PokewalkerStore(libraryRoot);
        var gameId = store.KeyFor(romPath);
        if (store.Read(gameId) is { } existing)
        {
            return Fail($"{existing.Name} is already out on a stroll. Bring it back first.");
        }

        if (VaultService.Load(LibrarySavePaths.BatterySavePath(romPath), loadSave) is not { Save: SAV4HGSS sav })
        {
            return Fail("Tallgrass can only read a HeartGold or SoulSilver save here.");
        }

        if (course < 0 || course >= PokewalkerData.Courses.Count || course >= SAV4HGSS.PokewalkerCourseFlagCount)
        {
            return Fail("That course does not exist.");
        }

        var unlocked = UnlockedCourses(sav);
        if (!unlocked[course])
        {
            var c = PokewalkerData.Courses[course];
            return Fail($"{c.Name} is not open yet on this save ({c.Unlock}).");
        }

        var pk = Pokemon(sav, box, slot);
        if (pk is null)
        {
            return Fail(box == VaultService.Party ? $"Party slot {slot + 1} is empty." : $"Box {box + 1} slot {slot + 1} is empty.");
        }

        if (pk.IsEgg)
        {
            return Fail("An Egg cannot go for a walk.");
        }

        rng ??= Random.Shared;
        var data = PokewalkerData.Courses[course];
        var record = new PokewalkerStrollRecord
        {
            GameId = gameId,
            Course = course,
            Box = box,
            Slot = slot,
            Species = pk.Species,
            Name = SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English),
            Pid = pk.PID,
            Tid = pk.TID16,
            Sid = pk.SID16,
            Picked = [rng.Next(data.Groups[0].Count), rng.Next(data.Groups[1].Count), rng.Next(data.Groups[2].Count)],
            Start = JournalSession.Format(now),
        };
        store.Save(record);
        return new PokewalkerResult(true, $"{record.Name} set off on {data.Name}.");
    }

    /// <summary>Brings the stroll home: works out the steps and writes EXP, watts, found Pokemon and items into the save through the
    /// save-safety path, then clears the record. Nothing is written to the save when the Pokemon is no longer where it was.</summary>
    public static PokewalkerResult Return(string libraryRoot, string romPath, DateTimeOffset now,
        Func<byte[], SaveFile?>? loadSave = null, Action<string>? log = null, Func<bool>? gameRunning = null, Random? rng = null,
        TimeSpan? playedOverride = null)
    {
        if (VaultService.GameOpen(gameRunning, romPath))
        {
            return Fail(VaultService.GameRunningMessage);
        }

        var store = new PokewalkerStore(libraryRoot);
        var gameId = store.KeyFor(romPath);
        if (store.Read(gameId) is not { } record || record.Course < 0 || record.Course >= PokewalkerData.Courses.Count)
        {
            return Fail("No Pokémon is out on a stroll.");
        }

        bool paidThisSession;
        lock (PaidThisSession)
        {
            paidThisSession = PaidThisSession.Contains(SessionKey(store, record));
        }

        if (record.Settled || paidThisSession)
        {
            return Fail($"{record.Name} already came home and was paid; the stroll record is cleared now.", cancel: () => store.Delete(gameId));
        }

        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return Fail(LibraryGuard.BusyMessage);
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (VaultService.Load(savePath, loadSave) is not { } loaded || loaded.Save is not SAV4HGSS sav)
        {
            return Fail("Tallgrass can only read a HeartGold or SoulSilver save here.");
        }

        var original = loaded.Bytes;
        var (box, slot) = Find(sav, record);
        if (slot < 0)
        {
            return Fail($"{record.Name} is no longer in the save, so the stroll was cancelled without changing anything.", cancel: () => store.Delete(gameId));
        }

        rng ??= Random.Shared;
        var course = PokewalkerData.Courses[record.Course];
        var played = playedOverride ?? (JournalSession.Parse(record.Start) is { } since ? PlayedSince(libraryRoot, romPath, since) : TimeSpan.Zero);
        var steps = StepsFor(played);

        // EXP: one a step, at most one level (the walker's rule); Pokemon already at 100 gain nothing.
        var pk = Pokemon(sav, box, slot)!;
        var level = pk.CurrentLevel;
        var gainedExp = 0;
        var leveled = false;
        if (level < 100)
        {
            var growth = pk.PersonalInfo.EXPGrowth;
            var cap = Experience.GetEXP((byte)Math.Min(100, level + 1), growth);
            var newExp = (uint)Math.Min((long)pk.EXP + steps, cap);
            gainedExp = (int)(newExp - pk.EXP);
            pk.EXP = newExp;
            var newLevel = Experience.GetLevel(newExp, growth);
            if (newLevel != level)
            {
                pk.CurrentLevel = (byte)newLevel;
                pk.ResetPartyStats();
                leveled = true;
            }

            SetPokemon(sav, box, slot, pk);
        }

        var watts = steps / StepsPerWatt;
        sav.PokewalkerWatts = (uint)Math.Min(99_999L, sav.PokewalkerWatts + watts);
        sav.PokewalkerSteps = (uint)Math.Min(uint.MaxValue, (long)sav.PokewalkerSteps + steps);

        var caught = new List<string>();
        var found = Math.Min(MaxCatches, steps / StepsPerRadarSearch);
        for (var i = 0; i < found; i++)
        {
            var group = PokewalkerData.RollEncounter(course, record.Picked, steps, rng.NextDouble() * 100);
            var member = course.Groups[group][Math.Min(record.Picked[group], course.Groups[group].Count - 1)];
            var free = FirstFreeBoxSlot(sav);
            if (free is not { } spot)
            {
                caught.Add($"{member.Name} (no free box space: it left)");
                continue;
            }

            if (NewWalkerPokemon(sav, member, rng) is { } mon)
            {
                sav.SetBoxSlotAtIndex(mon, spot.Box, spot.Slot);
                caught.Add($"{member.Name} Lv{member.Level} (Box {spot.Box + 1})");
            }
        }

        var items = new List<string>();
        var rolls = Math.Min(MaxItems, steps / StepsPerItemRoll);
        for (var i = 0; i < rolls; i++)
        {
            var idx = PokewalkerData.RollItem(course, steps, rng.NextDouble() * 100);
            if (idx < 0)
            {
                continue;
            }

            var name = course.Items[idx].Name;
            items.Add(GiveItem(sav, name) ? name : $"{name} (bag full: left behind)");
        }

        var expectedExp = pk.EXP;
        var expectedWatts = sav.PokewalkerWatts;
        var write = VaultService.WriteSave(romPath, savePath, original, sav, loadSave, after =>
            after is SAV4HGSS a && a.PokewalkerWatts == expectedWatts && Pokemon(a, box, slot) is { } back && back.PID == record.Pid && back.EXP == expectedExp);
        if (!write.Ok)
        {
            return Fail(write.Message);
        }

        try
        {
            store.Delete(gameId);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The save is already paid: keep a marker so a second Return cannot pay again.
            record.Settled = true;
            try
            {
                store.Save(record);
            }
            catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException)
            {
                // Neither worked (file locked): remember in memory so this app session cannot pay it twice.
                lock (PaidThisSession)
                {
                    PaidThisSession.Add(SessionKey(store, record));
                }

                log?.Invoke($"pokewalker: could not clear or mark the stroll record of {record.Name}: {e2.Message}");
            }
        }

        log?.Invoke($"pokewalker: {record.Name} back from {course.Name}, {steps} steps; save backup {write.Backup}");
        var text = $"{record.Name} is back from {course.Name} after {steps:N0} steps: +{gainedExp:N0} EXP{(leveled ? " (level up!)" : "")}, +{watts:N0} watts"
            + (caught.Count > 0 ? "; met " + string.Join(", ", caught) : "") + (items.Count > 0 ? "; found " + string.Join(", ", items) : "") + ".";
        return new PokewalkerResult(true, text, steps, gainedExp, leveled, watts, caught, items, write.Backup);
    }

    /// <summary>Calls the stroll off without changing the save.</summary>
    public static PokewalkerResult Cancel(string libraryRoot, string romPath)
    {
        var store = new PokewalkerStore(libraryRoot);
        var gameId = store.KeyFor(romPath);
        if (store.Read(gameId) is not { } record)
        {
            return Fail("No Pokémon is out on a stroll.");
        }

        store.Delete(gameId);
        return new PokewalkerResult(true, $"{record.Name} came home early with nothing.");
    }

    private static readonly HashSet<string> PaidThisSession = [];

    private static string SessionKey(PokewalkerStore store, PokewalkerStrollRecord record) => $"{store.PathFor(record.GameId)}|{record.Start}|{record.Pid}";

    private static PokewalkerResult Fail(string message, Action? cancel = null)
    {
        try
        {
            cancel?.Invoke();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A record that cannot be deleted now is retried on the next Return.
        }

        return new PokewalkerResult(false, message);
    }

    private static PKM? Pokemon(SaveFile sav, int box, int slot)
    {
        if (box == VaultService.Party ? slot < 0 || slot >= sav.PartyCount : box < 0 || box >= sav.BoxCount || slot < 0 || slot >= sav.BoxSlotCount)
        {
            return null;
        }

        var pk = box == VaultService.Party ? sav.GetPartySlotAtIndex(slot) : sav.GetBoxSlotAtIndex(box, slot);
        return pk.Species == 0 ? null : pk;
    }

    private static void SetPokemon(SaveFile sav, int box, int slot, PKM pk)
    {
        if (box == VaultService.Party)
        {
            sav.SetPartySlotAtIndex(pk, slot);
        }
        else
        {
            sav.SetBoxSlotAtIndex(pk, box, slot);
        }
    }

    /// <summary>Where the stroll's Pokemon is now: its recorded slot first, else anywhere in the party and boxes (it may have been moved
    /// in the game while Tallgrass was closed). Slot -1 = gone.</summary>
    private static (int Box, int Slot) Find(SaveFile sav, PokewalkerStrollRecord r)
    {
        bool Same(PKM? pk) => pk is not null && pk.Species == r.Species && pk.PID == r.Pid && pk.TID16 == r.Tid && pk.SID16 == r.Sid;
        if (Same(Pokemon(sav, r.Box, r.Slot)))
        {
            return (r.Box, r.Slot);
        }

        for (var i = 0; i < sav.PartyCount; i++)
        {
            if (Same(sav.GetPartySlotAtIndex(i)))
            {
                return (VaultService.Party, i);
            }
        }

        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                if (Same(Pokemon(sav, b, s)))
                {
                    return (b, s);
                }
            }
        }

        return (0, -1);
    }

    private static (int Box, int Slot)? FirstFreeBoxSlot(SaveFile sav)
    {
        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                if (sav.GetBoxSlotAtIndex(b, s).Species == 0 && !sav.IsBoxSlotOverwriteProtected(b, s))
                {
                    return (b, s);
                }
            }
        }

        return null;
    }

    /// <summary>A Pokemon the way the real walker hands one over: trainer details from the save, Pokewalker met location, a PID that
    /// follows the walker's own generator, random IVs.</summary>
    internal static PK4? NewWalkerPokemon(SAV4HGSS sav, WalkerPokemon member, Random rng)
    {
        var info = PersonalTable.HGSS.GetFormEntry((ushort)member.Dex, 0);
        var nature = (Nature)rng.Next(25);
        var gender = info.Genderless ? (byte)2 : info.OnlyMale ? (byte)0 : info.OnlyFemale ? (byte)1 : (byte)(rng.Next(256) < info.Gender ? 1 : 0);
        var pk = new PK4
        {
            Species = (ushort)member.Dex,
            Form = 0,
            Language = sav.Language,
            Version = sav.Version,
            OriginalTrainerName = sav.OT,
            OriginalTrainerGender = sav.Gender,
            TID16 = sav.TID16,
            SID16 = sav.SID16,
            Nature = nature,
            Gender = gender,
            Ball = 4,
            MetLocation = PokewalkerMetLocation,
            MetLevel = (byte)member.Level,
            MetDate = DateOnly.FromDateTime(DateTime.Now),
            CurrentFriendship = 70,
            IsNicknamed = false,
        };
        pk.PID = PokewalkerRNG.GetPID(sav.TID16, sav.SID16, (uint)nature, gender, info.Gender);
        pk.Nickname = SpeciesName.GetSpeciesNameGeneration((ushort)member.Dex, sav.Language, 4);
        pk.EXP = Experience.GetEXP((byte)member.Level, info.EXPGrowth);
        pk.CurrentLevel = (byte)member.Level;
        pk.IV_HP = rng.Next(32);
        pk.IV_ATK = rng.Next(32);
        pk.IV_DEF = rng.Next(32);
        pk.IV_SPA = rng.Next(32);
        pk.IV_SPD = rng.Next(32);
        pk.IV_SPE = rng.Next(32);
        pk.Ability = info.GetAbilityAtIndex((int)(pk.PID & 1));
        var moves = new ushort[4];
        LearnSource4HGSS.Instance.GetLearnset((ushort)member.Dex, 0).SetEncounterMoves((byte)member.Level, moves);
        pk.SetMoves(moves);
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        return pk;
    }

    /// <summary>Puts one of the named item into the bag (names like "TM18 - Rain Dance" match the item by their first word's text).</summary>
    internal static bool GiveItem(SAV4HGSS sav, string itemName)
    {
        var names = GameInfo.GetStrings("en").itemlist;
        var wanted = itemName.Split(" - ", 2)[0].Trim();
        var id = -1;
        for (var i = 0; i < names.Length; i++)
        {
            if (string.Equals(names[i], wanted, StringComparison.OrdinalIgnoreCase))
            {
                id = i;
                break;
            }
        }

        if (id <= 0)
        {
            return false;
        }

        var bag = sav.Inventory;
        var pouch = bag.Pouches.FirstOrDefault(p => p.CanContain((ushort)id));
        if (pouch is null || pouch.GiveItem(bag, (ushort)id, 1) < 1)
        {
            return false;
        }

        bag.CopyTo(sav);
        return true;
    }
}
