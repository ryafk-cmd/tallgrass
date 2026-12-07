using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-QA4, check C7 of research_notes/ui-research/07-design-qa.md: every interactive control kind of the theme, found
/// on the real screens (Dark, 1100 wide), is drawn at rest and in :pointerover, :pressed, keyboard focus and disabled. A state must
/// change more than 2 % of the control's pixels (channel delta over 8), and a focus ring must reach 3:1 against the surface it sits on.
/// Hits live in QaBaselines/states.txt (screen|state|probe|owner); the test fails on a hit that is not baselined.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowQaStatesTests : HeadlessTestBase
{
    /// <summary>The screens the probes come from, in this order; each kind is probed once, on the first screen that has it.</summary>
    private static readonly string[] QaStateScreens = ["home", "library-search", "settings-play", "settings-display", "settings-controls", "game-linkroom", "first-run", "tv"];

    /// <summary>V115-G5: screens added after the first pass (Collection, Tools, Vault, Transfer, Event gallery, Library care, a game page, two more
    /// Settings pages); each is probed for every control kind it holds, in Dark.</summary>
    private static readonly string[] QaStateExtraScreens =
        ["pokemon", "game-connect", "vault", "event-gallery", "transfer", "settings-librarycare", "game", "settings-library", "settings-about"];

    /// <summary>V115-G5: the Light theme, a screen per family (shelves, Collection, Vault, Link Room, Transfer, Settings).</summary>
    private static readonly string[] QaStateLightScreens = ["home", "pokemon", "vault", "game-linkroom", "transfer", "settings-play"];

    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task QaStatesEveryControlKindShowsHoverPressedFocusAndDisabled()
    {
        var hits = new List<StateHit>();
        var rows = new List<StateRow>();
        await Session.Dispatch(() =>
        {
            void Probe(string name, ThemeChoice theme, HashSet<string> probed, string label)
            {
                var (_, answered, open) = QaScreens.Single(s => s.Name == name);
                var window = new MainWindow(QaSampleLibrary(answered ? theme : null), _ => { }) { Width = 1100, Height = 720 }.WithQaProfiles();
                window.UseVersionForTest("1.7.0");
                window.Show();
                if (!answered) Ui.ApplyTheme(Avalonia.Application.Current!, theme);
                open(window);
                CaptureQaFrame(window);
                // The Home hero pushes the shelves below the fold at 720 px: scroll the first cover tile into view so it can be probed.
                var tile = window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.GetType().Name == "CoverCardView" && c.IsEffectivelyVisible);
                if (tile is not null && !probed.Contains("card"))
                {
                    tile.BringIntoView();
                    CaptureQaFrame(window);
                }

                foreach (var (kind, control) in StateProbes.Find(window, name == "tv"))
                {
                    if (!probed.Add(kind)) continue;
                    var row = StateProbes.Measure(window, control, label, kind);
                    rows.Add(row);
                    hits.AddRange(row.Hits);
                }

                window.Close();
            }

            var once = new HashSet<string>();
            foreach (var name in QaStateScreens) Probe(name, ThemeChoice.Dark, once, name);
            // V115-G5: the screens the first pass never reached, every control kind each one has (not once overall), Dark; then Light.
            foreach (var name in QaStateExtraScreens) Probe(name, ThemeChoice.Dark, [], name);
            foreach (var name in QaStateLightScreens) Probe(name, ThemeChoice.Light, [], name + "-light");

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
            StateProbes.WriteSheet(rows, Path.Combine(QaBaseline.RepoRoot(), "test-results", "states.png")); // bitmaps need the headless platform
        }, CancellationToken.None);

        var fresh = QaBaseline.Compare("states", hits.Select(h => (h.Key, h.ToString())).ToList(), StateProbes.SuggestOwner,
            "State coverage (C7, V115-QA4, G5) over " + rows.Count + " probes x 4 states, 1100, Dark and Light");
        File.AppendAllLines(Path.Combine(QaBaseline.RepoRoot(), "test-results", "states.txt"),
            ["PROBES (rows of states.png; columns rest, hover, pressed, focus, disabled):",
             .. rows.Select((r, i) => $"  row {i + 1} · {r.Screen} · {r.Probe} · {r.Measured}")]);
        // Every control kind of the theme was found somewhere, so a renamed control cannot silently drop out of the check.
        var missing = StateProbes.Kinds.Where(k => !rows.Any(r => r.Kind == k)).ToList();
        Assert.True(missing.Count == 0, "No probe found for: " + string.Join(", ", missing));
        Assert.True(fresh.Count == 0, "New state coverage hits (see test-results/states.txt):\n" + string.Join("\n", fresh));
    }

    [Fact]
    public async Task QaStatesCatchAControlWithNoStatesOnASyntheticWindow()
    {
        StateRow? bare = null, fluent = null;
        await Session.Dispatch(() =>
        {
            var flat = new Button
            {
                Name = "Flat", Width = 120, Height = 40, Margin = new Thickness(24),
                Template = new FuncControlTemplate<Button>((_, _) => new Border { Background = Brushes.SlateGray }),
            };
            var themed = new Button { Name = "Themed", Content = "Themed", Margin = new Thickness(24) };
            var window = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { flat, themed } } };
            window.Show();
            CaptureQaFrame(window);
            bare = StateProbes.Measure(window, flat, "synthetic", "flat");
            fluent = StateProbes.Measure(window, themed, "synthetic", "themed");
            window.Close();
        }, CancellationToken.None);

        // :pressed still shows on a bare template (Fluent scales a pressed Button to 0.98) and so does focus (the window's adorner ring).
        foreach (var state in new[] { "hover", "disabled" })
            Assert.Contains(bare!.Hits, h => h.State == state);
        Assert.DoesNotContain(fluent!.Hits, h => h.State is "hover" or "pressed" or "disabled");
    }
}

/// <summary>One C7 hit: <see cref="Key"/> is what the baseline lists.</summary>
internal sealed record StateHit(string Screen, string State, string Probe, string Measured, string Expected)
{
    public string Key => $"{Screen}|{State}|{Probe}";

    public override string ToString() => $"{Screen} · {Probe} · {State} · {Measured} · {Expected}";
}

/// <summary>One probed control: its hits and the five crops (rest, hover, pressed, focus, disabled) for the contact sheet.</summary>
internal sealed record StateRow(string Screen, string Kind, string Probe, string Measured, List<StateHit> Hits, List<(int W, int H, byte[] Bgra)> Crops);

internal static class StateProbes
{
    private const int Inflate = 12;
    private const int ChannelDelta = 8;
    private const double MinChanged = 0.02;
    private const double MinRing = 3.0;
    private const int RingDelta = 48; // ring ink is a clearly drawn pixel; faint anti-aliased edges would make the mode near the surface

    // V134-3b: no screen holds a CheckBox any more (the first-run opt-in became a ToggleSwitch); the style gallery still shows it.
    // V200-6: no screen holds a play-style card any more (the first-run question and Settings > Play cards became the Extras switches,
    // probed as "switch"); its probe stays below, like the CheckBox one, in case a card comes back.
    // V200-14 step 2.7: the Tools page was the last QA screen with hub cards (only Run recipes keeps them, not a QA screen); the
    // "hubcard" probe stays below in the same way.
    internal static readonly string[] Kinds =
        ["button", "primary", "ghost", "nav", "pill", "card", "textbox", "combobox", "switch", "radio", "tv-play", "tv-pill", "tv-card"];

    /// <summary>The first app-made (not template part), shown, fully on-screen control of each kind.</summary>
    internal static IEnumerable<(string Kind, Control Control)> Find(Window window, bool tv)
    {
        var controls = window.GetVisualDescendants().OfType<Control>()
            .Where(c => c.TemplatedParent is null && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.Bounds.Width > 0 && c.Bounds.Height > 0)
            .Where(c => new Rect(window.ClientSize).Contains(InWindow(c)))
            .ToList();
        var tests = tv
            ? new (string, Func<Control, bool>)[]
            {
                ("tv-play", c => c is Button { Name: "TvPlay" }),
                ("tv-pill", c => c is ToggleButton { IsChecked: not true } t && t.Classes.Contains("tvpill")),
                ("tv-card", c => c is Button b && b.Classes.Contains("tvcard")),
            }
            : new (string, Func<Control, bool>)[]
            {
                ("button", c => c is Button { Name: "AddGamesButton" }),
                ("button", c => c.GetType() == typeof(Button) && c.Classes.Count == 0),
                ("primary", c => c is Button b && (b.Classes.Contains("primary") || b.Classes.Contains("cta"))),
                ("ghost", c => c is Button b && b.Classes.Contains("ghost")),
                ("hubcard", c => c is Button b && b.Classes.Contains("hubcard")),
                ("nav", c => c is ToggleButton { IsChecked: not true } t && t.Classes.Contains("nav")),
                ("pill", c => c is ToggleButton { IsChecked: not true } t && (t.Name ?? "").StartsWith("CoverPill", StringComparison.Ordinal)),
                ("card", c => c.GetType().Name == "CoverCardView"),
                ("textbox", c => c.GetType() == typeof(TextBox)),
                ("combobox", c => c.GetType() == typeof(ComboBox)),
                ("checkbox", c => c.GetType() == typeof(CheckBox)),
                ("radio", c => c.GetType() == typeof(RadioButton)),
                ("switch", c => c.GetType() == typeof(ToggleSwitch)),
                ("stylecard", c => c is ToggleButton t && t.Classes.Contains("stylecard")),
            };
        var found = new HashSet<string>();
        foreach (var (kind, test) in tests)
        {
            if (found.Contains(kind)) continue;
            var match = controls.FirstOrDefault(test);
            if (match is null) continue;
            found.Add(kind);
            yield return (kind, match);
        }
    }

    /// <summary>Draws the control at rest and in each state (set directly, then undone) and compares the crops.</summary>
    internal static StateRow Measure(Window window, Control c, string screen, string kind)
    {
        var probe = kind + " " + c.GetType().Name + (string.IsNullOrEmpty(c.Name) ? "" : "#" + c.Name);
        var own = InWindow(c);
        var rest = new QaPixels(MainWindowQaPicturesSupport.CaptureQaFrame(window));
        var crop = rest.Clamp(own.Inflate(Inflate));
        var area = Math.Max(1, (int)(own.Width * own.Height));
        var inv = CultureInfo.InvariantCulture;
        var hits = new List<StateHit>();
        var crops = new List<(int, int, byte[])> { Crop(rest, crop) };
        var measured = new List<string>();
        var pseudo = (IPseudoClasses)c.Classes;

        foreach (var state in new[] { "hover", "pressed", "focus", "disabled" })
        {
            if (state == "pressed" && c is TextBox)
            {
                crops.Add((0, 0, [])); // a text field has no pressed look (Fluent defines none); keep the sheet's columns aligned
                continue;
            }

            switch (state)
            {
                case "hover": pseudo.Set(":pointerover", true); break;
                case "pressed": pseudo.Set(":pressed", true); break;
                case "focus": c.Focus(NavigationMethod.Tab); break;
                default: c.IsEnabled = false; break;
            }

            var shot = new QaPixels(MainWindowQaPicturesSupport.CaptureQaFrame(window));
            switch (state)
            {
                case "hover": pseudo.Set(":pointerover", false); break;
                case "pressed": pseudo.Set(":pressed", false); break;
                case "focus": window.Focus(); break; // Avalonia 12's IFocusManager has no ClearFocus
                default: c.IsEnabled = true; break;
            }

            crops.Add(Crop(shot, crop));
            var changed = 0;
            var ring = new Dictionary<int, int>();
            var ringOut = new Dictionary<int, int>(); // strong changes outside the control: the adorner ring, and the band a growing card adds
            var surface = new Dictionary<int, int>();
            for (var y = crop.Y; y < crop.Bottom; y++)
                for (var x = crop.X; x < crop.Right; x++)
                {
                    var outside = !own.Contains(new Point(x + 0.5, y + 0.5));
                    var (before, after) = (rest.At(x, y), shot.At(x, y));
                    if (outside) surface[before] = surface.GetValueOrDefault(before) + 1;
                    if (QaPixels.Delta(before, after) <= ChannelDelta) continue;
                    changed++;
                    if (QaPixels.Delta(before, after) > RingDelta)
                    {
                        ring[after] = ring.GetValueOrDefault(after) + 1;
                        if (outside) ringOut[after] = ringOut.GetValueOrDefault(after) + 1;
                    }
                }

            var share = (double)changed / area;
            measured.Add(state + " " + share.ToString("P1", inv));
            // A focus ring is a thin line round the control, so its pixel count grows with the perimeter, not the area: it must redraw at least a
            // 1 px band all round (a big card or row would otherwise never reach 2 % of its area with a correct 2 px ring).
            // A headed switch draws its ring round the switch row only (Fluent's focus target), not the header text above it.
            var ringBox = c is ToggleSwitch && c.GetVisualDescendants().OfType<Grid>().FirstOrDefault(g => g.Name == "SwitchAreaGrid")?.GetVisualParent() is Visual row
                ? InWindow(row)
                : own;
            var perimeter = 2 * (ringBox.Width + ringBox.Height);
            var drawn = state == "focus" ? changed > perimeter : share > MinChanged;
            if (!drawn)
            {
                hits.Add(new StateHit(screen, state, probe, share.ToString("P1", inv) + " changed", state == "focus" ? "> 1 px ring" : "> 2 %"));
            }
            else if (state == "focus" && ring.Count > 0 && surface.Count > 0)
            {
                // The surface is what the control sits on (the band outside it at rest). The ring is the clearly drawn new colour with the
                // best contrast among those with at least a 25th of the strong changes (a card that grows on focus adds a wide band of its own art colour; the text of a scaled card adds white); colours outside the control are tried first at a 100th, since the adorner sits there: the adorner sits outside, a theme border inside,
                // and focus may also restyle neighbours (TV pills select their shelf), so neither "outside only" nor "the mode" is safe.
                var under = surface.MaxBy(kv => kv.Value).Key;
                var strong = ring.Values.Sum();
                var outer = ringOut.Values.Sum();
                var picks = ringOut.Where(kv => kv.Value * 100 >= outer).Select(kv => kv.Key).ToList();
                var ink = (picks.Count > 0 ? picks : ring.Where(kv => kv.Value * 25 >= strong).Select(kv => kv.Key).ToList())
                    .DefaultIfEmpty(ring.MaxBy(kv => kv.Value).Key) // a gradient ring spreads over many colours, none with a tenth
                    .MaxBy(k => Contrast.Ratio(QaPixels.Hex(k), QaPixels.Hex(under)));
                var ratio = Contrast.Ratio(QaPixels.Hex(ink), QaPixels.Hex(under));
                measured.Add($"ring {QaPixels.Hex(ink)} on {QaPixels.Hex(under)} {ratio.ToString("0.0", inv)}");
                if (ratio < MinRing)
                    hits.Add(new StateHit(screen, "focus-contrast", probe, $"{QaPixels.Hex(ink)} on {QaPixels.Hex(under)} = {ratio.ToString("0.00", inv)}", ">= 3:1"));
            }
        }

        return new StateRow(screen, kind, probe, string.Join(", ", measured), hits, crops);
    }

    /// <summary>The contact sheet: one row per probe, columns rest, hover, pressed, focus, disabled; each cell capped at 320 x 180.</summary>
    internal static void WriteSheet(List<StateRow> rows, string path)
    {
        const int gap = 8, maxW = 320, maxH = 180;
        var cellW = Math.Min(maxW, rows.SelectMany(r => r.Crops).Max(c => c.W));
        var heights = rows.Select(r => Math.Min(maxH, r.Crops.Max(c => c.H))).ToList();
        var width = gap + (5 * (cellW + gap));
        var height = gap + heights.Sum(h => h + gap);
        var sheet = new byte[width * height * 4];
        for (var i = 0; i < sheet.Length; i += 4) (sheet[i], sheet[i + 1], sheet[i + 2], sheet[i + 3]) = (40, 40, 40, 255);
        var top = gap;
        for (var r = 0; r < rows.Count; r++)
        {
            for (var col = 0; col < rows[r].Crops.Count; col++)
            {
                var (w, h, bgra) = rows[r].Crops[col];
                var left = gap + (col * (cellW + gap));
                for (var y = 0; y < Math.Min(h, heights[r]); y++)
                    Array.Copy(bgra, y * w * 4, sheet, (((top + y) * width) + left) * 4, Math.Min(w, cellW) * 4);
            }

            top += heights[r] + gap;
        }

        using var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var buffer = bitmap.Lock())
        {
            for (var y = 0; y < height; y++)
                Marshal.Copy(sheet, y * width * 4, buffer.Address + (y * buffer.RowBytes), width * 4);
        }

        using var file = File.Create(path);
        bitmap.Save(file, new PngBitmapEncoderOptions());
    }

    /// <summary>Who clears a hit (07-design-qa.md "Baselines"): D-27 focus, D-28 control hover/pressed/disabled, D-06 card and pill
    /// states, D-26 nav pressed, D-33 TV.</summary>
    internal static string SuggestOwner(string key)
    {
        var parts = key.Split('|');
        var (screen, state, probe) = (parts[0], parts[1], parts[2]);
        if (screen == "tv") return "D-33 V115-12c";
        if (probe.StartsWith("card ", StringComparison.Ordinal) || probe.StartsWith("pill ", StringComparison.Ordinal)) return "D-06 V115-11b";
        if (probe.StartsWith("nav ", StringComparison.Ordinal) && state == "pressed") return "D-26 V115-11b";
        return state.StartsWith("focus", StringComparison.Ordinal) ? "D-27 V115-10b" : "D-28 V115-10b";
    }

    private static (int W, int H, byte[] Bgra) Crop(QaPixels pixels, PixelRect r)
    {
        var bytes = new byte[r.Width * r.Height * 4];
        for (var y = 0; y < r.Height; y++)
            Array.Copy(pixels.Bgra, (((r.Y + y) * pixels.Width) + r.X) * 4, bytes, y * r.Width * 4, r.Width * 4);
        return (r.Width, r.Height, bytes);
    }

    private static Rect InWindow(Visual v)
    {
        var top = TopLevel.GetTopLevel(v)!;
        var p = v.TranslatePoint(new Point(0, 0), top);
        // V200-17: both corners, so a control scaled by a Viewbox (the TV screen's 450 px covers) is measured at the size it is drawn.
        var q = v.TranslatePoint(new Point(v.Bounds.Width, v.Bounds.Height), top);
        return p is { } a && q is { } b ? new Rect(a, b) : new Rect(p ?? default, v.Bounds.Size);
    }
}
