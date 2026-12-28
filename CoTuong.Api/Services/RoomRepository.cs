using CoTuong.Data;
using Microsoft.EntityFrameworkCore;

namespace CoTuong.Api.Services;

/// <summary>Kho truy xuất dữ liệu phòng chơi và người dùng (SPAC-31).</summary>
public interface IRoomRepository
{
    Task<User?> FindUserByIdAsync(long userId, CancellationToken ct = default);
    Task<bool> IsUserInActiveRoomAsync(long userId, long? excludeRoomId = null, CancellationToken ct = default);
    Task<bool> RoomCodeExistsAsync(string code, CancellationToken ct = default);
    Task<Room?> FindByIdOrCodeAsync(string idOrCode, CancellationToken ct = default);
    Task AddRoomAsync(Room room, CancellationToken ct = default);
    Task DeclinePendingInvitesForRoomAsync(long roomId, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public class EfRoomRepository : IRoomRepository
{
    private readonly AppDbContext _db;

    public EfRoomRepository(AppDbContext db) => _db = db;

    public Task<User?> FindUserByIdAsync(long userId, CancellationToken ct = default)
        => _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);

    public Task<bool> IsUserInActiveRoomAsync(long userId, long? excludeRoomId = null, CancellationToken ct = default)
    {
        var q = _db.Rooms.Where(r =>
            (r.HostId == userId || r.GuestId == userId) &&
            (r.Status == "WAITING" || r.Status == "PLAYING"));

        if (excludeRoomId is long excluded)
            q = q.Where(r => r.Id != excluded);

        return q.AnyAsync(ct);
    }

    public Task<bool> RoomCodeExistsAsync(string code, CancellationToken ct = default)
        => _db.Rooms.AnyAsync(r => r.Code == code, ct);

    public async Task<Room?> FindByIdOrCodeAsync(string idOrCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(idOrCode))
            return null;

        string trimmed = idOrCode.Trim();
        var query = _db.Rooms
            .Include(r => r.Host)
            .Include(r => r.Guest);

        if (long.TryParse(trimmed, out long roomId))
        {
            var byId = await query.FirstOrDefaultAsync(r => r.Id == roomId, ct);
            if (byId is not null)
                return byId;
        }

        string code = trimmed.ToUpperInvariant();
        return await query.FirstOrDefaultAsync(r => r.Code == code, ct);
    }

    public async Task AddRoomAsync(Room room, CancellationToken ct = default)
    {
        _db.Rooms.Add(room);
        await _db.SaveChangesAsync(ct);
    }

    public async Task DeclinePendingInvitesForRoomAsync(long roomId, CancellationToken ct = default)
    {
        var pending = await _db.RoomInvites
            .Where(i => i.RoomId == roomId && i.Status == "PENDING")
            .ToListAsync(ct);

        foreach (var invite in pending)
            invite.Status = "DECLINED";
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
        => _db.SaveChangesAsync(ct);
}
