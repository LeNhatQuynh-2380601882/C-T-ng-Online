namespace CoTuong.Api.Services;

/// <summary>
/// Theo dõi trạng thái trực tuyến của người chơi theo từng kết nối SignalR,
/// hỗ trợ an toàn nhiều thiết bị / nhiều tab cùng một tài khoản (SPAC-32 / SPAC-14).
/// </summary>
public interface IOnlinePresenceTracker
{
    void TrackConnection(long userId, string connectionId);
    void RemoveConnection(string connectionId);
    bool IsOnline(long userId);
    int GetConnectionCount(long userId);
}

public sealed class InMemoryOnlinePresenceTracker : IOnlinePresenceTracker
{
    private readonly object _sync = new();
    private readonly Dictionary<long, HashSet<string>> _userConnections = new();
    private readonly Dictionary<string, long> _connectionUsers = new(StringComparer.Ordinal);

    public void TrackConnection(long userId, string connectionId)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(connectionId))
            return;

        lock (_sync)
        {
            if (_connectionUsers.TryGetValue(connectionId, out long previousUserId) && previousUserId != userId)
                RemoveFromUserLocked(previousUserId, connectionId);

            _connectionUsers[connectionId] = userId;
            if (!_userConnections.TryGetValue(userId, out var connections))
            {
                connections = new HashSet<string>(StringComparer.Ordinal);
                _userConnections[userId] = connections;
            }

            connections.Add(connectionId);
        }
    }

    public void RemoveConnection(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
            return;

        lock (_sync)
        {
            if (_connectionUsers.Remove(connectionId, out long userId))
                RemoveFromUserLocked(userId, connectionId);
        }
    }

    public bool IsOnline(long userId)
    {
        if (userId <= 0)
            return false;

        lock (_sync)
            return _userConnections.TryGetValue(userId, out var connections) && connections.Count > 0;
    }

    public int GetConnectionCount(long userId)
    {
        if (userId <= 0)
            return 0;

        lock (_sync)
            return _userConnections.TryGetValue(userId, out var connections) ? connections.Count : 0;
    }

    private void RemoveFromUserLocked(long userId, string connectionId)
    {
        if (!_userConnections.TryGetValue(userId, out var connections))
            return;

        connections.Remove(connectionId);
        if (connections.Count == 0)
            _userConnections.Remove(userId);
    }
}
