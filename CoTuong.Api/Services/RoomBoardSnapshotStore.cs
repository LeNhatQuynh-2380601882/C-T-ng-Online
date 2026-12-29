using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using CoTuong.Api.Dtos;

namespace CoTuong.Api.Services;

/// <summary>Kho sao lưu bản chụp bàn cờ để khôi phục khi vùng nhớ RAM bị mất hoặc khởi động lại (SPAC-22).</summary>
public interface IRoomBoardSnapshotStore
{
    void Save(RoomBoardSnapshot snapshot);
    RoomBoardSnapshot? TryLoad(string roomCode);
    void Remove(string roomCode);
}

public class InMemoryRoomBoardSnapshotStore : IRoomBoardSnapshotStore
{
    private readonly ConcurrentDictionary<string, RoomBoardSnapshot> _snapshots =
        new(StringComparer.OrdinalIgnoreCase);

    public void Save(RoomBoardSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string key = NormalizeKey(snapshot.RoomCode);
        var copy = CloneSnapshot(snapshot, key);

        _snapshots.AddOrUpdate(
            key,
            copy,
            (_, existing) => IsNewerOrDifferentMatch(existing, copy) ? copy : existing);
    }

    public RoomBoardSnapshot? TryLoad(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode)) return null;
        return _snapshots.TryGetValue(roomCode.Trim(), out var snap)
            ? CloneSnapshot(snap, snap.RoomCode)
            : null;
    }

    public void Remove(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode)) return;
        _snapshots.TryRemove(roomCode.Trim(), out _);
    }

    internal static bool IsNewerOrDifferentMatch(RoomBoardSnapshot existing, RoomBoardSnapshot incoming)
    {
        bool samePlayers = existing.RedUserId == incoming.RedUserId
                           && existing.BlackUserId == incoming.BlackUserId;
        return !samePlayers || incoming.MoveNumber >= existing.MoveNumber;
    }

    internal static RoomBoardSnapshot CloneSnapshot(RoomBoardSnapshot src, string normalizedRoomCode)
        => new()
        {
            RoomCode = normalizedRoomCode,
            RedUserId = src.RedUserId,
            BlackUserId = src.BlackUserId,
            Fen = src.Fen,
            MoveNumber = src.MoveNumber,
            UpdatedAt = src.UpdatedAt,
            LastMove = src.LastMove is null
                ? null
                : new RoomBoardMoveRecord
                {
                    FromRow = src.LastMove.FromRow,
                    FromCol = src.LastMove.FromCol,
                    ToRow = src.LastMove.ToRow,
                    ToCol = src.LastMove.ToCol,
                    Piece = src.LastMove.Piece,
                    Captured = src.LastMove.Captured
                }
        };

    private static string NormalizeKey(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            throw new ArgumentException("Mã phòng không hợp lệ.", nameof(roomCode));
        return roomCode.Trim().ToUpperInvariant();
    }
}

/// <summary>
/// Lưu bản chụp bàn cờ ra tệp JSON theo cơ chế ghi nguyên tử (temp file + atomic replace),
/// chống hỏng dữ liệu khi gặp sự cố sập tiến trình giữa chừng (SPAC-22).
/// </summary>
public class FileRoomBoardSnapshotStore : IRoomBoardSnapshotStore
{
    private static readonly Regex SafeCodeRegex = new(@"^[A-Za-z0-9_-]{1,32}$", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly string _directory;
    private readonly ConcurrentDictionary<string, object> _roomLocks = new(StringComparer.OrdinalIgnoreCase);

    public FileRoomBoardSnapshotStore(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("Thư mục lưu snapshot không hợp lệ.", nameof(directory));
        _directory = directory;
    }

    public void Save(RoomBoardSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string key = ValidateAndNormalizeCode(snapshot.RoomCode);
        var gate = _roomLocks.GetOrAdd(key, _ => new object());

        lock (gate)
        {
            Directory.CreateDirectory(_directory);
            string targetPath = GetFilePath(key);

            var existing = ReadUnlocked(targetPath);
            if (existing is not null && !InMemoryRoomBoardSnapshotStore.IsNewerOrDifferentMatch(existing, snapshot))
                return;

            var toWrite = InMemoryRoomBoardSnapshotStore.CloneSnapshot(snapshot, key);
            string tempPath = Path.Combine(_directory, $"{key}.{Guid.NewGuid():N}.tmp");

            try
            {
                string json = JsonSerializer.Serialize(toWrite, JsonOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, targetPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { /* bỏ qua tệp tạm nếu không xóa được */ }
                }
            }
        }
    }

    public RoomBoardSnapshot? TryLoad(string roomCode)
    {
        if (!TryNormalizeCode(roomCode, out string key))
            return null;

        var gate = _roomLocks.GetOrAdd(key, _ => new object());
        lock (gate)
        {
            return ReadUnlocked(GetFilePath(key));
        }
    }

    public void Remove(string roomCode)
    {
        if (!TryNormalizeCode(roomCode, out string key))
            return;

        var gate = _roomLocks.GetOrAdd(key, _ => new object());
        lock (gate)
        {
            string targetPath = GetFilePath(key);
            if (File.Exists(targetPath))
                File.Delete(targetPath);
        }
    }

    private string GetFilePath(string normalizedKey) => Path.Combine(_directory, $"{normalizedKey}.json");

    private static RoomBoardSnapshot? ReadUnlocked(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<RoomBoardSnapshot>(json, JsonOptions);
        }
        catch (JsonException)
        {
            try { File.Delete(path); } catch { /* bỏ qua nếu không xóa được tệp hỏng */ }
            return null;
        }
    }

    private static string ValidateAndNormalizeCode(string roomCode)
    {
        if (!TryNormalizeCode(roomCode, out string key))
            throw new ArgumentException("Mã phòng không hợp lệ.", nameof(roomCode));
        return key;
    }

    private static bool TryNormalizeCode(string? roomCode, out string normalized)
    {
        normalized = roomCode?.Trim().ToUpperInvariant() ?? "";
        return SafeCodeRegex.IsMatch(normalized);
    }
}
