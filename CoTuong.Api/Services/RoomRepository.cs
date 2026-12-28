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

/// <summary>Kho truy xuất danh sách phòng, tham gia/rời phòng và lời mời bạn bè (SPAC-32).</summary>
public interface IRoomLobbyRepository : IRoomRepository
{
    Task<IReadOnlyList<Room>> SearchWaitingRoomsAsync(
        string? search,
        int? timeControlMinutes,
        bool includePrivate,
        int limit,
        string? status = null,
        CancellationToken ct = default);

    Task<User?> FindUserByUsernameAsync(string username, CancellationToken ct = default);
    Task<IReadOnlyList<User>> SearchUsersAsync(string? query, int limit, CancellationToken ct = default);
    Task<RoomInvite?> FindInviteByRoomAndInviteeAsync(long roomId, long inviteeUserId, CancellationToken ct = default);
    Task<RoomInvite?> FindInviteByIdAsync(long inviteId, CancellationToken ct = default);
    Task<IReadOnlyList<RoomInvite>> GetPendingInvitesForUserAsync(long userId, DateTimeOffset minCreatedAt, CancellationToken ct = default);
    Task AddInviteAsync(RoomInvite invite, CancellationToken ct = default);
}

public class EfRoomRepository : IRoomLobbyRepository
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

    public Task<User?> FindUserByUsernameAsync(string username, CancellationToken ct = default)
    {
        string normalized = username.Trim().ToLowerInvariant();
        return _db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == normalized, ct);
    }

    public async Task<IReadOnlyList<User>> SearchUsersAsync(string? query, int limit, CancellationToken ct = default)
    {
        var q = _db.Users.Where(u => u.IsVerified).AsQueryable();

        if (!string.IsNullOrWhiteSpace(query))
        {
            string normalized = query.Trim().ToLowerInvariant();
            q = q.Where(u => u.Username.ToLower().Contains(normalized));
        }

        return await q
            .OrderBy(u => u.Username)
            .Take(Math.Clamp(limit, 1, 50))
            .ToListAsync(ct);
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

    public async Task<IReadOnlyList<Room>> SearchWaitingRoomsAsync(
        string? search,
        int? timeControlMinutes,
        bool includePrivate,
        int limit,
        string? status = null,
        CancellationToken ct = default)
    {
        string? term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        string? upperTerm = term?.ToUpperInvariant();
        string normalizedStatus = string.IsNullOrWhiteSpace(status) ? "WAITING" : status.Trim().ToUpperInvariant();

        var q = _db.Rooms
            .Include(r => r.Host)
            .Include(r => r.Guest)
            .AsQueryable();

        q = normalizedStatus switch
        {
            "PLAYING" => q.Where(r => r.Status == "PLAYING"),
            "ALL" => q.Where(r => r.Status == "WAITING" || r.Status == "PLAYING"),
            _ => q.Where(r => r.Status == "WAITING" && r.GuestId == null)
        };

        if (!includePrivate)
        {
            // Cho phép tìm đúng mã phòng riêng tư để người chơi nhập mật khẩu vào phòng, còn duyệt sảnh thì ẩn phòng riêng
            if (upperTerm is not null)
                q = q.Where(r => !r.IsPrivate || r.Code == upperTerm);
            else
                q = q.Where(r => !r.IsPrivate);
        }

        if (term is not null && upperTerm is not null)
            q = q.Where(r => r.Name.Contains(term) || r.Code.Contains(upperTerm));

        if (timeControlMinutes is int t)
            q = q.Where(r => r.TimeControlMinutes == t);

        return await q
            .OrderByDescending(r => r.CreatedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(ct);
    }

    public Task<RoomInvite?> FindInviteByRoomAndInviteeAsync(long roomId, long inviteeUserId, CancellationToken ct = default)
        => _db.RoomInvites
            .Include(i => i.Room)
            .Include(i => i.Invitee)
            .FirstOrDefaultAsync(i => i.RoomId == roomId && i.InviteeId == inviteeUserId, ct);

    public Task<RoomInvite?> FindInviteByIdAsync(long inviteId, CancellationToken ct = default)
        => _db.RoomInvites
            .Include(i => i.Room!)
            .ThenInclude(r => r.Host)
            .Include(i => i.Invitee)
            .FirstOrDefaultAsync(i => i.Id == inviteId, ct);

    public async Task<IReadOnlyList<RoomInvite>> GetPendingInvitesForUserAsync(
        long userId,
        DateTimeOffset minCreatedAt,
        CancellationToken ct = default)
    {
        return await _db.RoomInvites
            .Include(i => i.Room!)
            .ThenInclude(r => r.Host)
            .Include(i => i.Invitee)
            .Where(i => i.InviteeId == userId
                        && i.Status == "PENDING"
                        && i.CreatedAt > minCreatedAt
                        && i.Room != null
                        && i.Room.Status == "WAITING"
                        && i.Room.GuestId == null)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task AddInviteAsync(RoomInvite invite, CancellationToken ct = default)
    {
        _db.RoomInvites.Add(invite);
        await _db.SaveChangesAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
        => _db.SaveChangesAsync(ct);
}
