using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Blank saves are constructed directly with PKHeX.Core (no test-games in the cloud sandbox — task
/// 1.10's "synthetic ROM headers" note). SAV1/SAV2/SAV5BW/SAV5B2W2 (task 2.6) round-trip through
/// Write()+reconstruct cleanly and prove the mapping end to end. SAV3 and SAV4/SAV4HGSS (task 2.6) share the
/// same PKHeX.Core 26.8.26 limitation (confirmed live by probing the restored package, not guessed): a blank
/// save's own SetChecksums throws ArgumentOutOfRangeException the moment Write() is called (BlockInfo4/
/// BlockInfoRSBPE reading an uninitialized revision field), so there is no clean round trip for those two
/// generations here. Real Diamond/Platinum/HeartGold save-summary reading needs a genuine save — tracked as
/// a Windows check (W12-adjacent; see STATE.md). What IS provable without Write() at all: every field
/// SaveSummaryReader.Read touches (OT, Badges/Badges16, CaughtCount, SeenCount, PlayedHours, ChecksumsValid)
/// reads cleanly off a freshly-constructed SAV4/SAV4HGSS with no exception — Read() never calls Write()
/// itself, so this is a faithful test of Read()'s own real code path, not a workaround for it.</summary>
public class SaveSummaryReaderTests
{
    [Fact]
    public void ReadsGen1SaveAfterRoundTrip()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        sav.OT = "RED";
        sav.Badges = 0b0000_0101; // 2 badges
        var bytes = sav.Write(BinaryExportSetting.None).ToArray();
        var reloaded = new SAV1(bytes, LanguageID.English, GameVersion.RD);

        var summary = SaveSummaryReader.Read(reloaded);

        Assert.NotNull(summary);
        Assert.Equal("RED", summary!.TrainerName);
        Assert.Equal(2, summary.BadgeCount);
        Assert.Equal(0b0000_0101, summary.BadgeBits); // task V17-4c2: the raw bits, so the timeline lights the right badges
        Assert.True(summary.ChecksumValid);
    }

    [Fact]
    public void ReadsGen2SaveAfterRoundTrip()
    {
        var sav = new SAV2(LanguageID.English, GameVersion.GD);
        sav.OT = "GOLD";
        sav.Badges = 0b0000_1111; // 4 badges
        var bytes = sav.Write(BinaryExportSetting.None).ToArray();
        var reloaded = new SAV2(bytes, LanguageID.English, GameVersion.GD);

        var summary = SaveSummaryReader.Read(reloaded);

        Assert.NotNull(summary);
        Assert.Equal("GOLD", summary!.TrainerName);
        Assert.Equal(4, summary.BadgeCount);
        Assert.True(summary.ChecksumValid);
    }

    [Fact]
    public void Gen3ReadNeverThrowsEvenOnAnUnderInitializedSave()
    {
        // PKHeX.Core 26.8.26's SAV3E(bool) blank constructor leaves sector/checksum state such that
        // ChecksumsValid itself throws ArgumentOutOfRangeException (confirmed by direct reflection/probing
        // against the restored package, not a guess) — exactly the kind of malformed state a corrupted
        // save copy could also produce. Read() must degrade to null, not crash the caller.
        var sav = new SAV3E(false);
        sav.OT = "EMER";

        var summary = SaveSummaryReader.Read(sav);

        Assert.Null(summary);
    }

    [Fact]
    public void PlayTimeAndDexComeThroughUnchanged()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        sav.OT = "ASH";
        // SeenCount/CaughtCount are derived from the Pokedex flag bits, not settable directly; a blank
        // save has none seen/caught, which is exactly what a freshly-imported game's tile should show.
        var summary = SaveSummaryReader.Read(sav);

        Assert.NotNull(summary);
        Assert.Equal(0, summary!.DexSeen);
        Assert.Equal(0, summary.DexCaught);
        Assert.Equal(TimeSpan.Zero, summary.PlayTime);
    }

    [Fact]
    public void ReadsGen4DiamondPearlPlatinumBadgesFromABlankSave()
    {
        var sav = new SAV4DP();
        sav.OT = "DIA";
        sav.Badges = 0b0000_0111; // 3 Sinnoh badges

        var summary = SaveSummaryReader.Read(sav);

        Assert.NotNull(summary);
        Assert.Equal("DIA", summary!.TrainerName);
        Assert.Equal(3, summary.BadgeCount);
    }

    [Fact]
    public void ReadsGen4HeartGoldSoulSilverJohtoAndKantoAsSixteenBadgeBits()
    {
        // HG/SS keep Johto in Badges16 (low byte) and Kanto in Badges (probed S602); the summary joins them as bits 0-7 and 8-15
        // and the count covers both regions. A plain SAV4 case would read Badges (Kanto only), hence the SAV4HGSS case first.
        var sav = new SAV4HGSS { OT = "GOLD", Badges16 = 0xFF, Badges = 0b111 };   // all 8 Johto badges and 3 of Kanto's

        var summary = SaveSummaryReader.Read(sav);

        Assert.NotNull(summary);
        Assert.Equal(11, summary!.BadgeCount);
        Assert.Equal(0xFF | (0b111 << 8), summary.BadgeBits);
        Assert.Equal(0xFF | (0b111 << 8), MilestoneRules.BadgeBitsOf(sav));
    }

    [Fact]
    public void HeartGoldWithOnlyJohtoBadgesCountsJohtoOnly()
    {
        var summary = SaveSummaryReader.Read(new SAV4HGSS { OT = "GOLD", Badges16 = 0b101 })!;
        Assert.Equal(2, summary.BadgeCount);
        Assert.Equal(0b101, summary.BadgeBits);
    }

    [Fact]
    public void ReadsGen5BlackWhiteBadgesAfterRoundTrip()
    {
        var sav = new SAV5BW();
        sav.OT = "WHITE";
        sav.Misc.Badges = 0b0000_0011; // 2 badges
        var bytes = sav.Write(BinaryExportSetting.None).ToArray();
        var reloaded = new SAV5BW(bytes);

        var summary = SaveSummaryReader.Read(reloaded);

        Assert.NotNull(summary);
        Assert.Equal("WHITE", summary!.TrainerName);
        Assert.Equal(2, summary.BadgeCount);
        Assert.True(summary.ChecksumValid);
    }

    [Fact]
    public void ReadsGen5Black2White2BadgesAfterRoundTrip()
    {
        var sav = new SAV5B2W2();
        sav.OT = "B2";
        sav.Misc.Badges = 0b0111_1111; // 7 badges
        var bytes = sav.Write(BinaryExportSetting.None).ToArray();
        var reloaded = new SAV5B2W2(bytes);

        var summary = SaveSummaryReader.Read(reloaded);

        Assert.NotNull(summary);
        Assert.Equal("B2", summary!.TrainerName);
        Assert.Equal(7, summary.BadgeCount);
        Assert.True(summary.ChecksumValid);
    }

    [Fact]
    public void ReadBytesReturnsNullForUnrecognizedData()
    {
        Assert.Null(SaveSummaryReader.Read(new byte[16]));
    }

    [Fact]
    public void ReadSaveFileReturnsNullForNull()
    {
        Assert.Null(SaveSummaryReader.Read((SaveFile?)null));
    }
}
