
namespace Tallgrass.Core;

/// <summary>
/// Persists per-device, per-system controller mappings (task 1.12) to controllers.json in the library
/// root — same one-JSON-file pattern as LibraryImporter's library.json and SaveHistory's history.json.
/// Keyed by a caller-supplied device key (e.g. an SDL joystick GUID string) and GameSystem, so remapping
/// one system or one physical pad never touches another's saved mapping.
/// </summary>
public sealed class ControllerProfileStore(string libraryRoot)
{
    private const string FileName = "controllers.json";

    public string LibraryRoot { get; } = libraryRoot;

    /// <summary>The saved mapping for this device+system, or DefaultFor(fallbackKind, system) if nothing was ever saved.</summary>
    public ControllerMapping GetMapping(string deviceKey, GameSystem system, GamepadKind fallbackKind)
    {
        var saved = ReadAll();
        if (!saved.TryGetValue(MakeKey(deviceKey, system), out var bindings))
        {
            return ControllerMapping.DefaultFor(fallbackKind, system);
        }

        if (system == GameSystem.GameBoyAdvance)
        {
            // Review D1-8 (M5): the Gen 1-3 setup asks for 8 buttons and saves the same mapping under GBA, which also has
            // L and R. Where the player bound nothing to L/R, keep them on the shoulders instead of leaving them dead.
            var withShoulders = new Dictionary<GamepadButton, JoypadButton>(bindings);
            foreach (var (physical, action) in new[] { (GamepadButton.LeftShoulder, JoypadButton.L), (GamepadButton.RightShoulder, JoypadButton.R) })
            {
                if (!withShoulders.ContainsValue(action) && !withShoulders.ContainsKey(physical))
                {
                    withShoulders[physical] = action;
                }
            }

            return new ControllerMapping(withShoulders);
        }

        return new ControllerMapping(bindings);
    }

    public bool HasSavedMapping(string deviceKey, GameSystem system) => ReadAll().ContainsKey(MakeKey(deviceKey, system));

    public void SaveMapping(string deviceKey, GameSystem system, ControllerMapping mapping)
    {
        var saved = ReadAll();
        saved[MakeKey(deviceKey, system)] = new Dictionary<GamepadButton, JoypadButton>(mapping.Bindings);
        WriteAll(saved);
    }

    private static string MakeKey(string deviceKey, GameSystem system) => $"{deviceKey}::{system}";

    private Dictionary<string, Dictionary<GamepadButton, JoypadButton>> ReadAll()
    {
        var path = Path.Combine(LibraryRoot, FileName);
        if (!File.Exists(path))
        {
            return [];
        }

        return ManifestRecovery.ReadOrQuarantine<Dictionary<string, Dictionary<GamepadButton, JoypadButton>>>(path, []);
    }

    private void WriteAll(Dictionary<string, Dictionary<GamepadButton, JoypadButton>> saved)
    {
        Directory.CreateDirectory(LibraryRoot);
        VersionedJson.Write(Path.Combine(LibraryRoot, FileName), saved);
    }
}
