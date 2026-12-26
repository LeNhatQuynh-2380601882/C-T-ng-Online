using CoTuong.Api.Dtos;
using CoTuong.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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

        var host = await _db.Users.FindAsync(req.HostUserId);
        if (host is null)
            return NotFound(new { error = "Host khong ton tai" });

        string code;
        do { code = GenerateCode(); }
        while (await _db.Rooms.AnyAsync(r => r.Code == code));

        var room = new Room
        {
            Code = code,
            HostId = req.HostUserId,
            Status = "WAITING",
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Rooms.Add(room);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetRoom), new { code = room.Code }, new RoomResponse
        {
            Id = room.Id,
            Code = room.Code,
            HostUsername = host.Username,
            Status = room.Status,
            CreatedAt = room.CreatedAt
        });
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

        var guest = await _db.Users.FindAsync(req.GuestUserId);
        if (guest is null)
            return NotFound(new { error = "Guest khong ton tai" });

        if (room.HostId == req.GuestUserId)
            return BadRequest(new { error = "Khong the tham gia phong cua minh" });

        room.GuestId = req.GuestUserId;
        room.Status = "PLAYING";
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);

        return Ok(new RoomResponse
        {
            Id = room.Id,
            Code = room.Code,
            HostUsername = host?.Username,
            GuestUsername = guest.Username,
            Status = room.Status,
            CreatedAt = room.CreatedAt
        });
    }

    [HttpGet("{code}")]
    public async Task<IActionResult> GetRoom(string code)
    {
        var room = await _db.Rooms
            .Include(r => r.Host)
            .Include(r => r.Guest)
            .FirstOrDefaultAsync(r => r.Code == code);

        if (room is null) return NotFound(new { error = "Phong khong ton tai" });

        return Ok(new RoomResponse
        {
            Id = room.Id,
            Code = room.Code,
            HostUsername = room.Host?.Username,
            GuestUsername = room.Guest?.Username,
            Status = room.Status,
            CreatedAt = room.CreatedAt
        });
    }

    private static string GenerateCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var rng = new Random();
        return new string(Enumerable.Range(0, 6)
            .Select(_ => chars[rng.Next(chars.Length)]).ToArray());
    }
}