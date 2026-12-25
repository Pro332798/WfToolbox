using System.Net;
using System.Net.Http;
using System.Text;
using WfToolbox.App.Models;
using WfToolbox.App.Services;
using Xunit;

namespace WfToolbox.Tests;

public class OpenWfIntegrationTests
{
    [Fact]
    public void LocalWorldKeepsAllCycleRowsBeforeItsFirstResponse()
    {
        using var world = new WorldStateService(new AppSettings { UseOpenWf = true });
        Assert.Equal(new[] { "夜灵平野", "奥布山谷", "魔胎之境", "双衍王境" }, world.Cycles.Select(c => c.Zone));
        Assert.All(world.Cycles, cycle => Assert.Equal("等待本地数据", cycle.Countdown));
    }

    private const string Account = "0123456789abcdef01234567";
    private const string Inventory = """
        {"RegularCredits":1234.5,"PremiumCredits":50.75,"FusionPoints":99.25,
         "MiscItems":[],"Recipes":[],"Affiliations":[],"XPInfo":[],"PlayerLevel":2,
         "DailyAffiliationCetus":-150,"Suits":[]}
        """;

    private sealed class Handler(string session) : HttpMessageHandler
    {
        internal List<Uri> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            var body = request.RequestUri!.AbsolutePath == "/custom/export" ? Inventory : session;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task LocalSessionReadsOnlyLocalInventoryWithTwoAuthFields()
    {
        using var handler = new Handler($$"""{"logged_in":true,"account_id":"{{Account}}","auth_query":"accountId={{Account}}&nonce=12345","server_host":"127.0.0.1"}""");
        using var http = new HttpClient(handler);
        var source = new OpenWfDataSource(http);
        Assert.Equal(Inventory, await source.ReadInventoryAsync());
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, uri => Assert.True(uri.IsLoopback));
        Assert.Equal("/custom/export", handler.Requests[1].AbsolutePath);
        Assert.Equal(2, handler.Requests[1].Query.TrimStart('?').Split('&').Length);
    }

    [Theory]
    [InlineData("example.com", "accountId=0123456789abcdef01234567&nonce=12345")]
    [InlineData("127.0.0.1", "accountId=0123456789abcdef01234567&nonce=0")]
    [InlineData("127.0.0.1", "accountId=0123456789abcdef01234567&nonce=12345&ct=1")]
    [InlineData("127.0.0.1", "accountId=0123456789abcdef01234567&nonce=1&nonce=2")]
    public async Task InvalidSessionsNeverReachExport(string host, string query)
    {
        using var handler = new Handler($$"""{"logged_in":true,"account_id":"{{Account}}","auth_query":"{{query}}","server_host":"{{host}}"}""");
        using var http = new HttpClient(handler);
        await Assert.ThrowsAnyAsync<Exception>(() => new OpenWfDataSource(http).ReadInventoryAsync());
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void WorldStateUsesTheActualBuildAndLocalServer()
    {
        var url = OpenWfDataSource.WorldStateUrl("2026.10.28.09.54");
        Assert.True(url.IsLoopback);
        Assert.Equal("/dynamic/worldState.php", url.AbsolutePath);
        Assert.Contains("2026.10.28.09.54%2F", url.Query, StringComparison.OrdinalIgnoreCase);
        Assert.ThrowsAny<Exception>(() => OpenWfDataSource.WorldStateUrl("2026.10.28.09.54&nonce=1"));
        Assert.ThrowsAny<Exception>(() => OpenWfDataSource.ValidateInventory("{\"error\":\"expired\"}"));
    }

    [Fact]
    public void OpenWfFractionalBalancesAndExhaustedStandingCanBeDisplayed()
    {
        string cache = Path.Combine(Path.GetTempPath(), "wftoolbox-test-" + Guid.NewGuid() + ".dat");
        var settings = new AppSettings { UseOpenWf = true, InventorySyncEnabled = true };
        using var inventory = new LocalInventoryService(settings, new MarketService(), new AccountMasteryService(settings), cache);
        try
        {
            inventory.ApplyInventoryJson(Inventory, DateTime.UtcNow, "OpenWF 测试");
            Assert.True(inventory.HasSnapshot);
            Assert.Equal(1234, inventory.Credits);
            Assert.Equal(50, inventory.Platinum);
            Assert.Equal(99, inventory.Endo);
            Assert.Equal(0, inventory.Standing!.DailyRemaining["CetusSyndicate"]);
        }
        finally { if (File.Exists(cache)) File.Delete(cache); }
    }
}
