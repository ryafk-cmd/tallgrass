using System.Diagnostics;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>What an Export or Open in PKHeX did: a sentence for the status line, and the file written when it worked.</summary>
public sealed record CollectionActionResult(bool Ok, string Message, string? File = null);

/// <summary>Task V17-4e3: the Collection detail buttons. Export writes the Pokemon as a PKHeX file into <library>\Exports (a copy: the
/// save and the Vault are never changed); Open in PKHeX exports it and starts the PKHeX.exe the person set in Settings.</summary>
public static class CollectionExport
{
    public const string FolderName = "Exports";

    public static string Folder(string libraryRoot) => Path.Combine(libraryRoot, FolderName);

    /// <summary>The Pokemon as the Vault stores it: PKHeX's party form (the box form lacks level and stats in some generations).</summary>
    internal static byte[] PartyBytes(PKM pk)
    {
        var copy = pk.Clone();
        if (!copy.PartyStatsPresent)
        {
            copy.ResetPartyStats();
        }

        var bytes = new byte[copy.SIZE_PARTY];
        copy.WriteDecryptedDataParty(bytes);
        return bytes;
    }

    /// <summary>"Charmander Lv5 POKEMON RED.pk1": letters, digits, space and dash only; <paramref name="taken"/> says whether a name is used.</summary>
    public static string FileName(DexHolding holding, Func<string, bool> taken)
    {
        var species = SpeciesName.GetSpeciesName((ushort)holding.Species, (int)LanguageID.English);
        var raw = holding.Level > 0 ? $"{species} Lv{holding.Level} {holding.Where}" : $"{species} {holding.Where}";
        var clean = new string([.. raw.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-')]).Trim();
        var ext = holding.Extension.Length > 0 ? holding.Extension : "pk";
        var name = $"{clean}.{ext}";
        for (var n = 2; taken(name); n++)
        {
            name = $"{clean} ({n}).{ext}";
        }

        return name;
    }

    /// <summary>Writes a copy of <paramref name="holding"/> to <library>\Exports. Never touches the save or the Vault.</summary>
    public static CollectionActionResult Export(string libraryRoot, DexHolding holding)
    {
        try
        {
            byte[] bytes;
            if (holding.Data is { Length: > 0 } data)
            {
                bytes = data;
            }
            else if (holding.VaultFile is { } vaultFile)
            {
                var source = Path.Combine(new VaultStore(libraryRoot).FolderPath, Path.GetFileName(vaultFile));
                if (!File.Exists(source))
                {
                    return new(false, "That Pokémon's file is missing from the Vault, so there is nothing to export. Open the Vault page to check it.");
                }

                bytes = File.ReadAllBytes(source);
            }
            else
            {
                return new(false, "This Pokémon could not be read from the save, so it cannot be exported. Open the Pokémon page again after closing the game.");
            }

            var folder = Folder(libraryRoot);
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, FileName(holding, n => File.Exists(Path.Combine(folder, n))));
            AtomicFile.WriteAllBytes(file, bytes);
            return new(true, $"Exported to {file}", file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, $"The file could not be written ({ex.Message}). Check that the library folder is not read-only and has free space, then try again.");
        }
    }

    /// <summary>Text for the Open in PKHeX button when no PKHeX.exe path is set (or the file is gone).</summary>
    public const string NeedsPathMessage = "Set the PKHeX.exe path in Settings (Settings, then PKHeX), then come back.";

    /// <summary>True when <paramref name="pkhexPath"/> names a file that exists.</summary>
    public static bool PkhexAvailable(string pkhexPath) => pkhexPath.Length > 0 && File.Exists(pkhexPath);

    /// <summary>Exports the Pokemon, then starts PKHeX with that file. <paramref name="start"/> replaces the process start (tests).</summary>
    public static CollectionActionResult OpenInPkhex(string libraryRoot, DexHolding holding, string pkhexPath, Action<string, string>? start = null)
    {
        if (!PkhexAvailable(pkhexPath))
        {
            return new(false, pkhexPath.Length == 0 ? NeedsPathMessage : $"PKHeX.exe was not found at {pkhexPath}. Set the right path in Settings, then try again.");
        }

        var exported = Export(libraryRoot, holding);
        if (!exported.Ok || exported.File is null)
        {
            return exported;
        }

        try
        {
            if (start is not null)
            {
                start(pkhexPath, exported.File);
            }
            else
            {
                Process.Start(new ProcessStartInfo(pkhexPath) { ArgumentList = { exported.File }, UseShellExecute = false });
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return new(false, $"PKHeX could not be started ({ex.Message}). The file is at {exported.File}; open it from PKHeX yourself.", exported.File);
        }

        return new(true, $"Opened in PKHeX: {exported.File}", exported.File);
    }
}
