namespace Tallgrass.Core;

/// <summary>Tells a real battery save from the blank one the player writes after a few seconds of play (task V1-10,
/// review S3): a cartridge's fresh save RAM is all 0xFF (or all 0x00), and that must not show CONTINUE.</summary>
public static class SaveFileState
{
    /// <summary>Task V13-5b: whether a library game has a save worth continuing, for its own system. A 3DS game's save is a
    /// .3dsave pack: it counts when the pack holds a main save file that is not blank.</summary>
    public static bool HasProgress(GameSystem system, string romPath)
    {
        if (system != GameSystem.Nintendo3DS)
        {
            return HasProgress(LibrarySavePaths.BatterySavePath(romPath));
        }

        try
        {
            var main = ThreeDsSaveSync.ReadMainSave(ThreeDsSaveSync.PackPath(romPath));
            return main is not null && HasProgress(main);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    public static bool HasProgress(string savPath)
    {
        try
        {
            var info = new FileInfo(savPath);
            if (!info.Exists || info.Length == 0)
            {
                return false;
            }

            var bytes = File.ReadAllBytes(savPath);
            return HasProgress(bytes);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static bool HasProgress(ReadOnlySpan<byte> save)
    {
        if (save.IsEmpty)
        {
            return false;
        }

        var first = save[0];
        if (first is not (0x00 or 0xFF))
        {
            return true;
        }

        foreach (var b in save)
        {
            if (b != first)
            {
                return true;
            }
        }

        return false;
    }
}
