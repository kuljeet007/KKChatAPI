using System.Data;
using Dapper;

namespace KKChat_API.Repositories;

public sealed record CallRecordDto(
    Guid Id, Guid? ConversationId, Guid InitiatorId, byte CallType, bool IsGroup,
    string RoomId, string? JoinLinkCode, byte Status, DateTime StartedAt,
    DateTime? AnsweredAt, DateTime? EndedAt, int? DurationSeconds);

public sealed record CallEndDto(Guid Id, byte Status, DateTime StartedAt, DateTime? AnsweredAt, DateTime? EndedAt, int? DurationSeconds);
public sealed record CallLinkDto(Guid Id, string RoomId, string JoinLinkCode, byte CallType, DateTime StartedAt);
public sealed record CallHistoryItemDto(
    Guid Id, Guid? ConversationId, Guid InitiatorId, byte CallType, bool IsGroup,
    byte Status, DateTime StartedAt, DateTime? AnsweredAt, DateTime? EndedAt,
    int? DurationSeconds, byte MyParticipantStatus, string PeerName, Guid? PeerUserId, bool IsOutgoing);

public interface ICallRepository
{
    Task<CallRecordDto> StartCallAsync(Guid initiatorId, Guid? conversationId, byte callType, bool isGroup, string roomId, IReadOnlyList<Guid> participantIds, CancellationToken ct);
    Task UpdateParticipantStateAsync(Guid callId, Guid userId, byte status, CancellationToken ct);
    Task<CallEndDto?> EndCallAsync(Guid callId, byte status, CancellationToken ct);
    Task<CallLinkDto> CreateLinkAsync(Guid initiatorId, byte callType, CancellationToken ct);
    Task<IReadOnlyList<CallHistoryItemDto>> GetHistoryAsync(Guid userId, string filter, int limit, CancellationToken ct);
}

public sealed class CallRepository(ISqlExecutor sql) : ICallRepository
{
    public async Task<CallRecordDto> StartCallAsync(Guid initiatorId, Guid? conversationId, byte callType, bool isGroup, string roomId, IReadOnlyList<Guid> participantIds, CancellationToken ct)
    {
        var table = new DataTable();
        table.Columns.Add("ItemId", typeof(Guid));
        foreach (var id in participantIds.Distinct()) table.Rows.Add(id);

        var p = new DynamicParameters();
        p.Add("@InitiatorId", initiatorId);
        p.Add("@ConversationId", conversationId);
        p.Add("@CallType", callType);
        p.Add("@IsGroup", isGroup);
        p.Add("@RoomId", roomId);
        p.Add("@ParticipantIds", table.AsTableValuedParameter("dbo.udtt_GuidList"));
        return (await sql.QuerySingleOrDefaultAsync<CallRecordDto>("dbo.usp_Call_Start", p, ct))!;
    }

    public Task UpdateParticipantStateAsync(Guid callId, Guid userId, byte status, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Call_UpdateParticipantState", new { CallId = callId, UserId = userId, Status = status }, ct);

    public Task<CallEndDto?> EndCallAsync(Guid callId, byte status, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<CallEndDto>("dbo.usp_Call_End", new { CallId = callId, Status = status }, ct);

    public async Task<CallLinkDto> CreateLinkAsync(Guid initiatorId, byte callType, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<CallLinkDto>("dbo.usp_Call_CreateLink", new { InitiatorId = initiatorId, CallType = callType }, ct))!;

    public Task<IReadOnlyList<CallHistoryItemDto>> GetHistoryAsync(Guid userId, string filter, int limit, CancellationToken ct) =>
        sql.QueryAsync<CallHistoryItemDto>("dbo.usp_Call_GetHistory", new { UserId = userId, Filter = filter, Limit = limit }, ct);
}
