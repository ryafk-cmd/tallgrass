namespace Tallgrass.Core;

/// <summary>LF2-5: where the player last saved, read from the save file itself. The offsets are the ones LiveCheck (Player) real-checked
/// against live RAM for every Gen 1-3 map (V14-1c); names come from <see cref="MapNames"/>. Japanese Gen 1-2 saves keep a different
/// layout and Gen 4+ has no name table, so those (and any map missing from a table) give null rather than a guess.</summary>
public static class SavePlace
{
    /// <summary>The live map id (the <see cref="MapNames"/> table) and map group/number the save was written on, or null.</summary>
    public static (string GameId, int Group, int Number)? MapOf(PKHeX.Core.SaveFile? sav)
    {
        try
        {
            return sav switch
            {
                PKHeX.Core.SAV1 { Japanese: false } s => (s.Version == PKHeX.Core.GameVersion.YW ? "pokeyellow" : "pokered", 0, s.Data[0x260A]), // sMainData 0x25A3 + (wCurMap - wMainDataStart)
                PKHeX.Core.SAV2 { Japanese: false } s => s.Version == PKHeX.Core.GameVersion.C
                    ? ("pokecrystal", s.Data[0x2843], s.Data[0x2844])                                                                       // sCurMapData 0x2833 + (wMapGroup - wCurMapData)
                    : ("pokegold", s.Data[0x2868], s.Data[0x2869]),                                                                         // Gold/Silver: sCurMapData 0x2856 + 0x12
                PKHeX.Core.SAV3E s => ("pokeemerald", s.Large[4], s.Large[5]),                                                              // SaveBlock1 location.mapGroup / mapNum
                PKHeX.Core.SAV3FRLG s => ("pokefirered", s.Large[4], s.Large[5]),
                PKHeX.Core.SAV3RS s => ("pokeruby", s.Large[4], s.Large[5]),
                _ => null,
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            // Same guard as SaveSummaryReader: a Gen 3 save with broken sectors can throw inside PKHeX.Core; no place is the honest answer.
            return null;
        }
    }

    /// <summary>The readable place name ("Viridian Forest") the save was written on, or null when it is not known.</summary>
    public static string? Read(PKHeX.Core.SaveFile? sav)
        => MapOf(sav) is { } at ? MapNames.For(at.GameId, at.Group, at.Number) : null;
}
