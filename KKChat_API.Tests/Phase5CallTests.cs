using KKChat_API.Services;
using Microsoft.Extensions.Configuration;

namespace KKChat_API.Tests;

public sealed class Phase5CallTests
{
    [Fact]
    public void TurnCredentialsService_Generates_HMAC_Creds_And_Respects_ForceRelay()
    {
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WebRTC:StunUrl"] = "stun:stun.example.com:3478",
                ["WebRTC:TurnUrl"] = "turn:turn.example.com:3478",
                ["WebRTC:TurnSecret"] = "SuperSecretCoturnKey123",
                ["WebRTC:TurnTtlSeconds"] = "3600"
            })
            .Build();

        var svc = new TurnCredentialsService(cfg, TimeProvider.System);
        var resp = svc.Generate(Guid.NewGuid(), forceRelay: true);

        Assert.Equal("relay", resp.IceTransportPolicy);
        Assert.Equal(2, resp.IceServers.Count);
        Assert.False(string.IsNullOrWhiteSpace(resp.IceServers[1].Username));
        Assert.False(string.IsNullOrWhiteSpace(resp.IceServers[1].Credential));
    }
}
