using System.Collections.Concurrent;

namespace KKChat_API.Services;

/// <summary>
/// Thread-safe multi-device SignalR presence tracker.
/// Marks a user offline ONLY when their last active connection disconnects.
/// </summary>
public interface IPresenceService
{
    bool AddConnection(Guid userId, string connectionId);
    bool RemoveConnection(Guid userId, string connectionId);
    bool IsOnline(Guid userId);
    IReadOnlyCollection<Guid> GetOnlineUsers();
}

public sealed class PresenceService : IPresenceService
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> _connections = new();

    /// <returns>True if user transitioned from offline → online.</returns>
    public bool AddConnection(Guid userId, string connectionId)
    {
        var userConns = _connections.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>());
        var wasEmpty = userConns.IsEmpty;
        userConns[connectionId] = 1;
        return wasEmpty;
    }

    /// <returns>True if user transitioned from online → offline.</returns>
    public bool RemoveConnection(Guid userId, string connectionId)
    {
        if (!_connections.TryGetValue(userId, out var userConns))
            return false;

        userConns.TryRemove(connectionId, out _);
        if (userConns.IsEmpty)
        {
            _connections.TryRemove(userId, out _);
            return true;
        }
        return false;
    }

    public bool IsOnline(Guid userId) => _connections.ContainsKey(userId);

    public IReadOnlyCollection<Guid> GetOnlineUsers() => _connections.Keys.ToArray();
}
