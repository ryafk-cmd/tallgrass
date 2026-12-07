namespace Tallgrass.Core;

/// <summary>Task V200-23a: the pause-menu hint text for the pad chord (23b shows it on the HUD chip and the controls legend).</summary>
public static class PauseHint
{
    /// <summary>The HUD chip: key text and what it does.</summary>
    public static readonly (string Keys, string Action) PadChip = ("Start+Select", "menu");

    /// <summary>The controls legend's pad cell for the menu row.</summary>
    public const string LegendPad = "Guide, or hold Start + Select";
}
