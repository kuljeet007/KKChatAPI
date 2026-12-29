using System.Security.Claims;
using KKChat_API.Repositories;
using KKChat_API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace KKChat_API.Hubs;

public sealed record InitiateCallPayload(Guid? ConversationId, Guid[] TargetUserIds, byte CallType = 1, bool IsGroup = false);
public sealed record SignalPayload(Guid CallId, Guid TargetUserId, string DataJson);
public sealed record CallActionPayload(Guid CallId, Guid[] NotifyUserIds, string? Reason = null);

/// <summary>
/// WebRTC P2P & LiveKit SFU signaling hub for 1-to-1 and group audio/video calls.
/// </summary>
[Authorize]
public sealed class CallHub(
    ICallRepository callRepo,
    ITurnCredentialsService turnService,
    ILogger<CallHub> logger) : Hub
{
    private Guid CurrentUserId =>
        Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub"), out var id)
            ? id
            : throw new HubException("UNAUTHORIZED");

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"calluser:{CurrentUserId}");
        await base.OnConnectedAsync();
    }

    public async Task<object> InitiateCall(InitiateCallPayload req)
    {
        var callerId = CurrentUserId;
        var roomId = $"kk_{Guid.NewGuid():N}";
        var call = await callRepo.StartCallAsync(callerId, req.ConversationId, req.CallType, req.IsGroup, roomId, req.TargetUserIds, Context.ConnectionAborted);
        var turn = turnService.Generate(callerId, forceRelay: false);

        foreach (var targetId in req.TargetUserIds)
        {
            await Clients.Group($"calluser:{targetId}").SendAsync("IncomingCall", new
            {
                callId = call.Id,
                conversationId = call.ConversationId,
                callerId,
                callType = call.CallType,
                isGroup = call.IsGroup,
                roomId = call.RoomId
            });
        }

        logger.LogInformation("Call {CallId} initiated by {Caller} (Type={Type}, Group={Group})", call.Id, callerId, req.CallType, req.IsGroup);
        return new { call, turn };
    }

    public async Task RingingAck(Guid callId, Guid callerId)
    {
        await callRepo.UpdateParticipantStateAsync(callId, CurrentUserId, 2, Context.ConnectionAborted);
        await Clients.Group($"calluser:{callerId}").SendAsync("CallStateChanged", new { callId, state = "ringing", userId = CurrentUserId });
    }

    public async Task AcceptCall(Guid callId, Guid callerId)
    {
        await callRepo.UpdateParticipantStateAsync(callId, CurrentUserId, 3, Context.ConnectionAborted);
        await Clients.Group($"calluser:{callerId}").SendAsync("CallAccepted", new { callId, userId = CurrentUserId });
    }

    public async Task DeclineCall(CallActionPayload req)
    {
        await callRepo.UpdateParticipantStateAsync(req.CallId, CurrentUserId, 4, Context.ConnectionAborted);
        await callRepo.EndCallAsync(req.CallId, 5, Context.ConnectionAborted);
        foreach (var uid in req.NotifyUserIds)
            await Clients.Group($"calluser:{uid}").SendAsync("CallEnded", new { callId = req.CallId, reason = "declined" });
    }

    public Task SendOffer(SignalPayload p) =>
        Clients.Group($"calluser:{p.TargetUserId}").SendAsync("ReceiveOffer", new { p.CallId, fromUserId = CurrentUserId, sdpJson = p.DataJson });

    public Task SendAnswer(SignalPayload p) =>
        Clients.Group($"calluser:{p.TargetUserId}").SendAsync("ReceiveAnswer", new { p.CallId, fromUserId = CurrentUserId, sdpJson = p.DataJson });

    public Task SendIceCandidate(SignalPayload p) =>
        Clients.Group($"calluser:{p.TargetUserId}").SendAsync("ReceiveIceCandidate", new { p.CallId, fromUserId = CurrentUserId, candidateJson = p.DataJson });

    public Task RequestVideoUpgrade(Guid callId, Guid targetUserId) =>
        Clients.Group($"calluser:{targetUserId}").SendAsync("SwitchToVideoRequest", new { callId, fromUserId = CurrentUserId });

    public async Task EndCall(CallActionPayload req)
    {
        var ended = await callRepo.EndCallAsync(req.CallId, 3, Context.ConnectionAborted);
        foreach (var uid in req.NotifyUserIds)
            await Clients.Group($"calluser:{uid}").SendAsync("CallEnded", new { callId = req.CallId, reason = req.Reason ?? "ended", durationSeconds = ended?.DurationSeconds ?? 0 });
    }
}
