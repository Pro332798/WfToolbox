using System.Text.Json;
using WfToolbox.App.Services;
using Xunit;
using System.Net;
using System.Net.Http;

namespace WfToolbox.Tests;

public class ForkUpdateTests
{
    private sealed class FeedHandler(HttpStatusCode apiStatus, string apiBody, string fallbackBody) : HttpMessageHandler
    {
        internal List<string> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string url = request.RequestUri!.AbsoluteUri;
            Requests.Add(url);
            bool api = url == ForkUpdateService.ApiUrl;
            return Task.FromResult(new HttpResponseMessage(api ? apiStatus : HttpStatusCode.OK)
                { Content = new StringContent(api ? apiBody : fallbackBody) });
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "quota exceeded")]
    [InlineData(HttpStatusCode.TooManyRequests, "quota exceeded")]
    [InlineData(HttpStatusCode.OK, "invalid json")]
    public async Task ApiFailuresUseTheValidatedPublishedIndex(HttpStatusCode status, string apiBody)
    {
        using var handler = new FeedHandler(status, apiBody,
            JsonSerializer.Serialize(new[] { Release("openwf-v1.1.0.2") }));
        using var http = new HttpClient(handler);
        Assert.Equal(new Version(1, 1, 0, 2), (await ForkUpdateService.FetchLatestAsync(http))!.Version);
        Assert.Equal(new[] { ForkUpdateService.ApiUrl, ForkUpdateService.FallbackUrl }, handler.Requests);
    }

    [Fact]
    public async Task SuccessfulApiDoesNotNeedTheFallback()
    {
        using var handler = new FeedHandler(HttpStatusCode.OK, "[]", "invalid json");
        using var http = new HttpClient(handler);
        Assert.Null(await ForkUpdateService.FetchLatestAsync(http));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task FallbackCannotRedirectToAnotherRepository()
    {
        using var handler = new FeedHandler(HttpStatusCode.Forbidden, "quota exceeded",
            JsonSerializer.Serialize(new[] { Release("openwf-v1.1.0.2", page: "https://example.com/download") }));
        using var http = new HttpClient(handler);
        Assert.Null(await ForkUpdateService.FetchLatestAsync(http));
    }

    private static object Release(string tag, bool draft = false, bool preview = false, string? page = null, bool asset = true) => new
    {
        tag_name = tag, draft, prerelease = preview,
        html_url = page ?? "https://github.com/Pro332798/WfToolbox/releases/tag/" + tag,
        body = "测试发行版",
        assets = asset ? new[] { new { name = "WfToolbox-OpenWF-v" + tag.Replace("openwf-v", "") + "-win-x64.zip" } } : []
    };

    [Fact]
    public void ChoosesHighestStableForkBuildOnly()
    {
        string json = JsonSerializer.Serialize(new[] {
            Release("v99.0.0"), Release("openwf-v1.1.0.1"), Release("openwf-v1.2.0.3"),
            Release("openwf-v9.0.0", draft: true), Release("openwf-v8.0.0", preview: true) });
        var result = ForkUpdateService.Latest(json);
        Assert.Equal(new Version(1, 2, 0, 3), result!.Version);
    }

    [Theory]
    [InlineData("https://evil.example/Pro332798/WfToolbox/releases/tag/openwf-v1.1.0.1")]
    [InlineData("http://github.com/Pro332798/WfToolbox/releases/tag/openwf-v1.1.0.1")]
    [InlineData("https://github.com/KaiGe-Martin/WfToolbox/releases/tag/openwf-v1.1.0.1")]
    [InlineData("https://github.com/Pro332798/WfToolbox/releases/tag/openwf-v1.1.0.1?redirect=evil")]
    public void RejectsPagesOutsideTheForkRelease(string page) =>
        Assert.Null(ForkUpdateService.Latest(JsonSerializer.Serialize(new[] { Release("openwf-v1.1.0.1", page: page) })));

    [Fact]
    public void RequiresARealDownloadAndHandlesEmptyRepository()
    {
        Assert.Null(ForkUpdateService.Latest("[]"));
        Assert.Null(ForkUpdateService.Latest(JsonSerializer.Serialize(new[] { Release("openwf-v1.1.0.1", asset: false) })));
    }
}
