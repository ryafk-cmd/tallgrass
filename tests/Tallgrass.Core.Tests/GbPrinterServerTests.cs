using System.Net;
using System.Net.Sockets;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V116-7: a test that needs a printer port; skipped with a plain reason when this PC refuses the whole range (a free range still runs and fails for real).</summary>
public sealed class PrinterPortsFactAttribute : FactAttribute
{
    public PrinterPortsFactAttribute()
    {
        if (!GbPrinterServer.PortsAvailable())
        {
            Skip = $"printer ports {GbPrinterServer.FirstPort}-{GbPrinterServer.LastPort} unavailable on this PC";
        }
    }
}

/// <summary>Task V18-2: the printer server answers a fake game over loopback exactly like gambatte's Network Client link and saves a PNG.</summary>
[Collection("PrinterPorts")]
public class GbPrinterServerTests : IDisposable
{
    private readonly string folder = Path.Combine(Directory.CreateTempSubdirectory("tallgrass-gbprinter-").FullName, "Prints");

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(folder)!, true);
        }
        catch (IOException)
        {
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Clocks one byte out like the game does: [data, 0x01] out, [printer byte, 0x80] back.</summary>
    private static byte Exchange(NetworkStream stream, byte data)
    {
        stream.Write([data, 0x01], 0, 2);
        var reply = new byte[2];
        var got = 0;
        while (got < 2)
        {
            var n = stream.Read(reply, got, 2 - got);
            Assert.True(n > 0, "server closed the connection");
            got += n;
        }

        Assert.Equal(0x80, reply[1]);
        return reply[0];
    }

    private static void Packet(NetworkStream stream, byte command, byte[] data)
    {
        var packet = new List<byte> { 0x88, 0x33, command, 0, (byte)(data.Length & 0xFF), (byte)(data.Length >> 8) };
        packet.AddRange(data);
        var sum = packet.Skip(2).Sum(b => b);
        packet.Add((byte)(sum & 0xFF));
        packet.Add((byte)(sum >> 8));
        foreach (var b in packet)
        {
            Exchange(stream, b);
        }

        Exchange(stream, 0);
        Exchange(stream, 0);
    }

    [PrinterPortsFact]
    public void CoreOptionsPointGambatteAtTheLoopbackPort()
    {
        using var server = GbPrinterServer.Start(folder);
        var options = server.CoreOptions();
        Assert.InRange(server.Port, GbPrinterServer.FirstPort, GbPrinterServer.LastPort);
        Assert.Equal("Network Client", options["gambatte_gb_link_mode"]);
        Assert.Equal(server.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), options["gambatte_gb_link_network_port"]);
        var address = string.Concat(Enumerable.Range(1, 12).Select(i => options[$"gambatte_gb_link_network_server_ip_{i}"]));
        Assert.Equal("127000000001", address);
    }

    [PrinterPortsFact]
    public void TwoServersTakeDifferentPorts()
    {
        using var first = GbPrinterServer.Start(folder);
        using var second = GbPrinterServer.Start(folder);
        Assert.NotEqual(first.Port, second.Port);
    }

    [PrinterPortsFact]
    public void AFakeGamePrintsAndAPngLandsInThePrintsFolder()
    {
        string? saved;
        using (var server = GbPrinterServer.Start(folder))
        {
            using var client = new TcpClient();
            client.Connect(IPAddress.Loopback, server.Port);
            var stream = client.GetStream();
            Packet(stream, GbPrinter.CommandInit, []);
            Packet(stream, GbPrinter.CommandData, Enumerable.Repeat((byte)0xFF, 640).ToArray());
            Packet(stream, GbPrinter.CommandData, []);
            Packet(stream, GbPrinter.CommandPrint, [1, 0x03, 0xE4, 0x40]); // bottom margin set: ends the picture
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (server.Pictures == 0 && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(20);
            }

            Assert.Equal(1, server.Pictures);
            saved = server.LastPicture;
        }

        Assert.NotNull(saved);
        Assert.Equal(folder, Path.GetDirectoryName(saved));
        Assert.StartsWith("print-", Path.GetFileName(saved));
        var png = File.ReadAllBytes(saved!);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png.Take(4).ToArray());
        Assert.Single(Directory.GetFiles(folder, "*.png"));
    }

    [PrinterPortsFact]
    public void AnUnwritablePrintsFolderKeepsTheServerAliveAndThePictureInMemory()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
        File.WriteAllText(folder, "not a folder"); // CreateDirectory(PrintsFolder) now fails
        var server = GbPrinterServer.Start(folder);
        try
        {
            using var client = new TcpClient();
            client.Connect(IPAddress.Loopback, server.Port);
            var stream = client.GetStream();
            Packet(stream, GbPrinter.CommandInit, []);
            Packet(stream, GbPrinter.CommandData, Enumerable.Repeat((byte)0xFF, 640).ToArray());
            Packet(stream, GbPrinter.CommandData, []);
            Packet(stream, GbPrinter.CommandPrint, [1, 0x03, 0xE4, 0x40]);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (server.SaveFailures == 0 && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(20);
            }

            Assert.True(server.SaveFailures >= 1);
            Assert.NotNull(server.LastSaveError);
            Assert.Equal(0, server.Pictures);
            Assert.Equal(1, server.UnsavedPictures);
            Assert.Equal(0x00, Exchange(stream, 0) & 0x00); // still answering: the serve thread did not die
        }
        finally
        {
            server.Dispose(); // must not throw either
        }

        File.Delete(folder);
    }

    [PrinterPortsFact]
    public void DisposeSavesAnUnfinishedPicture()
    {
        using (var server = GbPrinterServer.Start(folder))
        {
            using var client = new TcpClient();
            client.Connect(IPAddress.Loopback, server.Port);
            var stream = client.GetStream();
            Packet(stream, GbPrinter.CommandInit, []);
            Packet(stream, GbPrinter.CommandData, Enumerable.Repeat((byte)0xFF, 640).ToArray());
            Packet(stream, GbPrinter.CommandData, []);
            Packet(stream, GbPrinter.CommandPrint, [1, 0x10, 0xE4, 0x40]); // no bottom margin: page waits for a joiner
        }

        Assert.Single(Directory.GetFiles(folder, "*.png"));
    }

    [Fact]
    public void PauseMenuHasAPrinterRowAndOnlyWhenOffered()
    {
        var setting = new GbPrinterSetting();
        var menu = new PauseMenu(new PlaySpeed(), printer: setting);
        Assert.Equal(["Game Boy Printer: Off", "Back to library"], menu.Labels().TakeLast(2));
        while (menu.Selected != MenuRow.GbPrinter)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.GbPrinterChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Game Boy Printer: On", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.GbPrinterChanged, menu.Handle(MenuInput.Left));
        Assert.False(setting.On);
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.StartsWith("Game Boy Printer", StringComparison.Ordinal));
    }

    [Fact]
    public void PrinterSettingDefaultsToOffAndIsRemembered()
    {
        var store = new PlayerSettingsStore(Path.GetDirectoryName(folder)!);
        Assert.False(store.ReadGameBoyPrinter());
        store.SaveGameBoyPrinter(true);
        Assert.True(new PlayerSettingsStore(Path.GetDirectoryName(folder)!).ReadGameBoyPrinter());
        store.SaveLivePanel(true);
        Assert.True(store.ReadGameBoyPrinter());
        store.SaveGameBoyPrinter(false);
        Assert.False(store.ReadGameBoyPrinter());
        Assert.True(store.ReadLivePanel());
    }

    [PrinterPortsFact]
    public void HttpPostWithEmbeddedPrintPacketProducesZeroPngs()
    {
        using var server = GbPrinterServer.Start(folder);
        using (var client = new TcpClient())
        {
            client.Connect(IPAddress.Loopback, server.Port);
            var stream = client.GetStream();
            var payload = new List<byte>();
            payload.AddRange(System.Text.Encoding.ASCII.GetBytes("POST / HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: 700\r\n\r\n"));
            // Embed a valid INIT + DATA + PRINT packet sequence inside the HTTP body (each byte paired with 0x00 clock byte).
            void EmbedPacket(byte command, byte[] data)
            {
                var raw = new List<byte> { 0x88, 0x33, command, 0, (byte)(data.Length & 0xFF), (byte)(data.Length >> 8) };
                raw.AddRange(data);
                var sum = command + (data.Length & 0xFF) + (data.Length >> 8) + data.Sum(b => b);
                raw.Add((byte)(sum & 0xFF));
                raw.Add((byte)((sum >> 8) & 0xFF));
                raw.Add(0);
                raw.Add(0);
                foreach (var b in raw)
                {
                    payload.Add(b);
                    payload.Add(0);
                }
            }

            EmbedPacket(GbPrinter.CommandInit, []);
            EmbedPacket(GbPrinter.CommandData, Enumerable.Repeat((byte)0xFF, 640).ToArray());
            EmbedPacket(GbPrinter.CommandPrint, [1, 0x13, 0xE4, 0x40]);
            var bytes = payload.ToArray();
            try
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
            catch (IOException)
            {
                // Server is expected to close the connection as soon as it sees "POST".
            }
        }

        Assert.Equal(0, server.Pictures);
        Assert.False(Directory.Exists(folder) && Directory.GetFiles(folder, "*.png").Length > 0);
    }

    [PrinterPortsFact]
    public void StalledSocketTimesOutAndDisposeReturnsQuickly()
    {
        var server = new GbPrinterServer(folder, ioTimeoutMs: 250);
        using var stalled = new TcpClient();
        stalled.Connect(IPAddress.Loopback, server.Port);
        Thread.Sleep(50);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        server.Dispose();
        sw.Stop();

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), $"Dispose took {sw.Elapsed.TotalMilliseconds:F0} ms");
    }

    [Fact]
    public void JoinerCapsPendingPagesAndGuardsHeightOverflow()
    {
        var joiner = new GbPrintJoiner();
        var oneRow = new byte[GbPrintPage.Width * 8];
        for (var i = 0; i < GbPrintJoiner.MaxPendingPages + 10; i++)
        {
            Assert.Null(joiner.Add(new GbPrintPage(8, oneRow, 1, 0, 0, 0xE4)));
        }

        Assert.Equal(GbPrintJoiner.MaxPendingPages, joiner.PendingPages);

        var overflow = new GbPrintJoiner();
        overflow.Add(new GbPrintPage(int.MaxValue / GbPrintPage.Width, [], 1, 0, 0, 0xE4));
        overflow.Add(new GbPrintPage(8, [], 1, 0, 0, 0xE4));
        Assert.Null(overflow.Flush());
        Assert.Equal(0, overflow.PendingPages);
    }
}
