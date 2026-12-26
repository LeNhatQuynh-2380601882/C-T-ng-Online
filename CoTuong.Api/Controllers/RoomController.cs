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

    // POST /api/rooms → tạo phòng (SPAC-14b)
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
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Rooms.Add(room);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetRoom), new { code = room.Code }, ToResponse(room, host, null));
    }

    // GET /api/rooms → danh sách phòng công khai còn trống (SPAC-14b)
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

    // POST /api/rooms/{code}/join → tham gia (giữ + thêm kiểm tra mật khẩu)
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
        room.Status = "PLAYING";
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        return Ok(ToResponse(room, host, guest));
    }

    // GET /api/rooms/{code}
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