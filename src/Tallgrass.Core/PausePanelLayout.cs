namespace Tallgrass.Core;

/// <summary>A rectangle in window pixels.</summary>
public readonly record struct PanelRect(float X, float Y, float W, float H)
{
    public float Right => X + W;

    public float Bottom => Y + H;

    public bool Contains(PanelRect inner) =>
        inner.X >= X - 0.01f && inner.Y >= Y - 0.01f && inner.Right <= Right + 0.01f && inner.Bottom <= Bottom + 0.01f;
}

/// <summary>
/// Task V115-13f (board HubQuick, fixes D-38/D-39): where everything in the Player's pause menu goes, in physical window pixels.
/// One unit u scales with the window (u = 1 at 640x540) and is clamped so the text never drops under 12 px. The card is inset from
/// the window by a margin on every side (nothing touches the title bar or the edges), right-aligned so the game stays visible on
/// the left, and holds top to bottom: header (title, chip, system line), the menu rows as pills, the five slot cards in one line
/// with an info line under them, and the footer (hint line and key chips). When the rows do not fit, the slots go first, then the
/// rows scroll in a window around the selection. Pure maths so it is unit-tested; the Player only measures and draws.
/// </summary>
public sealed record PausePanelLayout(
    float Unit,
    PanelRect Card,
    float Pad,
    float Radius,
    int SmallPx,
    int BodyPx,
    int TitlePx,
    PanelRect Header,
    PanelRect Rows,
    float RowPitch,
    float RowHeight,
    int FirstRow,
    int VisibleRows,
    PanelRect? Slots,
    float SlotWidth,
    float SlotGap,
    float SlotThumbHeight,
    PanelRect Footer)
{
    public const int MinTextPx = 12;

    /// <summary>LF3-4: a window narrower than this gets the sheet layout (audit item 17).</summary>
    public const int CompactBelowWidth = 640;

    /// <summary>LF3-4 sheet sizes: text no smaller than 14 px, rows 44-48 px, save slots at least 52 px wide, the sheet at most 420 px wide.</summary>
    public const int CompactSmallPx = 14;

    public const int CompactBodyPx = 16;

    public const float CompactRowPitchMin = 44;

    public const float CompactSlotMinWidth = 52;

    public const float CompactSheetMaxWidth = 420;

    /// <summary>V123-5c (problem 9): a compact window shorter than this gets the dense step: 12/14 px text, 30-36 px rows, tighter
    /// padding, so a GBA at 2x (498x367) shows six rows instead of two.</summary>
    public const int DenseBelowHeight = 480;

    public const int DenseSmallPx = 12;

    public const int DenseBodyPx = 14;

    public const float DenseRowPitchMin = 30;

    /// <summary>V200-24 (24b review): a menu that scrolls even without the slot strip keeps the strip while at least this many rows
    /// still show beside it.</summary>
    public const int MinRowsBesideStrip = 5;

    public static bool IsCompact(int windowW) => windowW < CompactBelowWidth;

    public static bool IsDense(int windowW, int windowH) => IsCompact(windowW) && windowH < DenseBelowHeight;

    /// <summary>The window unit: 1 at 640x540, clamped to 0.75..2.5.</summary>
    public static float UnitFor(int windowW, int windowH) => Math.Clamp(Math.Min(windowH / 540f, windowW / 640f), 0.75f, 2.5f);

    public static int SmallPxFor(float u) => Math.Max(MinTextPx, (int)MathF.Round(12 * u));

    public static int BodyPxFor(float u) => Math.Max(13, (int)MathF.Round(15 * u));

    public static int TitlePxFor(float u) => Math.Max(17, (int)MathF.Round(22 * u));

    public static float MarginFor(float u) => MathF.Round(16 * u);

    /// <summary>The pause menu for a window, a row count, the selected row and the number of save slots (0 = no slot strip).</summary>
    public static PausePanelLayout For(int windowW, int windowH, int rowCount, int selected, int slotCount = 6)
    {
        var compact = IsCompact(windowW);
        var dense = IsDense(windowW, windowH);
        var u = compact ? 1f : UnitFor(windowW, windowH);
        var margin = MarginFor(u);
        var small = dense ? DenseSmallPx : compact ? CompactSmallPx : SmallPxFor(u);
        var body = dense ? DenseBodyPx : compact ? CompactBodyPx : BodyPxFor(u);
        var title = TitlePxFor(u);
        var pad = MathF.Round((dense ? 12 : 18) * u);
        var cardW = MathF.Floor(Math.Min(compact ? CompactSheetMaxWidth : 360 * u, windowW - (2 * margin)));
        var cardX = compact ? MathF.Round((windowW - cardW) / 2) : windowW - margin - cardW;
        var card = new PanelRect(cardX, margin, cardW, Math.Max(0, windowH - (2 * margin)));
        var innerX = card.X + pad;
        var innerW = card.W - (2 * pad);

        var headerH = MathF.Ceiling((title * 1.35f) + (small * 1.5f));
        var header = new PanelRect(innerX, card.Y + pad, innerW, headerH);
        var gap = MathF.Round((dense ? 8 : 12) * u);
        var footerH = MathF.Ceiling((small * 1.6f) + (small * 2.2f) + (6 * u));
        var footer = new PanelRect(innerX, card.Bottom - pad - footerH, innerW, footerH);

        var slotGap = MathF.Round(6 * u);
        var slotW = slotCount > 0 ? MathF.Floor((innerW - ((slotCount - 1) * slotGap)) / slotCount) : 0;
        var thumbH = MathF.Floor(slotW * 2 / 3);
        var slotsH = MathF.Ceiling(thumbH + (small * 1.7f));

        var rowsTop = header.Bottom + gap;
        var avail = footer.Y - gap - rowsTop;
        var pitchMax = dense ? 36 : compact ? 48 : MathF.Round(36 * u);
        var pitchMin = dense ? DenseRowPitchMin : compact ? CompactRowPitchMin : MathF.Ceiling((body * 1.6f) + 3);
        rowCount = Math.Max(0, rowCount);

        // 1) rows at a pitch between min and max with the slots, 2) without the slots, 3) scroll at the min pitch. V200-24 (24b
        // review): rows that scroll even without the slots keep the slots while MinRowsBesideStrip rows still show beside them.
        var stripRoom = avail - slotsH - gap;
        var withSlots = slotCount > 0 && slotW >= (compact ? CompactSlotMinWidth : 24)
            && (rowCount * pitchMin <= stripRoom || (rowCount * pitchMin > avail && MinRowsBesideStrip * pitchMin <= stripRoom));
        var rowsAvail = withSlots ? stripRoom : avail;
        var pitch = rowCount == 0 ? pitchMax : Math.Clamp(MathF.Floor(rowsAvail / rowCount), pitchMin, pitchMax);
        var visible = rowCount;
        var first = 0;
        if (rowCount * pitch > rowsAvail)
        {
            visible = Math.Max(1, (int)(rowsAvail / pitch));
            first = Math.Clamp(selected - (visible / 2), 0, Math.Max(0, rowCount - visible));
            if (withSlots)
            {
                pitch = Math.Min(pitchMax, MathF.Floor(rowsAvail / visible)); // the scrolling rows fill their room: no band above the strip
            }
        }

        // A menu shorter than the window hugs its content: the card shrinks and centres vertically (no empty void on tall windows);
        // the compact sheet sits on the bottom edge instead.
        var needed = MathF.Ceiling((2 * pad) + headerH + gap + (visible * pitch) + (withSlots ? gap + slotsH : 0) + gap + footerH);
        if (needed < card.H)
        {
            card = card with { Y = compact ? windowH - margin - needed : MathF.Round((windowH - needed) / 2), H = needed };
            header = header with { Y = card.Y + pad };
            rowsTop = header.Bottom + gap;
            footer = footer with { Y = card.Bottom - pad - footerH };
        }

        var rows = new PanelRect(innerX, rowsTop, innerW, visible * pitch);
        var rowH = pitch - MathF.Max(2, MathF.Round(4 * u));
        PanelRect? slots = withSlots ? new PanelRect(innerX, footer.Y - gap - slotsH, innerW, slotsH) : null;

        return new PausePanelLayout(u, card, pad, MathF.Round(20 * u), small, body, title, header, rows, pitch, rowH, first, visible,
            slots, slotW, slotGap, thumbH, footer);
    }

    /// <summary>The Controls page in the same card style: as wide as wantedW (up to 90% of the window), right-aligned, the
    /// line pitch from the space left under the header.</summary>
    public static (PanelRect Card, float Pad, float Pitch, int SmallPx, int BodyPx, int TitlePx) ControlsFor(int windowW, int windowH, float wantedW, int lineCount)
    {
        var compact = IsCompact(windowW);
        var dense = IsDense(windowW, windowH);
        var u = compact ? 1f : UnitFor(windowW, windowH);
        var margin = MarginFor(u);
        var pad = MathF.Round((dense ? 12 : 18) * u);
        var w = compact
            ? MathF.Floor(Math.Min(CompactSheetMaxWidth, windowW - (2 * margin)))
            : MathF.Floor(Math.Min(Math.Max(wantedW + (2 * pad), 300 * u), Math.Min(windowW * 0.9f, windowW - (2 * margin))));
        var card = new PanelRect(compact ? MathF.Round((windowW - w) / 2) : windowW - margin - w, margin, w, Math.Max(0, windowH - (2 * margin)));
        var small = dense ? DenseSmallPx : compact ? CompactSmallPx : SmallPxFor(u);
        var body = dense ? DenseBodyPx : compact ? CompactBodyPx : BodyPxFor(u);
        var title = TitlePxFor(u);
        var top = (title * 1.35f) + (small * 1.8f);
        var bottom = small * 3.6f;
        var avail = card.H - (2 * pad) - top - bottom;
        var pitch = lineCount == 0 ? 0 : Math.Clamp(MathF.Floor(avail / lineCount), compact ? 36 : small * 1.3f, compact ? 48 : body * 2.2f);
        return (card, pad, pitch, small, body, title);
    }

    /// <summary>LF3-4: rows for the compact Controls sheet. Two lines per action (36 px+ rows) while they all fit; otherwise one line per
    /// action at the small size (action left, keys right) so every line stays reachable; the footer notes only when there is room left.
    /// V200-23b review: two-line rows hold both lines (action, then the key chip) with 3 px above and below, or fall back to one line.</summary>
    public static (float Top, float Pitch, bool TwoLine, bool Notes) ControlsSheetRows(PanelRect card, float pad, int titlePx, int smallPx, int bodyPx, int lineCount)
    {
        var top = card.Y + pad + (titlePx * 1.35f) + (smallPx * 0.6f);
        var avail = card.Bottom - pad - top;
        var notesH = smallPx * 3.4f;
        var twoLine = MathF.Floor(avail / Math.Max(1, lineCount)) >= Math.Max(36, MathF.Ceiling(TwoLineRowContentPx(bodyPx, smallPx) + 6f));
        var pitch = twoLine ? MathF.Min(48, MathF.Floor(avail / Math.Max(1, lineCount))) : MathF.Floor(avail / Math.Max(1, lineCount));
        pitch = twoLine ? pitch : Math.Max(pitch, MathF.Ceiling(smallPx * 1.35f));
        return (top, pitch, twoLine, pitch * lineCount <= avail - notesH);
    }

    /// <summary>V200-23b review: the one-line Controls sheet's columns: the keys start 12 px after the widest action (at the body
    /// size while the widest keys still fit, else at the small size); only when nothing fits does the action column stay at 45 %.</summary>
    public static (bool SmallAction, float KeysX) ControlsSheetColumns(float innerW, float actionBodyW, float actionSmallW, float keysW)
    {
        const float gap = 12f;
        if (actionBodyW + gap + keysW <= innerW)
        {
            return (false, MathF.Ceiling(actionBodyW + gap));
        }

        return actionSmallW + gap + keysW <= innerW ? (true, MathF.Ceiling(actionSmallW + gap)) : (true, innerW * 0.45f);
    }

    /// <summary>V200-23b review: the height of a two-line Controls sheet row's ink: the action line, a 1 px gap, the key chip.</summary>
    public static float TwoLineRowContentPx(int bodyPx, int smallPx) => (bodyPx * 1.2f) + 1f + (smallPx * 1.4f);

    /// <summary>V200-32 review: the width a row's value may use: what its name leaves (less the gap), and never under half the row,
    /// so a short name ("Undo") gives its value the room to say what it will take back.</summary>
    public static int ValueRoom(int room, int nameWidth, int gap) => Math.Max(room / 2, room - nameWidth - gap);
}
