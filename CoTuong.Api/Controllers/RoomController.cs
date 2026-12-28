using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace CoTuong.Api.Controllers;

[ApiController]
[Route("api/rooms")]
public class RoomController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly RoomManagementService _management;

    public RoomController(AppDbContext db, RoomManagementService? management = null)
    {
        _db = db;
        _management = management ?? new RoomManagementService(new EfRoomRepository(db));
    }

    [HttpPost]
    public async Task<IActionResult> CreateRoom([FromBody] CreateRoomRequest req, CancellationToken ct)
    {
        var result = await _management.CreateRoomAsync(req, ct);
        if (result.Status == RoomOpStatus.Created && result.Data is not null)
            return CreatedAtAction(nameof(GetRoom), new { code = result.Data.Code }, result.Data);
        return ToErrorResult(result);
    }

    [HttpGet]
    public async Task<IActionResult> GetRooms([FromQuery] string? search, [FromQuery] int? time)
    {
        var q = _db.Rooms
            .Include(r => r.Host)
            .Include(r => r.Guest)
            .Where(r => !r.IsPrivate && r.GuestId == null && r.Status == "WAITING")
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(r => r.Name.Contains(search) || r.Code.Contains(search));

        if (time is int t)
            q = q.Where(r => r.TimeControlMinutes == t);

        var rooms = await q.OrderByDescending(r => r.CreatedAt).Take(50).ToListAsync();
        return Ok(rooms.Select(r => ToResponse(r, r.Host, r.Guest)));
    }

    [HttpPost("{code}/join")]
    public async Task<IActionResult> JoinRoom(string code, [FromBody] JoinRoomRequest req)
    {
        if (req.GuestUserId <= 0)
            return BadRequest(new { error = "GuestUserId khong hop le" });

        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null)
            return NotFound(new { error = "Phong khong ton tai" });

        if (room.GuestId is not null)
            return Conflict(new { error = "Phong da day" });

        if (room.IsPrivate)
        {
            if (string.IsNullOrWhiteSpace(req.Password) || Sha256(req.Password) != room.PasswordHash)
                return Unauthorized(new { error = "Mat khau phong khong dung" });
        }

        var guest = await _db.Users.FindAsync(req.GuestUserId);
        if (guest is null)
            return NotFound(new { error = "Guest khong ton tai" });

        if (room.HostId == req.GuestUserId)
            return BadRequest(new { error = "Khong the tham gia phong cua minh" });

        room.GuestId = req.GuestUserId;
        room.Status = "WAITING";
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        return Ok(ToResponse(room, host, guest));
    }

    // POST /api/rooms/{code}/ready → đặt/hủy sẵn sàng (SPAC-14c)
    [HttpPost("{code}/ready")]
    public async Task<IActionResult> SetReady(string code, [FromBody] ReadyRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phong khong ton tai" });
        if (room.Status != "WAITING")
            return Conflict(new { error = "Chi dat san sang khi dang cho doi thu" });

        if (req.UserId == room.HostId)
            room.HostReady = req.Ready;
        else if (req.UserId == room.GuestId)
            room.GuestReady = req.Ready;
        else
            return Forbid();

        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = room.GuestId is null ? null : await _db.Users.FindAsync(room.GuestId);
        return Ok(ToResponse(room, host, guest));
    }

    // POST /api/rooms/{code}/start → host bắt đầu khi cả 2 sẵn sàng
    [HttpPost("{code}/start")]
    public async Task<IActionResult> StartGame(string code, [FromBody] StartRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phong khong ton tai" });
        if (room.HostId != req.HostUserId)
            return Forbid();
        if (room.Status != "WAITING")
            return Conflict(new { error = "Ván đấu đã bắt đầu" });
        if (room.GuestId is null)
            return BadRequest(new { error = "Chưa đủ 2 người chơi" });
        if (!room.HostReady || !room.GuestReady)
            return BadRequest(new { error = "Cả 2 người chơi phải sẵn sàng" });

        room.Status = "PLAYING";
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = await _db.Users.FindAsync(room.GuestId);
        return Ok(ToResponse(room, host, guest));
    }

    // POST /api/rooms/{code}/leave → rời phòng, host rời thì chuyển chủ
    [HttpPost("{code}/leave")]
    public async Task<IActionResult> LeaveRoom(string code, [FromBody] LeaveRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phong khong ton tai" });
        if (room.Status == "PLAYING")
            return Conflict(new { error = "Không thể rời khi đang thi đấu" });

        if (req.UserId == room.GuestId)
        {
            room.GuestId = null;
            room.GuestReady = false;
            room.Status = "WAITING";
        }
        else if (req.UserId == room.HostId)
        {
            if (room.GuestId is long g)
            {
                room.HostId = g;
                room.GuestId = null;
                room.HostReady = false;
                room.GuestReady = false;
                room.Status = "WAITING";
            }
            else
            {
                room.Status = "CLOSED";
            }
        }
        else
        {
            return Forbid();
        }

        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = room.GuestId is null ? null : await _db.Users.FindAsync(room.GuestId);
        return Ok(ToResponse(room, host, guest));
    }

    // PUT /api/rooms/{code} (hoặc {id}) → host đổi cấu hình trước khi đấu, reset sẵn sàng & báo realtime (SPAC-31)
    [HttpPut("{code}")]
    public async Task<IActionResult> UpdateRoom(string code, [FromBody] UpdateRoomRequest req, CancellationToken ct)
    {
        var result = await _management.UpdateRoomAsync(code, req, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // DELETE /api/rooms/{code} (hoặc {id}) → chủ phòng đóng phòng + thông báo realtime (SPAC-31)
    [HttpDelete("{code}")]
    public async Task<IActionResult> DeleteRoom(
        string code,
        [FromQuery] long? hostUserId = null,
        [FromBody] CloseRequest? req = null,
        CancellationToken ct = default)
    {
        long resolvedHostId = hostUserId ?? req?.HostUserId ?? 0;
        var result = await _management.CloseRoomAsync(code, resolvedHostId, ct);
        return result.Status == RoomOpStatus.Ok
            ? Ok(new { message = "Phong da dong", roomCode = result.Data!.RoomCode, roomId = result.Data.RoomId })
            : ToErrorResult(result);
    }

    // POST /api/rooms/{code}/kick → chủ phòng loại khách khỏi phòng khi chưa thi đấu + báo realtime (SPAC-31 / SPAC-14)
    [HttpPost("{code}/kick")]
    public async Task<IActionResult> KickGuest(string code, [FromBody] KickGuestRequest req, CancellationToken ct)
    {
        var result = await _management.KickGuestAsync(code, req, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // POST /api/rooms/{code}/close → giữ tương thích ngược với client gọi POST close
    [HttpPost("{code}/close")]
    public async Task<IActionResult> CloseRoom(string code, [FromBody] CloseRequest req, CancellationToken ct)
    {
        var result = await _management.CloseRoomAsync(code, req.HostUserId, ct);
        return result.Status == RoomOpStatus.Ok
            ? Ok(new { message = "Phong da dong", roomCode = result.Data!.RoomCode, roomId = result.Data.RoomId })
            : ToErrorResult(result);
    }

    [HttpGet("{code}")]
    public async Task<IActionResult> GetRoom(string code, CancellationToken ct)
    {
        var result = await _management.GetRoomAsync(code, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    private IActionResult ToErrorResult<T>(RoomOpResult<T> result) => result.Status switch
    {
        RoomOpStatus.BadRequest => BadRequest(new { error = result.Error }),
        RoomOpStatus.Unauthorized => Unauthorized(new { error = result.Error }),
        RoomOpStatus.Forbidden => StatusCode(403, new { error = result.Error }),
        RoomOpStatus.NotFound => NotFound(new { error = result.Error }),
        RoomOpStatus.Conflict => Conflict(new { error = result.Error }),
        _ => BadRequest(new { error = result.Error ?? "Yeu cau khong hop le" })
    };

    private static RoomResponse ToResponse(Room r, User? host, User? guest)
        => RoomManagementService.ToResponse(r, host, guest);

    private static string Sha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    private static string GenerateCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var rng = new Random();
        return new string(Enumerable.Range(0, 6)
            .Select(_ => chars[rng.Next(chars.Length)]).ToArray());
    }
        // POST /api/rooms/{code}/invite → gửi lời mời
    [HttpPost("{code}/invite")]
    public async Task<IActionResult> InvitePlayer(string code, [FromBody] InviteRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phong khong ton tai" });
        if (room.HostId != req.HostUserId) return Forbid();
        if (room.Status != "WAITING") return Conflict(new { error = "Chi moi khi dang cho doi thu" });

        var invitee = await _db.Users.FindAsync(req.InviteeUserId);
        if (invitee is null) return NotFound(new { error = "Nguoi duoc moi khong ton tai" });

        // Kiểm tra invitee chưa ở phòng khác
        var inOtherRoom = await _db.Rooms.AnyAsync(r =>
            (r.HostId == req.InviteeUserId || r.GuestId == req.InviteeUserId) && r.Status == "WAITING");
        if (inOtherRoom) return BadRequest(new { error = "Nguoi nay da o phong khac" });

        // Kiểm tra chưa mời trùng
        var existing = await _db.RoomInvites.FirstOrDefaultAsync(i =>
            i.RoomId == room.Id && i.InviteeId == req.InviteeUserId && i.Status == "PENDING");
        if (existing is not null) return BadRequest(new { error = "Da gui loi moi roi" });

        var invite = new RoomInvite
        {
            RoomId = room.Id,
            InviteeId = req.InviteeUserId,
            Status = "PENDING",
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.RoomInvites.Add(invite);
        await _db.SaveChangesAsync();

        return Ok(new InviteResponse
        {
            Id = invite.Id,
            RoomId = room.Id,
            RoomCode = room.Code,
            RoomName = room.Name,
            InviteeId = invitee.Id,
            InviteeUsername = invitee.Username,
            Status = invite.Status,
            CreatedAt = invite.CreatedAt,
            ExpiresAt = invite.CreatedAt.AddSeconds(60)
        });
    }

    // GET /api/invites/pending?userId= → xem lời mời chờ
    [HttpGet("/api/invites/pending")]
    public async Task<IActionResult> GetPendingInvites([FromQuery] long userId)
    {
        var invites = await _db.RoomInvites
            .Include(i => i.Room)
            .Include(i => i.Invitee)
            .Where(i => i.InviteeId == userId && i.Status == "PENDING" &&
                        i.CreatedAt > DateTimeOffset.UtcNow.AddSeconds(-60))
            .ToListAsync();

        return Ok(invites.Select(i => new InviteResponse
        {
            Id = i.Id,
            RoomId = i.RoomId,
            RoomCode = i.Room?.Code ?? "",
            RoomName = i.Room?.Name ?? "",
            InviteeId = i.InviteeId,
            InviteeUsername = i.Invitee?.Username,
            Status = i.Status,
            CreatedAt = i.CreatedAt,
            ExpiresAt = i.CreatedAt.AddSeconds(60)
        }));
    }

    // POST /api/invites/{id}/accept → chấp nhận, auto join (không cần mật khẩu)
    [HttpPost("/api/invites/{id}/accept")]
    public async Task<IActionResult> AcceptInvite(long id, [FromBody] InviteActionRequest req)
    {
        var invite = await _db.RoomInvites
            .Include(i => i.Room)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invite is null) return NotFound(new { error = "Loi moi khong ton tai" });
        if (invite.InviteeId != req.UserId) return Forbid();
        if (invite.Status != "PENDING") return Conflict(new { error = "Loi moi da het han hoac da duoc phan hoi" });
        if (invite.CreatedAt < DateTimeOffset.UtcNow.AddSeconds(-60))
            return Conflict(new { error = "Loi moi het han sau 60 giay" });

        var room = invite.Room!;
        if (room.GuestId is not null) return Conflict(new { error = "Phong da day" });

        invite.Status = "ACCEPTED";
        room.GuestId = req.UserId;
        room.Status = "WAITING";
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = await _db.Users.FindAsync(req.UserId);
        return Ok(ToResponse(room, host, guest));
    }

    // POST /api/invites/{id}/decline → từ chối
    [HttpPost("/api/invites/{id}/decline")]
    public async Task<IActionResult> DeclineInvite(long id, [FromBody] InviteActionRequest req)
    {
        var invite = await _db.RoomInvites.FirstOrDefaultAsync(i => i.Id == id);
        if (invite is null) return NotFound(new { error = "Loi moi khong ton tai" });
        if (invite.InviteeId != req.UserId) return Forbid();
        if (invite.Status != "PENDING") return Conflict(new { error = "Loi moi da het han" });

        invite.Status = "DECLINED";
        await _db.SaveChangesAsync();
        return Ok(new { message = "Da tu choi loi moi" });
    }

    // POST /api/invites/{id}/cancel → host hủy lời mời
    [HttpPost("/api/invites/{id}/cancel")]
    public async Task<IActionResult> CancelInvite(long id, [FromBody] InviteActionRequest req)
    {
        var invite = await _db.RoomInvites
            .Include(i => i.Room)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invite is null) return NotFound(new { error = "Loi moi khong ton tai" });
        if (invite.Room!.HostId != req.UserId) return Forbid();
        if (invite.Status != "PENDING") return Conflict(new { error = "Loi moi da het han" });

        invite.Status = "DECLINED";
        await _db.SaveChangesAsync();
        return Ok(new { message = "Da huy loi moi" });
    }
}