using System.Collections.Concurrent;

namespace CoTuong.Api.Services;

/// <summary>
/// Theo dõi người chơi đang trực tuyến qua kết nối SignalR (hỗ trợ 1 tài khoản mở nhiều thiết bị).
/// </summary>
public class OnlineUserTracker
{
    private readonly ConcurrentDictionary<long, HashSet<string>> _userConnections = new();
    private readonly ConcurrentDictionary<string, long> _connectionToUser = new();
    private readonly object _lock = new();

    public void AddConnection(long userId, string connectionId)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(connectionId)) return;

        lock (_lock)
        {
            if (!_userConnections.TryGetValue(userId, out var set))
            {
                set = new HashSet<string>();
                _userConnections[userId] = set;
            }
            set.Add(connectionId);
            _connectionToUser[connectionId] = userId;
        }
    }

    public long? RemoveConnection(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId)) return null;

        lock (_lock)
        {
            if (!_connectionToUser.TryRemove(connectionId, out var userId))
                return null;

            if (_userConnections.TryGetValue(userId, out var set))
            {
                set.Remove(connectionId);
                if (set.Count == 0)
                    _userConnections.TryRemove(userId, out _);
            }
            return userId;
        }
    }

    public bool IsOnline(long userId)
    {
        lock (_lock)
        {
            return _userConnections.TryGetValue(userId, out var set) && set.Count > 0;
        }
    }

    public IReadOnlyCollection<long> GetOnlineUserIds()
    {
        lock (_lock)
        {
            return _userConnections.Keys.ToList();
        }
    }
}
