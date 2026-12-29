using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace KKChat_API.Hubs;

/// <summary>
/// WebRTC signaling hub for 1-to-1 P2P and LiveKit group audio/video calls.
/// Full offer/answer/ICE/ringing signaling is implemented in Phase 5.
/// </summary>
[Authorize]
public sealed class CallHub(ILogger<CallHub> logger) : Hub
{
    public override async Task OnConnectedAsync()
    {
        logger.LogDebug("CallHub connected: {ConnectionId} User={User}", Context.ConnectionId, Context.UserIdentifier);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        logger.LogDebug("CallHub disconnected: {ConnectionId} User={User}", Context.ConnectionId, Context.UserIdentifier);
        await base.OnDisconnectedAsync(exception);
    }
}
