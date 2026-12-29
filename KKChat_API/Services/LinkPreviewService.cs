using System.Net;
using System.Net.Sockets;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.Caching.Hybrid;

namespace KKChat_API.Services;

public sealed record LinkPreviewDto(
    string Url,
    string Domain,
    string? Title,
    string? Description,
    string? ImageUrl);

public interface ILinkPreviewService
{
    Task<LinkPreviewDto?> FetchAsync(string url, CancellationToken ct = default);
}

/// <summary>
/// SSRF-protected OpenGraph link preview fetcher backed by AngleSharp + HybridCache.
/// Blocks all loopback, private RFC1918, link-local, multicast, and cloud metadata IPs.
/// </summary>
public sealed class LinkPreviewService(
    HttpClient httpClient,
    HybridCache cache,
    ILogger<LinkPreviewService> logger) : ILinkPreviewService
{
    public static bool IsPublicIpAddress(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return false;
        if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal) return false;

        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            if (b[0] == 0) return false;                           // 0.0.0.0/8
            if (b[0] == 10) return false;                          // 10.0.0.0/8
            if (b[0] == 127) return false;                         // 127.0.0.0/8
            if (b[0] == 169 && b[1] == 254) return false;          // 169.254.0.0/16 (cloud metadata!)
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return false; // 172.16.0.0/12
            if (b[0] == 192 && b[1] == 168) return false;          // 192.168.0.0/16
            if (b[0] >= 224) return false;                         // Multicast / reserved
        }
        return true;
    }

    public async Task<LinkPreviewDto?> FetchAsync(string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        // Reject raw private IPs or localhost directly
        if (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return null;

        if (IPAddress.TryParse(uri.Host, out var literalIp) && !IsPublicIpAddress(literalIp))
            return null;

        var cacheKey = $"linkpreview:{uri.AbsoluteUri}";
        return await cache.GetOrCreateAsync(
            cacheKey,
            async cancel =>
            {
                try
                {
                    var addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, cancel);
                    if (addresses.Length == 0 || addresses.Any(a => !IsPublicIpAddress(a)))
                        return null;

                    using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                    req.Headers.UserAgent.ParseAdd("KKChatLinkBot/1.0");
                    using var res = await httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancel);
                    if (!res.IsSuccessStatusCode) return null;

                    var contentType = res.Content.Headers.ContentType?.MediaType ?? "";
                    if (!contentType.Contains("html", StringComparison.OrdinalIgnoreCase)) return null;

                    // Read at most 256 KB
                    await using var stream = await res.Content.ReadAsStreamAsync(cancel);
                    var buffer = new byte[256 * 1024];
                    var total = 0;
                    int read;
                    while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), cancel)) > 0)
                        total += read;

                    var html = System.Text.Encoding.UTF8.GetString(buffer, 0, total);
                    var parser = new HtmlParser();
                    var doc = await parser.ParseDocumentAsync(html, cancel);

                    string? Meta(string prop) =>
                        doc.QuerySelector($"meta[property='{prop}']")?.GetAttribute("content")?.Trim()
                        ?? doc.QuerySelector($"meta[name='{prop}']")?.GetAttribute("content")?.Trim();

                    var title = Meta("og:title") ?? doc.Title?.Trim();
                    var desc = Meta("og:description") ?? Meta("description");
                    var img = Meta("og:image");

                    if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(desc))
                        return null;

                    return new LinkPreviewDto(uri.AbsoluteUri, uri.Host, title, desc, img);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogDebug(ex, "Link preview failed for {Host}", uri.Host);
                    return null;
                }
            },
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromHours(1) },
            cancellationToken: ct);
    }
}
