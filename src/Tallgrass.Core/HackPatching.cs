namespace Tallgrass.Core;

public enum HackPatchStatus
{
    /// <summary>Patched and added to the library as a hack linked to its base game.</summary>
    Patched,

    /// <summary>The same patched ROM is already in the library; nothing was added.</summary>
    AlreadyInLibrary,

    /// <summary>The library holds no official game to patch. Add the original game first.</summary>
    NoBaseInLibrary,

    /// <summary>No game in the library is the base this patch was made for (checksum or size mismatch).</summary>
    WrongBase,

    /// <summary>An IPS patch names no base, several games fit, and no choice was made; or a BSP patch's own menu question was
    /// cancelled (task V183-3d).</summary>
    BaseNotChosen,

    /// <summary>Not a valid IPS, UPS or BPS patch, or it failed while being applied.</summary>
    BadPatch,
}

/// <param name="Warning">Set only when the player chose "Apply anyway" on a checksum mismatch (task V183-2).</param>
public sealed record HackPatchResult(HackPatchStatus Status, LibraryEntry? Entry, string Message, string? Warning = null);

/// <summary>Task V183-2: a patch whose base checksum matches no library game, offered on <paramref name="Base"/> (same size for
/// UPS/BPS, same game family for a catalogued IPS). <paramref name="Need"/> says what the patch was made for.</summary>
public sealed record PatchMismatch(string PatchName, string Need, LibraryEntry Base);

/// <summary>Task V12-1: applies an IPS/UPS/BPS patch to a base game from the library and shelves the result as a hack linked
/// to that base (<see cref="LibraryEntry.BaseSha256"/>). Runs offline on the user's own dumps; the patched ROM is built in a
/// scratch folder, imported through <see cref="LibraryImporter"/> (so the copy is hash-verified like any import) and the
/// scratch copy is removed. BPS and UPS carry the base's CRC32, so the base is found automatically; IPS carries nothing, so
/// when more than one game could fit the caller's <c>chooseBase</c> decides.</summary>
public static class HackPatching
{
    public static readonly string[] PatchExtensions = [".ips", ".ups", ".bps", ".bsp", ".xdelta", ".xdelta3", ".vcdiff"];

    private static readonly GameSystem[] Patchable =
        [GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance, GameSystem.NintendoDS];

    /// <summary>True for a file whose extension and first bytes say IPS, UPS, BPS or xdelta, or a non-empty .bsp (it has no magic bytes).</summary>
    public static bool IsPatchFile(string path)
    {
        if (!PatchExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            var head = new byte[5];
            using var f = File.OpenRead(path);
            var n = f.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            if (IsBsp(path))
            {
                return n > 0;
            }

            return RomPatcher.Detect(head.AsSpan(0, n)) is not null;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static bool IsBsp(string path) => string.Equals(Path.GetExtension(path), ".bsp", StringComparison.OrdinalIgnoreCase);

    public static HackPatchResult Apply(
        string libraryRoot,
        string patchPath,
        Func<string, IReadOnlyList<LibraryEntry>, LibraryEntry?>? chooseBase = null,
        HackCatalogue? catalogue = null,
        string? expectedResultSha1 = null,
        Func<PatchMismatch, bool>? applyAnyway = null,
        Func<string, IReadOnlyList<string>, int?>? bspMenu = null)
    {
        ArgumentNullException.ThrowIfNull(libraryRoot);
        ArgumentNullException.ThrowIfNull(patchPath);
        catalogue ??= HackCatalogue.ForLibrary(libraryRoot);

        var patchName = Path.GetFileName(patchPath);
        byte[] patch;
        PatchInfo info;
        try
        {
            patch = RomPatcher.ReadPatchFile(patchPath);
            info = IsBsp(patchPath) ? new PatchInfo(PatchFormat.Bsp, null, null, null, null) : RomPatcher.Inspect(patch);
        }
        catch (PatchException ex)
        {
            return new HackPatchResult(HackPatchStatus.BadPatch, null, $"{patchName}: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new HackPatchResult(HackPatchStatus.BadPatch, null, $"{patchName} could not be read ({ex.Message}). Nothing was added.");
        }

        var importer = new LibraryImporter(libraryRoot);
        var official = importer.ReadManifest().Where(e => !e.IsHack && Patchable.Contains(e.System)).ToList();
        if (official.Count == 0)
        {
            return new HackPatchResult(HackPatchStatus.NoBaseInLibrary, null,
                $"{patchName}: add the original game to your library first, then add the patch.");
        }

        var record = catalogue.FindByPatch(patch);
        // A Hack Studio patch must build exactly the finished ROM, so it is never applied anyway.
        var anyway = expectedResultSha1 is null ? applyAnyway : null;
        var chosen = PickBase(libraryRoot, patch, info, official, chooseBase, catalogue, record, patchName, anyway, out var failure, out var forced);
        if (chosen is null)
        {
            return failure!;
        }

        var baseRom = RomInfo.ReadRom(Path.Combine(libraryRoot, chosen.LibraryFileName));
        if (baseRom is null)
        {
            return new HackPatchResult(HackPatchStatus.BadPatch, null, $"{patchName}: the base game file for {chosen.Title} could not be read.");
        }

        byte[] patched;
        var scriptText = string.Empty;
        var menuCancelled = false;
        try
        {
            if (info.Format == PatchFormat.Bsp)
            {
                // V183-3d: a null answer from a chooser is Cancel, which adds nothing; with no chooser the patch is refused.
                Func<string, IReadOnlyList<string>, int?>? menu = bspMenu is null ? null : (text, options) =>
                {
                    var answer = bspMenu(text, options);
                    menuCancelled = answer is null;
                    return answer;
                };
                var bsp = BspPatcher.Apply(patch, baseRom.Value.Bytes, menu);
                patched = bsp.Output;
                scriptText = bsp.Message;
            }
            else
            {
                patched = RomPatcher.Apply(patch, baseRom.Value.Bytes, skipBaseChecks: forced);
            }
        }
        catch (VcdiffChecksumException ex) when (!forced)
        {
            // Task V183-4: an xdelta names no base, so a wrong game shows only as a failed Adler-32 after decoding. The patch
            // is refused as a wrong base, or (Comfort, never a Studio patch) offered once more with its checks skipped.
            var refused = new HackPatchResult(HackPatchStatus.WrongBase, null,
                $"{patchName}: this patch does not fit {chosen.Title}. {ex.Message} Add the exact game it was made for, then try again.");
            if (anyway is null || !anyway(new PatchMismatch(patchName, "This patch was made for a different game or version.", chosen)))
            {
                return refused;
            }

            try
            {
                patched = RomPatcher.Apply(patch, baseRom.Value.Bytes, skipBaseChecks: true);
            }
            catch (PatchException ex2)
            {
                return new HackPatchResult(HackPatchStatus.BadPatch, null, $"{patchName}: {ex2.Message}");
            }

            forced = true;
        }
        catch (PatchException) when (menuCancelled)
        {
            return new HackPatchResult(HackPatchStatus.BaseNotChosen, null, $"{patchName}: no choice was made, so nothing was added.");
        }
        catch (PatchException ex)
        {
            return new HackPatchResult(HackPatchStatus.BadPatch, null, $"{patchName}: {ex.Message}");
        }

        // Task V114-8: a Hack Studio patch names the SHA-1 of the finished ROM; anything else is refused before it is shelved.
        if (expectedResultSha1 is not null
            && !string.Equals(RomHashes.Sha1Hex(patched), expectedResultSha1, StringComparison.OrdinalIgnoreCase))
        {
            return new HackPatchResult(HackPatchStatus.BadPatch, null,
                $"{patchName}: the patched game is not the one the Hack Studio finished (checksum differs), so nothing was added.");
        }

        var stem = Path.GetFileNameWithoutExtension(patchName);
        var scratch = Directory.CreateTempSubdirectory("tallgrass-hack-").FullName;
        try
        {
            var romPath = Path.Combine(scratch, stem + Path.GetExtension(baseRom.Value.Name));
            AtomicFile.WriteAllBytes(romPath, patched);
            var result = importer.Import(romPath, _ => false, skipIfAlreadyImported: true,
                hack: new HackContext(record?.DisplayTitle ?? LibraryTitles.ForPatch(stem), chosen, record?.Id));
            var warning = forced && result.Entry is not null
                ? $"{result.Entry.Title} was built on {chosen.Title}, but the patch was made for a different version, so it may not run right."
                : null;
            return result.Status switch
            {
                ImportStatus.Imported => new HackPatchResult(HackPatchStatus.Patched, result.Entry,
                    $"Added {result.Entry!.Title}, built on {chosen.Title}."
                    + (warning is null ? "" : " The patch was made for a different version, so it may not run right.")
                    + (scriptText.Length == 0 ? "" : " The patch says: " + scriptText), warning),
                ImportStatus.AlreadyInLibrary => new HackPatchResult(HackPatchStatus.AlreadyInLibrary, result.Entry,
                    $"{result.Entry!.Title} is already in your library."),
                _ => new HackPatchResult(HackPatchStatus.BadPatch, null, $"{patchName}: the patched game could not be added."),
            };
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    private static LibraryEntry? PickBase(
        string libraryRoot,
        byte[] patch,
        PatchInfo info,
        List<LibraryEntry> official,
        Func<string, IReadOnlyList<LibraryEntry>, LibraryEntry?>? chooseBase,
        HackCatalogue catalogue,
        HackRecord? record,
        string patchName,
        Func<PatchMismatch, bool>? applyAnyway,
        out HackPatchResult? failure,
        out bool forced)
    {
        failure = null;
        forced = false;
        // An IPS or an xdelta (VCDIFF) names no base checksum; the catalogue may. isIps below means "no checksum in the patch".
        var isIps = info.Format is PatchFormat.Ips or PatchFormat.Vcdiff;
        var isBsp = info.Format == PatchFormat.Bsp;
        var need = info.Format == PatchFormat.Ips ? IpsEnd(patch) : info.Format == PatchFormat.Vcdiff ? info.SourceSize ?? 0 : 0;

        // UPS/BPS name their base by size and CRC32. An IPS carries nothing, but a patch the catalogue knows names its base
        // there. Either way the base is the library game that is exactly it, checked by checksum, never by title.
        if (!isBsp && (!isIps || record is not null))
        {
            var wantCrc = isIps ? record!.BaseGame.Crc : info.SourceCrc32 ?? 0;
            foreach (var entry in official)
            {
                var path = Path.Combine(libraryRoot, entry.LibraryFileName);
                if (!File.Exists(path))
                {
                    continue;
                }

                var length = RomInfo.RomLength(path);
                if (!isIps && length != info.SourceSize)
                {
                    continue;
                }

                if (RomInfo.ReadRom(path) is { } rom && RomHashes.Crc32(rom.Bytes) == wantCrc
                    && (!isIps || record!.BaseGame.Sha1.Length == 0
                        || string.Equals(RomHashes.Sha1Hex(rom.Bytes), record.BaseGame.Sha1, StringComparison.OrdinalIgnoreCase)))
                {
                    return entry;
                }
            }

            var needName = record?.BaseGame.FriendlyName ?? catalogue.NameForBaseCrc(wantCrc);
            failure = new HackPatchResult(HackPatchStatus.WrongBase, null,
                WrongBaseMessage(patchName, wantCrc, isIps ? null : info.SourceSize, needName, official));
            if (applyAnyway is null)
            {
                return null;
            }

            // Task V183-2: offer the nearest game the patch could still go on: the same size for UPS/BPS (their bounds need it),
            // the same game family for a catalogued IPS. Nothing near enough keeps the plain refusal.
            var candidates = official
                .Where(e => File.Exists(Path.Combine(libraryRoot, e.LibraryFileName)))
                .Where(e => isIps
                    ? HackCatalogue.GameFamily(e.Title) == HackCatalogue.GameFamily(record!.BaseGame.FriendlyName)
                        && RomInfo.RomLength(Path.Combine(libraryRoot, e.LibraryFileName)) >= need
                    : RomInfo.RomLength(Path.Combine(libraryRoot, e.LibraryFileName)) == info.SourceSize)
                .ToList();
            var candidate = candidates.Count switch
            {
                0 => null,
                1 => candidates[0],
                _ => chooseBase?.Invoke(patchName, candidates),
            };
            if (candidate is null
                || !applyAnyway(new PatchMismatch(patchName, NeedText(wantCrc, isIps ? null : info.SourceSize, needName), candidate)))
            {
                return null;
            }

            failure = null;
            forced = true;
            return candidate;
        }

        // A BSP checks its own base (its script refuses a wrong game), so like an unknown IPS every game is a candidate.
        // Unknown IPS: no checksum. Games too small to hold the patch's last change are unlikely bases; but an IPS may also
        // grow the ROM (expanded GBA hacks), so when nothing is big enough every game is offered instead of refusing.
        var present = official.Where(e => File.Exists(Path.Combine(libraryRoot, e.LibraryFileName))).ToList();
        if (isBsp && present.Count > 0)
        {
            // Task V183-3e: dry-run the script on each game (a menu is answered with its first option) and offer only the games it
            // does not refuse, so the base picker never lists a game the patch would turn away.
            var broken = default(string);
            var accepted = present.Where(e => BspAccepts(patch, Path.Combine(libraryRoot, e.LibraryFileName), ref broken)).ToList();
            if (accepted.Count == 0)
            {
                // A script that cannot run at all (malformed) is a bad patch, not a wrong game.
                failure = broken is not null
                    ? new HackPatchResult(HackPatchStatus.BadPatch, null, $"{patchName}: {broken}")
                    : new HackPatchResult(HackPatchStatus.WrongBase, null,
                        $"{patchName}: none of the games in your library is accepted by this patch. Add the game it was made for, then try again.");
                return null;
            }

            present = accepted;
        }

        var fits = present.Where(e => RomInfo.RomLength(Path.Combine(libraryRoot, e.LibraryFileName)) >= need).ToList();
        if (fits.Count == 0 && info.Format == PatchFormat.Ips)
        {
            fits = present;
        }

        if (fits.Count == 0)
        {
            failure = new HackPatchResult(HackPatchStatus.WrongBase, null, present.Count > 0
                ? $"{patchName}: none of the games in your library is big enough to be the base of this patch (it reads {need} bytes of its game)."
                : $"{patchName}: there is no game in your library to use as the base of this patch.");
            return null;
        }

        if (fits.Count == 1)
        {
            return fits[0];
        }

        var picked = chooseBase?.Invoke(patchName, fits);
        if (picked is null)
        {
            failure = new HackPatchResult(HackPatchStatus.BaseNotChosen, null,
                $"{patchName}: pick the game this patch is for, then add it again.");
        }

        return picked;
    }

    /// <summary>Task V183-3e: true when the BSP script runs to a clean exit on the game; <paramref name="broken"/> keeps the
    /// message of a script that could not run at all (its own refusal of a game does not count).</summary>
    private static bool BspAccepts(byte[] patch, string gamePath, ref string? broken)
    {
        try
        {
            // A game too big for a BSP is refused by size alone, without reading it (a DS dump is up to 512 MB).
            if (RomInfo.RomLength(gamePath) is not { } length || length > BspPatcher.MaxBuffer
                || RomInfo.ReadRom(gamePath) is not { } rom)
            {
                return false;
            }

            BspPatcher.Apply(patch, rom.Bytes, (_, _) => 0);
            return true;
        }
        catch (BspReadPastGameException)
        {
            // Running off the end of a game that is not the patch's own is that game's refusal, not a broken script.
            return false;
        }
        catch (PatchException ex)
        {
            if (ex.Message.StartsWith("The BSP patch cannot run", StringComparison.Ordinal))
            {
                broken ??= ex.Message;
            }

            return false;
        }
    }

    /// <summary>Task V12-2: the plain line for "this patch is not for any game you have". With the base's name known it says what
    /// the patch needs and what the library holds of that game ("needs Pokémon Crystal (Rev 1); you have Pokémon Crystal
    /// (original release)"); without it, the size and checksum.</summary>
    private static string WrongBaseMessage(string patchName, uint wantCrc, long? wantSize, string? needName, List<LibraryEntry> official)
    {
        if (needName is null)
        {
            return $"{patchName}: none of the games in your library is the base this patch was made for "
                + $"(it needs a {wantSize}-byte game with CRC32 {wantCrc:X8}). Add that exact game, then try again.";
        }

        var family = HackCatalogue.GameFamily(needName);
        var needsRev = HackCatalogue.HasRevision(needName);
        var have = official
            .Where(e => HackCatalogue.GameFamily(e.Title) == family)
            .Select(e => HackCatalogue.FriendlyGameName(e.Title) + (needsRev && !HackCatalogue.HasRevision(e.Title) ? " (original release)" : ""))
            .Distinct()
            .ToList();

        return have.Count == 0
            ? $"{patchName}: this patch needs {needName} (CRC32 {wantCrc:X8}), which is not in your library. Add that exact game, then try again."
            : $"{patchName}: this patch needs {needName} (CRC32 {wantCrc:X8}); you have {string.Join(" and ", have)}, which is not the same version. "
              + "Add the exact game it needs, then try again.";
    }

    /// <summary>Task V183-2: what the patch was made for, for the "Apply anyway" dialog.</summary>
    private static string NeedText(uint wantCrc, long? wantSize, string? needName) => needName is null
        ? $"This patch was made for a {wantSize}-byte game with CRC32 {wantCrc:X8}."
        : $"This patch was made for {needName} (CRC32 {wantCrc:X8}).";

    /// <summary>Highest byte an IPS patch writes, plus one (0 if the patch cannot be walked).</summary>
    internal static long IpsEnd(ReadOnlySpan<byte> patch)
    {
        long end = 0;
        var pos = 5;
        while (pos + 3 <= patch.Length && !patch.Slice(pos, 3).SequenceEqual("EOF"u8))
        {
            long offset = (patch[pos] << 16) | (patch[pos + 1] << 8) | patch[pos + 2];
            if (pos + 5 > patch.Length)
            {
                return end;
            }

            long size = (patch[pos + 3] << 8) | patch[pos + 4];
            pos += 5;
            if (size == 0)
            {
                if (pos + 3 > patch.Length)
                {
                    return end;
                }

                size = (patch[pos] << 8) | patch[pos + 1];
                pos += 3;
            }
            else
            {
                pos += (int)size;
            }

            end = Math.Max(end, offset + size);
        }

        return end;
    }
}
