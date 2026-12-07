using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>What the player asked to change; null keeps the field as it is. <see cref="Nickname"/> "" = the species name.
/// <see cref="Moves"/> holds up to four move ids (0 = empty). <see cref="Ribbons"/> maps a PKHeX ribbon name to 0/1, or to a
/// count for Gen 3 contest ribbons; ribbons not named keep their value.</summary>
public sealed record VaultEditRequest(string? Nickname = null, int? HeldItem = null, IReadOnlyList<int>? Moves = null,
    IReadOnlyDictionary<string, int>? Ribbons = null);

/// <summary>PKHeX LegalityAnalysis in full: every problem line of its report, not only the first.</summary>
public sealed record LegalityReport(bool Legal, IReadOnlyList<string> Problems)
{
    /// <summary>"Legal" or the first problem, for the Vault entry's one-line note.</summary>
    public string Note => Legal ? "legal" : Problems.Count > 0 ? Problems[0] : "not legal";

    public static LegalityReport For(PKM pk)
    {
        try
        {
            var la = new LegalityAnalysis(pk);
            if (la.Valid)
            {
                return new LegalityReport(true, []);
            }

            var lines = la.Report(false).Split('\n').Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith("Legal", StringComparison.OrdinalIgnoreCase)).ToList();
            return new LegalityReport(false, lines.Count > 0 ? lines : ["not legal"]);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            return new LegalityReport(false, ["legality could not be checked: " + ex.Message]);
        }
    }
}

public sealed record VaultEditChoice(int Id, string Name);

/// <summary>One ribbon the editor offers: <see cref="Max"/> is 1 for a plain ribbon, 4 for a Gen 3 contest rank.</summary>
public sealed record VaultRibbonChoice(string Name, string Label, int Max, int Value);

/// <summary>What the editor panel shows for one Vault Pokemon: its current values and the choices for each field.</summary>
public sealed record VaultEditForm(VaultEntry Entry, string SpeciesName, string Nickname, int NicknameMax, bool CanHoldItem, int HeldItem,
    IReadOnlyList<VaultEditChoice> Items, IReadOnlyList<int> Moves, IReadOnlyList<VaultEditChoice> MoveChoices,
    IReadOnlyList<VaultRibbonChoice> Ribbons, LegalityReport Legality);

public sealed record VaultEditOpen(bool Ok, string Message, VaultEditForm? Form = null);

/// <summary>An applied edit: the changed copy and its legality, or a refusal with the reason (then <see cref="Edited"/> is null).</summary>
public sealed record VaultEditResult(bool Ok, string Message, PKM? Edited = null, LegalityReport? Legality = null);

/// <summary>Task V121-6: edits nickname, held item, moves and ribbons of a Vault Pokemon on a COPY. The original Vault file is
/// only read; saving writes a new Vault entry beside it (<see cref="VaultEntry.CopiedFrom"/>). The copy keeps the original's file
/// format and generation: the editor never converts, so nothing here leads toward Home. A copy PKHeX flags is still saved,
/// with the flag on the entry (the Vault's "flagged but kept" rule).</summary>
public static class VaultEditor
{
    /// <summary>Reads Vault Pokemon <paramref name="entryId"/> and returns the editor's form; nothing is written.</summary>
    public static VaultEditOpen Open(string libraryRoot, string entryId, Action<string>? log = null)
    {
        var read = Read(libraryRoot, entryId, log, repair: false);
        if (read is not { Pk: { } pk, Entry: { } entry })
        {
            return new VaultEditOpen(false, read.Message);
        }

        if (pk.IsEgg)
        {
            return new VaultEditOpen(false, EggMessage);
        }

        var moves = pk.Moves.ToArray();
        var form = new VaultEditForm(entry, SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English), pk.IsNicknamed ? pk.Nickname : "",
            pk.MaxStringLengthNickname, CanHoldItem(pk), pk.HeldItem, ItemChoices(pk), [.. moves.Select(m => (int)m)], MoveChoices(pk, moves),
            RibbonChoices(pk), LegalityReport.For(pk));
        return new VaultEditOpen(true, "", form);
    }

    /// <summary>The edit applied to a copy, with its legality; nothing is written (the panel's live legality).</summary>
    public static VaultEditResult Preview(string libraryRoot, string entryId, VaultEditRequest request, Action<string>? log = null)
    {
        var read = Read(libraryRoot, entryId, log, repair: false);
        return read.Pk is null ? new VaultEditResult(false, read.Message) : Apply(read.Pk, request);
    }

    /// <summary>Applies the edit to a copy and stores it as a new Vault entry. The original entry's file and index line stay
    /// exactly as they were.</summary>
    public static VaultMoveResult SaveCopy(string libraryRoot, string entryId, VaultEditRequest request, DateTimeOffset now, Action<string>? log = null)
    {
        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return VaultService.Fail(LibraryGuard.BusyMessage);
        }

        var read = Read(libraryRoot, entryId, log, repair: true); // the gate is held
        if (read is not { Pk: { } pk, Entry: { } original })
        {
            return VaultService.Fail(read.Message);
        }

        var edit = Apply(pk, request);
        if (edit is not { Ok: true, Edited: { } copy })
        {
            return VaultService.Fail(edit.Message);
        }

        var store = new VaultStore(libraryRoot);
        var index = store.ReadIndex(m => log?.Invoke($"vault: {m}"));
        var entry = VaultService.Describe(copy, "", now);
        entry.Id = VaultService.NewId(index);
        entry.FileName = $"{entry.Id}.{entry.Format}";
        entry.FromGame = original.FromGame;
        entry.CopiedFrom = original.Id;
        entry.Journey = original.Journey is { Count: > 0 } ? [.. original.Journey] : null;
        var file = store.PathFor(entry);
        try
        {
            var bytes = new byte[copy.SIZE_PARTY];
            copy.WriteDecryptedDataParty(bytes);
            AtomicFile.WriteAllBytes(file, bytes);
            index.Entries.Add(entry);
            store.SaveIndex(index);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            VaultService.TryDelete(file);
            return VaultService.Fail($"The Vault could not be written ({ex.Message}); nothing was changed.");
        }

        log?.Invoke($"vault: saved an edited copy of {original.Id} as {entry.Id} ({(entry.Legal ? "legal" : "flag: " + entry.LegalityNote)})");
        return new VaultMoveResult(true, $"{entry.SpeciesName} Lv{entry.Level} is in the Vault as a new copy ({entry.Id}); the original stays as it is.", entry);
    }

    internal const string EggMessage = "An egg cannot be edited. Hatch it first.";

    /// <summary>The edit on a clone of <paramref name="original"/> (never changed), or the first field the game cannot hold.</summary>
    public static VaultEditResult Apply(PKM original, VaultEditRequest request)
    {
        if (original.IsEgg)
        {
            return new VaultEditResult(false, EggMessage);
        }

        var pk = original.Clone();
        var refusal = (request.Nickname is { } nick ? SetNickname(pk, nick) : null)
            ?? (request.HeldItem is { } item ? SetHeldItem(pk, item) : null)
            ?? (request.Moves is { } moves ? SetMoves(pk, moves) : null)
            ?? (request.Ribbons is { } ribbons ? SetRibbons(pk, ribbons) : null);
        if (refusal is not null)
        {
            return new VaultEditResult(false, refusal);
        }

        if (!pk.PartyStatsPresent)
        {
            pk.ResetPartyStats();
        }

        var legality = LegalityReport.For(pk);
        return new VaultEditResult(true, legality.Legal ? "Legal." : $"Flagged by PKHeX ({legality.Problems.Count}).", pk, legality);
    }

    private static string? SetNickname(PKM pk, string requested)
    {
        var nick = requested.Trim();
        var species = SpeciesName.GetSpeciesNameGeneration(pk.Species, pk.Language, pk.Format);
        if (nick.Length == 0 || string.Equals(nick, species, StringComparison.Ordinal))
        {
            pk.ClearNickname();
            return null;
        }

        if (nick.Length > pk.MaxStringLengthNickname)
        {
            return $"A nickname in this game has at most {pk.MaxStringLengthNickname} letters.";
        }

        // PKHeX cuts a long name short (Gen 3-5), drops letters the game has no tile for, or throws (Gen 1-2): read it back.
        try
        {
            pk.SetNickname(nick);
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException)
        {
            return CannotWrite(nick);
        }

        return pk.Nickname == nick ? null : CannotWrite(nick);
    }

    private static string CannotWrite(string nick) => $"This game cannot write the nickname \"{nick}\". Use plain letters and numbers.";

    private static bool CanHoldItem(PKM pk) => pk.Format > 1;

    private static string? SetHeldItem(PKM pk, int item)
    {
        if (item == pk.HeldItem)
        {
            return null;
        }

        if (item != 0 && !CanHoldItem(pk))
        {
            return "A Gen 1 Pokémon cannot hold an item.";
        }

        if (item < 0 || item > pk.MaxItemID || (item != 0 && !ItemRestrictions.IsHeldItemAllowed(item, pk.Context)))
        {
            return "That item cannot be held in this game.";
        }

        pk.HeldItem = item;
        return pk.HeldItem == item ? null : "That item cannot be held in this game.";
    }

    private static string? SetMoves(PKM pk, IReadOnlyList<int> requested)
    {
        var chosen = requested.Where(m => m != 0).ToList();
        if (chosen.Count == 0)
        {
            return "A Pokémon needs at least one move.";
        }

        if (chosen.Count > 4)
        {
            return "A Pokémon has at most four moves.";
        }

        if (chosen.Any(m => m < 0 || m > pk.MaxMoveID))
        {
            return "One of those moves does not exist in this game.";
        }

        if (chosen.Distinct().Count() != chosen.Count)
        {
            return "The same move is chosen twice.";
        }

        var before = pk.Moves.ToArray();
        var ppBefore = new[] { pk.Move1_PP, pk.Move2_PP, pk.Move3_PP, pk.Move4_PP };
        var after = new ushort[4];
        for (var i = 0; i < chosen.Count; i++)
        {
            after[i] = (ushort)chosen[i];
        }

        pk.SetMoves(after);

        // A slot's PP Ups belong to the move that was there: a new move starts without them, at full PP. A kept move keeps its current PP.
        for (var i = 0; i < 4; i++)
        {
            if (i >= before.Length || before[i] != after[i])
            {
                ClearPPUps(pk, i);
                SetPP(pk, i, after[i] == 0 ? 0 : pk.GetMovePP(after[i], 0));
            }
            else
            {
                SetPP(pk, i, ppBefore[i]);
            }
        }
        return null;
    }

    private static void SetPP(PKM pk, int slot, int pp)
    {
        switch (slot)
        {
            case 0: pk.Move1_PP = pp; break;
            case 1: pk.Move2_PP = pp; break;
            case 2: pk.Move3_PP = pp; break;
            default: pk.Move4_PP = pp; break;
        }
    }

    private static void ClearPPUps(PKM pk, int slot)
    {
        switch (slot)
        {
            case 0: pk.Move1_PPUps = 0; break;
            case 1: pk.Move2_PPUps = 0; break;
            case 2: pk.Move3_PPUps = 0; break;
            default: pk.Move4_PPUps = 0; break;
        }
    }

    private static string? SetRibbons(PKM pk, IReadOnlyDictionary<string, int> requested)
    {
        var known = RibbonInfo.GetRibbonInfo(pk).ToDictionary(r => r.Name, StringComparer.Ordinal);
        foreach (var (name, value) in requested)
        {
            if (!known.TryGetValue(name, out var info) || pk.GetType().GetProperty(name) is not { CanWrite: true } property)
            {
                return $"This game has no ribbon \"{name}\".";
            }

            var max = MaxOf(info);
            if (value < 0 || value > max)
            {
                return $"{RibbonLabel(name)} goes from 0 to {max}.";
            }

            property.SetValue(pk, info.Type == RibbonValueType.Byte ? (byte)value : (object)(value == 1));
        }

        return null;
    }

    private static int MaxOf(RibbonInfo info) => info.Type == RibbonValueType.Byte ? info.MaxCount : 1;

    private static int ValueOf(RibbonInfo info) => info.Type == RibbonValueType.Byte ? info.RibbonCount : info.HasRibbon ? 1 : 0;

    private static string RibbonLabel(string name) =>
        GameInfo.Strings.Ribbons.GetNameSafe(name, out var label) && label.Length > 0 ? label : name.Replace("Ribbon", "", StringComparison.Ordinal);

    /// <summary>"None" plus every item this generation lets a Pokemon hold, named in the generation's own item list (each
    /// generation numbers its items differently).</summary>
    private static List<VaultEditChoice> ItemChoices(PKM pk)
    {
        if (!CanHoldItem(pk))
        {
            return [];
        }

        var names = GameInfo.Strings.GetItemStrings(pk.Context, GameVersion.Any);
        var choices = new List<VaultEditChoice> { new(0, "None") };
        for (var i = 1; i <= pk.MaxItemID && i < names.Length; i++)
        {
            if (names[i].Length > 0 && !names[i].StartsWith('?') && ItemRestrictions.IsHeldItemAllowed(i, pk.Context))
            {
                choices.Add(new VaultEditChoice(i, names[i]));
            }
        }

        if (pk.HeldItem != 0 && choices.All(c => c.Id != pk.HeldItem))
        {
            choices.Add(new VaultEditChoice(pk.HeldItem, pk.HeldItem < names.Length ? names[pk.HeldItem] : $"Item {pk.HeldItem}"));
        }

        return choices;
    }

    /// <summary>The moves PKHeX says this Pokemon can learn from any source, plus the moves it has now, by name.</summary>
    private static List<VaultEditChoice> MoveChoices(PKM pk, ushort[] current)
    {
        var ids = new SortedSet<int>(current.Where(m => m != 0).Select(m => (int)m));
        try
        {
            var la = new LegalityAnalysis(pk);
            var learn = LearnPossible.Get(pk, la.EncounterMatch, la.Info.EvoChainsAllGens, MoveSourceType.All);
            for (var i = 1; i < learn.Length && i <= pk.MaxMoveID; i++)
            {
                if (learn[i])
                {
                    ids.Add(i);
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            // The current moves are still offered.
        }

        var names = GameInfo.Strings.Move;
        return [.. ids.Select(i => new VaultEditChoice(i, i < names.Count ? names[i] : $"Move {i}")).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The ribbons PKHeX can give this Pokemon in its games, plus any it already has.</summary>
    private static List<VaultRibbonChoice> RibbonChoices(PKM pk)
    {
        var giveable = pk.Clone();
        try
        {
            RibbonApplicator.SetAllValidRibbons(giveable);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            giveable = pk;
        }

        var can = RibbonInfo.GetRibbonInfo(giveable).Where(r => ValueOf(r) > 0).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        return [.. RibbonInfo.GetRibbonInfo(pk).Where(r => can.Contains(r.Name) || ValueOf(r) > 0)
            .Select(r => new VaultRibbonChoice(r.Name, RibbonLabel(r.Name), MaxOf(r), ValueOf(r)))];
    }

    private static (PKM? Pk, VaultEntry? Entry, string Message) Read(string libraryRoot, string entryId, Action<string>? log, bool repair)
    {
        var entry = VaultService.List(libraryRoot, log, repair).FirstOrDefault(e => string.Equals(e.Id, entryId, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return (null, null, $"The Vault holds no Pokémon with id {entryId}.");
        }

        try
        {
            var data = File.ReadAllBytes(new VaultStore(libraryRoot).PathFor(entry));
            var pk = EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None));
            return pk is { Species: > 0 } ? (pk, entry, "") : (null, entry, $"The Vault file for {entry.Id} is not a Pokémon PKHeX can read.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, entry, $"The Vault file for {entry.Id} could not be read ({ex.Message}).");
        }
    }
}
