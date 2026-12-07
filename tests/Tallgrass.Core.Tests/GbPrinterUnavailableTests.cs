using System.Net;
using System.Net.Sockets;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V116-7: when no printer port can be bound the player gets one plain message and no exception. Never skipped: it holds every bindable port itself.</summary>
[Collection("PrinterPorts")]
public class GbPrinterUnavailableTests
{
    [Fact]
    public void WhenEveryPrinterPortIsTakenStartReturnsNullWithThePlainMessage()
    {
        var held = new List<TcpListener>();
        try
        {
            for (var port = GbPrinterServer.FirstPort; port <= GbPrinterServer.LastPort; port++)
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                try
                {
                    listener.Start();
                    held.Add(listener);
                }
                catch (SocketException)
                {
                    // already refused by this PC: exactly the case under test
                }
            }

            var folder = Path.Combine(Path.GetTempPath(), "tallgrass-gbprinter-unavailable");
            var server = GbPrinterServer.TryStart(folder, out var notice);
            Assert.Null(server);
            Assert.Equal("Printer unavailable: another program is using its ports", notice);
            Assert.Equal(GbPrinterServer.UnavailableMessage, notice);
            Assert.False(GbPrinterServer.PortsAvailable());
            Assert.Throws<IOException>(() => GbPrinterServer.Start(folder));
        }
        finally
        {
            foreach (var listener in held)
            {
                listener.Stop();
            }
        }
    }

    [Fact]
    public void WhenAPortIsFreeStartReturnsAServerAndNoNotice()
    {
        if (!GbPrinterServer.PortsAvailable())
        {
            return; // this PC refuses the whole range; the test above covers that state
        }

        var folder = Path.Combine(Path.GetTempPath(), "tallgrass-gbprinter-available");
        using var server = GbPrinterServer.TryStart(folder, out var notice);
        Assert.NotNull(server);
        Assert.Null(notice);
    }
}
