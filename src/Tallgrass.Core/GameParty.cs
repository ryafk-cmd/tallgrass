using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One move on the game page's party panel: its name, modern type name and PP now / most (PpMax 0 when unknown).</summary>
public sealed record PartyMove(string Name, string Type, int Pp, int PpMax);

/// <summary>Task V17-4c3: one party member as the game page's party of six shows it. Nature and Ability are null for Gen 1-2 (the
/// games have neither); Types holds one name for a single-type species. SpeciesId (V150-4, 0 when unknown) picks the team picture's sprite.</summary>
public sealed record PartyMember(
    string Nickname, string Species, int Level, IReadOnlyList<string> Types, int Hp, int HpMax,
    string? Nature, string? Ability, IReadOnlyList<PartyMove> Moves, bool Shiny, int SpeciesId = 0)
{
    /// <summary>HP bar colour band from the Hub board: green above half, amber above a fifth, else red.</summary>
    public string HpBand => HpMax <= 0 || Hp * 2 > HpMax ? "green" : Hp * 5 > HpMax ? "amber" : "red";

    public double HpRatio => HpMax <= 0 ? 0 : Math.Clamp((double)Hp / HpMax, 0, 1);

    /// <summary>"Species · Lv 47", the board's second line of a party button.</summary>
    public string SpeciesLine => Species + " · Lv " + Level;

    /// <summary>"Surf  10/15", one line of the detail panel's move list.</summary>
    public static string MoveLine(PartyMove m) => m.PpMax > 0 ? m.Name + "  " + m.Pp + "/" + m.PpMax : m.Name;
}

public static class GameParty
{
    public const int Max = 6;

    /// <summary>The newest save's party (empty for no save, 3DS, or a save PKHeX cannot read). Reads only.</summary>
    public static IReadOnlyList<PartyMember> FromGame(GameSystem system, string romPath)
    {
        if (system is GameSystem.Nintendo3DS)
        {
            return [];
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        try
        {
            if (File.Exists(savePath) && SaveUtil.TryGetSaveFile(File.ReadAllBytes(savePath), out var sav) && sav is not null)
            {
                return FromSave(sav);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            // a save that cannot be read leaves the party panel out; the page still draws
        }

        return [];
    }

    public static IReadOnlyList<PartyMember> FromSave(SaveFile sav) =>
        [.. sav.PartyData.Where(p => p.Species != 0).Take(Max).Select(From)];

    public static PartyMember From(PKM pk)
    {
        var strings = GameInfo.Strings;
        var species = pk.Species < strings.specieslist.Length ? strings.specieslist[pk.Species] : "#" + pk.Species;
        var info = pk.PersonalInfo;
        var types = new List<string> { TypeName(pk.Format, info.Type1) };
        if (info.Type2 != info.Type1)
        {
            types.Add(TypeName(pk.Format, info.Type2));
        }

        var moves = new List<PartyMove>();
        for (var i = 0; i < 4; i++)
        {
            var id = pk.GetMove(i);
            if (id == 0)
            {
                continue;
            }

            var name = id < strings.movelist.Length ? strings.movelist[id] : "#" + id;
            var type = (int)MoveInfo.GetType(id, pk.Context);
            var pp = i switch { 0 => pk.Move1_PP, 1 => pk.Move2_PP, 2 => pk.Move3_PP, _ => pk.Move4_PP };
            var ups = i switch { 0 => pk.Move1_PPUps, 1 => pk.Move2_PPUps, 2 => pk.Move3_PPUps, _ => pk.Move4_PPUps };
            moves.Add(new PartyMove(name, TypeName(3, type), pp, pk.GetMovePP(id, ups)));
        }

        var modern = pk.Format >= 3;
        // V200-19 LF3 F3 (look rule 10): a Pokémon the player never named shows the catalogue name ("Turtwig"), not the save's
        // all-caps default ("TURTWIG"); a real nickname is the player's own word and is kept as typed.
        return new PartyMember(
            pk.IsNicknamed && !string.IsNullOrWhiteSpace(pk.Nickname) ? pk.Nickname : species, species, pk.Stat_Level > 0 ? pk.Stat_Level : pk.CurrentLevel, types, pk.Stat_HPCurrent, pk.Stat_HPMax,
            modern ? strings.natures[(int)pk.Nature] : null,
            modern && pk.Ability < strings.abilitylist.Length && pk.Ability > 0 ? strings.abilitylist[pk.Ability] : null,
            moves, pk.IsShiny, pk.Species);
    }

    /// <summary>Modern type name; <paramref name="format"/> below 3 means PKHeX's old Gen 1-2 numbering.</summary>
    private static string TypeName(int format, int type)
    {
        var modern = BattleHelper.ModernType(format, type);
        return (uint)modern < BattleHelper.TypeNames.Length ? BattleHelper.TypeNames[modern] : "Normal";
    }
}
