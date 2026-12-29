namespace KKChat_API.Repositories;

public sealed record UpsertPushEndpointRequest(
    byte Engine, // 1=MqttKKPush, 2=UnifiedPushNtfy, 3=AppleApns, 4=WebPush
    string? EndpointUri,
    string TopicOrToken,
    string? P256dhKey = null,
    string? AuthSecret = null);

public sealed record PendingPushRow(
    long Id,
    Guid DeviceId,
    Guid UserId,
    byte PayloadType,
    string EnvelopeJson,
    byte Engine,
    string? EndpointUri,
    string TopicOrToken);

public interface IPushRepository
{
    Task UpsertEndpointAsync(Guid deviceId, Guid userId, UpsertPushEndpointRequest req, CancellationToken ct);
    Task DeleteEndpointAsync(Guid deviceId, Guid userId, CancellationToken ct);
    Task EnqueueWakeAsync(Guid userId, byte payloadType, string envelopeJson, byte priority, CancellationToken ct);
    Task<IReadOnlyList<PendingPushRow>> DequeuePendingBatchAsync(int batchSize, CancellationToken ct);
    Task MarkDeliveredAsync(long id, CancellationToken ct);
    Task PurgeExpiredDataAsync(CancellationToken ct);
}

public sealed class PushRepository(ISqlExecutor sql) : IPushRepository
{
    public Task UpsertEndpointAsync(Guid deviceId, Guid userId, UpsertPushEndpointRequest req, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Push_UpsertEndpoint", new
        {
            DeviceId = deviceId,
            UserId = userId,
            req.Engine,
            req.EndpointUri,
            req.TopicOrToken,
            req.P256dhKey,
            req.AuthSecret
        }, ct);

    public Task DeleteEndpointAsync(Guid deviceId, Guid userId, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Push_DeleteEndpoint", new { DeviceId = deviceId, UserId = userId }, ct);

    public Task EnqueueWakeAsync(Guid userId, byte payloadType, string envelopeJson, byte priority, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Push_EnqueueWake", new
        {
            UserId = userId,
            PayloadType = payloadType,
            EnvelopeJson = envelopeJson,
            Priority = priority
        }, ct);

    public Task<IReadOnlyList<PendingPushRow>> DequeuePendingBatchAsync(int batchSize, CancellationToken ct) =>
        sql.QueryAsync<PendingPushRow>("dbo.usp_Push_DequeuePendingBatch", new { BatchSize = batchSize }, ct);

    public Task MarkDeliveredAsync(long id, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Push_MarkDelivered", new { Id = id }, ct);

    public Task PurgeExpiredDataAsync(CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Cleanup_PurgeExpiredData", cancellationToken: ct);
}
