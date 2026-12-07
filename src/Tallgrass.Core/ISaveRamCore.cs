namespace Tallgrass.Core;

/// <summary>
/// What BatterySaveManager needs from a running emulator core: read and write its battery-backed save RAM
/// (the .sav content). Tallgrass.Player.Libretro.LibretroCore is the real implementation
/// (retro_get_memory_data/size for RETRO_MEMORY_SAVE_RAM); tests use a fake.
/// </summary>
public interface ISaveRamCore
{
    byte[] GetSaveRam();

    void SetSaveRam(byte[] data);
}
