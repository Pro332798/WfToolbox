using System.Text.Json;
using System.Net.Http;

namespace WfToolbox.App.Services;

internal sealed record ForkRelease(Version Version, Uri Page, string Notes);

/// <summary>Release notifications only. Downloaded files never enter the signed installer.</summary>
internal static class ForkUpdateService
{
    internal const string Repository = "Pro332798/WfToolbox";
    internal const string TagPrefix = "openwf-v";
    internal const string ApiUrl = "https://api.github.com/repos/" + Repository + "/releases?per_page=100";
    internal const string FallbackUrl = "https://raw.githubusercontent.com/" + Repository + "/main/openwf-release.json";
    internal static Version Current => typeof(ForkUpdateService).Assembly.GetName().Version!;

    internal static async Task<ForkRelease?> FetchLatestAsync(HttpClient http)
    {
        async Task<ForkRelease?> Read(string url)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("WfToolbox-OpenWF/" + Current);
            using var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            return Latest(await response.Content.ReadAsStringAsync());
        }
        try { return await Read(ApiUrl); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // The published index is refreshed only after a successful fork release.
            // It uses exactly the same release/page/asset validation as the API response.
            return await Read(FallbackUrl);
        }
    }

    internal static ForkRelease? Latest(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("发行版列表格式无效。");
        ForkRelease? latest = null;
        foreach (var row in doc.RootElement.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object ||
                !row.TryGetProperty("tag_name", out var tagValue) || tagValue.ValueKind != JsonValueKind.String ||
                !row.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
                !row.TryGetProperty("prerelease", out var preview) || preview.ValueKind != JsonValueKind.False) continue;
            string tag = tagValue.GetString()!;
            if (!tag.StartsWith(TagPrefix, StringComparison.Ordinal) ||
                !Version.TryParse(tag[TagPrefix.Length..], out var version) ||
                tag != TagPrefix + version || version.Build < 0) continue;
            if (!row.TryGetProperty("html_url", out var pageValue) || pageValue.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(pageValue.GetString(), UriKind.Absolute, out var page) ||
                page.Scheme != "https" || page.Host != "github.com" || !string.IsNullOrEmpty(page.UserInfo) ||
                page.AbsolutePath != "/" + Repository + "/releases/tag/" + tag || page.Query.Length != 0 || page.Fragment.Length != 0) continue;
            string expectedAsset = $"WfToolbox-OpenWF-v{version}-win-x64.zip";
            if (!row.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array ||
                !assets.EnumerateArray().Any(asset => asset.ValueKind == JsonValueKind.Object &&
                    asset.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String && name.GetString() == expectedAsset)) continue;
            string notes = row.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString() ?? "" : "";
            if (notes.Length > 1000) notes = notes[..1000] + "…";
            if (latest == null || version > latest.Version) latest = new ForkRelease(version, page, notes);
        }
        return latest;
    }
}
