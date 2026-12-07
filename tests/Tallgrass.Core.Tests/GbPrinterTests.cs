using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V18-2: the Game Boy Printer protocol, driven the way a game drives it (byte by byte, reply to each byte).</summary>
public class GbPrinterTests
{
    /// <summary>Sends one packet and returns the (alive, status) pair the printer answered on the last two bytes.</summary>
    private static (byte Alive, byte Status) Send(GbPrinter printer, byte command, byte compression, byte[] data, int? badChecksum = null)
    {
        var packet = new List<byte> { 0x88, 0x33, command, compression, (byte)(data.Length & 0xFF), (byte)(data.Length >> 8) };
        packet.AddRange(data);
        var sum = packet.Skip(2).Sum(b => b);
        if (badChecksum is { } wrong)
        {
            sum = wrong;
        }

        packet.Add((byte)(sum & 0xFF));
        packet.Add((byte)(sum >> 8));
        byte alive = 0;
        byte status = 0;
        foreach (var b in packet)
        {
            printer.Exchange(b);
        }

        alive = printer.Exchange(0);
        status = printer.Exchange(0);
        return (alive, status);
    }

    private static byte[] Tiles(int rows, Func<int, byte> fill)
    {
        var bytes = new byte[rows * 640];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = fill(i);
        }

        return bytes;
    }

    private static byte[] PrintArgs(byte sheets = 1, byte margins = 0x13, byte palette = 0xE4, byte exposure = 0x40) => [sheets, margins, palette, exposure];

    [Fact]
    public void InitAnswersAliveAndReadyStatus()
    {
        var printer = new GbPrinter();
        var (alive, status) = Send(printer, GbPrinter.CommandInit, 0, []);
        Assert.Equal(GbPrinter.Alive, alive);
        Assert.Equal(0, status);
    }

    [Fact]
    public void SyncBytesAndHeaderAreAnsweredWithZero()
    {
        var printer = new GbPrinter();
        foreach (var b in new byte[] { 0x88, 0x33, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00 })
        {
            Assert.Equal(0, printer.Exchange(b));
        }
    }

    [Fact]
    public void GarbageBeforeTheMagicIsIgnored()
    {
        var printer = new GbPrinter();
        foreach (var b in new byte[] { 0x00, 0xFF, 0x33, 0x12, 0x88 })
        {
            printer.Exchange(b);
        }

        // the last 0x88 already counts as the first magic byte: finish an INIT with it
        foreach (var b in new byte[] { 0x33, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00 })
        {
            printer.Exchange(b);
        }

        Assert.Equal(GbPrinter.Alive, printer.Exchange(0));
        Assert.Equal(0, printer.Exchange(0));
    }

    [Fact]
    public void WrongChecksumSetsTheErrorBitAndDropsThePacket()
    {
        var printer = new GbPrinter();
        var (_, status) = Send(printer, GbPrinter.CommandData, 0, Tiles(1, i => 0xFF), badChecksum: 0x1234);
        Assert.Equal(GbPrinter.StatusChecksumError, status & GbPrinter.StatusChecksumError);
        Assert.Equal(0, printer.BufferedBytes);
    }

    [Fact]
    public void DataThenPrintMakesAPageWithThePaletteApplied()
    {
        var printer = new GbPrinter();
        GbPrintPage? page = null;
        printer.PagePrinted += p => page = p;
        Send(printer, GbPrinter.CommandInit, 0, []);
        // every tile row byte pair 0xFF,0xFF = colour 3 for all pixels
        var (_, afterData) = Send(printer, GbPrinter.CommandData, 0, Tiles(1, _ => 0xFF));
        Assert.Equal(GbPrinter.StatusUnprocessed, afterData & GbPrinter.StatusUnprocessed);
        Send(printer, GbPrinter.CommandData, 0, []);
        var (_, afterPrint) = Send(printer, GbPrinter.CommandPrint, 0, PrintArgs());
        Assert.NotNull(page);
        Assert.Equal(16, page!.Height);
        Assert.Equal(160 * 16, page.Shades.Length);
        Assert.All(page.Shades, s => Assert.Equal(3, s)); // 0xE4 maps colour 3 to shade 3
        Assert.Equal(1, page.MarginBefore);
        Assert.Equal(3, page.MarginAfter);
        Assert.Equal(GbPrinter.StatusBusy | GbPrinter.StatusPrintRequested, afterPrint);
    }

    [Fact]
    public void PaletteRemapsShades()
    {
        var printer = new GbPrinter();
        GbPrintPage? page = null;
        printer.PagePrinted += p => page = p;
        Send(printer, GbPrinter.CommandData, 0, Tiles(1, _ => 0xFF)); // colour 3 everywhere
        Send(printer, GbPrinter.CommandPrint, 0, PrintArgs(palette: 0x1B)); // 0x1B: colour 3 -> shade 0 (white)
        Assert.All(page!.Shades, s => Assert.Equal(0, s));
    }

    [Fact]
    public void TileBitsLandInTheRightPixels()
    {
        var printer = new GbPrinter();
        GbPrintPage? page = null;
        printer.PagePrinted += p => page = p;
        var data = new byte[640];
        // tile 0, row 0: low plane 1000 0000, high plane 0100 0000 -> pixel 0 colour 1, pixel 1 colour 2
        data[0] = 0x80;
        data[1] = 0x40;
        Send(printer, GbPrinter.CommandData, 0, data);
        Send(printer, GbPrinter.CommandPrint, 0, PrintArgs());
        Assert.Equal(1, page!.Shades[0]);
        Assert.Equal(2, page.Shades[1]);
        Assert.Equal(0, page.Shades[2]);
        // tile 1 starts at x = 8
        Assert.Equal(0, page.Shades[8]);
    }

    [Fact]
    public void SecondTileRowOfTheBufferIsTheSecondBand()
    {
        var printer = new GbPrinter();
        GbPrintPage? page = null;
        printer.PagePrinted += p => page = p;
        var data = new byte[640];
        data[20 * 16] = 0x80; // tile 20 = first tile of the second tile row, row 0, pixel 0 colour 1
        Send(printer, GbPrinter.CommandData, 0, data);
        Send(printer, GbPrinter.CommandPrint, 0, PrintArgs());
        Assert.Equal(1, page!.Shades[8 * 160]);
        Assert.Equal(0, page.Shades[0]);
    }

    [Fact]
    public void StatusRequestsReportBusyThenReady()
    {
        var printer = new GbPrinter { BusyPollsAfterPrint = 2 };
        Send(printer, GbPrinter.CommandData, 0, Tiles(1, _ => 0));
        Send(printer, GbPrinter.CommandPrint, 0, PrintArgs());
        Assert.Equal(GbPrinter.StatusBusy | GbPrinter.StatusPrintRequested, Send(printer, GbPrinter.CommandStatus, 0, []).Status);
        Assert.Equal(GbPrinter.StatusPrintRequested, Send(printer, GbPrinter.CommandStatus, 0, []).Status);
        Assert.Equal(0, Send(printer, GbPrinter.CommandStatus, 0, []).Status);
        Assert.Equal(0, Send(printer, GbPrinter.CommandStatus, 0, []).Status);
    }

    [Fact]
    public void RunLengthCompressedDataIsExpanded()
    {
        // 0x80|(n-2) repeats the next byte n times; (n-1) means n literal bytes
        var packed = new byte[] { 0x82, 0xAA, 0x01, 0x11, 0x22 };
        Assert.Equal(new byte[] { 0xAA, 0xAA, 0xAA, 0xAA, 0x11, 0x22 }, GbPrinter.Decompress(packed));
    }

    [Fact]
    public void CompressedPacketFillsTheBuffer()
    {
        var printer = new GbPrinter();
        // 640 bytes of 0x00 as runs of 129 (0xFF = 127 + 2): 129*4 = 516, then 124 = 0xFA...
        var packed = new List<byte>();
        var left = 640;
        while (left > 0)
        {
            var run = Math.Min(left, 129);
            if (run >= 2)
            {
                packed.Add((byte)(0x80 | (run - 2)));
                packed.Add(0);
            }
            else
            {
                packed.Add(0);
                packed.Add(0);
            }

            left -= run;
        }

        Send(printer, GbPrinter.CommandData, 1, packed.ToArray());
        Assert.Equal(640, printer.BufferedBytes);
    }

    [Fact]
    public void InitClearsTheBuffer()
    {
        var printer = new GbPrinter();
        Send(printer, GbPrinter.CommandData, 0, Tiles(1, _ => 1));
        Assert.Equal(640, printer.BufferedBytes);
        Send(printer, GbPrinter.CommandInit, 0, []);
        Assert.Equal(0, printer.BufferedBytes);
    }

    [Fact]
    public void BufferIsCappedAtOneFullPage()
    {
        var printer = new GbPrinter();
        for (var i = 0; i < 12; i++)
        {
            Send(printer, GbPrinter.CommandData, 0, Tiles(1, _ => 1));
        }

        Assert.Equal(9 * 640, printer.BufferedBytes);
    }

    [Fact]
    public void PrintWithNoDataMakesNoPage()
    {
        var printer = new GbPrinter();
        var raised = false;
        printer.PagePrinted += _ => raised = true;
        Send(printer, GbPrinter.CommandPrint, 0, PrintArgs());
        Assert.False(raised);
    }

    [Fact]
    public void JoinerEndsThePictureOnABottomMarginAndStacksPages()
    {
        var joiner = new GbPrintJoiner();
        var top = new GbPrintPage(16, Enumerable.Repeat((byte)1, 160 * 16).ToArray(), 1, 0, 0, 0xE4);
        var bottom = new GbPrintPage(8, Enumerable.Repeat((byte)2, 160 * 8).ToArray(), 1, 0, 3, 0xE4);
        Assert.Null(joiner.Add(top));
        Assert.Equal(1, joiner.PendingPages);
        var picture = joiner.Add(bottom);
        Assert.NotNull(picture);
        Assert.Equal(24, picture!.Height);
        Assert.Equal(1, picture.Shades[0]);
        Assert.Equal(2, picture.Shades[160 * 16]);
        Assert.Equal(0, joiner.PendingPages);
        Assert.Null(joiner.Flush());
    }

    [Fact]
    public void FlushEndsAnUnfinishedJob()
    {
        var joiner = new GbPrintJoiner();
        joiner.Add(new GbPrintPage(8, new byte[160 * 8], 1, 0, 0, 0xE4));
        Assert.NotNull(joiner.Flush());
    }

    [Fact]
    public void PictureBecomesAFourGreyPng()
    {
        var shades = new byte[160 * 8];
        shades[0] = 3;
        shades[1] = 2;
        shades[2] = 1;
        var png = new GbPrintPicture(8, shades).ToPng();
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png.Take(4).ToArray());
        Assert.Equal(160, (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]);
        Assert.Equal(8, (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23]);
    }
}
