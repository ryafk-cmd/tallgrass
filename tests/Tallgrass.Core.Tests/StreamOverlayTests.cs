using System.Net;
using System.Text.Json;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V18-1: the stream overlay's JSON, HTTP policy, loopback server, pause menu row and saved setting.</summary>
public class StreamOverlayTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-overlay-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static LivePartyMon Mon(string name = "PIKACHU", bool shiny = false, int hp = 30) =>
        new(25, name, 20, hp, 45, [84, 98], ["Thunder Shock", "Quick Attack"], shiny);

    private static LiveSnapshot Snap(params LivePartyMon[] party) => new("test", party, 3, 2, 1234, 0, 5);

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static string Get(string path, string host = "127.0.0.1", string method = "GET") =>
        $"{method} {path} HTTP/1.1\r\nHost: {host}\r\n\r\n";

    private static string Text(byte[] response) => System.Text.Encoding.UTF8.GetString(response);

    [Fact]
    public void JsonCarriesThePartyAndFooter()
    {
        var doc = Parse(StreamOverlayModel.Json(Snap(Mon(), Mon("EEVEE", shiny: true, hp: 0)), 3));
        Assert.Equal("ok", doc.GetProperty("status").GetString());
        var party = doc.GetProperty("party");
        Assert.Equal(2, party.GetArrayLength());
        Assert.Equal("PIKACHU Lv20", party[0].GetProperty("title").GetString());
        Assert.Equal("HP 30/45", party[0].GetProperty("hpText").GetString());
        Assert.False(party[0].GetProperty("shiny").GetBoolean());
        Assert.True(party[1].GetProperty("shiny").GetBoolean());
        Assert.Equal("FAINTED", party[1].GetProperty("hpText").GetString());
        Assert.Equal(["Thunder Shock", "Quick Attack"], party[0].GetProperty("moves").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("Badges 2   $1234", doc.GetProperty("footer").GetString());
    }

    [Fact]
    public void NoSnapshotOrAnInsaneOneIsWaitingAndAnEmptyPartyIsEmpty()
    {
        Assert.Equal("waiting", Parse(StreamOverlayModel.Json(null, 3)).GetProperty("status").GetString());
        var insane = new LivePartyMon(0, "X", 200, 5, 1, [], []);
        var waiting = Parse(StreamOverlayModel.Json(Snap(insane), 3));
        Assert.Equal("waiting", waiting.GetProperty("status").GetString());
        Assert.Equal(0, waiting.GetProperty("party").GetArrayLength());
        Assert.Equal("", waiting.GetProperty("footer").GetString());
        Assert.Equal("empty", Parse(StreamOverlayModel.Json(Snap(), 3)).GetProperty("status").GetString());
    }

    [Fact]
    public void ThePageIsSelfContainedAndTransparent()
    {
        Assert.Contains("background:transparent", StreamOverlayModel.Html, StringComparison.Ordinal);
        Assert.Contains("layout===\"strip\"", StreamOverlayModel.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("http://", StreamOverlayModel.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("https://", StreamOverlayModel.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void RespondServesThePageAndTheJsonToALocalViewer()
    {
        var page = Text(StreamOverlayServer.Respond(Get("/overlay?layout=strip"), IPAddress.Loopback, "{}"));
        Assert.StartsWith("HTTP/1.1 200 OK", page, StringComparison.Ordinal);
        Assert.Contains("text/html", page, StringComparison.Ordinal);
        Assert.Contains("Tallgrass stream overlay", page, StringComparison.Ordinal);
        var json = Text(StreamOverlayServer.Respond(Get("/overlay.json", "localhost:47831"), IPAddress.IPv6Loopback, "{\"status\":\"ok\"}"));
        Assert.StartsWith("HTTP/1.1 200 OK", json, StringComparison.Ordinal);
        Assert.EndsWith("{\"status\":\"ok\"}", json, StringComparison.Ordinal);
    }

    [Fact]
    public void RespondRefusesNonLoopbackPostBadHostAndUnknownPaths()
    {
        Assert.StartsWith("HTTP/1.1 403", Text(StreamOverlayServer.Respond(Get("/overlay"), IPAddress.Parse("192.168.1.20"), "{}")), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 403", Text(StreamOverlayServer.Respond(Get("/overlay"), null, "{}")), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 405", Text(StreamOverlayServer.Respond(Get("/overlay", method: "POST"), IPAddress.Loopback, "{}")), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 403", Text(StreamOverlayServer.Respond(Get("/overlay", "evil.example.com"), IPAddress.Loopback, "{}")), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 403", Text(StreamOverlayServer.Respond("GET /overlay HTTP/1.1\r\n\r\n", IPAddress.Loopback, "{}")), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 404", Text(StreamOverlayServer.Respond(Get("/secrets"), IPAddress.Loopback, "{}")), StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 400", Text(StreamOverlayServer.Respond("\r\n\r\n", IPAddress.Loopback, "{}")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARealFetchSeesTheLatestSnapshotOnLoopbackOnly()
    {
        using var server = StreamOverlayServer.TryStart(48931);
        Assert.NotNull(server);
        Assert.StartsWith("http://127.0.0.1:", server.Address, StringComparison.Ordinal);
        using var http = new HttpClient();

        var before = Parse(await http.GetStringAsync(new Uri(server.Address + ".json")));
        Assert.Equal("waiting", before.GetProperty("status").GetString());

        server.Update(Snap(Mon("MEW")), 3);
        var after = Parse(await http.GetStringAsync(new Uri(server.Address + ".json")));
        Assert.Equal("ok", after.GetProperty("status").GetString());
        Assert.Equal("MEW Lv20", after.GetProperty("party")[0].GetProperty("title").GetString());

        var page = await http.GetStringAsync(new Uri(server.Address));
        Assert.Contains("overlay.json", page, StringComparison.Ordinal);

        var endpoint = (IPEndPoint)server.LocalEndPoint;
        Assert.True(IPAddress.IsLoopback(endpoint.Address));
    }

    [Fact]
    public void ABusyPortMovesToTheNextFreeOne()
    {
        using var first = StreamOverlayServer.TryStart(48951);
        using var second = StreamOverlayServer.TryStart(48951);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first.Port, second.Port);
    }

    [Fact]
    public void WhenEveryPreferredPortIsTakenWindowsPicksAFreeOne()
    {
        using var first = StreamOverlayServer.TryStart(48971, portsTried: 1);
        using var second = StreamOverlayServer.TryStart(48971, portsTried: 1);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(48971, first.Port);
        Assert.NotEqual(48971, second.Port);
        Assert.True(second.Port > 0);
        Assert.EndsWith($":{second.Port}/overlay", second.Address, StringComparison.Ordinal);
    }

    [Fact]
    public void PauseMenuHasAStreamOverlayRowAfterThePartyPanel()
    {
        var setting = new StreamOverlaySetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), stream: setting);
        var labels = menu.Labels();
        Assert.Equal(["Party panel: Off", "Stream overlay: Off", "Back to library"], labels.TakeLast(3));
        while (menu.Selected != MenuRow.StreamOverlay)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.StreamOverlayChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Stream overlay: On", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.StreamOverlayChanged, menu.Handle(MenuInput.Left));
        Assert.False(setting.On);
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.StartsWith("Stream overlay", StringComparison.Ordinal));
    }

    [Fact]
    public void SavedAddressIsTheRealOneAndFallsBackToTheDefault()
    {
        Assert.Equal(StreamOverlayServer.DefaultAddress, StreamOverlayServer.SavedAddress(root));
        StreamOverlayServer.WriteAddress(root, "http://127.0.0.1:47835/overlay");
        Assert.Equal("http://127.0.0.1:47835/overlay", StreamOverlayServer.SavedAddress(root));
        File.WriteAllText(Path.Combine(root, StreamOverlayServer.AddressFileName), "http://evil.example/overlay");
        Assert.Equal(StreamOverlayServer.DefaultAddress, StreamOverlayServer.SavedAddress(root)); // only a loopback overlay address is trusted
        StreamOverlayServer.WriteAddress(root, "http://127.0.0.1:47835/overlay");
        StreamOverlayServer.ClearAddress(root);
        Assert.Equal(StreamOverlayServer.DefaultAddress, StreamOverlayServer.SavedAddress(root));
    }

    [Fact]
    public void SettingDefaultsToOffAndIsRemembered()
    {
        var store = new PlayerSettingsStore(root);
        Assert.False(store.ReadStreamOverlay());
        store.SaveStreamOverlay(true);
        Assert.True(new PlayerSettingsStore(root).ReadStreamOverlay());
        store.SaveLivePanel(true);
        Assert.True(store.ReadStreamOverlay());
        store.SaveStreamOverlay(false);
        Assert.False(store.ReadStreamOverlay());
        Assert.True(store.ReadLivePanel());
    }

    [Fact]
    public void TheOverlayIsAHelperFeatureWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "stream-overlay");
        Assert.Equal(FeatureKind.Helper, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("OBS"), s => s.Id == "stream-overlay");
        Assert.False(AppPrefs.For(PlayStyle.Classic).HelperTools);
    }
}
