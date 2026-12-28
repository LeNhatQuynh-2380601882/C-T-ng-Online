using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Mvc;

namespace CoTuong.Api.Controllers;

[ApiController]
[Route("api/rooms")]
public class RoomController : ControllerBase
{
    private readonly RoomManagementService _management;
    private readonly RoomLobbyService _lobby;

    public RoomController(
        AppDbContext db,
        RoomManagementService? management = null,
        RoomLobbyService? lobby = null)
    {
        var efRepo = db is null ? null : new EfRoomRepository(db);
        _management = management ?? new RoomManagementService(
            efRepo ?? throw new ArgumentNullException(nameof(db)));
        _lobby = lobby ?? (efRepo is not null ? new RoomLobbyService(efRepo) : null!);
    }

    [HttpPost]
    public async Task<IActionResult> CreateRoom([FromBody] CreateRoomRequest req, CancellationToken ct = default)
    {
        var result = await _management.CreateRoomAsync(req, ct);
        if (result.Status == RoomOpStatus.Created && result.Data is not null)
            return CreatedAtAction(nameof(GetRoom), new { code = result.Data.Code }, result.Data);
        return ToErrorResult(result);
    }

    // GET /api/rooms?search=&time=&status=&includePrivate=&limit= → danh sách & tìm kiếm phòng (SPAC-32 / SPAC-14)
    [HttpGet]
    public async Task<IActionResult> GetRooms(
        [FromQuery] string? search = null,
        [FromQuery] int? time = null,
        [FromQuery] string? status = null,
        [FromQuery] bool includePrivate = false,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var rooms = await _lobby.ListRoomsAsync(search, time, includePrivate, limit, status, ct);
        return Ok(rooms);
    }

    // GET /api/rooms/players/search?query=&limit= → tìm người chơi để mời vào phòng (SPAC-32 / SPAC-14)
    [HttpGet("players/search")]
    public async Task<IActionResult> SearchPlayers(
        [FromQuery] string? query = null,
        [FromQuery] int limit = 20,
        CancellationToken ct = default)
    {
        var players = await _lobby.SearchPlayersAsync(query, limit, ct);
        return Ok(players);
    }

    // GET /api/rooms/{code}/share → lấy đường dẫn chia sẻ phòng chơi (SPAC-32)
    [HttpGet("{code}/share")]
    public async Task<IActionResult> GetShareLink(string code, CancellationToken ct = default)
    {
        var result = await _lobby.GetShareInfoAsync(code, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // POST /api/rooms/{code}/join → tham gia phòng công khai hoặc phòng riêng có mật khẩu + báo realtime (SPAC-32)
    [HttpPost("{code}/join")]
    public async Task<IActionResult> JoinRoom(string code, [FromBody] JoinRoomRequest req, CancellationToken ct = default)
    {
        var result = await _lobby.JoinRoomAsync(code, req, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // POST /api/rooms/{code}/ready → xác nhận / hủy sẵn sàng + báo realtime (SPAC-32)
    [HttpPost("{code}/ready")]
    public async Task<IActionResult> SetReady(string code, [FromBody] ReadyRequest req, CancellationToken ct = default)
    {
        var result = await _lobby.SetReadyAsync(code, req, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // POST /api/rooms/{code}/start → chủ phòng bắt đầu khi cả 2 sẵn sàng + báo realtime (SPAC-32)
    [HttpPost("{code}/start")]
    public async Task<IActionResult> StartGame(string code, [FromBody] StartRequest req, CancellationToken ct = default)
    {
        var result = await _lobby.StartGameAsync(code, req, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // POST /api/rooms/{code}/leave → rời phòng (chuyển chủ hoặc đóng phòng nếu trống) + báo realtime (SPAC-32)
    [HttpPost("{code}/leave")]
    public async Task<IActionResult> LeaveRoom(string code, [FromBody] LeaveRequest req, CancellationToken ct = default)
    {
        var result = await _lobby.LeaveRoomAsync(code, req, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // PUT /api/rooms/{code} (hoặc {id}) → host đổi cấu hình trước khi đấu, reset sẵn sàng & báo realtime (SPAC-31)
    [HttpPut("{code}")]
    public async Task<IActionResult> UpdateRoom(string code, [FromBody] UpdateRoomRequest req, CancellationToken ct = default)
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
    public async Task<IActionResult> KickGuest(string code, [FromBody] KickGuestRequest req, CancellationToken ct = default)
    {
        var result = await _management.KickGuestAsync(code, req, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // POST /api/rooms/{code}/close → giữ tương thích ngược với client gọi POST close
    [HttpPost("{code}/close")]
    public async Task<IActionResult> CloseRoom(string code, [FromBody] CloseRequest req, CancellationToken ct = default)
    {
        var result = await _management.CloseRoomAsync(code, req.HostUserId, ct);
        return result.Status == RoomOpStatus.Ok
            ? Ok(new { message = "Phong da dong", roomCode = result.Data!.RoomCode, roomId = result.Data.RoomId })
            : ToErrorResult(result);
    }

    [HttpGet("{code}")]
    public async Task<IActionResult> GetRoom(string code, CancellationToken ct = default)
    {
        var result = await _management.GetRoomAsync(code, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // POST /api/rooms/{code}/invite → gửi lời mời bạn trực tuyến + thông báo realtime (SPAC-32)
    [HttpPost("{code}/invite")]
    public async Task<IActionResult> InvitePlayer(
        string code,
        [FromBody] InviteRequest req,
        [FromQuery] bool requireOnline = false,
        CancellationToken ct = default)
    {
        var result = await _lobby.SendInviteAsync(code, req, ct, requireOnline);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // GET /api/invites/pending?userId= → xem danh sách lời mời đang chờ còn hạn (SPAC-32)
    [HttpGet("/api/invites/pending")]
    public async Task<IActionResult> GetPendingInvites([FromQuery] long userId, CancellationToken ct = default)
    {
        var invites = await _lobby.GetPendingInvitesAsync(userId, ct);
        return Ok(invites);
    }

    // POST /api/invites/{id}/accept → chấp nhận lời mời, tự động vào phòng không cần nhập mật khẩu (SPAC-32)
    [HttpPost("/api/invites/{id}/accept")]
    public async Task<IActionResult> AcceptInvite(long id, [FromBody] InviteActionRequest req, CancellationToken ct = default)
    {
        var result = await _lobby.AcceptInviteAsync(id, req, ct);
        return result.Status == RoomOpStatus.Ok ? Ok(result.Data) : ToErrorResult(result);
    }

    // POST /api/invites/{id}/decline → từ chối lời mời + báo lại cho chủ phòng (SPAC-32)
    [HttpPost("/api/invites/{id}/decline")]
    public async Task<IActionResult> DeclineInvite(long id, [FromBody] InviteActionRequest req, CancellationToken ct = default)
    {
        var result = await _lobby.DeclineInviteAsync(id, req, ct);
        return result.Status == RoomOpStatus.Ok
            ? Ok(new { message = "Da tu choi loi moi", inviteId = id })
            : ToErrorResult(result);
    }

    // POST /api/invites/{id}/cancel → chủ phòng hủy lời mời đã gửi (SPAC-32)
    [HttpPost("/api/invites/{id}/cancel")]
    public async Task<IActionResult> CancelInvite(long id, [FromBody] InviteActionRequest req, CancellationToken ct = default)
    {
        var result = await _lobby.CancelInviteAsync(id, req, ct);
        return result.Status == RoomOpStatus.Ok
            ? Ok(new { message = "Da huy loi moi", inviteId = id })
            : ToErrorResult(result);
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
}
