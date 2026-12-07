using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Data;
using Avalonia.Diagnostics;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V115-QA4, check C2 of research_notes/ui-research/07-design-qa.md: layout lint over every QA-1 screen (Dark,
/// 1100, 1280, 1500 and 1920 wide). Rules: grid (4 px), rows (equal heights and gaps), text-centre (label ink centre within 1 px of its box centre),
/// clipped/trimmed/overlap/clip-out, target (32 px, 48 in TV) and centring/max-width (1280 and up). Hits live in
/// QaBaselines/layout.txt (screen|rule|path|owner); the test fails on a hit that is not baselined.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowQaLayoutTests : HeadlessTestBase
{
    [Fact]
    [Trait("Suite", "QaVisual")]
    public async Task QaLayoutLintFindsNoUnbaselinedHitsOnAnyScreen()
    {
        var hits = new List<LayoutHit>();
        await Session.Dispatch(() =>
        {
            using var today = PinQaToday(); // V200-6: the always-on Today card names the weekday
            foreach (var (name, answered, open) in QaScreens)
            {
                var library = QaSampleLibrary(answered ? ThemeChoice.Dark : null);
                foreach (var (width, height) in QaSizes)
                {
                    var window = new MainWindow(library, _ => { }) { Width = width, Height = height }.WithQaProfiles();
                    window.UseVersionForTest("1.7.0");
                    window.Show();
                    if (!answered) Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
                    open(window);
                    var pixels = new QaPixels(CaptureQaFrame(window));
                    hits.AddRange(LayoutLint.Run(window, pixels, name, width, tv: name == "tv"));
                    window.Close();
                }
            }

            Ui.ApplyTheme(Avalonia.Application.Current!, ThemeChoice.Dark);
        }, CancellationToken.None);

        var fresh = QaBaseline.Compare("layout", hits.Select(h => (h.Key, h.ToString())).ToList(), LayoutLint.SuggestOwner,
            "Layout lint (C2, V115-QA4) over " + QaScreens.Length + " screens x " + QaSizes.Length + " widths, Dark");
        Assert.True(fresh.Count == 0, "New layout lint hits (see test-results/layout-lint.txt):\n" + string.Join("\n", fresh));
    }

    [Fact]
    public async Task QaLayoutLintCatchesEachRuleOnASyntheticWindow()
    {
        List<LayoutHit> hits = [];
        await Session.Dispatch(() =>
        {
            var tight = new TextBlock { Text = "A label far too long for its box", Width = 40, TextWrapping = TextWrapping.NoWrap };
            var trimmed = new TextBlock { Text = "Pocket Monsters Crystal Version", Width = 60, TextTrimming = TextTrimming.CharacterEllipsis };
            var row = new StackPanel
            {
                Name = "Row", Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(24),
                Children =
                {
                    new Button { Content = "Tall", Height = 48 },
                    new Button { Content = "Short", Height = 36, Margin = new Thickness(4, 0, 0, 0) },
                    new Button { Content = "x", Width = 20, Height = 20, Padding = new Thickness(0) },
                },
            };
            var label = new Border
            {
                Background = Brushes.DarkSlateGray, Height = 40, Width = 120,
                Child = new TextBlock { Text = "High", VerticalAlignment = VerticalAlignment.Top, Foreground = Brushes.White, FontSize = 14 },
            };
            var stack = new StackPanel
            {
                Name = "Stack", Margin = new Thickness(24, 0), Spacing = 4,
                Children = { tight, trimmed, label, new Border { Height = 20, Background = Brushes.Gray, Margin = new Thickness(0, -12, 0, 0) } },
            };
            var outside = new Border { Name = "Outside", Width = 32, Height = 12, Background = Brushes.Gray };
            Canvas.SetLeft(outside, -8);
            var clipper = new Canvas { Width = 40, Height = 20, ClipToBounds = true, Children = { outside } };
            var scaled = new Viewbox { Width = 100, Height = 52, Margin = new Thickness(0, 6, 0, 0), Child = new Border { Name = "Scaled", Width = 400, Height = 200, Background = Brushes.Gray } };
            var page = new ScrollViewer
            {
                Name = "PageScroll", Height = 60,
                Content = new Border { Width = 1400, Height = 40, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Gray },
            };
            var root = new StackPanel { Children = { row, stack, clipper, scaled, page } };
            var window = new Window { Width = 1500, Height = 500, Content = root };
            window.Show();
            var pixels = new QaPixels(CaptureQaFrame(window));
            hits = LayoutLint.Run(window, pixels, "synthetic", 1500, tv: false);
            window.Close();
        }, CancellationToken.None);

        var rules = hits.Select(h => h.Rule).Distinct().Order(StringComparer.Ordinal).ToList();
        foreach (var rule in new[] { "centring", "clip-out", "clipped", "grid", "max-width", "overlap", "row-gaps", "rows", "target", "text-centre", "trimmed" })
            Assert.Contains(rule, rules);
        Assert.DoesNotContain(hits, h => h.Rule == "clip-out" && !h.Path.Contains("Outside", StringComparison.Ordinal));
    }
}

/// <summary>One layout lint hit: <see cref="Key"/> is what the baseline lists (the width and the measured value are report-only).</summary>
internal sealed record LayoutHit(string Screen, int Width, string Rule, string Path, string Measured, string Expected)
{
    public string Key => $"{Screen}|{Rule}|{Path}";

    public override string ToString() => $"{Screen}-{Width} · {Path} · {Rule} · {Measured} · {Expected}";
}

/// <summary>The rendered frame as BGRA bytes, for checks that need the ink (text centring, page centring, states).</summary>
internal sealed class QaPixels
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Bgra { get; }

    public QaPixels(int width, int height, byte[] bgra)
    {
        Width = width;
        Height = height;
        Bgra = bgra;
    }

    public QaPixels(Bitmap bitmap)
    {
        Width = bitmap.PixelSize.Width;
        Height = bitmap.PixelSize.Height;
        Bgra = new byte[Width * Height * 4];
        var pin = GCHandle.Alloc(Bgra, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(bitmap.PixelSize), pin.AddrOfPinnedObject(), Bgra.Length, Width * 4);
        }
        finally
        {
            pin.Free();
        }

        if (bitmap.Format == PixelFormat.Rgba8888)
        {
            for (var i = 0; i < Bgra.Length; i += 4) (Bgra[i], Bgra[i + 2]) = (Bgra[i + 2], Bgra[i]);
        }
    }

    /// <summary>The pixel as 0xRRGGBB.</summary>
    public int At(int x, int y)
    {
        var i = (y * Width + x) * 4;
        return (Bgra[i + 2] << 16) | (Bgra[i + 1] << 8) | Bgra[i];
    }

    /// <summary>Sum of the three channel differences.</summary>
    public static int Delta(int a, int b) =>
        Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) + Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) + Math.Abs((a & 255) - (b & 255));

    public static string Hex(int rgb) => "#" + rgb.ToString("X6", CultureInfo.InvariantCulture);

    public PixelRect Clamp(Rect r)
    {
        var x0 = Math.Clamp((int)Math.Floor(r.X), 0, Width);
        var y0 = Math.Clamp((int)Math.Floor(r.Y), 0, Height);
        var x1 = Math.Clamp((int)Math.Ceiling(r.Right), 0, Width);
        var y1 = Math.Clamp((int)Math.Ceiling(r.Bottom), 0, Height);
        return new PixelRect(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// <summary>The most common colour in the area (the background under text or content).</summary>
    public int Mode(PixelRect r, int step = 1)
    {
        var counts = new Dictionary<int, int>();
        for (var y = r.Y; y < r.Bottom; y += step)
            for (var x = r.X; x < r.Right; x += step)
            {
                var c = At(x, y);
                counts[c] = counts.GetValueOrDefault(c) + 1;
            }

        return counts.Count == 0 ? 0 : counts.MaxBy(kv => kv.Value).Key;
    }
}

/// <summary>The C2 rules over one shown window. Only app-made controls are checked (TemplatedParent null), so Fluent template parts
/// are judged through the control that owns them.</summary>
internal static class LayoutLint
{
    private const double Tolerance = 0.5;
    private const double PageMaxWidth = 1280; // report section 5: "Content max-width 1280, centred" (the V115-10a token)

    internal static List<LayoutHit> Run(Window window, QaPixels pixels, string screen, int width, bool tv)
    {
        var hits = new List<LayoutHit>();
        // V200-16: the first run covers the whole window, so only what it draws is on screen (the page under it is not judged).
        var root = window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "FirstRunHost" && c.IsEffectivelyVisible) ?? (Visual)window;
        var controls = root.GetVisualDescendants().OfType<Control>()
            .Where(c => c.TemplatedParent is null && c.IsEffectivelyVisible && c.Bounds.Width > 0 && c.Bounds.Height > 0)
            .ToList();
        var paths = NamePaths(controls);
        void Hit(Control c, string rule, string measured, string expected) =>
            hits.Add(new LayoutHit(screen, width, rule, paths[c], measured, expected));

        var grid = new List<(Control C, string Measured, string Expected, string? Styled)>();
        var centre = new List<(Control C, string Measured, string Expected)>();
        foreach (var c in controls)
        {
            Grid(c, (ctl, _, measured, expected, styled) => grid.Add((ctl, measured, expected, styled)));
            if (IsInteractive(c))
            {
                var min = tv ? 48 : 32;
                if (c.Bounds.Width < min - Tolerance || c.Bounds.Height < min - Tolerance)
                    Hit(c, "target", $"{c.Bounds.Width:0.#}x{c.Bounds.Height:0.#}", $">= {min}x{min}");
            }

            if (c is TextBlock tb) Text(tb, width, Hit);
            if (c is Panel panel)
            {
                if (IsRowPanel(panel) && !(panel.GetVisualParent() is Panel outer && IsRowPanel(outer)))
                    Rows(panel, Hit);
                Overlap(panel, paths, Hit);
            }

            ClipOut(c, Hit);
            TextCentre(c, window, pixels, (ctl, _, measured, expected) => centre.Add((ctl, measured, expected)));
        }

        // Repeated items (cover cards, chips, one per game or filter) carry the same off-grid value: one hit per type and value.
        // Off-centre labels are one system-wide fault per control kind (D-11), so they key by kind alone.
        string Kind(Control c) => c.GetType().Name + string.Concat(c.Classes.Where(k => !k.StartsWith(':')).Select(k => "." + k));
        var repeats = grid.Where(g => g.Styled is null).GroupBy(g => (Kind(g.C), g.Measured)).Where(r => r.Count() > 1)
            .Select(r => r.Key).ToHashSet();
        foreach (var g in grid)
            hits.Add(new LayoutHit(screen, width, "grid",
                g.Styled ?? (repeats.Contains((Kind(g.C), g.Measured)) ? $"each>{Kind(g.C)} {g.Measured}" : paths[g.C]), g.Measured, g.Expected));
        var kinds = centre.GroupBy(t => Kind(t.C)).Where(k => k.Count() > 1).Select(k => k.Key).ToHashSet();
        foreach (var t in centre)
            hits.Add(new LayoutHit(screen, width, "text-centre", kinds.Contains(Kind(t.C)) ? $"each>{Kind(t.C)}" : paths[t.C], t.Measured, t.Expected));

        if (width >= 1280 && !tv) Centring(window, pixels, controls, paths, Hit);
        return hits;
    }

    /// <summary>"nearest named ancestor>Type.classes\"label\"" or "Type#Name", made unique within the screen with [n].</summary>
    private static Dictionary<Control, string> NamePaths(List<Control> controls)
    {
        var paths = new Dictionary<Control, string>();
        var seen = new Dictionary<string, int>();
        foreach (var c in controls)
        {
            string own;
            if (!string.IsNullOrEmpty(c.Name))
            {
                own = c.GetType().Name + "#" + c.Name;
            }
            else
            {
                var classes = string.Concat(c.Classes.Where(k => !k.StartsWith(':')).Select(k => "." + k));
                var label = Label(c);
                own = c.GetType().Name + classes + (label is null ? "" : "\"" + label + "\"");
                var anchor = c.GetVisualAncestors().OfType<Control>().FirstOrDefault(a => !string.IsNullOrEmpty(a.Name) && a.TemplatedParent is null);
                if (anchor is not null) own = anchor.Name + ">" + own;
            }

            var n = seen.GetValueOrDefault(own) + 1;
            seen[own] = n;
            paths[c] = n == 1 ? own : $"{own}[{n}]";
        }

        return paths;
    }

    private static string? Label(Control c)
    {
        var text = c switch
        {
            TextBlock t => t.Text,
            ContentControl { Content: string s } => s,
            TextBox t => t.PlaceholderText,
            _ => null,
        };
        text ??= Avalonia.Automation.AutomationProperties.GetName(c);
        text ??= c is Panel ? null : c.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.Text))?.Text;
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Replace('|', '/').Replace('"', '\'');
        return text.Length > 24 ? text[..24] : text;
    }

    internal static bool IsInteractive(Control c) =>
        c is Button or TextBox or ComboBox or Slider or NumericUpDown or ListBoxItem;

    private static bool IsRowPanel(Panel p) =>
        p is StackPanel { Orientation: Orientation.Horizontal } or WrapPanel { Orientation: Orientation.Horizontal };

    private static bool On4(double v) => Math.Abs(v - Math.Round(v / 4) * 4) <= 0.01;

    private static string Fmt(Thickness t) => t.IsUniform ? $"{t.Left:0.##}" : $"{t.Left:0.##},{t.Top:0.##},{t.Right:0.##},{t.Bottom:0.##}";

    private static Rect InWindow(Visual v)
    {
        var top = TopLevel.GetTopLevel(v);
        var p = top is null ? null : v.TranslatePoint(new Point(0, 0), top);
        // Both corners, so content scaled by a Viewbox (the TV screen) is measured at the size it is drawn, not its design size.
        var q = top is null ? null : v.TranslatePoint(new Point(v.Bounds.Width, v.Bounds.Height), top);
        return p is { } a && q is { } b ? new Rect(a, b) : new Rect(p ?? default, v.Bounds.Size);
    }

    /// <summary>Rule 1: margins, paddings, spacings and set sizes on the 4 px grid; interactive heights on the grid. When every
    /// off-grid value comes from a style (not set on the control), the hit is one per screen, type and value ("style>Type value"),
    /// so a theme fix clears one baseline line instead of hundreds.</summary>
    private static void Grid(Control c, Action<Control, string, string, string, string?> hit)
    {
        var bad = new List<string>();
        var local = false;
        void Bad(string text, AvaloniaProperty? property)
        {
            bad.Add(text);
            local |= property is null || c.GetDiagnostic(property).Priority <= BindingPriority.LocalValue;
        }

        void Th(string name, Thickness t, AvaloniaProperty property)
        {
            if (!On4(t.Left) || !On4(t.Top) || !On4(t.Right) || !On4(t.Bottom)) Bad($"{name} {Fmt(t)}", property);
        }

        Th("Margin", c.Margin, Layoutable.MarginProperty);
        switch (c)
        {
            case Decorator d: Th("Padding", d.Padding, Decorator.PaddingProperty); break;
            case Avalonia.Controls.Primitives.TemplatedControl t: Th("Padding", t.Padding, Avalonia.Controls.Primitives.TemplatedControl.PaddingProperty); break;
            case TextBlock tb: Th("Padding", tb.Padding, TextBlock.PaddingProperty); break;
        }

        if (c is StackPanel { Spacing: var s } && !On4(s)) Bad($"Spacing {s:0.##}", StackPanel.SpacingProperty);
        if (c is not TextBlock)
        {
            if (!double.IsNaN(c.Width) && !On4(c.Width)) Bad($"Width {c.Width:0.##}", Layoutable.WidthProperty);
            if (!double.IsNaN(c.Height) && !On4(c.Height)) Bad($"Height {c.Height:0.##}", Layoutable.HeightProperty);
            if (IsInteractive(c) && Math.Abs(c.Bounds.Height - Math.Round(c.Bounds.Height / 4) * 4) > Tolerance)
                Bad($"height {c.Bounds.Height:0.#}", null);
        }

        if (bad.Count == 0) return;
        var measured = string.Join("; ", bad);
        hit(c, "grid", measured, "multiples of 4", local ? null : $"style>{c.GetType().Name} {measured}");
    }

    /// <summary>Rule 4 (text): untrimmed one-line text wider or taller than its box; trimming that fires at 1500.</summary>
    private static void Text(TextBlock tb, int width, Action<Control, string, string, string> hit)
    {
        if (string.IsNullOrEmpty(tb.Text)) return;
        var layout = tb.TextLayout;
        var room = tb.Bounds.Size.Deflate(tb.Padding);
        if (tb.TextTrimming == TextTrimming.None)
        {
            if (tb.TextWrapping == TextWrapping.NoWrap && layout.Width > room.Width + Tolerance)
                hit(tb, "clipped", $"text {layout.Width:0.#} wide in {room.Width:0.#}", "fits");
            else if (layout.Height > room.Height + Tolerance)
                hit(tb, "clipped", $"text {layout.Height:0.#} tall in {room.Height:0.#}", "fits");
        }
        else if (width >= 1500 && layout.TextLines.Any(l => l.HasCollapsed))
        {
            hit(tb, "trimmed", "ellipsis at 1500", "whole name at 1500");
        }
    }

    /// <summary>Rule 2: interactive controls sharing one line of a horizontal row have equal heights and equal gaps.</summary>
    private static void Rows(Panel row, Action<Control, string, string, string> hit)
    {
        var items = new List<Control>();
        void Flatten(Panel p)
        {
            foreach (var child in p.Children.Where(k => k.IsVisible && k.Bounds.Width > 0))
            {
                if (child is Panel inner && IsRowPanel(inner)) Flatten(inner);
                else items.Add(child);
            }
        }

        Flatten(row);
        var placed = items.Select(i => (Control: i, Rect: InWindow(i))).OrderBy(i => i.Rect.Y).ToList();
        var lines = new List<List<(Control Control, Rect Rect)>>();
        foreach (var item in placed)
        {
            var line = lines.FirstOrDefault(l => Overlaps(l[0].Rect, item.Rect));
            if (line is null) lines.Add([item]);
            else line.Add(item);
        }

        foreach (var line in lines)
        {
            var ordered = line.OrderBy(i => i.Rect.X).ToList();
            var heights = ordered.Where(i => IsInteractive(i.Control)).Select(i => i.Rect.Height).ToList();
            // The TV row's picked card is taller than the rest on purpose (focus is the product on a TV).
            if (heights.Count > 1 && heights.Max() - heights.Min() > Tolerance && row.Name != "TvCards")
                hit(row, "rows", "heights " + string.Join("/", heights.Select(h => h.ToString("0.#", CultureInfo.InvariantCulture))), "equal");
            var gaps = new List<double>();
            for (var i = 1; i < ordered.Count; i++)
                if (IsInteractive(ordered[i - 1].Control) && IsInteractive(ordered[i].Control))
                    gaps.Add(ordered[i].Rect.X - ordered[i - 1].Rect.Right);
            // LF2-7: the TV row's picked card is scaled 1.06 about its floor, so its drawn edges eat into the (equal, 24 px) layout gaps on purpose.
            if (gaps.Count > 1 && gaps.Max() - gaps.Min() > Tolerance && row.Name != "TvCards")
                hit(row, "row-gaps", "gaps " + string.Join("/", gaps.Select(g => g.ToString("0.#", CultureInfo.InvariantCulture))), "equal");
        }

        static bool Overlaps(Rect a, Rect b)
        {
            var shared = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
            return shared >= 0.5 * Math.Min(a.Height, b.Height);
        }
    }

    /// <summary>Rule 4 (overlap): siblings that stack or flow must not intersect; in a Grid only children of different cells.</summary>
    private static void Overlap(Panel panel, Dictionary<Control, string> paths, Action<Control, string, string, string> hit)
    {
        if (panel is not (StackPanel or WrapPanel or DockPanel or Avalonia.Controls.Grid)) return;
        var kids = panel.Children.Where(k => k.IsVisible && k.Bounds.Width > 0 && k.Bounds.Height > 0 && paths.ContainsKey(k)).ToList();
        for (var i = 0; i < kids.Count; i++)
            for (var j = i + 1; j < kids.Count; j++)
            {
                if (panel is Avalonia.Controls.Grid && SameCell(kids[i], kids[j])) continue;
                var x = kids[i].Bounds.Intersect(kids[j].Bounds);
                if (x.Width > Tolerance && x.Height > Tolerance)
                    hit(kids[j], "overlap", $"{x.Width:0.#}x{x.Height:0.#} over {paths[kids[i]]}", "no overlap");
            }

        static bool SameCell(Control a, Control b)
        {
            static bool Shared(int a0, int an, int b0, int bn) => a0 < b0 + bn && b0 < a0 + an;
            return Shared(Avalonia.Controls.Grid.GetRow(a), Avalonia.Controls.Grid.GetRowSpan(a), Avalonia.Controls.Grid.GetRow(b), Avalonia.Controls.Grid.GetRowSpan(b))
                && Shared(Avalonia.Controls.Grid.GetColumn(a), Avalonia.Controls.Grid.GetColumnSpan(a), Avalonia.Controls.Grid.GetColumn(b), Avalonia.Controls.Grid.GetColumnSpan(b));
        }
    }

    /// <summary>Rule 4 (clip-out): a control that sticks out of a parent that clips (scroll presenters excepted).</summary>
    private static void ClipOut(Control c, Action<Control, string, string, string> hit)
    {
        // A Viewbox scales its child down (the TV view is laid out at 1920x1080), so unscaled bounds overflow by design.
        if (c.GetVisualParent() is not Visual { ClipToBounds: true } parent || parent is ScrollContentPresenter or TopLevel or Viewbox) return;
        var b = c.Bounds;
        var size = parent.Bounds.Size;
        if (b.X < -Tolerance || b.Y < -Tolerance || b.Right > size.Width + Tolerance || b.Bottom > size.Height + Tolerance)
            hit(c, "clip-out", $"{b.X:0.#},{b.Y:0.#} {b.Width:0.#}x{b.Height:0.#} in {size.Width:0.#}x{size.Height:0.#}", "inside its parent");
    }

    /// <summary>True when no clipping ancestor (a scroll viewport) cuts the control, so its pixels are on the frame.</summary>
    private static bool FullyShown(Control c, Window window)
    {
        var r = InWindow(c);
        if (r.X < 0 || r.Y < 0 || r.Right > window.Bounds.Width || r.Bottom > window.Bounds.Height) return false;
        foreach (var a in c.GetVisualAncestors().OfType<Visual>().Where(a => a.ClipToBounds))
            if (!InWindow(a).Contains(r)) return false;
        return true;
    }

    /// <summary>Rule 3: a one-line label in a button or a filled small Border has its ink centre (cap top to baseline, from the
    /// frame) within 1 px of the box centre (D-11, D-33).</summary>
    private static void TextCentre(Control c, Window window, QaPixels pixels, Action<Control, string, string, string> hit)
    {
        var boxed = c is Button and not (CheckBox or RadioButton or ToggleSwitch)
            || c is Border { Background: not null } b && b.Bounds.Height <= 64;
        if (!boxed || c.Bounds.Height < 16) return;
        var labels = c.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text)).ToList();
        if (labels.Count != 1 || labels[0].TextLayout.TextLines.Count != 1 || labels[0].VerticalAlignment == VerticalAlignment.Stretch && c is Border) return;
        if (labels[0].VerticalAlignment == VerticalAlignment.Bottom) return; // a name pinned to the bottom of a card is the design, not a centring slip
        if (!FullyShown(c, window)) return;
        var tb = labels[0];
        var box = InWindow(c);
        var area = InWindow(tb);
        var scale = tb.Bounds.Height > 0 ? area.Height / tb.Bounds.Height : 1; // the TV Viewbox draws at less than design size; the line metrics are in design px
        var baseline = area.Y + (tb.Padding.Top + tb.TextLayout.TextLines[0].Baseline) * scale;
        var scan = pixels.Clamp(new Rect(area.X, area.Y, area.Width, Math.Max(0, baseline - area.Y)));
        if (scan.Width == 0 || scan.Height == 0) return;
        var bg = pixels.Mode(scan);
        // V200-14 step 2.7: an accent (the e-acute in "Pokémon") rises above the cap top; its letter's columns are left out of the scan, so
        // the ink top is the cap top the rule names (the label "Pokémon" measured 1.2 px high before).
        var marks = new List<(double L, double R)>();
        var text = tb.Text!;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i].ToString().Normalize(System.Text.NormalizationForm.FormD).Length > 1)
            {
                var glyph = tb.TextLayout.HitTestTextPosition(i);
                marks.Add((area.X + (tb.Padding.Left + glyph.X) * scale - 1, area.X + (tb.Padding.Left + glyph.Right) * scale + 1));
            }
        }

        int? inkTop = null;
        for (var y = scan.Y; y < scan.Bottom && inkTop is null; y++)
            for (var x = scan.X; x < scan.Right; x++)
                if (!marks.Exists(m => x >= m.L && x <= m.R) && QaPixels.Delta(pixels.At(x, y), bg) > 96)
                {
                    inkTop = y;
                    break;
                }

        if (inkTop is null) return;
        var off = (inkTop.Value + baseline) / 2 - (box.Y + box.Height / 2);
        if (Math.Abs(off) > 1)
            hit(c, "text-centre", $"ink centre {off:+0.0;-0.0} px ({(off > 0 ? "low" : "high")}) in {box.Height:0.#} box", "within 1 px");
    }

    /// <summary>Rule 6 (1280 wide and up, LF2-2): the page's ink is centred (left and right margins within 8 px) and no wider than the max-width token.</summary>
    private static void Centring(Window window, QaPixels pixels, List<Control> controls, Dictionary<Control, string> paths,
        Action<Control, string, string, string> hit)
    {
        if (controls.FirstOrDefault(c => c.Name == "PageScroll") is not { } page) return;
        var r = InWindow(page);
        var area = pixels.Clamp(new Rect(r.X, r.Y, Math.Max(0, r.Width - 16), r.Height)); // the right 16 px hold the scroll bar
        if (area.Width == 0 || area.Height == 0) return;
        // The ground is read from the page's left gutter, not the whole area: since LF2-1 the object cards (Surface2) can cover most of a
        // page, and the area's commonest colour would then be the card, making the ground at x = 0 look like ink.
        var bg = pixels.Mode(pixels.Clamp(new Rect(r.X, r.Y, 8, r.Height)), 2);
        // Since LF2-1 a settings group is a transparent row whose only right-hand extent is its 1 px divider, so a page of two
        // groups has just 2 ink pixels in the divider's last columns. A horizontal hairline run (>= 200 px, at most 2 px thick, so a
        // tinted zone plate doesn't count) marks its columns as ink.
        var hairline = new bool[area.Width];
        bool Off(int x, int y) => QaPixels.Delta(pixels.At(x, y), bg) > 24;
        for (var y = area.Y + 2; y < area.Bottom - 2; y++)
        {
            var run = 0;
            for (var x = area.X; x <= area.Right; x++)
            {
                if (x < area.Right && Off(x, y) && !Off(x, y - 2) && !Off(x, y + 2)) { run++; continue; }
                if (run >= 200)
                    for (var i = x - run; i < x; i++) hairline[i - area.X] = true;
                run = 0;
            }
        }

        int? first = null, last = null;
        for (var x = area.X; x < area.Right; x++)
        {
            if (hairline[x - area.X])
            {
                first ??= x;
                last = x;
                continue;
            }

            var ink = 0;
            for (var y = area.Y; y < area.Bottom && ink < 3; y++)
                if (QaPixels.Delta(pixels.At(x, y), bg) > 48) ink++;
            if (ink < 3) continue;
            first ??= x;
            last = x;
        }

        if (first is null) return;
        var left = first.Value - r.X;
        var right = r.Right - 1 - last!.Value;
        var content = last.Value - first.Value + 1;
        if (Math.Abs(left - right) > 8)
            hit(page, "centring", $"margins {left:0}/{right:0}", "differ by <= 8");
        if (content > PageMaxWidth)
            hit(page, "max-width", $"content {content} wide", $"<= {PageMaxWidth}");
    }

    /// <summary>Who clears a hit: the audit D-number and V115 task, for the suggested baseline (07-design-qa.md "Baselines").</summary>
    internal static string SuggestOwner(string key)
    {
        var parts = key.Split('|');
        var (screen, rule, path) = (parts[0], parts[1], parts[2]);
        var settings = screen.StartsWith("settings", StringComparison.Ordinal);
        var library = screen is "home" or "library-search";
        return rule switch
        {
            "text-centre" when screen == "tv" => "D-33 V115-12c",
            "text-centre" => "D-11 V115-10a",
            "centring" or "max-width" when library => "D-05 V115-7",
            "centring" or "max-width" => "D-42 V115-11a",
            "rows" or "row-gaps" when library => "D-02 V115-10b",
            "rows" or "row-gaps" when settings => "D-23 V115-13d",
            "target" when screen == "tv" => "D-33 V115-12c",
            "target" => "D-44 V115-10b",
            "grid" when path.Contains("Button", StringComparison.Ordinal) || path.Contains("TextBox", StringComparison.Ordinal) => "D-02 V115-10b",
            "grid" => "D-02 V115-10a",
            "clipped" or "trimmed" when library => "D-04 V115-7",
            "clipped" or "trimmed" or "overlap" when settings => "D-43 V115-13d",
            _ => screen switch
            {
                "first-run" => "D-35 V115-12a",
                "home" or "library-search" => "D-01 V115-12a",
                "game" or "game-connect" => "D-08 V115-12b",
                "pokemon" => "D-12 V115-13a",
                "event-gallery" or "transfer" => "D-15 V115-13a",
                "tools" => "D-17 V115-13c",
                "tv" => "D-33 V115-12c",
                _ when settings => "D-21 V115-13d",
                _ => "D-45 V115-10b",
            },
        };
    }
}

/// <summary>Baseline handling shared by the C2 and C7 checks: QaBaselines/&lt;check&gt;.txt lists "key|owner" lines; hits not listed fail.
/// Writes test-results/&lt;report&gt;.txt with NEW, CLEARED, the full list, and a suggested baseline for the clearing tasks.</summary>
internal static class QaBaseline
{
    internal static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("repo root (Tallgrass.sln) not found");
    }

    /// <summary>Returns the keys that are not baselined. <paramref name="check"/> names the baseline (layout, states) and the report
    /// (layout-lint, states).</summary>
    internal static List<string> Compare(string check, List<(string Key, string Line)> hits, Func<string, string> owner, string title)
    {
        var root = RepoRoot();
        var file = Path.Combine(root, "tests", "Tallgrass.App.Tests", "QaBaselines", check + ".txt");
        var baseline = File.Exists(file)
            ? File.ReadAllLines(file).Where(l => l.Trim().Length > 0 && !l.StartsWith('#'))
                .Select(l => { var i = l.LastIndexOf('|'); return (Key: l[..i], Owner: l[(i + 1)..].Trim()); }).ToList()
            : [];
        var keys = hits.Select(h => h.Key).Distinct().Order(StringComparer.Ordinal).ToList();
        var allowed = baseline.Select(b => b.Key).ToHashSet();
        var fresh = keys.Where(k => !allowed.Contains(k)).ToList();
        var gone = baseline.Where(b => !keys.Contains(b.Key)).Select(b => b.Key).ToList();

        var report = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        report.AppendLine(inv, $"{title}: {hits.Count} hits, {keys.Count} distinct, {baseline.Count} baselined, {fresh.Count} new, {gone.Count} cleared");
        foreach (var rule in keys.GroupBy(k => k.Split('|')[1]).OrderBy(g => g.Key, StringComparer.Ordinal))
            report.AppendLine(inv, $"  {rule.Key}: {rule.Count()}");
        report.AppendLine("NEW (fix it, or baseline it with a reason in the commit message):");
        foreach (var f in fresh) report.AppendLine("  " + f + "|" + owner(f));
        report.AppendLine(inv, $"CLEARED (delete these lines from QaBaselines/{check}.txt; the baseline may only shrink):");
        foreach (var g in gone) report.AppendLine("  " + g);
        report.AppendLine("ALL HITS (screen-width · path · rule · measured · expected):");
        foreach (var h in hits.Select(h => h.Line).Distinct()) report.AppendLine("  " + h);
        var dir = Directory.CreateDirectory(Path.Combine(root, "test-results")).FullName;
        var name = check == "layout" ? "layout-lint" : check;
        File.WriteAllText(Path.Combine(dir, name + ".txt"), report.ToString());
        File.WriteAllLines(Path.Combine(dir, name + "-suggested-baseline.txt"), keys.Select(k => k + "|" + owner(k)));
        return fresh;
    }
}
