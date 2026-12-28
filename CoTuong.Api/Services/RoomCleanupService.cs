using CoTuong.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CoTuong.Api.Services;

public class RoomCleanupService : BackgroundService
{
    private readonly IServiceProvider _sp;

    public RoomCleanupService(IServiceProvider sp) => _sp = sp;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                // Đóng phòng idle 30 phút (chỉ WAITING, chưa PLAYING)
                var idleRooms = await db.Rooms
                    .Where(r => r.Status == "WAITING" &&
                                r.LastActivityAt < DateTimeOffset.UtcNow.AddMinutes(-30))
                    .ToListAsync(stoppingToken);

                foreach (var room in idleRooms)
                {
                    room.Status = "CLOSED";
                }

                // Hủy lời mời hết hạn 60 giây
                var expiredInvites = await db.RoomInvites
                    .Where(i => i.Status == "PENDING" &&
                                i.CreatedAt < DateTimeOffset.UtcNow.AddSeconds(-60))
                    .ToListAsync(stoppingToken);

                foreach (var invite in expiredInvites)
                {
                    invite.Status = "DECLINED";
                }

                // SPAC-17: xóa tài khoản chưa kích hoạt sau 24h
                var deadUsers = await db.Users
                    .Where(u => !u.IsVerified &&
                                u.CreatedAt < DateTimeOffset.UtcNow.AddHours(-24))
                    .ToListAsync(stoppingToken);
                db.Users.RemoveRange(deadUsers);

                if (idleRooms.Count > 0 || expiredInvites.Count > 0 || deadUsers.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[RoomCleanup] Error: {ex.Message}");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); // chạy mỗi phút
        }
    }
}