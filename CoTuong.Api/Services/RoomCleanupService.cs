using CoTuong.Api.Hubs;
using CoTuong.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CoTuong.Api.Services;

public class RoomCleanupService : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly IHubContext<RoomHub> _hub;

    public RoomCleanupService(IServiceProvider sp, IHubContext<RoomHub> hub)
    {
        _sp = sp;
        _hub = hub;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now = DateTimeOffset.UtcNow;

                // SPAC-14: Tự động đóng phòng chỉ có 1 người (WAITING, GuestId == null) không hoạt động trong 30 phút
                var idleRooms = await db.Rooms
                    .Where(r => r.Status == "WAITING" &&
                                r.GuestId == null &&
                                r.LastActivityAt < now.AddMinutes(-30))
                    .ToListAsync(stoppingToken);

                foreach (var room in idleRooms)
                {
                    room.Status = "CLOSED";
                    room.LastActivityAt = now;
                }

                // SPAC-14: Hủy lời mời hết hạn sau 60 giây
                var expiredInvites = await db.RoomInvites
                    .Include(i => i.Room)
                    .Where(i => i.Status == "PENDING" &&
                                i.CreatedAt < now.AddSeconds(-60))
                    .ToListAsync(stoppingToken);

                foreach (var invite in expiredInvites)
                {
                    invite.Status = "EXPIRED";
                }

                // SPAC-17: Xóa tài khoản chưa kích hoạt sau 24h
                var deadUsers = await db.Users
                    .Where(u => !u.IsVerified &&
                                u.CreatedAt < now.AddHours(-24))
                    .ToListAsync(stoppingToken);
                db.Users.RemoveRange(deadUsers);

                if (idleRooms.Count > 0 || expiredInvites.Count > 0 || deadUsers.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);

                    foreach (var room in idleRooms)
                    {
                        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync(
                            "RoomClosed",
                            new { roomCode = room.Code, reason = "Phong tu dong dong do khong co hoat dong trong 30 phut" },
                            stoppingToken);
                    }

                    foreach (var invite in expiredInvites)
                    {
                        var payload = new
                        {
                            inviteId = invite.Id,
                            roomCode = invite.Room?.Code,
                            inviteeId = invite.InviteeId,
                            message = "Loi moi vao phong da het han sau 60 giay"
                        };
                        await _hub.Clients.Group(RoomHub.UserGroup(invite.InviteeId))
                            .SendAsync("InviteExpired", payload, stoppingToken);
                        if (invite.Room is not null)
                        {
                            await _hub.Clients.Group(RoomHub.UserGroup(invite.Room.HostId))
                                .SendAsync("InviteExpired", payload, stoppingToken);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[RoomCleanup] Error: {ex.Message}");
            }

            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        }
    }
}
