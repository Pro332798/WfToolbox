using System.Text.Json;
using WfToolbox.App.Services;
using Xunit;

namespace WfToolbox.Tests;

public class ForkUpdateTests
{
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
