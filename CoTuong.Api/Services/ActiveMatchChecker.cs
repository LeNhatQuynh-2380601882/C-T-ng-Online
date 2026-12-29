using CoTuong.Data;
using Microsoft.EntityFrameworkCore;

namespace CoTuong.Api.Services;

/// <summary>
/// Kiểm tra chỉ đọc xem người dùng có đang trong một ván cờ trạng thái PLAYING hay không
/// để miễn hết phiên tự động theo idle timeout (SPAC-28), không chỉnh sửa module phòng/ván cờ.
/// </summary>
public interface IActiveMatchChecker
{
    Task<bool> IsUserInActiveMatchAsync(long userId, CancellationToken ct = default);
}

public class EfActiveMatchChecker : IActiveMatchChecker
{
    private readonly AppDbContext _db;

    public EfActiveMatchChecker(AppDbContext db) => _db = db;

    public Task<bool> IsUserInActiveMatchAsync(long userId, CancellationToken ct = default)
        => _db.Rooms
            .AsNoTracking()
            .AnyAsync(r => r.Status == "PLAYING" && (r.HostId == userId || r.GuestId == userId), ct);
}
