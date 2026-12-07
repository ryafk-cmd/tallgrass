namespace Tallgrass.Core;

/// <summary>One page the Game Boy Printer was told to print (task V18-2): 160 px wide, <see cref="Height"/> rows,
/// one byte per pixel holding the final shade 0 (white) to 3 (black), already run through the print command's palette.</summary>
public sealed record GbPrintPage(int Height, byte[] Shades, int Sheets, int MarginBefore, int MarginAfter, byte Palette)
{
    public const int Width = 160;
}

/// <summary>Task V18-2: the Game Boy Printer as the Game Boy sees it on the link cable. The game is the clock master, so every
/// byte it sends comes back with this printer's reply from <see cref="Exchange"/>. Protocol (public: gbdev "Gameboy Printer"):
/// 0x88 0x33, command (1 INIT, 2 PRINT, 4 DATA, 0xF status), compression flag, length (2 bytes, little endian), data, checksum
/// (2 bytes, little endian, the sum of command, flag, length and data), then two more bytes from the game during which the
/// printer answers 0x81 ("alive") and its status byte. Everything else the printer answers 0x00.
/// DATA fills a buffer of 2-bpp tiles (20 tiles per row, 640 bytes per two rows, optionally run-length compressed), PRINT
/// (sheets, margins, palette, exposure) turns the buffer into a <see cref="GbPrintPage"/>.</summary>
public sealed class GbPrinter
{
    /// <summary>The 0x81 the printer answers on the first byte after the checksum.</summary>
    public const byte Alive = 0x81;

    public const byte CommandInit = 0x01;
    public const byte CommandPrint = 0x02;
    public const byte CommandData = 0x04;
    public const byte CommandStatus = 0x0F;

    // status bits
    public const byte StatusChecksumError = 0x01;
    public const byte StatusBusy = 0x02;
    public const byte StatusPrintRequested = 0x04;
    public const byte StatusUnprocessed = 0x08;
    public const byte StatusPacketError = 0x10;

    private const int TileBytes = 16;
    private const int TilesPerRow = 20;
    private const int MaxBufferBytes = 9 * 640; // 160 x 144, the real printer's image memory

    private enum Stage { Sync1, Sync2, Command, Compression, LengthLow, LengthHigh, Data, ChecksumLow, ChecksumHigh, AliveByte, StatusByte }

    private Stage stage = Stage.Sync1;
    private byte command;
    private byte compression;
    private int length;
    private int sum;
    private int received;
    private int checksum;
    private readonly byte[] data = new byte[0x2000];
    private readonly byte[] image = new byte[MaxBufferBytes];
    private int imageBytes;
    private byte status;
    private bool checksumOk;
    private int busyPolls;

    /// <summary>How many status requests after PRINT still report "busy" before the printer is ready again (a real print takes seconds).</summary>
    public int BusyPollsAfterPrint { get; init; } = 3;

    /// <summary>Raised for every PRINT command that had picture data.</summary>
    public event Action<GbPrintPage>? PagePrinted;

    /// <summary>Bytes of picture data waiting for a PRINT.</summary>
    public int BufferedBytes => imageBytes;

    public byte Status => status;

    /// <summary>The game clocked <paramref name="sent"/> out; returns the byte the printer shifts back.</summary>
    public byte Exchange(byte sent)
    {
        switch (stage)
        {
            case Stage.Sync1:
                stage = sent == 0x88 ? Stage.Sync2 : Stage.Sync1;
                return 0;
            case Stage.Sync2:
                stage = sent == 0x33 ? Stage.Command : sent == 0x88 ? Stage.Sync2 : Stage.Sync1;
                sum = 0;
                return 0;
            case Stage.Command:
                command = sent;
                sum += sent;
                stage = Stage.Compression;
                return 0;
            case Stage.Compression:
                compression = sent;
                sum += sent;
                stage = Stage.LengthLow;
                return 0;
            case Stage.LengthLow:
                length = sent;
                sum += sent;
                stage = Stage.LengthHigh;
                return 0;
            case Stage.LengthHigh:
                length |= sent << 8;
                sum += sent;
                received = 0;
                stage = length > 0 ? Stage.Data : Stage.ChecksumLow;
                if (length > data.Length)
                {
                    // far more than any real packet: skip the body but keep the framing
                    status |= StatusPacketError;
                }

                return 0;
            case Stage.Data:
                if (received < data.Length)
                {
                    data[received] = sent;
                }

                received++;
                sum += sent;
                if (received >= length)
                {
                    stage = Stage.ChecksumLow;
                }

                return 0;
            case Stage.ChecksumLow:
                checksum = sent;
                stage = Stage.ChecksumHigh;
                return 0;
            case Stage.ChecksumHigh:
                checksum |= sent << 8;
                checksumOk = (sum & 0xFFFF) == checksum && length <= data.Length;
                stage = Stage.AliveByte;
                return 0;
            case Stage.AliveByte:
                stage = Stage.StatusByte;
                return Alive;
            default: // StatusByte
                stage = Stage.Sync1;
                return Process();
        }
    }

    /// <summary>Runs the packet that just ended and returns the status byte for the game.</summary>
    private byte Process()
    {
        if (!checksumOk)
        {
            status |= StatusChecksumError;
            return status;
        }

        status = (byte)(status & ~StatusChecksumError);
        switch (command)
        {
            case CommandInit:
                imageBytes = 0;
                busyPolls = 0;
                status = 0;
                break;
            case CommandData:
                AddData();
                break;
            case CommandPrint:
                Print();
                break;
            case CommandStatus:
                return PollStatus();
        }

        return status;
    }

    private byte PollStatus()
    {
        if (busyPolls > 0)
        {
            // printing: busy and print-requested while it lasts, then print-requested alone for one more poll, then ready
            var reply = busyPolls > 1 ? (byte)(StatusBusy | StatusPrintRequested) : StatusPrintRequested;
            busyPolls--;
            if (busyPolls == 0)
            {
                status = 0;
            }

            return reply;
        }

        return status;
    }

    private void AddData()
    {
        if (length == 0)
        {
            return;
        }

        var raw = compression == 0 ? data.AsSpan(0, length) : Decompress(data.AsSpan(0, length));
        var room = MaxBufferBytes - imageBytes;
        var take = Math.Min(raw.Length, room);
        raw[..take].CopyTo(image.AsSpan(imageBytes));
        imageBytes += take;
        status |= StatusUnprocessed;
    }

    /// <summary>The printer's run-length scheme: a control byte with bit 7 set repeats the next byte (control and 0x7F) + 2 times,
    /// otherwise (control + 1) literal bytes follow.</summary>
    public static byte[] Decompress(ReadOnlySpan<byte> packed)
    {
        var output = new List<byte>(packed.Length * 2);
        var i = 0;
        while (i < packed.Length)
        {
            var control = packed[i++];
            if ((control & 0x80) != 0)
            {
                if (i >= packed.Length)
                {
                    break;
                }

                var value = packed[i++];
                for (var n = 0; n < (control & 0x7F) + 2; n++)
                {
                    output.Add(value);
                }
            }
            else
            {
                var count = control + 1;
                for (var n = 0; n < count && i < packed.Length; n++)
                {
                    output.Add(packed[i++]);
                }
            }
        }

        return output.ToArray();
    }

    private void Print()
    {
        if (length < 4)
        {
            status |= StatusPacketError;
            return;
        }

        var sheets = data[0];
        var margins = data[1];
        var palette = data[2];
        var tiles = imageBytes / TileBytes;
        var rows = tiles / TilesPerRow;
        if (rows > 0)
        {
            var shades = new byte[GbPrintPage.Width * rows * 8];
            for (var tile = 0; tile < rows * TilesPerRow; tile++)
            {
                var tileX = tile % TilesPerRow * 8;
                var tileY = tile / TilesPerRow * 8;
                for (var y = 0; y < 8; y++)
                {
                    var low = image[tile * TileBytes + y * 2];
                    var high = image[tile * TileBytes + y * 2 + 1];
                    for (var x = 0; x < 8; x++)
                    {
                        var color = ((high >> (7 - x)) & 1) << 1 | ((low >> (7 - x)) & 1);
                        shades[(tileY + y) * GbPrintPage.Width + tileX + x] = (byte)((palette >> (color * 2)) & 3);
                    }
                }
            }

            var page = new GbPrintPage(rows * 8, shades, sheets, margins >> 4, margins & 0x0F, palette);
            imageBytes = 0;
            busyPolls = BusyPollsAfterPrint;
            status = (byte)(StatusBusy | StatusPrintRequested);
            PagePrinted?.Invoke(page);
        }
        else
        {
            imageBytes = 0;
            status = 0;
        }
    }
}

/// <summary>Task V18-2: joins the pages of one print job into a picture. A PRINT with a bottom margin of 0 means "more follows" (the
/// game feeds the next band straight on); a bottom margin above 0 tears the paper off and ends the picture.</summary>
public sealed class GbPrintJoiner
{
    public const int MaxPendingPages = 16;

    private readonly List<GbPrintPage> pending = [];

    /// <summary>Adds a page; returns the finished picture when this page ended the job, otherwise null.</summary>
    public GbPrintPicture? Add(GbPrintPage page)
    {
        if (pending.Count >= MaxPendingPages)
        {
            pending.RemoveAt(0);
        }

        pending.Add(page);
        return page.MarginAfter > 0 ? Flush() : null;
    }

    /// <summary>Ends the job now (the game stopped printing, or the session closed); null when nothing is waiting.</summary>
    public GbPrintPicture? Flush()
    {
        if (pending.Count == 0)
        {
            return null;
        }

        long totalHeight = 0;
        long totalShades = 0;
        foreach (var page in pending)
        {
            if (page.Height < 0)
            {
                pending.Clear();
                return null;
            }

            totalHeight += page.Height;
            totalShades += page.Shades.Length;
        }

        if (totalHeight <= 0 || totalHeight > int.MaxValue / GbPrintPage.Width || totalShades > (long)GbPrintPage.Width * totalHeight)
        {
            pending.Clear();
            return null;
        }

        var height = (int)totalHeight;
        var shades = new byte[GbPrintPage.Width * height];
        var at = 0;
        foreach (var page in pending)
        {
            page.Shades.CopyTo(shades, at);
            at += page.Shades.Length;
        }

        pending.Clear();
        return new GbPrintPicture(height, shades);
    }

    public int PendingPages => pending.Count;
}

/// <summary>A finished print: 160 px wide, four greys.</summary>
public sealed record GbPrintPicture(int Height, byte[] Shades)
{
    /// <summary>White, light grey, dark grey, black: the four shades of the printer's paper.</summary>
    public static readonly byte[] Greys = [255, 170, 85, 0];

    /// <summary>A PNG of the picture (RGB, only the four grey values).</summary>
    public byte[] ToPng()
    {
        var rgb = new byte[Shades.Length * 3];
        for (var i = 0; i < Shades.Length; i++)
        {
            var grey = Greys[Shades[i] & 3];
            rgb[i * 3] = grey;
            rgb[i * 3 + 1] = grey;
            rgb[i * 3 + 2] = grey;
        }

        return PngWriter.Write(rgb, GbPrintPage.Width, (uint)Height);
    }
}
