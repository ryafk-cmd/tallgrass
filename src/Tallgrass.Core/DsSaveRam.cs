namespace Tallgrass.Core;

/// <summary>V200-27 step 8 (plans/V200-27.md section 5): the result of putting a DS game's library save into melonDS DS's
/// SAVE_RAM. <see cref="Baseline"/> is what the battery manager starts from; null means write nothing this session.</summary>
public sealed record DsSaveRamResult(bool MayStart, byte[]? Baseline, string Detail);

/// <summary>V200-27: melonDS DS keeps no save file; it exposes the cart's save as RETRO_MEMORY_SAVE_RAM (zeros at first) and
/// installs it into the cart on the first retro_run. Before that run the library .sav goes in like the legacy core read it:
/// min(file, cart) bytes, the rest 0xFF (a blank DS flash), a 0-byte or missing file = all 0xFF.</summary>
public static class DsSaveRam
{
    /// <summary>Step 10: the toast a failed flush shows (at most once per <see cref="RetryToastGap"/>).</summary>
    public const string RetryToast = "Couldn't write the save. Retrying."; // 38-character toast rule (StateWordsTests)

    public static readonly TimeSpan RetryToastGap = TimeSpan.FromSeconds(30);

    /// <summary>The cart buffer for a save file: min bytes copied, the rest 0xFF.</summary>
    public static byte[] Buffer(byte[]? file, int size)
    {
        var buffer = new byte[size];
        Array.Fill(buffer, (byte)0xFF);
        if (file is { Length: > 0 })
        {
            Array.Copy(file, buffer, Math.Min(file.Length, size));
        }

        return buffer;
    }

    /// <summary>Call after the game loads and before its first frame. A library .sav whose length differs from SAVE_RAM is first
    /// copied into pre-melondsds/ (an equal-hash copy is reused); then the buffer goes in and must read back equal (a core that
    /// ignores the write would otherwise flush its own blank buffer over the save).</summary>
    public static DsSaveRamResult Prepare(ISaveRamCore core, string romPath)
    {
        var size = core.GetSaveRam().Length;
        if (size == 0)
        {
            return new(true, null, "no save RAM (core error screen): nothing written");
        }

        byte[]? file;
        try
        {
            var path = LibrarySavePaths.BatterySavePath(romPath);
            file = File.Exists(path) ? File.ReadAllBytes(path) : null;
            if (file is { Length: > 0 } && file.Length != size)
            {
                DsSaveMigration.Backup(DsSaveMigration.BackupFolder(romPath), DsSaveMigration.LibraryBackupName, file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, null, "save copy failed: " + ex.Message);
        }

        var buffer = Buffer(file, size);
        core.SetSaveRam(buffer);
        if (!core.GetSaveRam().AsSpan().SequenceEqual(buffer))
        {
            return new(false, null, "the core did not take the save");
        }

        return new(true, buffer, file is { Length: > 0 }
            ? $"loaded (ds sram, {Math.Min(file.Length, size)} of {file.Length} bytes into {size})"
            : $"none (ds sram, {size} bytes of 0xFF)");
    }
}
