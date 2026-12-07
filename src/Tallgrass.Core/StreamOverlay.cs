using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Tallgrass.Core;

/// <summary>Task V18-1: the stream overlay's on/off setting, stepped from the pause menu and remembered in player-settings.json. Off until the player turns it on.</summary>
public sealed class StreamOverlaySetting(bool on = false)
{
    public bool On { get; private set; } = on;

    public void Toggle() => On = !On;

    public string Label => On ? "On" : "Off";
}

/// <summary>
/// Task V18-1: what the stream overlay page shows, built from the same snapshot and the same <see cref="LivePanelModel.IsSane"/> rule as the
/// party panel (a snapshot that fails it, or none, is "waiting", never a wrong party). The page is one fixed HTML document that polls
/// /overlay.json about once a second; layout=column (default) stacks the party, layout=strip lays it out in a row. Background is transparent.
/// </summary>
public static class StreamOverlayModel
{
    public const string Waiting = "Waiting for game data";

    /// <summary>The JSON the page polls: status ("ok", "empty" or "waiting"), the party rows and the badges/money footer.</summary>
    public static string Json(LiveSnapshot? snapshot, int generation)
    {
        var rows = LivePanelModel.Rows(snapshot, generation);
        var status = rows is null ? "waiting" : rows.Count == 0 ? "empty" : "ok";
        var party = (rows ?? []).Select(m => new
        {
            title = m.Title,
            hp = Math.Round(m.HpFraction, 3),
            hpText = m.HpText,
            moves = m.Moves,
            shiny = m.Shiny,
        });
        return JsonSerializer.Serialize(new
        {
            status,
            party,
            footer = rows is null || snapshot is null ? "" : LivePanelModel.Footer(snapshot),
        });
    }

    /// <summary>The overlay page. No external fetches: its only network call is /overlay.json on its own origin.</summary>
    public const string Html = """
        <!doctype html>
        <html lang="en"><head><meta charset="utf-8"><title>Tallgrass stream overlay</title>
        <style>
        html,body{margin:0;background:transparent;color:#fff;font-family:"Segoe UI",Arial,sans-serif}
        #party{display:flex;flex-direction:column;gap:8px;padding:8px;width:max-content}
        body.strip #party{flex-direction:row;align-items:flex-start}
        .mon{background:rgba(20,24,30,.82);border-radius:8px;padding:6px 10px;min-width:210px;text-shadow:0 1px 2px #000}
        .mon.shiny .name{color:#ffd73c}
        .name{font-weight:600;font-size:18px}
        .bar{height:8px;background:#464646;border-radius:4px;margin:4px 0}
        .bar>i{display:block;height:100%;border-radius:4px;background:#46c85a}
        .bar>i.mid{background:#e6c83c}.bar>i.low{background:#dc463c}
        .hp{font-size:14px;color:#ddd}
        .moves{font-size:13px;color:#96bee6;margin-top:2px}
        .note,.footer{background:rgba(20,24,30,.82);border-radius:8px;padding:6px 10px;font-size:15px;color:#ffdc50}
        .note{color:#aaa}
        </style></head>
        <body><div id="party"></div>
        <script>
        var layout=new URLSearchParams(location.search).get("layout");
        if(layout==="strip")document.body.className="strip";
        var box=document.getElementById("party");
        function el(tag,cls,text){var e=document.createElement(tag);if(cls)e.className=cls;if(text!==undefined)e.textContent=text;return e}
        function draw(d){
          box.textContent="";
          if(d.status!=="ok"){box.appendChild(el("div","note",d.status==="empty"?"No Pokemon yet":"Waiting for game data"));return}
          d.party.forEach(function(m){
            var c=el("div","mon"+(m.shiny?" shiny":""));
            c.appendChild(el("div","name",(m.shiny?"★ ":"")+m.title));
            var bar=el("div","bar"),fill=el("i",m.hp>0.5?"":m.hp>0.2?"mid":"low");
            fill.style.width=Math.round(m.hp*100)+"%";bar.appendChild(fill);c.appendChild(bar);
            c.appendChild(el("div","hp",m.hpText));
            if(m.moves.length)c.appendChild(el("div","moves",m.moves.join(" · ")));
            box.appendChild(c)});
          if(d.footer)box.appendChild(el("div","footer",d.footer));
        }
        function poll(){fetch("overlay.json",{cache:"no-store"}).then(function(r){return r.json()}).then(draw).catch(function(){})}
        poll();setInterval(poll,1000);
        </script></body></html>
        """;
}

/// <summary>
/// Task V18-1: the tiny local web server behind the stream overlay. Binds 127.0.0.1 only (a raw TcpListener on the loopback address needs no
/// admin rights, no URL reservation and raises no firewall prompt), answers GET /overlay (the page) and GET /overlay.json (the latest
/// snapshot) and nothing else, refuses any peer that is not loopback, any Host header that is not 127.0.0.1 or localhost (DNS rebinding)
/// and any foreign Origin (V200-35).
/// Nothing leaves the PC. Off unless the pause-menu row is on.
/// </summary>
public sealed class StreamOverlayServer : IDisposable
{
    public const int PreferredPort = 47831;
    private const int PortsTried = 10;
    private const int MaxRequestBytes = 8192;
    private const int MaxConcurrentConnections = 16;

    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim concurrency = new(MaxConcurrentConnections, MaxConcurrentConnections);
    private volatile string json = StreamOverlayModel.Json(null, 1);

    private StreamOverlayServer(TcpListener listener, int port)
    {
        this.listener = listener;
        Port = port;
        _ = Task.Run(AcceptLoop);
    }

    public int Port { get; }

    /// <summary>The bound endpoint (always the loopback address; tests check it).</summary>
    public EndPoint LocalEndPoint => listener.LocalEndpoint;

    public string Address => Url(Port);

    /// <summary>The address shown in Settings before any game runs (the port is the first free one from here).</summary>
    public static string DefaultAddress => Url(PreferredPort);

    private static string Url(int port) => $"http://127.0.0.1:{port}/overlay";

    /// <summary>V17-8 (L4): the running Player writes the address it really bound here (the port can differ from the preferred one).</summary>
    public const string AddressFileName = "stream-overlay.address";

    /// <summary>What Settings shows and copies: the address a running game wrote, else <see cref="DefaultAddress"/>.</summary>
    public static string SavedAddress(string libraryRoot)
    {
        try
        {
            var path = Path.Combine(libraryRoot, AddressFileName);
            if (File.Exists(path) && File.ReadAllText(path).Trim() is { } text
                && Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp && uri.Host == "127.0.0.1" && uri.AbsolutePath == "/overlay")
            {
                return text;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // fall through to the default
        }

        return DefaultAddress;
    }

    /// <summary>Best effort: the address is a convenience, never worth failing a game for.</summary>
    public static void WriteAddress(string libraryRoot, string address)
    {
        try
        {
            File.WriteAllText(Path.Combine(libraryRoot, AddressFileName), address);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ignored
        }
    }

    public static void ClearAddress(string libraryRoot)
    {
        try
        {
            File.Delete(Path.Combine(libraryRoot, AddressFileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ignored
        }
    }

    /// <summary>
    /// Starts on the preferred port, or the next free one; as a last resort lets Windows pick any free loopback port (a PC can reserve a whole
    /// block, e.g. Docker/WinNAT ranges: 44600-48700 here), in which case <see cref="Address"/> is the only place the real port shows.
    /// Null when nothing can be bound.
    /// </summary>
    public static StreamOverlayServer? TryStart(int preferredPort = PreferredPort, int portsTried = PortsTried)
    {
        for (var port = preferredPort; port < preferredPort + portsTried + 1; port++)
        {
            var requested = port < preferredPort + portsTried ? port : 0;
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, requested) { ExclusiveAddressUse = true };
                listener.Start();
                return new StreamOverlayServer(listener, ((IPEndPoint)listener.LocalEndpoint).Port);
            }
            catch (SocketException)
            {
                // taken or reserved: try the next one
            }
        }

        return null;
    }

    /// <summary>Sets what /overlay.json serves next.</summary>
    public void Update(LiveSnapshot? snapshot, int generation) => json = StreamOverlayModel.Json(snapshot, generation);

    private async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                await concurrency.WaitAsync(stop.Token);
                try
                {
                    client = await listener.AcceptTcpClientAsync(stop.Token);
                }
                catch
                {
                    concurrency.Release();
                    throw;
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            _ = Task.Run(() => Serve(client));
        }
    }

    private async Task Serve(TcpClient client)
    {
        try
        {
            using (client)
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(3));
                    var stream = client.GetStream();
                    var buffer = new byte[MaxRequestBytes];
                    var length = 0;
                    while (length < buffer.Length && !HeadersComplete(buffer, length))
                    {
                        var n = await stream.ReadAsync(buffer.AsMemory(length), timeout.Token);
                        if (n == 0)
                        {
                            break;
                        }

                        length += n;
                    }

                    byte[] response;
                    if (!HeadersComplete(buffer, length))
                    {
                        if (length >= buffer.Length)
                        {
                            response = Reply(431, "Request Header Fields Too Large", "text/plain", "Request headers too large.");
                        }
                        else
                        {
                            return;
                        }
                    }
                    else
                    {
                        var peer = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
                        response = Respond(Encoding.ASCII.GetString(buffer, 0, length), peer, json, Port);
                    }

                    await stream.WriteAsync(response, timeout.Token);
                    try
                    {
                        client.Client.Shutdown(SocketShutdown.Send);
                    }
                    catch (SocketException)
                    {
                    }
                }
                catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
                {
                    // a viewer that went away mid-request is not an error
                }
            }
        }
        finally
        {
            concurrency.Release();
        }
    }

    private static bool HeadersComplete(byte[] buffer, int length) =>
        Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n", StringComparison.Ordinal);

    /// <summary>The whole HTTP policy as a pure function (tested without a socket): peer must be loopback, GET only, one Host that is 127.0.0.1 or localhost, no foreign Origin or cross-site fetch.</summary>
    public static byte[] Respond(string request, IPAddress? peer, string currentJson) =>
        Respond(request, peer, currentJson, expectedPort: null);

    public static byte[] Respond(string request, IPAddress? peer, string currentJson, int? expectedPort)
    {
        if (peer is null || !IPAddress.IsLoopback(peer))
        {
            return Reply(403, "Forbidden", "text/plain", "Local requests only.");
        }

        var lines = request.Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length < 2)
        {
            return Reply(400, "Bad Request", "text/plain", "Bad request.");
        }

        if (first[0] != "GET")
        {
            return Reply(405, "Method Not Allowed", "text/plain", "GET only.");
        }

        // V200-35: exactly one Host, and it must be this PC (DNS rebinding); an Origin, when a browser sends one, must be this page's own
        // (a foreign site's fetch). OBS loads the page directly and its same-origin GET sends no Origin, so it keeps working.
        var headers = lines.Skip(1).TakeWhile(l => l.Length > 0).Select(l => l.Split(':', 2)).Where(p => p.Length == 2).ToList();
        var hosts = headers.Where(p => p[0].Trim().Equals("Host", StringComparison.OrdinalIgnoreCase)).Select(p => p[1].Trim()).ToList();
        var origins = headers.Where(p => p[0].Trim().Equals("Origin", StringComparison.OrdinalIgnoreCase)).Select(p => p[1].Trim()).ToList();
        var crossSite = headers.Any(p => p[0].Trim().Equals("Sec-Fetch-Site", StringComparison.OrdinalIgnoreCase)
            && p[1].Trim().Equals("cross-site", StringComparison.OrdinalIgnoreCase));
        if (crossSite
            || hosts.Count != 1 || !IsLocalAuthority(hosts[0], expectedPort)
            || origins.Count > 1 || (origins.Count == 1 && !IsLocalOrigin(origins[0], expectedPort)))
        {
            return Reply(403, "Forbidden", "text/plain", "Local requests only.");
        }

        var path = first[1].Split('?')[0];
        return path switch
        {
            "/overlay" or "/overlay/" => Reply(200, "OK", "text/html; charset=utf-8", StreamOverlayModel.Html),
            "/overlay.json" => Reply(200, "OK", "application/json; charset=utf-8", currentJson),
            _ => Reply(404, "Not Found", "text/plain", "Not found."),
        };
    }

    /// <summary>"127.0.0.1" or "localhost", with an optional numeric port (1..65535, matching <paramref name="expectedPort"/> when known); nothing else (the listener binds IPv4 loopback only, so no [::1]).</summary>
    private static bool IsLocalAuthority(string authority, int? expectedPort)
    {
        var colon = authority.IndexOf(':', StringComparison.Ordinal);
        var name = colon < 0 ? authority : authority[..colon];
        var port = colon < 0 ? null : authority[(colon + 1)..];
        if (name is not ("127.0.0.1" or "localhost"))
        {
            return false;
        }

        if (port is null)
        {
            return true;
        }

        return port.Length is > 0 and <= 5
            && port.All(char.IsAsciiDigit)
            && int.TryParse(port, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            && parsed is >= 1 and <= 65535
            && (expectedPort is null || parsed == expectedPort.Value);
    }

    private static bool IsLocalOrigin(string origin, int? expectedPort) =>
        origin.StartsWith("http://", StringComparison.Ordinal) && IsLocalAuthority(origin["http://".Length..], expectedPort);

    private static byte[] Reply(int code, string reason, string contentType, string body)
    {
        var payload = Encoding.UTF8.GetBytes(body);
        var head = $"HTTP/1.1 {code} {reason}\r\nContent-Type: {contentType}\r\nContent-Length: {payload.Length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nConnection: close\r\n\r\n";
        return [.. Encoding.ASCII.GetBytes(head), .. payload];
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
    }
}
