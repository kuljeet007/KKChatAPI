using System.Security.Cryptography;
using System.Text;

namespace KKChat_API.Services;

public sealed record IceServerDto(string[] Urls, string? Username = null, string? Credential = null);
public sealed record TurnCredentialsResponse(IReadOnlyList<IceServerDto> IceServers, string IceTransportPolicy, long ExpiresAtUnix);

public interface ITurnCredentialsService
{
    TurnCredentialsResponse Generate(Guid userId, bool forceRelay);
}

/// <summary>
/// Generates time-limited Coturn HMAC-SHA1 credentials (RFC 5389) for WebRTC NAT traversal.
/// Supports `forceRelay = true` ("Always Relay Calls") so peers never expose their IP address!
/// </summary>
public sealed class TurnCredentialsService(IConfiguration config, TimeProvider timeProvider) : ITurnCredentialsService
{
    public TurnCredentialsResponse Generate(Guid userId, bool forceRelay)
    {
        var stunUrl = config["WebRTC:StunUrl"] ?? "stun:stun.l.google.com:19302";
        var turnUrl = config["WebRTC:TurnUrl"];
        var turnSecret = config["WebRTC:TurnSecret"];
        var ttlSeconds = int.TryParse(config["WebRTC:TurnTtlSeconds"], out var ttl) ? ttl : 3600;

        var expiresAt = timeProvider.GetUtcNow().ToUnixTimeSeconds() + ttlSeconds;
        var servers = new List<IceServerDto> { new([stunUrl]) };

        if (!string.IsNullOrWhiteSpace(turnUrl) && !string.IsNullOrWhiteSpace(turnSecret))
        {
            var username = $"{expiresAt}:{userId:N}";
            using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(turnSecret));
            var credential = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(username)));
            servers.Add(new IceServerDto([turnUrl], username, credential));
        }

        return new TurnCredentialsResponse(
            servers,
            forceRelay ? "relay" : "all",
            expiresAt);
    }
}
