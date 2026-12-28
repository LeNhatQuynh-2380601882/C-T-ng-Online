using CoTuong.Api.Dtos;
using CoTuong.Api.Hubs;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace CoTuong.Api.Controllers;

/// <summary>
/// Quản lý phòng chơi và lời mời vào phòng (SPAC-14).
/// Trạng thái phòng: WAITING (đang chờ đối thủ), FULL (đủ người), PLAYING (đang thi đấu), FINISHED (kết thúc ván đấu), CLOSED (đã đóng).
/// </summary>
[ApiController]
[Route("api/rooms")]
public class RoomController : ControllerBase
{
    private static readonly string[] ActiveRoomStatuses = ["WAITING", "FULL", "PLAYING"];
    private static readonly string[] LobbyStatuses = ["WAITING", "FULL"];

    private readonly AppDbContext _db;
    private readonly IHubContext<RoomHub> _hub;
    private readonly OnlineUserTracker _onlineUsers;

    public RoomController(AppDbContext db, IHubContext<RoomHub> hub, OnlineUserTracker onlineUsers)
    {
        _db = db;
        _hub = hub;
        _onlineUsers = onlineUsers;
    }

    // POST /api/rooms -> Tạo phòng mới
    [HttpPost]
    public async Task<IActionResult> CreateRoom([FromBody] CreateRoomRequest req)
    {
        if (req.HostUserId <= 0)
            return Unauthorized(new { error = "Vui lòng đăng nhập trước khi tạo phòng" });

        var name = req.Name?.Trim() ?? "";
        if (name.Length < 5 || name.Length > 50)
            return BadRequest(new { error = "Tên phòng phải có từ 5–50 ký tự" });

        var color = (req.ColorMode ?? "RANDOM").ToUpperInvariant();
        if (color is not ("RED" or "BLACK" or "RANDOM"))
            return BadRequest(new { error = "Màu quân cờ phải là RED, BLACK hoặc RANDOM" });

        if (req.TimeControlMinutes is int t && t is not (5 or 10 or 15 or 30))
            return BadRequest(new { error = "Thời gian thi đấu phải là 5, 10, 15, 30 phút hoặc không giới hạn (null)" });

        string? pwdHash = null;
        if (req.IsPrivate)
        {
            if (string.IsNullOrWhiteSpace(req.Password) || req.Password.Length < 4 || req.Password.Length > 16)
                return BadRequest(new { error = "Mật khẩu phòng riêng tư phải có từ 4–16 ký tự" });
            pwdHash = Sha256(req.Password);
        }

        var host = await _db.Users.FindAsync(req.HostUserId);
        if (host is null)
            return Unauthorized(new { error = "Tài khoản không tồn tại hoặc chưa đăng nhập" });
        if (!host.IsVerified)
            return StatusCode(403, new { error = "Tài khoản chưa được kích hoạt" });

        if (await IsUserInActiveRoomAsync(req.HostUserId))
            return Conflict(new { error = "Bạn đang ở trong một phòng khác, không thể tạo thêm phòng" });

        string code;
        do { code = GenerateCode(); }
        while (await _db.Rooms.AnyAsync(r => r.Code == code));

        var now = DateTimeOffset.UtcNow;
        var room = new Room
        {
            Code = code,
            Name = name,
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

    // GET /api/rooms?search=&status=&time=&unlimited= -> Danh sách phòng công khai, tìm kiếm & lọc
    [HttpGet]
    public async Task<IActionResult> GetRooms(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int? time,
        [FromQuery] bool? unlimited)
    {
        var q = _db.Rooms
            .Include(r => r.Host)
            .Include(r => r.Guest)
            .Where(r => !r.IsPrivate && r.Status != "CLOSED")
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = status.Trim().ToUpperInvariant();
            q = q.Where(r => r.Status == normalizedStatus);
        }
        else
        {
            q = q.Where(r => r.Status == "WAITING" || r.Status == "FULL" || r.Status == "PLAYING");
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim();
            q = q.Where(r => r.Name.Contains(keyword) || r.Code.Contains(keyword));
        }

        if (unlimited == true)
            q = q.Where(r => r.TimeControlMinutes == null);
        else if (time is int t)
            q = q.Where(r => r.TimeControlMinutes == t);

        var rooms = await q.OrderByDescending(r => r.CreatedAt).Take(50).ToListAsync();
        return Ok(rooms.Select(r => ToResponse(r, r.Host, r.Guest)));
    }

    // GET /api/rooms/players/search?query=&requesterUserId= -> Tìm người chơi để mời theo tên đăng nhập hoặc mã người chơi
    [HttpGet("players/search")]
    public async Task<IActionResult> SearchPlayers([FromQuery] string? query, [FromQuery] long requesterUserId = 0)
    {
        var q = _db.Users.Where(u => u.IsVerified);
        if (requesterUserId > 0)
            q = q.Where(u => u.Id != requesterUserId);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var keyword = query.Trim();
            if (long.TryParse(keyword, out var idMatch))
                q = q.Where(u => u.Id == idMatch || u.Username.Contains(keyword));
            else
                q = q.Where(u => u.Username.Contains(keyword));
        }

        var users = await q.OrderBy(u => u.Username).Take(20).ToListAsync();
        var userIds = users.Select(u => u.Id).ToList();

        var busyUserIds = await _db.Rooms
            .Where(r => ActiveRoomStatuses.Contains(r.Status) &&
                        (userIds.Contains(r.HostId) || (r.GuestId != null && userIds.Contains(r.GuestId.Value))))
            .Select(r => new { r.HostId, r.GuestId })
            .ToListAsync();

        var busySet = new HashSet<long>();
        foreach (var r in busyUserIds)
        {
            busySet.Add(r.HostId);
            if (r.GuestId is long gid) busySet.Add(gid);
        }

        var result = users.Select(u => new PlayerSearchItem
        {
            UserId = u.Id,
            Username = u.Username,
            FullName = u.FullName,
            IsOnline = _onlineUsers.IsOnline(u.Id),
            InRoom = busySet.Contains(u.Id)
        });

        return Ok(result);
    }

    // GET /api/rooms/{code} -> Chi tiết phòng
    [HttpGet("{code}")]
    public async Task<IActionResult> GetRoom(string code)
    {
        var room = await _db.Rooms
            .Include(r => r.Host)
            .Include(r => r.Guest)
            .FirstOrDefaultAsync(r => r.Code == code);

        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        return Ok(ToResponse(room, room.Host, room.Guest));
    }

    // POST /api/rooms/{code}/join -> Tham gia phòng (công khai hoặc riêng tư cần mật khẩu)
    [HttpPost("{code}/join")]
    public async Task<IActionResult> JoinRoom(string code, [FromBody] JoinRoomRequest req)
    {
        if (req.GuestUserId <= 0)
            return Unauthorized(new { error = "Vui lòng đăng nhập trước khi tham gia phòng" });

        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null)
            return NotFound(new { error = "Phòng không tồn tại" });

        if (room.Status is "CLOSED" or "PLAYING" or "FINISHED")
            return Conflict(new { error = "Phòng hiện không nhận thêm người chơi" });

        if (room.GuestId is not null || room.Status == "FULL")
            return Conflict(new { error = "Phòng đã đủ 2 người chơi" });

        if (room.HostId == req.GuestUserId)
            return BadRequest(new { error = "Bạn đã là chủ phòng này" });

        var guest = await _db.Users.FindAsync(req.GuestUserId);
        if (guest is null)
            return Unauthorized(new { error = "Tài khoản không tồn tại hoặc chưa đăng nhập" });
        if (!guest.IsVerified)
            return StatusCode(403, new { error = "Tài khoản chưa được kích hoạt" });

        if (await IsUserInActiveRoomAsync(req.GuestUserId))
            return Conflict(new { error = "Bạn đang ở trong một phòng khác, chỉ được tham gia một phòng tại một thời điểm" });

        if (room.IsPrivate)
        {
            if (string.IsNullOrWhiteSpace(req.Password) || Sha256(req.Password) != room.PasswordHash)
                return Unauthorized(new { error = "Mật khẩu phòng không đúng" });
        }

        room.GuestId = req.GuestUserId;
        room.GuestReady = false;
        room.Status = "FULL";
        room.LastActivityAt = DateTimeOffset.UtcNow;

        var expiredInvites = await ExpirePendingInvitesForRoomAsync(room.Id);
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var resp = ToResponse(room, host, guest);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("PlayerJoined", new
        {
            room = resp,
            player = new { userId = guest.Id, username = guest.Username },
            message = $"{guest.Username} đã tham gia phòng"
        });
        await NotifyExpiredInvitesAsync(room.Code, expiredInvites, "Phòng đã đủ người nên lời mời hết hiệu lực");

        return Ok(resp);
    }

    // POST /api/rooms/{code}/ready -> Xác nhận hoặc hủy trạng thái sẵn sàng
    [HttpPost("{code}/ready")]
    public async Task<IActionResult> SetReady(string code, [FromBody] ReadyRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (!LobbyStatuses.Contains(room.Status))
            return Conflict(new { error = "Chỉ có thể đặt sẵn sàng khi phòng đang chờ bắt đầu" });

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
        var resp = ToResponse(room, host, guest);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("ReadyChanged", new
        {
            room = resp,
            userId = req.UserId,
            ready = req.Ready
        });

        return Ok(resp);
    }

    // POST /api/rooms/{code}/start -> Chỉ chủ phòng bắt đầu ván đấu khi cả 2 đã sẵn sàng
    [HttpPost("{code}/start")]
    public async Task<IActionResult> StartGame(string code, [FromBody] StartRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (room.HostId != req.HostUserId)
            return Forbid();
        if (room.Status == "PLAYING")
            return Conflict(new { error = "Ván đấu đã bắt đầu" });
        if (room.Status == "CLOSED")
            return Conflict(new { error = "Phòng đã đóng" });
        if (room.GuestId is null || room.Status != "FULL")
            return BadRequest(new { error = "Chưa đủ 2 người chơi trong phòng" });
        if (!room.HostReady || !room.GuestReady)
            return BadRequest(new { error = "Cả hai người chơi phải sẵn sàng trước khi bắt đầu ván đấu" });

        room.Status = "PLAYING";
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = await _db.Users.FindAsync(room.GuestId);
        var resp = ToResponse(room, host, guest);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("GameStarted", new
        {
            room = resp,
            message = "Ván đấu đã bắt đầu"
        });

        return Ok(resp);
    }

    // POST /api/rooms/{code}/finish -> Chuyển phòng sang trạng thái kết thúc ván đấu (FINISHED)
    [HttpPost("{code}/finish")]
    public async Task<IActionResult> FinishGame(string code, [FromBody] FinishGameRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (req.UserId != room.HostId && req.UserId != room.GuestId)
            return Forbid();
        if (room.Status != "PLAYING")
            return Conflict(new { error = "Phòng không ở trạng thái đang thi đấu" });

        room.Status = "FINISHED";
        room.HostReady = false;
        room.GuestReady = false;
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = room.GuestId is null ? null : await _db.Users.FindAsync(room.GuestId);
        var resp = ToResponse(room, host, guest);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("GameFinished", new
        {
            room = resp,
            message = "Ván đấu đã kết thúc. Người chơi có thể tiếp tục ván mới hoặc rời phòng"
        });

        return Ok(resp);
    }

    // POST /api/rooms/{code}/rematch -> Tiếp tục chơi ván mới sau khi kết thúc ván đấu
    [HttpPost("{code}/rematch")]
    public async Task<IActionResult> Rematch(string code, [FromBody] RematchRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (req.UserId != room.HostId && req.UserId != room.GuestId)
            return Forbid();
        if (room.Status != "FINISHED")
            return Conflict(new { error = "Chỉ có thể tạo ván mới sau khi kết thúc ván đấu" });

        room.Status = room.GuestId is not null ? "FULL" : "WAITING";
        room.HostReady = false;
        room.GuestReady = false;
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = room.GuestId is null ? null : await _db.Users.FindAsync(room.GuestId);
        var resp = ToResponse(room, host, guest);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("RematchStarted", new
        {
            room = resp,
            message = "Phòng đã sẵn sàng cho ván đấu mới"
        });

        return Ok(resp);
    }

    // POST /api/rooms/{code}/kick -> Chủ phòng loại người chơi khỏi phòng khi chưa thi đấu
    [HttpPost("{code}/kick")]
    public async Task<IActionResult> KickPlayer(string code, [FromBody] KickRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (room.HostId != req.HostUserId)
            return Forbid();
        if (room.Status == "PLAYING")
            return Conflict(new { error = "Không cho phép loại người chơi khỏi phòng khi đang thi đấu" });
        if (room.Status == "CLOSED")
            return Conflict(new { error = "Phòng đã đóng" });
        if (room.GuestId is null || room.GuestId != req.TargetUserId)
            return BadRequest(new { error = "Người chơi này không có trong phòng" });

        var kickedUser = await _db.Users.FindAsync(req.TargetUserId);
        room.GuestId = null;
        room.GuestReady = false;
        room.HostReady = false;
        room.Status = "WAITING";
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var resp = ToResponse(room, host, null);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("PlayerKicked", new
        {
            room = resp,
            kickedUserId = req.TargetUserId,
            kickedUsername = kickedUser?.Username,
            message = $"{kickedUser?.Username ?? "Người chơi"} đã bị chủ phòng mời ra khỏi phòng"
        });
        await _hub.Clients.Group(RoomHub.UserGroup(req.TargetUserId)).SendAsync("KickedFromRoom", new
        {
            roomCode = room.Code,
            message = "Bạn đã bị chủ phòng loại khỏi phòng"
        });

        return Ok(resp);
    }

    // POST /api/rooms/{code}/leave -> Rời phòng; nếu chủ phòng rời thì chuyển quyền chủ cho người còn lại; không còn ai thì đóng phòng
    [HttpPost("{code}/leave")]
    public async Task<IActionResult> LeaveRoom(string code, [FromBody] LeaveRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (room.Status == "PLAYING")
            return Conflict(new { error = "Không thể rời phòng chờ khi đang thi đấu" });
        if (room.Status == "CLOSED")
            return Conflict(new { error = "Phòng đã đóng" });

        var leaver = await _db.Users.FindAsync(req.UserId);
        var hostTransferred = false;
        var roomClosed = false;

        if (req.UserId == room.GuestId)
        {
            room.GuestId = null;
            room.GuestReady = false;
            room.Status = "WAITING";
        }
        else if (req.UserId == room.HostId)
        {
            if (room.GuestId is long newHostId)
            {
                room.HostId = newHostId;
                room.GuestId = null;
                room.HostReady = false;
                room.GuestReady = false;
                room.Status = "WAITING";
                hostTransferred = true;
            }
            else
            {
                room.Status = "CLOSED";
                room.HostReady = false;
                room.GuestReady = false;
                roomClosed = true;
            }
        }
        else
        {
            return Forbid();
        }

        room.LastActivityAt = DateTimeOffset.UtcNow;
        List<RoomInvite> expiredInvites = [];
        if (roomClosed)
            expiredInvites = await ExpirePendingInvitesForRoomAsync(room.Id);

        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = room.GuestId is null ? null : await _db.Users.FindAsync(room.GuestId);
        var resp = ToResponse(room, host, guest);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("PlayerLeft", new
        {
            room = resp,
            userId = req.UserId,
            username = leaver?.Username,
            message = $"{leaver?.Username ?? "Người chơi"} đã rời khỏi phòng"
        });

        if (hostTransferred)
        {
            await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("HostTransferred", new
            {
                room = resp,
                newHostId = room.HostId,
                newHostUsername = host?.Username,
                message = $"Quyền chủ phòng đã được chuyển cho {host?.Username}"
            });
        }

        if (roomClosed)
        {
            await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("RoomClosed", new
            {
                roomCode = room.Code,
                reason = "Phòng tự động đóng do không còn người chơi"
            });
            await NotifyExpiredInvitesAsync(room.Code, expiredInvites, "Phòng đã đóng nên lời mời hết hiệu lực");
        }

        return Ok(resp);
    }

    // PUT /api/rooms/{code} -> Chủ phòng đổi thông tin phòng khi chưa thi đấu, tự động reset sẵn sàng cả 2
    [HttpPut("{code}")]
    public async Task<IActionResult> UpdateRoom(string code, [FromBody] UpdateRoomRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (room.HostId != req.HostUserId)
            return Forbid();
        if (room.Status == "PLAYING")
            return Conflict(new { error = "Không cho phép thay đổi thông tin phòng khi đang thi đấu" });
        if (room.Status == "CLOSED")
            return Conflict(new { error = "Phòng đã đóng" });

        var name = req.Name?.Trim() ?? "";
        if (name.Length < 5 || name.Length > 50)
            return BadRequest(new { error = "Tên phòng phải có từ 5–50 ký tự" });

        var color = (req.ColorMode ?? "RANDOM").ToUpperInvariant();
        if (color is not ("RED" or "BLACK" or "RANDOM"))
            return BadRequest(new { error = "Màu quân cờ phải là RED, BLACK hoặc RANDOM" });

        if (req.TimeControlMinutes is int t && t is not (5 or 10 or 15 or 30))
            return BadRequest(new { error = "Thời gian thi đấu phải là 5, 10, 15, 30 phút hoặc không giới hạn (null)" });

        if (req.IsPrivate)
        {
            if (!string.IsNullOrWhiteSpace(req.Password))
            {
                if (req.Password.Length < 4 || req.Password.Length > 16)
                    return BadRequest(new { error = "Mật khẩu phòng riêng tư phải có từ 4–16 ký tự" });
                room.PasswordHash = Sha256(req.Password);
            }
            else if (room.PasswordHash is null)
            {
                return BadRequest(new { error = "Phòng riêng tư bắt buộc phải có mật khẩu (4–16 ký tự)" });
            }
        }
        else
        {
            room.PasswordHash = null;
        }

        room.Name = name;
        room.IsPrivate = req.IsPrivate;
        room.TimeControlMinutes = req.TimeControlMinutes;
        room.ColorMode = color;
        room.AllowChat = req.AllowChat;
        room.AllowVideoChat = req.AllowVideoChat;

        // Đặt lại trạng thái sẵn sàng của cả hai người chơi khi thông tin phòng thay đổi
        room.HostReady = false;
        room.GuestReady = false;
        room.LastActivityAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = room.GuestId is null ? null : await _db.Users.FindAsync(room.GuestId);
        var resp = ToResponse(room, host, guest);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("RoomUpdated", new
        {
            room = resp,
            message = "Thông tin phòng đã thay đổi, trạng thái sẵn sàng được đặt lại"
        });

        return Ok(resp);
    }

    // POST /api/rooms/{code}/close -> Chủ phòng đóng phòng khi chưa diễn ra ván đấu
    [HttpPost("{code}/close")]
    public async Task<IActionResult> CloseRoom(string code, [FromBody] CloseRequest req)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (room.HostId != req.HostUserId)
            return Forbid();
        if (room.Status == "PLAYING")
            return Conflict(new { error = "Không thể đóng phòng khi đang thi đấu" });

        room.Status = "CLOSED";
        room.HostReady = false;
        room.GuestReady = false;
        room.LastActivityAt = DateTimeOffset.UtcNow;

        var expiredInvites = await ExpirePendingInvitesForRoomAsync(room.Id);
        await _db.SaveChangesAsync();

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("RoomClosed", new
        {
            roomCode = room.Code,
            reason = "Chủ phòng đã đóng phòng"
        });
        await NotifyExpiredInvitesAsync(room.Code, expiredInvites, "Phòng đã đóng nên lời mời hết hiệu lực");

        return Ok(new { message = "Phòng đã đóng" });
    }

    // POST /api/rooms/{code}/invite -> Chủ phòng gửi lời mời đến người chơi đang trực tuyến và chưa ở phòng khác
    [HttpPost("{code}/invite")]
    public async Task<IActionResult> InvitePlayer(string code, [FromBody] InviteRequest req)
    {
        if (req.HostUserId <= 0)
            return Unauthorized(new { error = "Vui lòng đăng nhập trước khi gửi lời mời" });

        var room = await _db.Rooms.Include(r => r.Host).FirstOrDefaultAsync(r => r.Code == code);
        if (room is null) return NotFound(new { error = "Phòng không tồn tại" });
        if (room.HostId != req.HostUserId) return Forbid();
        if (room.Status != "WAITING" || room.GuestId is not null)
            return Conflict(new { error = "Chỉ có thể gửi lời mời khi phòng đang chờ đối thủ" });
        if (req.InviteeUserId == req.HostUserId)
            return BadRequest(new { error = "Không thể tự mời chính mình" });

        var invitee = await _db.Users.FindAsync(req.InviteeUserId);
        if (invitee is null || !invitee.IsVerified)
            return NotFound(new { error = "Người chơi được mời không tồn tại" });

        if (!_onlineUsers.IsOnline(req.InviteeUserId))
            return BadRequest(new { error = "Chỉ cho phép gửi lời mời đến người chơi đang trực tuyến" });

        if (await IsUserInActiveRoomAsync(req.InviteeUserId))
            return Conflict(new { error = "Người chơi này đang tham gia phòng khác" });

        var now = DateTimeOffset.UtcNow;
        var existing = await _db.RoomInvites.FirstOrDefaultAsync(i =>
            i.RoomId == room.Id && i.InviteeId == req.InviteeUserId);

        if (existing is not null &&
            existing.Status == "PENDING" &&
            existing.CreatedAt > now.AddSeconds(-60))
        {
            return Conflict(new { error = "Đã gửi lời mời đến người chơi này và vẫn còn hiệu lực" });
        }

        RoomInvite invite;
        if (existing is not null)
        {
            // Tái sử dụng bản ghi cũ đã hết hạn/từ chối/hủy để không vi phạm unique index (RoomId, InviteeId)
            existing.Status = "PENDING";
            existing.CreatedAt = now;
            invite = existing;
        }
        else
        {
            invite = new RoomInvite
            {
                RoomId = room.Id,
                InviteeId = req.InviteeUserId,
                Status = "PENDING",
                CreatedAt = now
            };
            _db.RoomInvites.Add(invite);
        }

        room.LastActivityAt = now;
        await _db.SaveChangesAsync();

        var resp = new InviteResponse
        {
            Id = invite.Id,
            RoomId = room.Id,
            RoomCode = room.Code,
            RoomName = room.Name,
            HostUsername = room.Host?.Username,
            InviteeId = invitee.Id,
            InviteeUsername = invitee.Username,
            Status = invite.Status,
            CreatedAt = invite.CreatedAt,
            ExpiresAt = invite.CreatedAt.AddSeconds(60)
        };

        await _hub.Clients.Group(RoomHub.UserGroup(invitee.Id)).SendAsync("InviteReceived", resp);
        return Ok(resp);
    }

    // GET /api/invites/pending?userId= -> Danh sách lời mời đang chờ còn hiệu lực (60 giây)
    [HttpGet("/api/invites/pending")]
    public async Task<IActionResult> GetPendingInvites([FromQuery] long userId)
    {
        if (userId <= 0)
            return Unauthorized(new { error = "Vui lòng đăng nhập" });

        var cutoff = DateTimeOffset.UtcNow.AddSeconds(-60);
        var invites = await _db.RoomInvites
            .Include(i => i.Room)!.ThenInclude(r => r!.Host)
            .Include(i => i.Invitee)
            .Where(i => i.InviteeId == userId &&
                        i.Status == "PENDING" &&
                        i.CreatedAt > cutoff &&
                        i.Room != null &&
                        i.Room.Status == "WAITING")
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync();

        return Ok(invites.Select(i => new InviteResponse
        {
            Id = i.Id,
            RoomId = i.RoomId,
            RoomCode = i.Room?.Code ?? "",
            RoomName = i.Room?.Name ?? "",
            HostUsername = i.Room?.Host?.Username,
            InviteeId = i.InviteeId,
            InviteeUsername = i.Invitee?.Username,
            Status = i.Status,
            CreatedAt = i.CreatedAt,
            ExpiresAt = i.CreatedAt.AddSeconds(60)
        }));
    }

    // POST /api/invites/{id}/accept -> Chấp nhận lời mời (vào phòng riêng tư không cần mật khẩu, hủy lời mời khác)
    [HttpPost("/api/invites/{id}/accept")]
    public async Task<IActionResult> AcceptInvite(long id, [FromBody] InviteActionRequest req)
    {
        if (req.UserId <= 0)
            return Unauthorized(new { error = "Vui lòng đăng nhập" });

        var invite = await _db.RoomInvites
            .Include(i => i.Room)
            .Include(i => i.Invitee)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invite is null) return NotFound(new { error = "Lời mời không tồn tại" });
        if (invite.InviteeId != req.UserId) return Forbid();
        if (invite.Status != "PENDING")
            return Conflict(new { error = "Lời mời đã hết hạn hoặc đã được phản hồi" });

        var now = DateTimeOffset.UtcNow;
        if (invite.CreatedAt < now.AddSeconds(-60))
        {
            invite.Status = "EXPIRED";
            await _db.SaveChangesAsync();
            return Conflict(new { error = "Lời mời đã hết hạn sau 60 giây" });
        }

        if (await IsUserInActiveRoomAsync(req.UserId))
            return Conflict(new { error = "Bạn đang ở trong một phòng khác" });

        var room = invite.Room!;
        if (room.Status != "WAITING" || room.GuestId is not null)
        {
            invite.Status = "EXPIRED";
            await _db.SaveChangesAsync();
            return Conflict(new { error = "Phòng đã đủ người hoặc đã đóng" });
        }

        invite.Status = "ACCEPTED";
        room.GuestId = req.UserId;
        room.GuestReady = false;
        room.Status = "FULL";
        room.LastActivityAt = now;

        // Khi phòng đã đủ người, tất cả lời mời chưa phản hồi khác mất hiệu lực
        var otherExpired = await ExpirePendingInvitesForRoomAsync(room.Id, excludeInviteId: invite.Id);
        await _db.SaveChangesAsync();

        var host = await _db.Users.FindAsync(room.HostId);
        var guest = invite.Invitee ?? await _db.Users.FindAsync(req.UserId);
        var resp = ToResponse(room, host, guest);

        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("InviteAccepted", new
        {
            inviteId = invite.Id,
            room = resp,
            username = guest?.Username,
            message = $"{guest?.Username} đã chấp nhận lời mời và tham gia phòng"
        });
        await _hub.Clients.Group(RoomHub.RoomGroup(room.Code)).SendAsync("PlayerJoined", new
        {
            room = resp,
            player = new { userId = req.UserId, username = guest?.Username },
            message = $"{guest?.Username} đã tham gia phòng"
        });
        await NotifyExpiredInvitesAsync(room.Code, otherExpired, "Phòng đã đủ người nên lời mời hết hiệu lực");

        return Ok(resp);
    }

    // POST /api/invites/{id}/decline -> Từ chối lời mời
    [HttpPost("/api/invites/{id}/decline")]
    public async Task<IActionResult> DeclineInvite(long id, [FromBody] InviteActionRequest req)
    {
        var invite = await _db.RoomInvites
            .Include(i => i.Room)
            .Include(i => i.Invitee)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invite is null) return NotFound(new { error = "Lời mời không tồn tại" });
        if (invite.InviteeId != req.UserId) return Forbid();
        if (invite.Status != "PENDING")
            return Conflict(new { error = "Lời mời đã hết hạn hoặc đã được phản hồi" });

        invite.Status = "DECLINED";
        await _db.SaveChangesAsync();

        if (invite.Room is not null)
        {
            await _hub.Clients.Group(RoomHub.UserGroup(invite.Room.HostId)).SendAsync("InviteDeclined", new
            {
                inviteId = invite.Id,
                roomCode = invite.Room.Code,
                inviteeId = invite.InviteeId,
                inviteeUsername = invite.Invitee?.Username,
                message = $"{invite.Invitee?.Username ?? "Người chơi"} đã từ chối lời mời"
            });
        }

        return Ok(new { message = "Đã từ chối lời mời" });
    }

    // POST /api/invites/{id}/cancel -> Chủ phòng hủy lời mời chưa được phản hồi
    [HttpPost("/api/invites/{id}/cancel")]
    public async Task<IActionResult> CancelInvite(long id, [FromBody] InviteActionRequest req)
    {
        var invite = await _db.RoomInvites
            .Include(i => i.Room)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invite is null) return NotFound(new { error = "Lời mời không tồn tại" });
        if (invite.Room!.HostId != req.UserId) return Forbid();
        if (invite.Status != "PENDING")
            return Conflict(new { error = "Lời mời đã hết hạn hoặc đã được phản hồi" });

        invite.Status = "CANCELLED";
        await _db.SaveChangesAsync();

        await _hub.Clients.Group(RoomHub.UserGroup(invite.InviteeId)).SendAsync("InviteCancelled", new
        {
            inviteId = invite.Id,
            roomCode = invite.Room.Code,
            message = "Chủ phòng đã hủy lời mời"
        });

        return Ok(new { message = "Đã hủy lời mời" });
    }

    private Task<bool> IsUserInActiveRoomAsync(long userId) =>
        _db.Rooms.AnyAsync(r =>
            ActiveRoomStatuses.Contains(r.Status) &&
            (r.HostId == userId || r.GuestId == userId));

    private async Task<List<RoomInvite>> ExpirePendingInvitesForRoomAsync(long roomId, long? excludeInviteId = null)
    {
        var pending = await _db.RoomInvites
            .Where(i => i.RoomId == roomId && i.Status == "PENDING" &&
                        (excludeInviteId == null || i.Id != excludeInviteId.Value))
            .ToListAsync();

        foreach (var inv in pending)
            inv.Status = "EXPIRED";

        return pending;
    }

    private async Task NotifyExpiredInvitesAsync(string roomCode, List<RoomInvite> invites, string message)
    {
        foreach (var inv in invites)
        {
            await _hub.Clients.Group(RoomHub.UserGroup(inv.InviteeId)).SendAsync("InviteExpired", new
            {
                inviteId = inv.Id,
                roomCode,
                inviteeId = inv.InviteeId,
                message
            });
        }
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
        HostId = r.HostId,
        GuestId = r.GuestId,
        HostUsername = host?.Username,
        GuestUsername = guest?.Username,
        PlayerCount = r.Status == "CLOSED" ? 0 : (r.GuestId is null ? 1 : 2),
        Status = r.Status,
        ShareUrl = $"/rooms/{r.Code}",
        CreatedAt = r.CreatedAt,
        LastActivityAt = r.LastActivityAt
    };

    private static string Sha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    private static string GenerateCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var bytes = RandomNumberGenerator.GetBytes(6);
        return new string(bytes.Select(b => chars[b % chars.Length]).ToArray());
    }
}
