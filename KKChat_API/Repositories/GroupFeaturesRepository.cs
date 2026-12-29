using System.Data;
using System.Text.Json;
using Dapper;
using KKChat_API.Models.DTOs;

namespace KKChat_API.Repositories;

public sealed record GroupMemberDto(
    Guid UserId, byte Role, DateTime JoinedAt,
    string Username, string DisplayName, string? About, string? AvatarThumbUrl,
    bool IsOnline, DateTime? LastSeenAt);

public sealed record PollOptionRow(
    long MessageId, string Question, bool AllowMultiple, bool IsClosed,
    long OptionId, string Label, int SortOrder, int VoteCount, bool MyVote);

public sealed record ScheduledMessageDto(
    long Id, Guid ConversationId, Guid SenderId, string? Body, bool IsSilent,
    DateTime ScheduledForUtc, byte Status, DateTime CreatedAt);

public sealed record DueScheduledRow(long Id, Guid ConversationId, Guid SenderId, byte Type, string? Body, bool IsSilent);

public sealed record FolderFlatRow(Guid Id, string Name, string? Icon, string? ColorHex, int SortOrder, Guid? ConversationId);

public sealed record JoinInviteResult(string Status, Guid? ConversationId);

public interface IGroupFeaturesRepository
{
    Task<ConversationDto?> CreateGroupAsync(Guid creatorId, string title, string? description, IReadOnlyList<Guid> memberIds, CancellationToken ct);
    Task<IReadOnlyList<GroupMemberDto>> GetMembersAsync(Guid userId, Guid conversationId, CancellationToken ct);
    Task<bool> AddMembersBatchAsync(Guid actorId, Guid conversationId, IReadOnlyList<Guid> memberIds, CancellationToken ct);
    Task<bool> UpdateMemberRoleAsync(Guid actorId, Guid conversationId, Guid targetUserId, byte newRole, CancellationToken ct);
    Task<bool> RemoveOrLeaveAsync(Guid actorId, Guid conversationId, Guid targetUserId, CancellationToken ct);
    Task<bool> UpdateInfoAsync(Guid actorId, Guid conversationId, string? title, string? description, bool? editInfoAdminOnly, bool? sendMsgAdminOnly, bool? addMemberAdminOnly, bool? approveNewMembers, CancellationToken ct);
    Task<string?> ResetInviteLinkAsync(Guid actorId, Guid conversationId, CancellationToken ct);
    Task<JoinInviteResult> JoinByInviteAsync(Guid userId, string inviteCode, CancellationToken ct);

    Task<IReadOnlyList<PollOptionRow>> CreatePollAsync(Guid conversationId, Guid senderId, string question, bool allowMultiple, IReadOnlyList<string> options, CancellationToken ct);
    Task<IReadOnlyList<PollOptionRow>> CastVoteAsync(Guid userId, long pollMessageId, long optionId, CancellationToken ct);
    Task<IReadOnlyList<PollOptionRow>> GetPollResultsAsync(Guid userId, long pollMessageId, CancellationToken ct);

    Task<ScheduledMessageDto> EnqueueScheduledAsync(Guid conversationId, Guid senderId, string body, bool isSilent, DateTime scheduledForUtc, CancellationToken ct);
    Task<IReadOnlyList<ScheduledMessageDto>> GetMyScheduledAsync(Guid userId, CancellationToken ct);
    Task<int> CancelScheduledAsync(Guid userId, long id, CancellationToken ct);
    Task<IReadOnlyList<DueScheduledRow>> ClaimDueScheduledBatchAsync(int batchSize, CancellationToken ct);

    Task UpsertFolderAsync(Guid userId, Guid? folderId, string name, string? icon, string? colorHex, IReadOnlyList<Guid> conversationIds, CancellationToken ct);
    Task<IReadOnlyList<FolderFlatRow>> GetFoldersAsync(Guid userId, CancellationToken ct);
    Task UpsertEventRsvpAsync(Guid userId, long eventMessageId, byte status, CancellationToken ct);
}

public sealed class GroupFeaturesRepository(ISqlExecutor sql) : IGroupFeaturesRepository
{
    private static SqlMapper.ICustomQueryParameter ToGuidTvp(IEnumerable<Guid> ids)
    {
        var table = new DataTable();
        table.Columns.Add("ItemId", typeof(Guid));
        foreach (var id in ids.Distinct()) table.Rows.Add(id);
        return table.AsTableValuedParameter("dbo.udtt_GuidList");
    }

    public Task<ConversationDto?> CreateGroupAsync(Guid creatorId, string title, string? description, IReadOnlyList<Guid> memberIds, CancellationToken ct)
    {
        var p = new DynamicParameters();
        p.Add("@CreatorId", creatorId);
        p.Add("@Title", title);
        p.Add("@Description", description);
        p.Add("@MemberIds", ToGuidTvp(memberIds));
        return sql.QuerySingleOrDefaultAsync<ConversationDto>("dbo.usp_Group_Create", p, ct);
    }

    public Task<IReadOnlyList<GroupMemberDto>> GetMembersAsync(Guid userId, Guid conversationId, CancellationToken ct) =>
        sql.QueryAsync<GroupMemberDto>("dbo.usp_Group_GetMembers", new { UserId = userId, ConversationId = conversationId }, ct);

    public async Task<bool> AddMembersBatchAsync(Guid actorId, Guid conversationId, IReadOnlyList<Guid> memberIds, CancellationToken ct)
    {
        var p = new DynamicParameters();
        p.Add("@ActorId", actorId);
        p.Add("@ConversationId", conversationId);
        p.Add("@MemberIds", ToGuidTvp(memberIds));
        var row = await sql.QuerySingleOrDefaultAsync<OkRow>("dbo.usp_Group_AddMembersBatch", p, ct);
        return row?.Ok ?? false;
    }

    public async Task<bool> UpdateMemberRoleAsync(Guid actorId, Guid conversationId, Guid targetUserId, byte newRole, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<OkRow>("dbo.usp_Group_UpdateMemberRole", new { ActorId = actorId, ConversationId = conversationId, TargetUserId = targetUserId, NewRole = newRole }, ct))?.Ok ?? false;

    public async Task<bool> RemoveOrLeaveAsync(Guid actorId, Guid conversationId, Guid targetUserId, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<OkRow>("dbo.usp_Group_RemoveOrLeave", new { ActorId = actorId, ConversationId = conversationId, TargetUserId = targetUserId }, ct))?.Ok ?? false;

    public async Task<bool> UpdateInfoAsync(Guid actorId, Guid conversationId, string? title, string? description, bool? editInfoAdminOnly, bool? sendMsgAdminOnly, bool? addMemberAdminOnly, bool? approveNewMembers, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<OkRow>("dbo.usp_Group_UpdateInfo", new
        {
            ActorId = actorId,
            ConversationId = conversationId,
            Title = title,
            Description = description,
            EditInfoAdminOnly = editInfoAdminOnly,
            SendMessageAdminOnly = sendMsgAdminOnly,
            AddMemberAdminOnly = addMemberAdminOnly,
            ApproveNewMembers = approveNewMembers
        }, ct))?.Ok ?? false;

    public Task<string?> ResetInviteLinkAsync(Guid actorId, Guid conversationId, CancellationToken ct) =>
        sql.ExecuteScalarAsync<string?>("dbo.usp_Group_ResetInviteLink", new { ActorId = actorId, ConversationId = conversationId }, ct);

    public async Task<JoinInviteResult> JoinByInviteAsync(Guid userId, string inviteCode, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<JoinInviteResult>("dbo.usp_Group_JoinByInvite", new { UserId = userId, InviteCode = inviteCode }, ct))
        ?? new JoinInviteResult("NOT_FOUND", null);

    public Task<IReadOnlyList<PollOptionRow>> CreatePollAsync(Guid conversationId, Guid senderId, string question, bool allowMultiple, IReadOnlyList<string> options, CancellationToken ct) =>
        sql.QueryAsync<PollOptionRow>("dbo.usp_Poll_Create", new
        {
            ConversationId = conversationId,
            SenderId = senderId,
            Question = question,
            AllowMultiple = allowMultiple,
            OptionsJson = JsonSerializer.Serialize(options)
        }, ct);

    public Task<IReadOnlyList<PollOptionRow>> CastVoteAsync(Guid userId, long pollMessageId, long optionId, CancellationToken ct) =>
        sql.QueryAsync<PollOptionRow>("dbo.usp_Poll_CastVote", new { UserId = userId, PollMessageId = pollMessageId, OptionId = optionId }, ct);

    public Task<IReadOnlyList<PollOptionRow>> GetPollResultsAsync(Guid userId, long pollMessageId, CancellationToken ct) =>
        sql.QueryAsync<PollOptionRow>("dbo.usp_Poll_GetResults", new { UserId = userId, PollMessageId = pollMessageId }, ct);

    public async Task<ScheduledMessageDto> EnqueueScheduledAsync(Guid conversationId, Guid senderId, string body, bool isSilent, DateTime scheduledForUtc, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<ScheduledMessageDto>("dbo.usp_Scheduled_Enqueue", new
        {
            ConversationId = conversationId,
            SenderId = senderId,
            Body = body,
            IsSilent = isSilent,
            ScheduledForUtc = scheduledForUtc
        }, ct))!;

    public Task<IReadOnlyList<ScheduledMessageDto>> GetMyScheduledAsync(Guid userId, CancellationToken ct) =>
        sql.QueryAsync<ScheduledMessageDto>("dbo.usp_Scheduled_GetMine", new { UserId = userId }, ct);

    public Task<int> CancelScheduledAsync(Guid userId, long id, CancellationToken ct) =>
        sql.ExecuteScalarAsync<int>("dbo.usp_Scheduled_Cancel", new { UserId = userId, Id = id }, ct);

    public Task<IReadOnlyList<DueScheduledRow>> ClaimDueScheduledBatchAsync(int batchSize, CancellationToken ct) =>
        sql.QueryAsync<DueScheduledRow>("dbo.usp_Scheduled_ClaimDueBatch", new { BatchSize = batchSize }, ct);

    public async Task UpsertFolderAsync(Guid userId, Guid? folderId, string name, string? icon, string? colorHex, IReadOnlyList<Guid> conversationIds, CancellationToken ct)
    {
        var p = new DynamicParameters();
        p.Add("@UserId", userId);
        p.Add("@FolderId", folderId);
        p.Add("@Name", name);
        p.Add("@Icon", icon);
        p.Add("@ColorHex", colorHex);
        p.Add("@ConversationIds", ToGuidTvp(conversationIds));
        await sql.ExecuteAsync("dbo.usp_Folder_UpsertWithMembers", p, ct);
    }

    public Task<IReadOnlyList<FolderFlatRow>> GetFoldersAsync(Guid userId, CancellationToken ct) =>
        sql.QueryAsync<FolderFlatRow>("dbo.usp_Folder_GetForUser", new { UserId = userId }, ct);

    public Task UpsertEventRsvpAsync(Guid userId, long eventMessageId, byte status, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Event_RsvpUpsert", new { UserId = userId, EventMessageId = eventMessageId, Status = status }, ct);

    private sealed record OkRow(bool Ok);
}
