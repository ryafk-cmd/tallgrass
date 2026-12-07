using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>
/// Task V200-25a: Settings > Display > Handheld look. Per Game Boy system: blending (Off, Smart, LCD ghosting) and scale (Whole
/// pixels, Fill, Sharp fill); a colour correction switch for Color and Advance. Saved in app-prefs.json (DisplayPrefs.HandheldLooks);
/// shown since V200-25b, when the Player reads the look (<see cref="HandheldLook.PlayerReadsLook"/>).
/// </summary>
internal sealed class HandheldLookCard
{
    /// <summary>The blending choices the card offers (the core's Mix and fast ghosting stay off the card).</summary>
    internal static readonly FrameBlending[] BlendingOrder = [FrameBlending.Off, FrameBlending.Smart, FrameBlending.LcdGhosting];

    internal static readonly ScaleMode[] ScaleOrder = [ScaleMode.WholePixels, ScaleMode.Fit, ScaleMode.SharpBilinear];

    private readonly MainWindow _w;
    private readonly Dictionary<GameSystem, FrameBlending[]> _blendItems = [];
    private bool _loading;

    internal HandheldLookCard(MainWindow window)
    {
        _w = window;
        Wire(GameSystem.GameBoy, _w.LookBlendGbCombo, _w.LookScaleGbCombo, null);
        Wire(GameSystem.GameBoyColor, _w.LookBlendGbcCombo, _w.LookScaleGbcCombo, _w.LookColourGbcSwitch);
        Wire(GameSystem.GameBoyAdvance, _w.LookBlendGbaCombo, _w.LookScaleGbaCombo, _w.LookColourGbaSwitch);
    }

    internal void Load(DisplayPrefs display)
    {
        _loading = true;
        Show(display, GameSystem.GameBoy, _w.LookBlendGbCombo, _w.LookScaleGbCombo, null);
        Show(display, GameSystem.GameBoyColor, _w.LookBlendGbcCombo, _w.LookScaleGbcCombo, _w.LookColourGbcSwitch);
        Show(display, GameSystem.GameBoyAdvance, _w.LookBlendGbaCombo, _w.LookScaleGbaCombo, _w.LookColourGbaSwitch);
        _loading = false;
    }

    private void Show(DisplayPrefs display, GameSystem system, ComboBox blend, ComboBox scale, ToggleSwitch? colour)
    {
        var look = display.LookFor(system);
        // V200-25b: a hand-written Mix or fast ghosting shows its own name as a fourth item, kept until the player picks another.
        FrameBlending[] items = Array.IndexOf(BlendingOrder, look.Blending) >= 0 ? BlendingOrder : [.. BlendingOrder, look.Blending];
        if (!items.SequenceEqual(_blendItems[system]))
        {
            _blendItems[system] = items;
            blend.ItemsSource = items.Select(HandheldLook.Label).ToList();
        }

        blend.SelectedIndex = Array.IndexOf(items, look.Blending);
        scale.SelectedIndex = Math.Max(0, Array.IndexOf(ScaleOrder, look.Scale));
        if (colour is not null)
        {
            colour.IsChecked = look.Colour == ColourCorrection.On;
        }
    }

    private void Wire(GameSystem system, ComboBox blend, ComboBox scale, ToggleSwitch? colour)
    {
        _blendItems[system] = BlendingOrder;
        blend.ItemsSource = BlendingOrder.Select(HandheldLook.Label).ToList();
        scale.ItemsSource = ScaleOrder.Select(HandheldLook.Label).ToList();
        blend.SelectionChanged += (_, _) =>
        {
            var items = _blendItems[system];
            if (blend.SelectedIndex >= 0 && blend.SelectedIndex < items.Length)
            {
                var blending = items[blend.SelectedIndex];
                Save(system, look => look with { Blending = blending });
            }
        };
        scale.SelectionChanged += (_, _) =>
        {
            if (scale.SelectedIndex >= 0)
            {
                var mode = ScaleOrder[scale.SelectedIndex];
                Save(system, look => look with { Scale = mode });
            }
        };
        if (colour is not null)
        {
            colour.IsCheckedChanged += (_, _) =>
            {
                var on = colour.IsChecked == true ? ColourCorrection.On : ColourCorrection.Off;
                Save(system, look => look with { Colour = on });
            };
        }
    }

    private void Save(GameSystem system, Func<HandheldLookChoice, HandheldLookChoice> change)
    {
        if (_loading || _w._settingsLoading)
        {
            return;
        }

        _w.SaveSetting(() => _w.Prefs.Update(p => p with { Display = p.Display.WithLook(system, change(p.Display.LookFor(system))) }));
    }
}
