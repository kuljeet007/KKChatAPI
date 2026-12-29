using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace KKChat_API.Hubs;

/// <summary>
/// Real-time messaging hub for KKChat (SignalR 11 + MessagePack + JWT refresh).
/// Core SendMessage / Receipts / Typing / Reactions / Sync handlers are added in Phase 2.
/// </summary>
[Authorize]
public sealed class ChatHub(ILogger<ChatHub> logger) : Hub
{
    public override async Task OnConnectedAsync()
    {
        logger.LogDebug("ChatHub connected: {ConnectionId} User={User}", Context.ConnectionId, Context.UserIdentifier);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        logger.LogDebug("ChatHub disconnected: {ConnectionId} User={User}", Context.ConnectionId, Context.UserIdentifier);
        await base.OnDisconnectedAsync(exception);
    }

    public Task Heartbeat() => Task.CompletedTask;
}
