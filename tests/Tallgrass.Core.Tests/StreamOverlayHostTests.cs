using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-35: the stream page answers this PC only: Host must be 127.0.0.1 or localhost (port optional), a foreign Origin is refused.</summary>
public class StreamOverlayHostTests
{
    private const string Secret = "{\"status\":\"ok\",\"party\":[{\"title\":\"MEW Lv20\"}]}";

    private static string Request(string path, params string[] headers) =>
        $"GET {path} HTTP/1.1\r\n{string.Concat(headers.Select(h => h + "\r\n"))}\r\n";

    private static string Answer(string request) => Encoding.UTF8.GetString(StreamOverlayServer.Respond(request, IPAddress.Loopback, Secret));

    private static void Refused(string response)
    {
        Assert.StartsWith("HTTP/1.1 403", response, StringComparison.Ordinal);
        Assert.DoesNotContain("MEW", response, StringComparison.Ordinal);
        Assert.DoesNotContain("Tallgrass stream overlay", response, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:47831")]
    [InlineData("localhost")]
    [InlineData("localhost:47831")]
    public void LocalHostWithOrWithoutThePortIsAnswered(string host)
    {
        Assert.StartsWith("HTTP/1.1 200 OK", Answer(Request("/overlay.json", "Host: " + host)), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 200 OK", Answer(Request("/overlay", "Host: " + host)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("evil.example.com")]
    [InlineData("evil.example.com:47831")]
    [InlineData("127.0.0.1.nip.io")]
    [InlineData("localhost.evil.example.com")]
    [InlineData("127.0.0.1:47831@evil.example.com")]
    [InlineData("127.0.0.1:abc")]
    [InlineData("localhost:47831:1")]
    [InlineData("127.0.0.1:")]
    [InlineData("[::1]:47831")]
    [InlineData("")]
    public void AForeignOrMalformedHostGetsARefusalWithNoData(string host)
    {
        Refused(Answer(Request("/overlay.json", "Host: " + host)));
        Refused(Answer(Request("/overlay", "Host: " + host)));
    }

    [Fact]
    public void TwoHostHeadersAreRefused()
    {
        Refused(Answer(Request("/overlay.json", "Host: localhost", "Host: evil.example.com")));
        Refused(Answer(Request("/overlay.json", "Host: evil.example.com", "Host: localhost")));
    }

    [Theory]
    [InlineData("http://evil.example.com")]
    [InlineData("https://evil.example.com")]
    [InlineData("http://127.0.0.1.nip.io:47831")]
    [InlineData("http://localhost.evil.example.com")]
    [InlineData("https://127.0.0.1:47831")]
    [InlineData("null")]
    [InlineData("")]
    public void AForeignOriginIsRefused(string origin)
    {
        Refused(Answer(Request("/overlay.json", "Host: 127.0.0.1:47831", "Origin: " + origin)));
        Refused(Answer(Request("/overlay", "Host: 127.0.0.1:47831", "Origin: " + origin)));
    }

    [Theory]
    [InlineData("http://127.0.0.1:47831")]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://localhost:47831")]
    public void ThePagesOwnOriginIsAnswered(string origin)
    {
        var response = Answer(Request("/overlay.json", "Host: 127.0.0.1:47831", "Origin: " + origin));
        Assert.StartsWith("HTTP/1.1 200 OK", response, StringComparison.Ordinal);
        Assert.EndsWith(Secret, response, StringComparison.Ordinal);
    }

    /// <summary>The same check over a real socket: a foreign Host is refused with no data, the normal local fetch (what OBS does) still works.</summary>
    [Fact]
    public async Task ARealRequestWithAForeignHostIsRefusedAndALocalOneStillWorks()
    {
        using var server = StreamOverlayServer.TryStart(48991);
        Assert.NotNull(server);
        server.Update(new LiveSnapshot("test", [new(151, "MEW", 20, 30, 45, [84, 98], ["Pound"], false)], 3, 2, 1234, 0, 5), 3);

        var foreign = await Raw(server.Port, $"GET /overlay.json HTTP/1.1\r\nHost: evil.example.com:{server.Port}\r\nConnection: close\r\n\r\n");
        Refused(foreign);

        var crossSite = await Raw(server.Port, $"GET /overlay.json HTTP/1.1\r\nHost: 127.0.0.1:{server.Port}\r\nOrigin: http://evil.example.com\r\nConnection: close\r\n\r\n");
        Refused(crossSite);

        using var http = new HttpClient();
        var local = await http.GetStringAsync(new Uri(server.Address + ".json"));
        Assert.Contains("MEW Lv20", local, StringComparison.Ordinal);
        var page = await http.GetStringAsync(new Uri(server.Address));
        Assert.Contains("overlay.json", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OversizedHeadersReturn431EvenWithForeignOriginAfter8Kb()
    {
        using var server = StreamOverlayServer.TryStart(48992);
        Assert.NotNull(server);
        server.Update(new LiveSnapshot("test", [new(151, "MEW", 20, 30, 45, [84, 98], ["Pound"], false)], 3, 2, 1234, 0, 5), 3);

        var pad = new string('a', 9000);
        var oversized = $"GET /overlay.json HTTP/1.1\r\nHost: 127.0.0.1:{server.Port}\r\nReferer: http://127.0.0.1/{pad}\r\nOrigin: http://evil.example.com\r\n\r\n";
        var response = await Raw(server.Port, oversized);

        Assert.StartsWith("HTTP/1.1 431", response, StringComparison.Ordinal);
        Assert.DoesNotContain("MEW", response, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WrongLocalPortAndCrossSiteFetchAreRefusedAndFrameOptionsIsSet()
    {
        using var server = StreamOverlayServer.TryStart(48993);
        Assert.NotNull(server);
        server.Update(new LiveSnapshot("test", [new(151, "MEW", 20, 30, 45, [84, 98], ["Pound"], false)], 3, 2, 1234, 0, 5), 3);

        var wrongPort = server.Port == 3000 ? 3001 : 3000;
        var wrongOrigin = await Raw(server.Port, $"GET /overlay.json HTTP/1.1\r\nHost: 127.0.0.1:{server.Port}\r\nOrigin: http://127.0.0.1:{wrongPort}\r\nConnection: close\r\n\r\n");
        Refused(wrongOrigin);

        var crossSite = await Raw(server.Port, $"GET /overlay.json HTTP/1.1\r\nHost: 127.0.0.1:{server.Port}\r\nSec-Fetch-Site: cross-site\r\nConnection: close\r\n\r\n");
        Refused(crossSite);

        var outOfRangePort = Encoding.UTF8.GetString(StreamOverlayServer.Respond(Request("/overlay.json", "Host: 127.0.0.1:99999"), IPAddress.Loopback, Secret));
        Refused(outOfRangePort);

        var ok = await Raw(server.Port, $"GET /overlay HTTP/1.1\r\nHost: 127.0.0.1:{server.Port}\r\nConnection: close\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 200 OK", ok, StringComparison.Ordinal);
        Assert.Contains("X-Frame-Options: DENY", ok, StringComparison.Ordinal);
    }

    private static async Task<string> Raw(int port, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }
}
