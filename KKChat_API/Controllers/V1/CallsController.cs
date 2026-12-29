using KKChat_API.Repositories;
using KKChat_API.Services;
using Livekit.Server.Sdk.Dotnet;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

public sealed record CreateCallLinkRequest(byte CallType = 2);
public sealed record LiveKitTokenRequest(string RoomId, string DisplayName);

[Authorize]
[Route("api/v1/calls")]
public sealed class CallsController(
    ICallRepository callRepo,
    ITurnCredentialsService turnService,
    IConfiguration config) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetHistory([FromQuery] string filter = "all", [FromQuery] int limit = 50, CancellationToken ct = default)
    {
        var safeFilter = filter == "missed" ? "missed" : "all";
        return Ok(await callRepo.GetHistoryAsync(CurrentUserId, safeFilter, Math.Clamp(limit, 1, 100), ct));
    }

    [HttpPost("link")]
    public async Task<IActionResult> CreateLink([FromBody] CreateCallLinkRequest req, CancellationToken ct)
    {
        var link = await callRepo.CreateLinkAsync(CurrentUserId, req.CallType == 1 ? (byte)1 : (byte)2, ct);
        return Ok(new { link.Id, link.RoomId, link.JoinLinkCode, joinUrl = $"https://kkchat.app/call/{link.JoinLinkCode}" });
    }

    [HttpGet("turn-credentials")]
    public IActionResult GetTurnCredentials([FromQuery] bool forceRelay = false) =>
        Ok(turnService.Generate(CurrentUserId, forceRelay));

    [HttpPost("livekit-token")]
    public IActionResult GetLiveKitToken([FromBody] LiveKitTokenRequest req)
    {
        var apiKey = config["LiveKit:ApiKey"];
        var apiSecret = config["LiveKit:ApiSecret"];
        var serverUrl = config["LiveKit:Url"];

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "LiveKit SFU credentials are not configured yet." });

        var token = new AccessToken(apiKey, apiSecret)
            .WithIdentity(CurrentUserId.ToString())
            .WithName(req.DisplayName)
            .WithGrants(new VideoGrants { RoomJoin = true, Room = req.RoomId, CanPublish = true, CanSubscribe = true });

        return Ok(new { serverUrl, token = token.ToJwt() });
    }
}
