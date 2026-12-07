using Xunit;

namespace Tallgrass.Core.Tests;

public class PausePanelLayoutTests
{
    // GBA 3x, 720p, 1080p, 4K-ish: the side card (640 px wide and up). Narrower windows get the LF3-4 sheet, tested below.
    public static TheoryData<int, int> Windows => new()
    {
        { 720, 480 }, { 1280, 720 }, { 1920, 1080 }, { 3200, 1800 },
    };

    // GB 3x, DS 2x (512x768 portrait), a small DS window, a tiny window.
    public static TheoryData<int, int> NarrowWindows => new()
    {
        { 480, 432 }, { 512, 768 }, { 400, 600 }, { 320, 288 },
    };

    [Theory]
    [MemberData(nameof(Windows))]
    public void CardSitsInsideTheWindowWithAMarginOnEverySide(int w, int h)
    {
        var l = PausePanelLayout.For(w, h, rowCount: 12, selected: 0);
        var margin = PausePanelLayout.MarginFor(l.Unit);

        Assert.True(l.Card.X >= margin - 0.01f, $"left {l.Card.X}");
        Assert.True(l.Card.Y >= margin - 0.01f, $"top {l.Card.Y}");
        Assert.Equal(w - margin, l.Card.Right, 1);
        Assert.True(l.Card.Bottom <= h - margin + 0.01f, $"bottom {l.Card.Bottom}");
    }

    [Theory]
    [InlineData(768, 672)]
    [InlineData(1920, 1080)]
    public void AShortMenuHugsItsContentAndCentresVertically(int w, int h)
    {
        var l = PausePanelLayout.For(w, h, rowCount: 7, selected: 0);

        Assert.NotNull(l.Slots);
        Assert.True(l.Card.H < h - (2 * PausePanelLayout.MarginFor(l.Unit)), $"card {l.Card.H} fills the window");
        Assert.True(Math.Abs(h - l.Card.Bottom - l.Card.Y) <= 1, $"top {l.Card.Y}, bottom gap {h - l.Card.Bottom}");
        Assert.True(l.Slots!.Value.Y - l.Rows.Bottom <= 13 * l.Unit + 1, $"void between rows and slots: {l.Slots.Value.Y - l.Rows.Bottom}");
    }

    [Fact]
    public void AMenuTallerThanTheWindowStillFillsItBetweenTheMargins()
    {
        var l = PausePanelLayout.For(720, 480, rowCount: 20, selected: 0);
        var margin = PausePanelLayout.MarginFor(l.Unit);

        // scrolling rows fill the card to within one row pitch
        Assert.True(l.VisibleRows < 20);
        Assert.True(l.Card.H >= 480 - (2 * margin) - l.RowPitch, $"card {l.Card.H}");
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void HeaderRowsSlotsAndFooterStayInsideTheCardWithoutOverlapping(int w, int h)
    {
        foreach (var rows in new[] { 8, 12, 20 })
        {
            var l = PausePanelLayout.For(w, h, rows, selected: rows - 1);

            Assert.True(l.Card.Contains(l.Header));
            Assert.True(l.Card.Contains(l.Rows), $"{w}x{h} {rows} rows: {l.Rows} outside {l.Card}");
            Assert.True(l.Card.Contains(l.Footer));
            Assert.True(l.Header.Bottom <= l.Rows.Y);
            var below = l.Slots ?? l.Footer;
            Assert.True(l.Rows.Bottom <= below.Y + 0.01f, $"{w}x{h} {rows} rows: rows end {l.Rows.Bottom} past {below.Y}");
            if (l.Slots is { } slots)
            {
                Assert.True(l.Card.Contains(slots));
                Assert.True(slots.Bottom <= l.Footer.Y);
                Assert.True((PauseMenu.StripCells * l.SlotWidth) + ((PauseMenu.StripCells - 1) * l.SlotGap) <= slots.W + 0.01f);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void NoTextIsSmallerThanTwelvePixelsAndRowsFitTheirText(int w, int h)
    {
        var l = PausePanelLayout.For(w, h, 12, 0);

        Assert.True(l.SmallPx >= 12);
        Assert.True(l.BodyPx >= 13);
        Assert.True(l.TitlePx >= 17);
        Assert.True(l.RowHeight >= l.BodyPx * 1.3f, $"{w}x{h}: row {l.RowHeight} for {l.BodyPx} px text");
    }

    [Fact]
    public void ABigWindowShowsEveryRowAndTheSlotStrip()
    {
        var l = PausePanelLayout.For(1280, 720, 9, 3);
        var helpers = PausePanelLayout.For(1280, 720, 12, 3);

        Assert.Equal(9, l.VisibleRows);
        Assert.Equal(0, l.FirstRow);
        Assert.NotNull(l.Slots);
        Assert.True(l.SlotThumbHeight >= 40);
        Assert.Equal(12, helpers.VisibleRows);
    }

    /// <summary>V200-24 (24b): the strip of 6 cells (Quick and a page of 5) keeps today's row counts: 10 rows still show the strip
    /// at 640x540 and at 150 % and 200 % (960x810, 1280x1080).</summary>
    [Fact]
    public void TheStripKeepsTodaysRowCounts()
    {
        foreach (var (w, h) in new[] { (640, 540), (960, 810), (1280, 1080) })
        {
            var l = PausePanelLayout.For(w, h, 10, 0, PauseMenu.StripCells);
            Assert.True(l.Slots is not null, $"{w}x{h}: 10 rows dropped the strip");
            Assert.Equal(10, l.VisibleRows);
        }

        Assert.NotNull(PausePanelLayout.For(640, 432, 8, 0, PauseMenu.StripCells).Slots);
        Assert.Null(PausePanelLayout.For(640, 432, 10, 0, PauseMenu.StripCells).Slots);
    }

    /// <summary>V200-24 (24b review): a menu that scrolls even without the strip (Emerald's 17 rows at 100, 150 and 200 %) keeps
    /// the strip: dropping it only showed two more rows of a list that scrolls anyway. The scrolling rows fill their room, so no
    /// empty band is left above the strip.</summary>
    [Fact]
    public void AMenuThatScrollsAnywayKeepsTheStrip()
    {
        foreach (var (w, h) in new[] { (640, 540), (960, 810), (1280, 1080) })
        {
            var l = PausePanelLayout.For(w, h, 17, 1, PauseMenu.StripCells);

            Assert.True(l.Slots is not null, $"{w}x{h}: 17 rows dropped the strip");
            Assert.True(l.VisibleRows is >= PausePanelLayout.MinRowsBesideStrip and < 17, $"{w}x{h}: visible {l.VisibleRows}");
            Assert.True(l.Rows.Bottom <= l.Slots!.Value.Y + 0.01f, $"{w}x{h}: rows end {l.Rows.Bottom} past {l.Slots.Value.Y}");
            Assert.True(l.Slots.Value.Y - l.Rows.Bottom <= (13 * l.Unit) + 1, $"{w}x{h}: void above the strip {l.Slots.Value.Y - l.Rows.Bottom}");
        }
    }

    [Fact]
    public void AShortWindowDropsTheSlotsBeforeItScrollsTheRows()
    {
        var classic = PausePanelLayout.For(640, 432, 8, 0);
        var l = PausePanelLayout.For(640, 432, 10, 0);

        Assert.NotNull(classic.Slots);
        Assert.Null(l.Slots);
        Assert.Equal(10, l.VisibleRows);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(19)]
    public void TooManyRowsScrollAWindowThatAlwaysHoldsTheSelection(int selected)
    {
        var l = PausePanelLayout.For(480, 432, 20, selected);

        Assert.True(l.VisibleRows < 20);
        Assert.InRange(selected, l.FirstRow, l.FirstRow + l.VisibleRows - 1);
        Assert.True(l.FirstRow + l.VisibleRows <= 20);
    }

    [Fact]
    public void ThePortraitDsWindowKeepsTheCardBelowTheTopEdge()
    {
        // D-39: Platinum's menu lines ran into the title bar; the card now starts a margin below the client top.
        var l = PausePanelLayout.For(720, 768, 14, 0);

        Assert.True(l.Card.Y >= 12);
        Assert.True(l.Header.Y >= l.Card.Y + 12);
    }

    /// <summary>LF3-4 (audit item 17): below 640 px wide the menu is a bottom sheet, 14/16 px text, 44 px+ rows, save slots 52 px+.</summary>
    [Theory]
    [MemberData(nameof(NarrowWindows))]
    public void BelowSixHundredFortyTheMenuIsABottomSheet(int w, int h)
    {
        var l = PausePanelLayout.For(w, h, rowCount: 8, selected: 0);
        var margin = PausePanelLayout.MarginFor(l.Unit);

        Assert.True(PausePanelLayout.IsCompact(w));
        Assert.True(l.Card.W <= PausePanelLayout.CompactSheetMaxWidth);
        Assert.True(l.Card.X >= margin - 0.01f && l.Card.Right <= w - margin + 0.01f, $"card {l.Card}");
        Assert.True(Math.Abs((w - l.Card.Right) - l.Card.X) <= 1, "centred across the window");
        Assert.True(l.Card.Bottom <= h - margin + 0.01f && l.Card.Bottom >= h - margin - 1, $"sheet sits on the bottom edge: {l.Card.Bottom}");
        var dense = PausePanelLayout.IsDense(w, h);
        Assert.True(l.SmallPx >= (dense ? 12 : 14) && l.BodyPx >= (dense ? 14 : 16), $"text {l.SmallPx}/{l.BodyPx}");
        Assert.True(l.RowPitch >= (dense ? 30 : 44), $"pitch {l.RowPitch}");
        Assert.True(l.RowHeight >= (dense ? 26 : 40), $"row {l.RowHeight}");
        Assert.True(l.Card.Contains(l.Rows) && l.Card.Contains(l.Footer));
        if (l.Slots is not null)
        {
            Assert.True(l.SlotWidth >= 52, $"slot {l.SlotWidth}");
            Assert.True(l.Card.Contains(l.Slots.Value));
        }
    }

    /// <summary>V123-5c (problem 9): a GBA at 2x (498x367) used to show two rows; the dense step shows at least five and keeps the selection in view.</summary>
    [Theory]
    [InlineData(498, 367)]
    [InlineData(530, 495)]
    public void ASmallPlayerWindowShowsMoreRowsAndScrolls(int w, int h)
    {
        var l = PausePanelLayout.For(w, h, rowCount: 14, selected: 12);

        Assert.InRange(12, l.FirstRow, l.FirstRow + l.VisibleRows - 1);
        Assert.True(l.Card.Contains(l.Rows) && l.Card.Contains(l.Footer));
        if (PausePanelLayout.IsDense(w, h))
        {
            Assert.True(l.VisibleRows >= 5, $"visible {l.VisibleRows}");
            Assert.True(l.SmallPx >= 12 && l.BodyPx >= 14);
        }
        else
        {
            Assert.True(l.VisibleRows >= 5, $"visible {l.VisibleRows}");
        }
    }

    [Fact]
    public void DenseOnlyBelowFourEightyHighAndNarrowerThanSixForty()
    {
        Assert.True(PausePanelLayout.IsDense(498, 367));
        Assert.False(PausePanelLayout.IsDense(498, 480));
        Assert.False(PausePanelLayout.IsDense(1280, 367));
    }

    [Fact]
    public void ASheetKeepsFiftyTwoPixelSlotsOnASmallDsWindowAndScrollsWhenTheRowsDoNotFit()
    {
        // V200-24 (24b): 6 cards of 52 px need a sheet 410 px wide; a narrower one drops the strip (plan V200-24, pause strip
        // paragraph: accepted; the Save/Load rows still name the slot) instead of shrinking the cards below 52 px.
        var ds = PausePanelLayout.For(410, 600, rowCount: 6, selected: 0);
        Assert.NotNull(ds.Slots);
        Assert.True(ds.SlotWidth >= 52);
        var narrow = PausePanelLayout.For(400, 600, rowCount: 6, selected: 0);
        Assert.True(narrow.Slots is null || narrow.SlotWidth >= 52);

        var scroll = PausePanelLayout.For(400, 480, rowCount: 14, selected: 10);
        Assert.True(scroll.VisibleRows < 14);
        Assert.True(scroll.FirstRow > 0 && scroll.FirstRow + scroll.VisibleRows >= 11, "selection stays in view");
        Assert.True(scroll.RowPitch >= 44);
    }

    [Fact]
    public void ControlsPageIsAFullWidthSheetBelowSixHundredForty()
    {
        var c = PausePanelLayout.ControlsFor(500, 760, 5000, 14);

        Assert.True(c.Card.W <= PausePanelLayout.CompactSheetMaxWidth);
        Assert.True(c.Card.X >= 16 - 0.01f && c.Card.Right <= 500 - 16 + 0.01f);
        Assert.True(c.SmallPx >= 14 && c.BodyPx >= 16);
        Assert.True(c.Pitch >= 36 && c.Pitch * 14 <= c.Card.H);
    }

    [Theory]
    [InlineData(512, 460, 15)]
    [InlineData(480, 432, 15)]
    [InlineData(560, 560, 15)]
    [InlineData(500, 760, 15)]
    [InlineData(620, 400, 15)]
    [InlineData(498, 367, 15)]
    public void CompactControlsSheetKeepsEveryLineReachable(int w, int h, int lines)
    {
        var c = PausePanelLayout.ControlsFor(w, h, 0, lines);
        var r = PausePanelLayout.ControlsSheetRows(c.Card, c.Pad, c.TitlePx, c.SmallPx, c.BodyPx, lines);

        Assert.True(r.Top + (r.Pitch * lines) <= c.Card.Bottom - c.Pad + 0.01f, "all lines inside the card");
        Assert.True(r.Pitch >= (r.TwoLine ? 36 : 17));
        Assert.True(c.SmallPx >= 12);
        if (r.Notes)
        {
            Assert.True(r.Top + (r.Pitch * lines) + (c.SmallPx * 3.4f) <= c.Card.Bottom - c.Pad + 0.01f);
        }
    }

    /// <summary>V200-23b review: a two-line row (action, then the key chip under it) needs its band to hold both lines plus a 3 px
    /// margin above and below; at 608x540 the 12-line legend drew them in 36 px bands, so each chip sat on the next row's label.</summary>
    [Theory]
    [InlineData(608, 540, 12)]
    [InlineData(608, 540, 15)]
    [InlineData(560, 760, 12)]
    [InlineData(500, 760, 15)]
    [InlineData(620, 900, 12)]
    public void CompactControlsSheetTwoLineRowsHoldBothLines(int w, int h, int lines)
    {
        var c = PausePanelLayout.ControlsFor(w, h, 0, lines);
        var r = PausePanelLayout.ControlsSheetRows(c.Card, c.Pad, c.TitlePx, c.SmallPx, c.BodyPx, lines);
        var twoLineContent = (c.BodyPx * 1.2f) + 1f + (c.SmallPx * 1.4f);

        Assert.True(!r.TwoLine || r.Pitch >= twoLineContent + 6f, $"pitch {r.Pitch} holds {twoLineContent} + 6");
        Assert.True(r.Top + (r.Pitch * lines) <= c.Card.Bottom - c.Pad + 0.01f, "all lines inside the card");
        Assert.True(r.Pitch >= (r.TwoLine ? twoLineContent + 6f : c.SmallPx * 1.35f));
    }

    /// <summary>V200-23b review: one-line rows at 608x540 (inner 384 px) put the keys after the widest action; the Menu row's keys
    /// ("Esc" chip and "Guide, or hold Start + Select", about 230 px) were cut at a fixed 45 % action column.</summary>
    [Theory]
    [InlineData(384, 159, 139, 230, true)]
    [InlineData(384, 120, 105, 200, false)]
    [InlineData(500, 159, 139, 230, false)]
    public void CompactControlsSheetColumnsFitTheWidestKeys(float innerW, float actionBodyW, float actionSmallW, float keysW, bool small)
    {
        var (smallAction, keysX) = PausePanelLayout.ControlsSheetColumns(innerW, actionBodyW, actionSmallW, keysW);

        Assert.Equal(small, smallAction);
        Assert.True(keysX + keysW <= innerW, $"keys end at {keysX + keysW}, inner {innerW}");
        Assert.True(keysX >= (smallAction ? actionSmallW : actionBodyW) + 8, "the widest action keeps a gap before the keys");
    }

    [Fact]
    public void CompactControlsSheetColumnsCutTheKeysOnlyWhenNothingFits()
    {
        var (smallAction, keysX) = PausePanelLayout.ControlsSheetColumns(300, 200, 180, 250);

        Assert.True(smallAction);
        Assert.Equal(300 * 0.45f, keysX, 1);
    }

    [Fact]
    public void ControlsCardIsAsWideAsItsTextUpToNinetyPercent()
    {
        var narrow = PausePanelLayout.ControlsFor(1280, 720, 400, 14);
        var wide = PausePanelLayout.ControlsFor(1280, 720, 5000, 14);

        Assert.True(narrow.Card.W < wide.Card.W);
        Assert.True(wide.Card.W <= 1280 * 0.9f);
        Assert.True(wide.Card.X >= 0);
        Assert.True(narrow.Pitch * 14 <= narrow.Card.H);
        Assert.True(narrow.SmallPx >= 12);
    }
}
