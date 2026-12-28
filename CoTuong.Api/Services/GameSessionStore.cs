using System.Collections.Concurrent;

namespace CoTuong.Api.Services;

/// <summary>Nơi giữ ván đang chơi theo mã phòng.</summary>
public interface IGameSessionStore
{
    /// <summary>Lấy ván của phòng, chưa có thì tạo. Gọi đồng thời vẫn chỉ có đúng một ván cho mỗi phòng.</summary>
    GameSession GetOrCreate(string roomCode, Func<GameSession> create);
    GameSession? Find(string roomCode);
}

/// <summary>
/// Bản tối thiểu để Hub chạy được: giữ trong RAM của một server, khởi động lại là mất ván.
/// SPAC-22 thay lớp này bằng cache đầy đủ (hết hạn, dọn ván cũ, khôi phục khi có sự cố).
/// </summary>
public class InMemoryGameSessionStore : IGameSessionStore
{
    private readonly ConcurrentDictionary<string, GameSession> _sessions = new();

    public GameSession GetOrCreate(string roomCode, Func<GameSession> create)
        => _sessions.GetOrAdd(roomCode, _ => create());

    public GameSession? Find(string roomCode)
        => _sessions.TryGetValue(roomCode, out var session) ? session : null;
}
