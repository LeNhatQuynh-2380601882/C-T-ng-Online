using CoTuong.Data;
using Microsoft.EntityFrameworkCore;

namespace CoTuong.Api.Services;

/// <summary>Phần thông tin phòng mà ván cờ cần.</summary>
public record GameRoom(string Code, string Status, string ColorMode, long HostId, long? GuestId);

public interface IGameRoomReader
{
    Task<GameRoom?> FindAsync(string roomCode);
}

public class GameRoomReader : IGameRoomReader
{
    private readonly AppDbContext _db;

    public GameRoomReader(AppDbContext db) => _db = db;

    public async Task<GameRoom?> FindAsync(string roomCode)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == roomCode);
        return room is null
            ? null
            : new GameRoom(room.Code, room.Status, room.ColorMode, room.HostId, room.GuestId);
    }
}
