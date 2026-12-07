using System.Globalization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V111-6: which party member the training helper shows: 0 = off, 1 = the lead, 2-6 = that party slot. Stepped from the pause menu
/// (Off, Lead, Slot 2.. up to the party size, Off) and remembered in player-settings.json. Off until the player turns it on.</summary>
public sealed class TrainingHelperSetting(int slot = 0)
{
    public const int MaxSlot = 6;

    public int Slot { get; private set; } = Math.Clamp(slot, 0, MaxSlot);

    public bool On => Slot > 0;

    /// <summary>How many Pokemon the party holds right now (the player keeps it current), so the menu steps only through real slots.</summary>
    public int PartyCount { get; set; } = MaxSlot;

    /// <summary>Steps Off, 1, 2 .. PartyCount, Off. A party of zero or one has only Off and Lead.</summary>
    public void Step()
    {
        var top = Math.Clamp(PartyCount, 1, MaxSlot);
        Slot = Slot >= top ? 0 : Slot + 1;
    }

    public string Label => Slot switch { 0 => "Off", 1 => "Lead", _ => "Slot " + Slot.ToString(CultureInfo.InvariantCulture) };
}

/// <summary>A party member's training numbers as the struct holds them, in the order HP, Atk, Def, SpA, SpD, Spe. Gen 1-2 hold DVs (0-15) and
/// stat exp (0-65535) with one Special (SpA = SpD); Gen 3-4 hold IVs (0-31), EVs (0-255) and a nature.</summary>
public sealed record LiveTraining(int[] Ivs, int[] Evs, int Nature, bool Legacy);

/// <summary>Task V111-6: the training helper's panel lines (IVs, EVs, nature and a hint for one party member). The column is 29 characters wide.</summary>
public static class TrainingHelperPanelModel
{
    public const int MaxChars = 29;

    private static readonly string[] ModernNames = ["HP", "Atk", "Def", "SpA", "SpD", "Spe"];
    private static readonly string[] LegacyNames = ["HP", "Atk", "Def", "Spe", "Spc"];
    private static readonly int[] ModernOrder = [0, 1, 2, 3, 4, 5];
    private static readonly int[] LegacyOrder = [0, 1, 2, 5, 3];
    private static readonly string[] NatureStats = ["Atk", "Def", "Spe", "SpA", "SpD"];

    /// <summary>Reads the numbers out of a decoded struct (Gen 1-4).</summary>
    public static LiveTraining Read(PKM pk, int generation)
    {
        int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
        int[] evs = [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE];
        return new LiveTraining(ivs, evs, generation >= 3 ? (int)pk.Nature : -1, generation <= 2);
    }

    /// <summary>Gen 1-2 stat exp turned into the bonus points it gives a stat at level 100 (the game rounds the square root up and divides by four, at most 63).</summary>
    public static int StatExpBonus(int statExp) => Math.Min(63, (int)Math.Ceiling(Math.Sqrt(Math.Max(0, statExp))) / 4);

    /// <summary>"+Atk -SpA" for a nature, or "neutral"; Gen 1-2 (nature -1) gives null.</summary>
    public static string? NatureWords(int nature)
    {
        if (nature < 0 || nature >= 25)
        {
            return null;
        }

        int up = nature / 5, down = nature % 5;
        return up == down ? "neutral" : $"+{NatureStats[up]} -{NatureStats[down]}";
    }

    /// <summary>The panel for the chosen member (null while the party is empty or the slot is past the party).</summary>
    public static IReadOnlyList<RouteLine> Lines(LivePartyMon? mon, int slot, int maxLines)
    {
        var lines = new List<RouteLine> { new(slot <= 1 ? "TRAINING (LEAD)" : $"TRAINING (SLOT {slot})", RouteLineKind.Header) };
        if (mon is null)
        {
            lines.Add(new("Waiting for the game", RouteLineKind.Dim));
            return Trim(lines, maxLines);
        }

        lines.Add(new(Fit($"{mon.SpeciesName} Lv{mon.Level}"), RouteLineKind.Plain));
        var t = mon.Training;
        if (t is null)
        {
            lines.Add(new("No training data", RouteLineKind.Dim));
            return Trim(lines, maxLines);
        }

        var order = t.Legacy ? LegacyOrder : ModernOrder;
        var names = t.Legacy ? LegacyNames : ModernNames;
        var nature = NatureWords(t.Nature);
        if (nature is not null)
        {
            lines.Add(new(Fit("Nature " + nature), RouteLineKind.Plain));
        }

        lines.Add(new(Row("   ", names, Cell), RouteLineKind.Dim));
        lines.Add(new(Row(t.Legacy ? "DV " : "IV ", order.Select(i => t.Ivs[i].ToString(CultureInfo.InvariantCulture)), Cell), RouteLineKind.Plain));
        var evCells = order.Select(i => (t.Legacy ? StatExpBonus(t.Evs[i]) : t.Evs[i]).ToString(CultureInfo.InvariantCulture));
        lines.Add(new(Row(t.Legacy ? "SX " : "EV ", evCells, Cell), RouteLineKind.Plain));

        // Gen 1-2: HP's DV is built from the other four, so the total and the weakest count Atk, Def, Spe, Spc only.
        var ivIdx = t.Legacy ? order.Skip(1).ToArray() : order;
        var ivMax = t.Legacy ? 15 : 31;
        var ivTotal = ivIdx.Sum(i => t.Ivs[i]);
        lines.Add(new(Fit($"{(t.Legacy ? "DV" : "IV")} total {ivTotal}/{ivIdx.Length * ivMax}"), RouteLineKind.Plain));
        var weakest = ivIdx.OrderBy(i => t.Ivs[i]).First();
        lines.Add(new(Fit($"Weakest {(t.Legacy ? "DV" : "IV")}: {names[Array.IndexOf(order, weakest)]} {t.Ivs[weakest]}"), RouteLineKind.Plain));

        if (t.Legacy)
        {
            var next = order.Where(i => StatExpBonus(t.Evs[i]) < 63).OrderBy(i => t.Evs[i]).Cast<int?>().FirstOrDefault();
            lines.Add(next is null ? new("Stat exp maxed", RouteLineKind.New) : new(Fit($"Train next: {names[Array.IndexOf(order, next.Value)]}"), RouteLineKind.New));
        }
        else
        {
            var total = t.Evs.Sum();
            if (total >= 510)
            {
                lines.Add(new("EVs 510/510, maxed", RouteLineKind.New));
            }
            else
            {
                lines.Add(new(Fit($"EVs {total}/510, {510 - total} left"), RouteLineKind.Plain));
                var next = order.Where(i => t.Evs[i] < 252).OrderBy(i => t.Evs[i]).Cast<int?>().FirstOrDefault();
                lines.Add(next is null ? new("Every EV at 252", RouteLineKind.New) : new(Fit($"Train next: {names[next.Value]}"), RouteLineKind.New));
            }
        }

        return Trim(lines, maxLines);
    }

    private static string Cell(string s) => s.PadLeft(4);

    private static string Row(string prefix, IEnumerable<string> cells, Func<string, string> cell) => prefix + string.Concat(cells.Select(cell));

    private static string Fit(string text) => text.Length <= MaxChars ? text : text[..MaxChars];

    private static List<RouteLine> Trim(List<RouteLine> lines, int maxLines) => maxLines > 0 && lines.Count > maxLines ? lines.Take(maxLines).ToList() : lines;
}
