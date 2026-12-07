namespace Tallgrass.Core;

/// <summary>What RtcManager needs from a running emulator core: read and write the Gen 2 (GBC MBC3+RTC —
/// Gold/Silver/Crystal) real-time-clock register state. Tallgrass.Player.Libretro.LibretroCore is the real
/// implementation (retro_get_memory_data/size for RETRO_MEMORY_RTC); tests use a fake.
/// <para>GBA (Gen 3: Ruby/Sapphire/Emerald) needs no equivalent — see RtcManager's own doc comment for why:
/// the pinned mGBA core just reads the host's wall-clock time directly for GBA RTC, so there is nothing to
/// persist. This interface exists for GBC's MBC3 RTC only.</para></summary>
public interface IRtcCore
{
    byte[] GetRtcState();

    void SetRtcState(byte[] data);
}
