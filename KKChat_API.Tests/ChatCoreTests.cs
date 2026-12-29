using KKChat_API.Services;

namespace KKChat_API.Tests;

public sealed class ChatCoreTests
{
    [Fact]
    public void PresenceService_Handles_MultiDevice_Transitions_Accurately()
    {
        var presence = new PresenceService();
        var userId = Guid.NewGuid();

        Assert.False(presence.IsOnline(userId));
        Assert.True(presence.AddConnection(userId, "phone-conn"));     // offline -> online
        Assert.False(presence.AddConnection(userId, "web-conn"));      // already online
        Assert.True(presence.IsOnline(userId));

        Assert.False(presence.RemoveConnection(userId, "phone-conn")); // web-conn still active
        Assert.True(presence.IsOnline(userId));

        Assert.True(presence.RemoveConnection(userId, "web-conn"));    // last conn gone -> offline
        Assert.False(presence.IsOnline(userId));
    }

    [Fact]
    public async Task BackgroundEventQueue_Enqueues_And_Dequeues_In_Order()
    {
        var queue = new BackgroundEventQueue();
        var convId = Guid.NewGuid();
        var senderId = Guid.NewGuid();

        await queue.EnqueueAsync(new BackgroundChatEvent("message", convId, senderId, 101, false));
        await queue.EnqueueAsync(new BackgroundChatEvent("message", convId, senderId, 102, true));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var items = new List<BackgroundChatEvent>();
        await foreach (var item in queue.DequeueAllAsync(cts.Token))
        {
            items.Add(item);
            if (items.Count == 2) break;
        }

        Assert.Equal(2, items.Count);
        Assert.Equal(101, items[0].MessageId);
        Assert.True(items[1].IsSilent);
    }
}
