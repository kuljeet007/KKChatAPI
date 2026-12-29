using System.Security.Claims;
using KKChat_API.Models.DTOs;
using KKChat_API.Repositories;
using KKChat_API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace KKChat_API.Hubs;

/// <summary>
/// Core real-time messaging hub (SignalR 11 + MessagePack + multi-device presence + non-blocking push queue).
/// </summary>
[Authorize]
public sealed class ChatHub(
    IChatRepository chatRepo,
    IPresenceService presence,
    IBackgroundEventQueue bgQueue,
    TimeProvider timeProvider,
    ILogger<ChatHub> logger) : Hub
{
    private Guid CurrentUserId =>
        Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub"), out var id)
            ? id
            : throw new HubException("UNAUTHORIZED");

    public override async Task OnConnectedAsync()
    {
        var userId = CurrentUserId;
        await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");

        // Join every active conversation room so broadcasts reach all user devices instantly
        var convs = await chatRepo.GetConversationsAsync(userId, "all", Context.ConnectionAborted);
        foreach (var c in convs)
            await Groups.AddToGroupAsync(Context.ConnectionId, $"conv:{c.Id}");

        var becameOnline = presence.AddConnection(userId, Context.ConnectionId);
        if (becameOnline)
        {
            await Clients.All.SendAsync("UserPresenceChanged", new
            {
                userId,
                isOnline = true,
                lastSeenAt = (DateTime?)null
            });
        }

        logger.LogDebug("ChatHub connected User={UserId} Conn={ConnId} Rooms={Count}", userId, Context.ConnectionId, convs.Count);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = CurrentUserId;
        var wentOffline = presence.RemoveConnection(userId, Context.ConnectionId);
        if (wentOffline)
        {
            await Clients.All.SendAsync("UserPresenceChanged", new
            {
                userId,
                isOnline = false,
                lastSeenAt = timeProvider.GetUtcNow().UtcDateTime
            });
        }
        await base.OnDisconnectedAsync(exception);
    }

    public async Task JoinConversationGroup(Guid conversationId) =>
        await Groups.AddToGroupAsync(Context.ConnectionId, $"conv:{conversationId}");

    public async Task<MessageDto> SendMessage(SendMessageRequest request)
    {
        var senderId = CurrentUserId;
        var msg = await chatRepo.SendMessageAsync(senderId, request, Context.ConnectionAborted);

        await Clients.Group($"conv:{msg.ConversationId}").SendAsync("ReceiveMessage", msg);
        await bgQueue.EnqueueAsync(new BackgroundChatEvent("message", msg.ConversationId, senderId, msg.Id, msg.IsSilent), Context.ConnectionAborted);
        return msg;
    }

    public async Task MarkDelivered(MarkDeliveredRequest request)
    {
        var userId = CurrentUserId;
        if (request.MessageIds.Length == 0) return;

        await chatRepo.MarkDeliveredBatchAsync(userId, request.MessageIds, Context.ConnectionAborted);
        await Clients.Group($"conv:{request.ConversationId}").SendAsync("MessageStatusUpdated", new
        {
            conversationId = request.ConversationId,
            messageIds = request.MessageIds,
            userId,
            status = "delivered",
            timestamp = timeProvider.GetUtcNow().UtcDateTime
        });
    }

    public async Task MarkRead(MarkReadRequest request)
    {
        var userId = CurrentUserId;
        await chatRepo.MarkReadUpToAsync(userId, request.ConversationId, request.UpToMessageId, Context.ConnectionAborted);
        await Clients.Group($"conv:{request.ConversationId}").SendAsync("MessageStatusUpdated", new
        {
            conversationId = request.ConversationId,
            upToMessageId = request.UpToMessageId,
            userId,
            status = "read",
            timestamp = timeProvider.GetUtcNow().UtcDateTime
        });
    }

    public async Task StartTyping(TypingRequest request) =>
        await Clients.OthersInGroup($"conv:{request.ConversationId}").SendAsync("TypingChanged", new
        {
            conversationId = request.ConversationId,
            userId = CurrentUserId,
            mode = request.Mode
        });

    public async Task StopTyping(TypingRequest request) =>
        await Clients.OthersInGroup($"conv:{request.ConversationId}").SendAsync("TypingChanged", new
        {
            conversationId = request.ConversationId,
            userId = CurrentUserId,
            mode = "stop"
        });

    public async Task EditMessage(MessageEditRequest request)
    {
        var res = await chatRepo.EditMessageAsync(CurrentUserId, request.MessageId, request.NewBody, Context.ConnectionAborted);
        if (!res.Ok || res.ConversationId is null)
            throw new HubException("EDIT_NOT_ALLOWED");

        await Clients.Group($"conv:{res.ConversationId}").SendAsync("MessageEdited", new
        {
            conversationId = res.ConversationId,
            messageId = request.MessageId,
            body = request.NewBody,
            editedAt = res.EditedAt
        });
    }

    public async Task DeleteMessage(MessageDeleteRequest request)
    {
        var res = await chatRepo.DeleteMessageAsync(CurrentUserId, request.MessageId, request.ForEveryone, Context.ConnectionAborted);
        if (!res.Ok || res.ConversationId is null)
            throw new HubException("DELETE_NOT_ALLOWED");

        if (request.ForEveryone)
        {
            await Clients.Group($"conv:{res.ConversationId}").SendAsync("MessageDeleted", new
            {
                conversationId = res.ConversationId,
                messageId = request.MessageId,
                scope = "everyone",
                deletedAt = timeProvider.GetUtcNow().UtcDateTime
            });
        }
    }

    public async Task ToggleReaction(MessageReactionRequest request)
    {
        var res = await chatRepo.ToggleReactionAsync(CurrentUserId, request.MessageId, request.Emoji, Context.ConnectionAborted);
        if (!res.Ok || res.ConversationId is null)
            throw new HubException("REACTION_NOT_ALLOWED");

        await Clients.Group($"conv:{res.ConversationId}").SendAsync("ReactionUpdated", new
        {
            conversationId = res.ConversationId,
            messageId = request.MessageId,
            userId = CurrentUserId,
            emoji = request.Emoji,
            action = res.Action
        });
    }

    public Task<IReadOnlyCollection<Guid>> GetOnlineUsers() =>
        Task.FromResult(presence.GetOnlineUsers());

    public Task Heartbeat() => Task.CompletedTask;
}
