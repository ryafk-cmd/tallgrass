namespace Tallgrass.Core;

/// <summary>
/// What SaveStateManager needs from a running emulator core: serialize/restore its full state, and a
/// thumbnail of what's on screen right now. Tallgrass.Player.Libretro.LibretroCore is the real
/// implementation (retro_serialize_size / retro_serialize / retro_unserialize); tests use a fake.
/// </summary>
public interface ICoreState
{
    byte[] Serialize();

    bool Unserialize(byte[] state);

    byte[] CaptureThumbnailPng();
}
