using System.Threading.Channels;

namespace KKChat_API.Services;

public sealed record BackgroundChatEvent(string Kind, Guid ConversationId, Guid SenderId, long MessageId, bool IsSilent);

public interface IBackgroundEventQueue
{
    ValueTask EnqueueAsync(BackgroundChatEvent item, CancellationToken ct = default);
    IAsyncEnumerable<BackgroundChatEvent> DequeueAllAsync(CancellationToken ct);
}

/// <summary>
/// High-throughput non-blocking Channel queue so SendMessage never waits on push or link preview I/O.
/// Phase 6 plugs KKPush (MQTT5 / dotAPNS) dispatch straight into BackgroundEventWorker.
/// </summary>
public sealed class BackgroundEventQueue : IBackgroundEventQueue
{
    private readonly Channel<BackgroundChatEvent> _channel = Channel.CreateBounded<BackgroundChatEvent>(
        new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropOldest });

    public ValueTask EnqueueAsync(BackgroundChatEvent item, CancellationToken ct = default) =>
        _channel.Writer.WriteAsync(item, ct);

    public IAsyncEnumerable<BackgroundChatEvent> DequeueAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);
}

public sealed class BackgroundEventWorker(
    IBackgroundEventQueue queue,
    ILogger<BackgroundEventWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var evt in queue.DequeueAllAsync(stoppingToken))
        {
            logger.LogDebug("Queued chat event: {Kind} Conv={ConvId} Msg={MsgId} Silent={Silent}",
                evt.Kind, evt.ConversationId, evt.MessageId, evt.IsSilent);
            // Phase 6: dispatch KKPush MQTT5 wake envelope to offline Android devices & dotAPNS to iOS
        }
    }
}
