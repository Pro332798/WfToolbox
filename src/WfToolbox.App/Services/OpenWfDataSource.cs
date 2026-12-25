using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WfToolbox.App.Services;

/// <summary>Only the running, loopback OpenWF session is used. Credentials never leave memory.</summary>
internal sealed class OpenWfDataSource
{
    internal static OpenWfDataSource Shared { get; } = new();
    private readonly HttpClient _http;
    private readonly string _directory;
    private readonly string _route = "/wftoolbox/session/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    private readonly SemaphoreSlim _bridgeLock = new(1, 1);
    private DateTime _lastBridgeAttempt;

    internal OpenWfDataSource(HttpClient? http = null, string? directory = null)
    {
        _http = http ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(8) };
        _directory = directory ?? AppContext.BaseDirectory;
    }

    private async Task<string> BodyAsync(HttpResponseMessage response, int limit)
    {
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("OpenWF 响应超过大小限制。");
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        while (true)
        {
            int count = await stream.ReadAsync(chunk, deadline.Token);
            if (count == 0) break;
            if (count > limit - buffer.Length) throw new InvalidDataException("OpenWF 响应超过大小限制。");
            buffer.Write(chunk, 0, count);
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private async Task EnsureBridgeAsync()
    {
        await _bridgeLock.WaitAsync();
        try
        {
            if (DateTime.UtcNow - _lastBridgeAttempt < TimeSpan.FromSeconds(20))
                throw new InvalidOperationException("OpenWF 连接正在初始化，请稍后刷新。");
            _lastBridgeAttempt = DateTime.UtcNow;
            using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("WfToolbox.OpenWF.Bridge.pluto")
                ?? throw new InvalidOperationException("缺少 OpenWF 桥接资源。");
            using var reader = new StreamReader(resource);
            string script = (await reader.ReadToEndAsync()).Replace("local route = \"/wftoolbox/session\"", $"local route = \"{_route}\"");
            string path = Path.Combine(_directory, "WfToolboxOpenWF.bridge.pluto");
            await File.WriteAllTextAsync(path, script, new UTF8Encoding(false));
            string encoded = Uri.EscapeDataString(path);
            using var stop = await _http.GetAsync("http://127.0.0.1:6155/stop_script?" + encoded);
            using var start = await _http.GetAsync("http://127.0.0.1:6155/start_script?" + encoded);
            if (!start.IsSuccessStatusCode) throw new InvalidOperationException("OpenWF 无法启动本地只读桥接。");
        }
        finally { _bridgeLock.Release(); }
    }

    // Keep this class private and avoid records/ToString, which could expose the nonce.
    private sealed class Session
    {
        internal string Account = "";
        internal string Nonce = "";
    }

    internal static bool IsLocalHost(string? host) => host?.ToLowerInvariant() is
        "127.0.0.1" or "localhost" or "::1" or "[::1]" or "127.0.0.1:80" or "localhost:80" or "[::1]:80";

    private static Session ParseSession(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("logged_in", out var logged) || logged.ValueKind != JsonValueKind.True)
            throw new InvalidOperationException("请先登录本机 OpenWF 游戏，再同步库存。");
        if (!IsLocalHost(root.GetProperty("server_host").GetString()))
            throw new InvalidOperationException("当前游戏未连接本机 SpaceNinjaServer（HTTP 80）。");
        string id = root.GetProperty("account_id").GetString() ?? "";
        string query = root.GetProperty("auth_query").GetString() ?? "";
        if (!Regex.IsMatch(id, "\\A[0-9a-fA-F]{24}\\z") || query.Length > 4096)
            throw new InvalidDataException("OpenWF 会话格式无效。");
        var fields = query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).ToArray();
        if (fields.Length != 2 || fields.Any(p => p.Length != 2) || fields.Count(p => p[0] == "accountId") != 1 || fields.Count(p => p[0] == "nonce") != 1)
            throw new InvalidDataException("OpenWF 会话参数无效。");
        string account = Uri.UnescapeDataString(fields.Single(p => p[0] == "accountId")[1]);
        string nonce = Uri.UnescapeDataString(fields.Single(p => p[0] == "nonce")[1]);
        if (account != id || !Regex.IsMatch(nonce, "\\A[0-9]+\\z") || !ulong.TryParse(nonce, out ulong n) || n is 0 or > 9007199254740991)
            throw new InvalidDataException("OpenWF 临时会话已失效，请重新登录游戏。");
        return new Session { Account = account, Nonce = nonce };
    }

    internal async Task<string> ReadInventoryAsync()
    {
        try
        {
            var url = "http://127.0.0.1:6155" + _route;
            using var first = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            Session session;
            if (first.StatusCode == HttpStatusCode.NotFound)
            {
                await EnsureBridgeAsync();
                using var retry = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                if (!retry.IsSuccessStatusCode) throw new InvalidOperationException("OpenWF 桥接暂不可用。");
                session = ParseSession(await BodyAsync(retry, 16384));
            }
            else
            {
                if (!first.IsSuccessStatusCode) throw new InvalidOperationException("OpenWF 桥接暂不可用。");
                session = ParseSession(await BodyAsync(first, 16384));
            }
            string export = "http://127.0.0.1/custom/export?accountId=" + Uri.EscapeDataString(session.Account) + "&nonce=" + Uri.EscapeDataString(session.Nonce);
            using var response = await _http.GetAsync(export, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("本地库存读取失败，请检查登录状态和服务端 export 权限。");
            string json = await BodyAsync(response, 64 * 1024 * 1024);
            ValidateInventory(json);
            return json;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        { throw new InvalidOperationException("无法连接 OpenWF 本地服务，请启动 SpaceNinjaServer 并登录游戏。"); }
        catch (JsonException) { throw new InvalidDataException("OpenWF 返回的库存或会话数据格式无效。"); }
    }

    internal static void ValidateInventory(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("RegularCredits", out _) || !root.TryGetProperty("MiscItems", out var items) || items.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("OpenWF 返回的内容不是有效库存。");
    }

    internal static Uri WorldStateUrl(string version)
    {
        if (!Regex.IsMatch(version, "\\A[0-9]{4}(\\.[0-9]{2}){4}\\z")) throw new InvalidDataException("OpenWF 游戏版本格式无效。");
        return new Uri("http://127.0.0.1/dynamic/worldState.php?buildLabel=" + Uri.EscapeDataString(version + "/"));
    }

    internal async Task<string> ReadWorldStateAsync()
    {
        try
        {
            using var buildResponse = await _http.GetAsync("http://127.0.0.1:6155/game_version", HttpCompletionOption.ResponseHeadersRead);
            if (!buildResponse.IsSuccessStatusCode) throw new InvalidOperationException("请启动 OpenWF 游戏以读取本地世界状态。");
            using var build = JsonDocument.Parse(await BodyAsync(buildResponse, 16384));
            var url = WorldStateUrl(build.RootElement.GetProperty("build_version").GetString() ?? "");
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("无法读取 SpaceNinjaServer 世界状态。");
            return await BodyAsync(response, 8 * 1024 * 1024);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        { throw new InvalidOperationException("无法连接 OpenWF 本地世界状态服务。"); }
    }
}

internal static class OpenWfMode
{
    internal static bool Enabled => true;
}
