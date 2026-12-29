using System.Data;
using Dapper;
using KKChat_API.Models.DTOs;

namespace KKChat_API.Repositories;

public interface IChatRepository
{
    Task<ConversationDto?> GetOrCreateDirectAsync(Guid userId, Guid peerUserId, CancellationToken ct);
    Task<ConversationDto?> GetOrCreateSelfAsync(Guid userId, CancellationToken ct);
    Task<ConversationDto?> GetConversationByIdAsync(Guid userId, Guid convId, CancellationToken ct);
    Task<IReadOnlyList<ConversationDto>> GetConversationsAsync(Guid userId, string filter, CancellationToken ct);
    Task<ConversationDto?> UpdateSettingsAsync(Guid userId, Guid convId, UpdateConversationSettingsRequest req, CancellationToken ct);
    Task ClearForUserAsync(Guid userId, Guid convId, CancellationToken ct);

    Task<MessageDto> SendMessageAsync(Guid senderId, SendMessageRequest req, CancellationToken ct);
    Task<IReadOnlyList<MessageDto>> GetMessagesPageAsync(Guid userId, Guid convId, long? beforeId, int limit, CancellationToken ct);
    Task MarkDeliveredBatchAsync(Guid userId, IReadOnlyList<long> messageIds, CancellationToken ct);
    Task MarkReadUpToAsync(Guid userId, Guid convId, long upToMessageId, CancellationToken ct);
    Task<MessageActionResult> EditMessageAsync(Guid userId, long messageId, string newBody, CancellationToken ct);
    Task<MessageActionResult> DeleteMessageAsync(Guid userId, long messageId, bool forAll, CancellationToken ct);
    Task<MessageActionResult> ToggleReactionAsync(Guid userId, long messageId, string emoji, CancellationToken ct);
    Task<bool> ToggleStarAsync(Guid userId, long messageId, CancellationToken ct);
    Task<PinToggleResult?> TogglePinAsync(Guid userId, long messageId, int hours, CancellationToken ct);
    Task<IReadOnlyList<StarredMessageDto>> GetStarredAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<SearchMessageDto>> SearchMessagesAsync(Guid userId, string query, Guid? convId, int limit, CancellationToken ct);
}

public sealed class ChatRepository(ISqlExecutor sql) : IChatRepository
{
    public Task<ConversationDto?> GetOrCreateDirectAsync(Guid userId, Guid peerUserId, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<ConversationDto>("dbo.usp_Conv_GetOrCreateDirect", new { UserId = userId, PeerUserId = peerUserId }, ct);

    public Task<ConversationDto?> GetOrCreateSelfAsync(Guid userId, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<ConversationDto>("dbo.usp_Conv_GetOrCreateSelf", new { UserId = userId }, ct);

    public Task<ConversationDto?> GetConversationByIdAsync(Guid userId, Guid convId, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<ConversationDto>("dbo.usp_Conv_GetByIdForUser", new { UserId = userId, ConversationId = convId }, ct);

    public Task<IReadOnlyList<ConversationDto>> GetConversationsAsync(Guid userId, string filter, CancellationToken ct) =>
        sql.QueryAsync<ConversationDto>("dbo.usp_Conv_GetListForUser", new { UserId = userId, Filter = filter }, ct);

    public Task<ConversationDto?> UpdateSettingsAsync(Guid userId, Guid convId, UpdateConversationSettingsRequest req, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<ConversationDto>("dbo.usp_Conv_UpdateParticipantSettings", new
        {
            UserId = userId,
            ConversationId = convId,
            req.IsPinned,
            req.IsArchived,
            req.IsLocked,
            req.IsFavorite,
            req.MutedUntil,
            req.ClearMute,
            req.DraftText,
            req.UpdateDraft,
            req.ThemeAccentOverride,
            req.WallpaperOverride
        }, ct);

    public Task ClearForUserAsync(Guid userId, Guid convId, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Conv_ClearForUser", new { UserId = userId, ConversationId = convId }, ct);

    public async Task<MessageDto> SendMessageAsync(Guid senderId, SendMessageRequest req, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<MessageDto>("dbo.usp_Msg_Send", new
        {
            req.ClientMessageId,
            req.ConversationId,
            SenderId = senderId,
            req.Type,
            req.Body,
            req.MetadataJson,
            req.ReplyToMessageId,
            req.IsViewOnce,
            req.IsSilent
        }, ct))!;

    public Task<IReadOnlyList<MessageDto>> GetMessagesPageAsync(Guid userId, Guid convId, long? beforeId, int limit, CancellationToken ct) =>
        sql.QueryAsync<MessageDto>("dbo.usp_Msg_GetPage", new
        {
            UserId = userId,
            ConversationId = convId,
            BeforeId = beforeId,
            Limit = Math.Clamp(limit, 1, 100)
        }, ct);

    public Task MarkDeliveredBatchAsync(Guid userId, IReadOnlyList<long> messageIds, CancellationToken ct)
    {
        var table = new DataTable();
        table.Columns.Add("ItemId", typeof(long));
        foreach (var id in messageIds.Distinct()) table.Rows.Add(id);

        var parms = new DynamicParameters();
        parms.Add("@UserId", userId);
        parms.Add("@MessageIds", table.AsTableValuedParameter("dbo.udtt_BigIntList"));
        return sql.ExecuteAsync("dbo.usp_Msg_MarkDeliveredBatch", parms, ct);
    }

    public Task MarkReadUpToAsync(Guid userId, Guid convId, long upToMessageId, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Msg_MarkReadUpTo", new { UserId = userId, ConversationId = convId, UpToMessageId = upToMessageId }, ct);

    public async Task<MessageActionResult> EditMessageAsync(Guid userId, long messageId, string newBody, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<MessageActionResult>("dbo.usp_Msg_Edit", new { UserId = userId, MessageId = messageId, NewBody = newBody }, ct))
        ?? new MessageActionResult(false, null);

    public async Task<MessageActionResult> DeleteMessageAsync(Guid userId, long messageId, bool forAll, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<MessageActionResult>("dbo.usp_Msg_Delete", new { UserId = userId, MessageId = messageId, ForAll = forAll }, ct))
        ?? new MessageActionResult(false, null);

    public async Task<MessageActionResult> ToggleReactionAsync(Guid userId, long messageId, string emoji, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<MessageActionResult>("dbo.usp_Msg_ToggleReaction", new { UserId = userId, MessageId = messageId, Emoji = emoji }, ct))
        ?? new MessageActionResult(false, null);

    public Task<bool> ToggleStarAsync(Guid userId, long messageId, CancellationToken ct) =>
        sql.ExecuteScalarAsync<bool>("dbo.usp_Msg_StarToggle", new { UserId = userId, MessageId = messageId }, ct);

    public Task<PinToggleResult?> TogglePinAsync(Guid userId, long messageId, int hours, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<PinToggleResult>("dbo.usp_Msg_PinToggle", new { UserId = userId, MessageId = messageId, Hours = hours }, ct);

    public Task<IReadOnlyList<StarredMessageDto>> GetStarredAsync(Guid userId, CancellationToken ct) =>
        sql.QueryAsync<StarredMessageDto>("dbo.usp_Msg_GetStarred", new { UserId = userId }, ct);

    public Task<IReadOnlyList<SearchMessageDto>> SearchMessagesAsync(Guid userId, string query, Guid? convId, int limit, CancellationToken ct) =>
        sql.QueryAsync<SearchMessageDto>("dbo.usp_Msg_Search", new { UserId = userId, Query = query, ConversationId = convId, Limit = Math.Clamp(limit, 1, 50) }, ct);
}
