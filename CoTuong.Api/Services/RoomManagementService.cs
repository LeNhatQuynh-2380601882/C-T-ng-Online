using System.Security.Cryptography;
using System.Text;
using CoTuong.Api.Dtos;
using CoTuong.Data;

namespace CoTuong.Api.Services;

public enum RoomOpStatus
{
    Ok,
    Created,
    BadRequest,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict
}

public record RoomOpResult<T>(RoomOpStatus Status, T? Data = default, string? Error = null)
{
    public static RoomOpResult<T> Ok(T data) => new(RoomOpStatus.Ok, data);
    public static RoomOpResult<T> Created(T data) => new(RoomOpStatus.Created, data);
    public static RoomOpResult<T> Fail(RoomOpStatus status, string error) => new(status, default, error);
}

/// <summary>
/// Nghiệp vụ tạo, tra cứu, cập nhật cấu hình và đóng phòng chơi dành cho chủ phòng (SPAC-31 / FR-02).
/// </summary>
public class RoomManagementService
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IRoomRepository _repo;
    private readonly IRoomRealtimeNotifier? _notifier;
    private readonly TimeProvider _time;

    public RoomManagementService(
        IRoomRepository repo,
        IRoomRealtimeNotifier? notifier = null,
        TimeProvider? timeProvider = null)
    {
        _repo = repo;
        _notifier = notifier;
        _time = timeProvider ?? TimeProvider.System;
    }

    public async Task<RoomOpResult<RoomResponse>> CreateRoomAsync(CreateRoomRequest req, CancellationToken ct = default)
    {
        if (req.HostUserId <= 0)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, "HostUserId khong hop le");

        var validationError = ValidateRoomSettings(
            req.Name,
            req.ColorMode,
            req.TimeControlMinutes,
            req.IsPrivate,
            req.Password,
            requirePasswordWhenPrivate: true,
            out string normalizedName,
            out string normalizedColor,
            out string? passwordHash);

        if (validationError is not null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, validationError);

        var host = await _repo.FindUserByIdAsync(req.HostUserId, ct);
        if (host is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Host khong ton tai");

        // Theo SPAC-14: mỗi người chơi chỉ được tham gia 1 phòng tại cùng một thời điểm
        if (await _repo.IsUserInActiveRoomAsync(req.HostUserId, null, ct))
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Nguoi choi dang tham gia mot phong khac");

        string code;
        do
        {
            code = GenerateSecureCode();
        } while (await _repo.RoomCodeExistsAsync(code, ct));

        var now = _time.GetUtcNow();
        var room = new Room
        {
            Code = code,
            Name = normalizedName,
            IsPrivate = req.IsPrivate,
            PasswordHash = passwordHash,
            TimeControlMinutes = req.TimeControlMinutes,
            ColorMode = normalizedColor,
            AllowChat = req.AllowChat,
            AllowVideoChat = req.AllowVideoChat,
            HostId = req.HostUserId,
            Host = host,
            Status = "WAITING",
            CreatedAt = now,
            LastActivityAt = now
        };

        await _repo.AddRoomAsync(room, ct);
        return RoomOpResult<RoomResponse>.Created(ToResponse(room, host, null));
    }

    public async Task<RoomOpResult<RoomResponse>> GetRoomAsync(string idOrCode, CancellationToken ct = default)
    {
        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var guest = room.Guest ?? (room.GuestId is long g ? await _repo.FindUserByIdAsync(g, ct) : null);
        return RoomOpResult<RoomResponse>.Ok(ToResponse(room, host, guest));
    }

    public async Task<RoomOpResult<RoomResponse>> UpdateRoomAsync(
        string idOrCode,
        UpdateRoomRequest req,
        CancellationToken ct = default)
    {
        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.HostId != req.HostUserId)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Forbidden, "Chi chu phong moi co quyen chinh sua");

        if (room.Status == "PLAYING")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Không đổi thông tin khi đang thi đấu");

        if (room.Status == "CLOSED")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Phòng đã đóng, không thể chỉnh sửa");

        bool needNewPassword = req.IsPrivate && room.PasswordHash is null;
        var validationError = ValidateRoomSettings(
            req.Name,
            req.ColorMode,
            req.TimeControlMinutes,
            req.IsPrivate,
            req.Password,
            requirePasswordWhenPrivate: needNewPassword,
            out string normalizedName,
            out string normalizedColor,
            out string? newPasswordHash);

        if (validationError is not null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, validationError);

        room.Name = normalizedName;
        room.IsPrivate = req.IsPrivate;
        room.TimeControlMinutes = req.TimeControlMinutes;
        room.ColorMode = normalizedColor;
        room.AllowChat = req.AllowChat;
        room.AllowVideoChat = req.AllowVideoChat;

        if (req.IsPrivate)
        {
            if (newPasswordHash is not null)
                room.PasswordHash = newPasswordHash;
        }
        else
        {
            room.PasswordHash = null;
        }

        // Đổi cấu hình trước ván -> reset trạng thái sẵn sàng của cả hai bên
        room.HostReady = false;
        room.GuestReady = false;
        room.LastActivityAt = _time.GetUtcNow();

        await _repo.SaveChangesAsync(ct);

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var guest = room.Guest ?? (room.GuestId is long g ? await _repo.FindUserByIdAsync(g, ct) : null);
        var response = ToResponse(room, host, guest);

        if (_notifier is not null)
            await _notifier.NotifyRoomUpdatedAsync(response, ct);

        return RoomOpResult<RoomResponse>.Ok(response);
    }

    public async Task<RoomOpResult<RoomClosedEvent>> CloseRoomAsync(
        string idOrCode,
        long hostUserId,
        CancellationToken ct = default)
    {
        if (hostUserId <= 0)
            return RoomOpResult<RoomClosedEvent>.Fail(RoomOpStatus.BadRequest, "HostUserId khong hop le");

        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<RoomClosedEvent>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.HostId != hostUserId)
            return RoomOpResult<RoomClosedEvent>.Fail(RoomOpStatus.Forbidden, "Chi chu phong moi co quyen dong phong");

        if (room.Status == "PLAYING")
            return RoomOpResult<RoomClosedEvent>.Fail(RoomOpStatus.Conflict, "Không đóng khi đang thi đấu");

        if (room.Status == "CLOSED")
            return RoomOpResult<RoomClosedEvent>.Fail(RoomOpStatus.Conflict, "Phòng đã đóng");

        var now = _time.GetUtcNow();
        room.Status = "CLOSED";
        room.HostReady = false;
        room.GuestReady = false;
        room.LastActivityAt = now;

        await _repo.DeclinePendingInvitesForRoomAsync(room.Id, ct);
        await _repo.SaveChangesAsync(ct);

        var closedEvent = new RoomClosedEvent(room.Id, room.Code, hostUserId, "Chủ phòng đã đóng phòng", now);
        if (_notifier is not null)
            await _notifier.NotifyRoomClosedAsync(closedEvent, ct);

        return RoomOpResult<RoomClosedEvent>.Ok(closedEvent);
    }

    public async Task<RoomOpResult<RoomResponse>> KickGuestAsync(
        string idOrCode,
        KickGuestRequest req,
        CancellationToken ct = default)
    {
        if (req.HostUserId <= 0)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, "HostUserId khong hop le");

        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.HostId != req.HostUserId)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Forbidden, "Chi chu phong moi co quyen loai nguoi choi");

        if (room.Status == "PLAYING")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Không thể loại người chơi khi đang thi đấu");

        if (room.Status == "CLOSED")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Phòng đã đóng");

        if (room.GuestId is not long kickedGuestId)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, "Phòng chưa có khách để loại");

        room.GuestId = null;
        room.Guest = null;
        room.HostReady = false;
        room.GuestReady = false;
        room.LastActivityAt = _time.GetUtcNow();

        await _repo.SaveChangesAsync(ct);

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var response = ToResponse(room, host, null);

        if (_notifier is not null)
        {
            await _notifier.NotifyGuestKickedAsync(
                new RoomGuestKickedEvent(room.Id, room.Code, req.HostUserId, kickedGuestId, response),
                ct);
        }

        return RoomOpResult<RoomResponse>.Ok(response);
    }

    public static RoomResponse ToResponse(Room r, User? host, User? guest) => new()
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
        Status = r.Status,
        ShareLink = $"/rooms/{r.Code}",
        CreatedAt = r.CreatedAt
    };

    public static string HashPassword(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    private static string? ValidateRoomSettings(
        string? name,
        string? colorMode,
        int? timeControlMinutes,
        bool isPrivate,
        string? password,
        bool requirePasswordWhenPrivate,
        out string normalizedName,
        out string normalizedColor,
        out string? passwordHash)
    {
        normalizedName = name?.Trim() ?? "";
        normalizedColor = (colorMode ?? "RANDOM").Trim().ToUpperInvariant();
        passwordHash = null;

        if (string.IsNullOrWhiteSpace(normalizedName) || normalizedName.Length < 5 || normalizedName.Length > 50)
            return "Ten phong phai tu 5-50 ky tu";

        if (normalizedColor is not ("RED" or "BLACK" or "RANDOM"))
            return "ColorMode phai la RED/BLACK/RANDOM";

        if (timeControlMinutes is int t && t is not (5 or 10 or 15 or 30))
            return "Thoi gian phai la 5/10/15/30 hoac null";

        if (isPrivate)
        {
            if (!string.IsNullOrWhiteSpace(password))
            {
                if (password.Length < 4 || password.Length > 16)
                    return "Mat khau phong rieng phai tu 4-16 ky tu";
                passwordHash = HashPassword(password);
            }
            else if (requirePasswordWhenPrivate)
            {
                return "Mat khau phong rieng phai tu 4-16 ky tu";
            }
        }

        return null;
    }

    private static string GenerateSecureCode()
    {
        Span<char> buffer = stackalloc char[6];
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        return new string(buffer);
    }
}
