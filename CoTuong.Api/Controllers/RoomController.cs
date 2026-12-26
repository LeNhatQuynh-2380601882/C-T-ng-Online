using CoTuong.Api.Dtos;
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

    public RoomController(AppDbContext db) => _db = db;

    [HttpPost]
    public async Task<IActionResult> CreateRoom([FromBody] CreateRoomRequest req)
    {
        if (req.HostUserId <= 0)
            return BadRequest(new { error = "HostUserId khong hop le" });

        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Length < 5 || req.Name.Length > 50)
            return BadRequest(new { error = "Ten phong phai tu 5-50 ky tu" });

        var color = (req.ColorMode ?? "RANDOM").ToUpperInvariant();
        if (color is not ("RED" or "BLACK" or "RANDOM"))
            return BadRequest(new { error = "ColorMode phai la RED/BLACK/RANDOM" });

        if (req.TimeControlMinutes is int t && t is not (5 or 10 or 15 or 30))
            return BadRequest(new { error = "Thoi gian phai la 5/10/15/30 hoac null" });

        string? pwdHash = null;
        if (req.IsPrivate)
        {
            if (string.IsNullOrWhiteSpace(req.Password) || req.Password.Length < 4 || req.Password.Length > 16)
                return BadRequest(new { error = "Mat khau phong rieng phai tu 4-16 ky tu" });
            pwdHash = Sha256(req.Password);
        }

        var host = await _db.Users.FindAsync(req.HostUserId);
        if (host is null)
            return NotFound(new { error = "Host khong ton tai" });

        string code;
        do { code = GenerateCode(); }
        while (await _db.Rooms.AnyAsync(r => r.Code == code));

        var now = DateTimeOffset.UtcNow;
        var room = new Room
        {
            Code = code,
            Name = req.Name.Trim(),
            IsPrivate = req.IsPrivate,
            PasswordHash = pwdHash,
            TimeControlMinutes = req.TimeControlMinutes,
            ColorMode = color,
            AllowChat = req.AllowChat,
            AllowVideoChat = req.AllowVideoChat,
            HostId = req.HostUserId,
            Status = "WAITING",
            CreatedAt = now,
            LastActivityAt = now
        };

        _db.Rooms.Add(room);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetRoom), new { code = room.Code }, ToResponse(room, host, null));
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

    // PUT /api/rooms/{code} → host đổi info, reset cả 2 sẵn sàng
    [HttpPut("{code}")]
    public async Task<IActionResult> UpdateRoom(string code, [FromBody] UpdateRoomRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phong khong ton tai" });
        if (room.HostId != req.HostUserId)
            return Forbid();
        if (room.Status == "PLAYING")
            return Conflict(new { error = "Không đổi thông tin khi đang thi đấu" });

        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Length < 5 || req.Name.Length > 50)
            return BadRequest(new { error = "Ten phong phai tu 5-50 ky tu" });

        var color = (req.ColorMode ?? "RANDOM").ToUpperInvariant();
        if (color is not ("RED" or "BLACK" or "RANDOM"))
            return BadRequest(new { error = "ColorMode phai la RED/BLACK/RANDOM" });

        if (req.TimeControlMinutes is int t && t is not (5 or 10 or 15 or 30))
            return BadRequest(new { error = "Thoi gian phai la 5/10/15/30 hoac null" });

        room.Name = req.Name.Trim();
        room.IsPrivate = req.IsPrivate;
        room.TimeControlMinutes = req.TimeControlMinutes;
        room.ColorMode = color;
        room.AllowChat = req.AllowChat;
        room.AllowVideoChat = req.AllowVideoChat;

        if (req.IsPrivate)
        {
            if (!string.IsNullOrWhiteSpace(req.Password))
            {
                if (req.Password.Length < 4 || req.Password.Length > 16)
                    return BadRequest(new { error = "Mat khau phong rieng phai tu 4-16 ky tu" });
                room.PasswordHash = Sha256(req.Password);
            }
            else if (room.PasswordHash is null)
            {
                return BadRequest(new { error = "Phong rieng can mat khau" });
            }
        }
        else
        {
            room.PasswordHash = null;
        }

        // Đổi info → reset sẵn sàng cả 2
        room.HostReady = false;
        room.GuestReady = false;
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = room.GuestId is null ? null : await _db.Users.FindAsync(room.GuestId);
        return Ok(ToResponse(room, host, guest));
    }

    // POST /api/rooms/{code}/close → host đóng khi chưa đấu
    [HttpPost("{code}/close")]
    public async Task<IActionResult> CloseRoom(string code, [FromBody] CloseRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phong khong ton tai" });
        if (room.HostId != req.HostUserId)
            return Forbid();
        if (room.Status == "PLAYING")
            return Conflict(new { error = "Không đóng khi đang thi đấu" });

        room.Status = "CLOSED";
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();
        return Ok(new { message = "Phong da dong" });
    }

    [HttpGet("{code}")]
    public async Task<IActionResult> GetRoom(string code)
    {
        var room = await _db.Rooms
            .Include(r => r.Host)
            .Include(r => r.Guest)
            .FirstOrDefaultAsync(r => r.Code == code);

        if (room is null) return NotFound(new { error = "Phong khong ton tai" });
        return Ok(ToResponse(room, room.Host, room.Guest));
    }

    private static RoomResponse ToResponse(Room r, User? host, User? guest) => new()
    {
        Id = r.Id,
        Code = r.Code,
        Name = r.Name,
        IsPrivate = r.IsPrivate,
        TimeControlMinutes = r.TimeControlMinutes,
        ColorMode = r.ColorMode,
        AllowChat = r.AllowChat,
        AllowVideoChat = r.AllowVideoChat,
        HostReady = r.HostReady,
        GuestReady = r.GuestReady,
        HostUsername = host?.Username,
        GuestUsername = guest?.Username,
        Status = r.Status,
        CreatedAt = r.CreatedAt
    };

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
}