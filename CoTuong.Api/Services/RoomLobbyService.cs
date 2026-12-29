using CoTuong.Api.Dtos;
using CoTuong.Data;

namespace CoTuong.Api.Services;

/// <summary>
/// Nghiệp vụ sảnh phòng chơi: danh sách & tìm kiếm phòng, chia sẻ link phòng, tham gia/rời phòng,
/// xác nhận sẵn sàng 2 người chơi và mời bạn trực tuyến kèm thông báo SignalR realtime (SPAC-32 / FR-02, FR-03).
/// </summary>
public class RoomLobbyService
{
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromSeconds(60);

    private readonly IRoomLobbyRepository _repo;
    private readonly IRoomLobbyRealtimeNotifier? _notifier;
    private readonly IOnlinePresenceTracker? _presence;
    private readonly TimeProvider _time;

    public RoomLobbyService(
        IRoomLobbyRepository repo,
        IRoomLobbyRealtimeNotifier? notifier = null,
        TimeProvider? timeProvider = null,
        IOnlinePresenceTracker? presence = null)
    {
        _repo = repo;
        _notifier = notifier;
        _time = timeProvider ?? TimeProvider.System;
        _presence = presence;
    }

    public async Task<IReadOnlyList<RoomResponse>> ListRoomsAsync(
        string? search = null,
        int? time = null,
        bool includePrivate = false,
        int limit = 50,
        string? status = null,
        CancellationToken ct = default)
    {
        var rooms = await _repo.SearchWaitingRoomsAsync(search, time, includePrivate, limit, status, ct);
        return rooms
            .Select(r => RoomManagementService.ToResponse(r, r.Host, r.Guest))
            .ToList();
    }

    public async Task<IReadOnlyList<PlayerSummaryDto>> SearchPlayersAsync(
        string? query = null,
        int limit = 20,
        CancellationToken ct = default)
    {
        var users = await _repo.SearchUsersAsync(query, limit, ct);
        var results = new List<PlayerSummaryDto>(users.Count);
        foreach (var u in users)
        {
            results.Add(new PlayerSummaryDto
            {
                Id = u.Id,
                Username = u.Username,
                IsOnline = _presence?.IsOnline(u.Id) ?? false,
                IsInActiveRoom = await _repo.IsUserInActiveRoomAsync(u.Id, null, ct)
            });
        }

        return results;
    }

    public async Task<RoomOpResult<RoomShareResponse>> GetShareInfoAsync(string idOrCode, CancellationToken ct = default)
    {
        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null || room.Status == "CLOSED")
            return RoomOpResult<RoomShareResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai hoac da dong");

        return RoomOpResult<RoomShareResponse>.Ok(new RoomShareResponse
        {
            RoomId = room.Id,
            RoomCode = room.Code,
            RoomName = room.Name,
            IsPrivate = room.IsPrivate,
            ShareLink = $"/rooms/{room.Code}"
        });
    }

    public async Task<RoomOpResult<RoomResponse>> JoinRoomAsync(
        string idOrCode,
        JoinRoomRequest req,
        CancellationToken ct = default)
    {
        if (req.GuestUserId <= 0)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, "GuestUserId khong hop le");

        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.Status != "WAITING")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Phong khong o trang thai cho nguoi choi");

        if (room.HostId == req.GuestUserId)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, "Khong the tham gia phong cua minh");

        if (room.GuestId is not null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Phong da day");

        if (room.IsPrivate)
        {
            if (string.IsNullOrWhiteSpace(req.Password) ||
                RoomManagementService.HashPassword(req.Password) != room.PasswordHash)
            {
                return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Unauthorized, "Mat khau phong khong dung");
            }
        }

        var guest = await _repo.FindUserByIdAsync(req.GuestUserId, ct);
        if (guest is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Guest khong ton tai");

        if (await _repo.IsUserInActiveRoomAsync(req.GuestUserId, room.Id, ct))
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Nguoi choi dang tham gia mot phong khac");

        room.GuestId = guest.Id;
        room.Guest = guest;
        room.GuestReady = false;
        room.LastActivityAt = _time.GetUtcNow();

        await _repo.DeclinePendingInvitesForRoomAsync(room.Id, ct);
        await _repo.SaveChangesAsync(ct);

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var response = RoomManagementService.ToResponse(room, host, guest);

        if (_notifier is not null)
        {
            await _notifier.NotifyPlayerJoinedAsync(
                new RoomPlayerJoinedEvent(room.Id, room.Code, guest.Id, guest.Username, response),
                ct);
        }

        return RoomOpResult<RoomResponse>.Ok(response);
    }

    public async Task<RoomOpResult<RoomResponse>> LeaveRoomAsync(
        string idOrCode,
        LeaveRequest req,
        CancellationToken ct = default)
    {
        if (req.UserId <= 0)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, "UserId khong hop le");

        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.Status == "PLAYING")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Không thể rời khi đang thi đấu");

        if (room.Status == "CLOSED")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Phòng đã đóng");

        var now = _time.GetUtcNow();
        long? transferredHostId = null;
        bool roomClosed = false;

        if (req.UserId == room.GuestId)
        {
            room.GuestId = null;
            room.Guest = null;
            room.HostReady = false;
            room.GuestReady = false;
            room.Status = "WAITING";
        }
        else if (req.UserId == room.HostId)
        {
            if (room.GuestId is long nextHostId)
            {
                room.HostId = nextHostId;
                room.Host = room.Guest ?? await _repo.FindUserByIdAsync(nextHostId, ct);
                room.GuestId = null;
                room.Guest = null;
                room.HostReady = false;
                room.GuestReady = false;
                room.Status = "WAITING";
                transferredHostId = nextHostId;
            }
            else
            {
                room.Status = "CLOSED";
                room.HostReady = false;
                room.GuestReady = false;
                roomClosed = true;
                await _repo.DeclinePendingInvitesForRoomAsync(room.Id, ct);
            }
        }
        else
        {
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Forbidden, "Ban khong o trong phong nay");
        }

        room.LastActivityAt = now;
        await _repo.SaveChangesAsync(ct);

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var guest = room.Guest ?? (room.GuestId is long g ? await _repo.FindUserByIdAsync(g, ct) : null);
        var response = RoomManagementService.ToResponse(room, host, guest);

        if (_notifier is not null)
        {
            await _notifier.NotifyPlayerLeftAsync(
                new RoomPlayerLeftEvent(room.Id, room.Code, req.UserId, transferredHostId, roomClosed, response),
                ct);

            if (roomClosed)
            {
                await _notifier.NotifyRoomClosedAsync(
                    new RoomClosedEvent(room.Id, room.Code, req.UserId, "Chủ phòng đã rời phòng trống", now),
                    ct);
            }
        }

        return RoomOpResult<RoomResponse>.Ok(response);
    }

    public async Task<RoomOpResult<RoomResponse>> SetReadyAsync(
        string idOrCode,
        ReadyRequest req,
        CancellationToken ct = default)
    {
        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.Status != "WAITING")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Chi dat san sang khi dang cho doi thu");

        if (req.UserId == room.HostId)
            room.HostReady = req.Ready;
        else if (req.UserId == room.GuestId)
            room.GuestReady = req.Ready;
        else
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Forbidden, "Ban khong o trong phong nay");

        room.LastActivityAt = _time.GetUtcNow();
        await _repo.SaveChangesAsync(ct);

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var guest = room.Guest ?? (room.GuestId is long g ? await _repo.FindUserByIdAsync(g, ct) : null);
        var response = RoomManagementService.ToResponse(room, host, guest);

        if (_notifier is not null)
            await _notifier.NotifyReadyChangedAsync(response, ct);

        return RoomOpResult<RoomResponse>.Ok(response);
    }

    public async Task<RoomOpResult<RoomResponse>> StartGameAsync(
        string idOrCode,
        StartRequest req,
        CancellationToken ct = default)
    {
        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.HostId != req.HostUserId)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Forbidden, "Chi chu phong moi co the bat dau van dau");

        if (room.Status != "WAITING")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Ván đấu đã bắt đầu hoặc phòng đã đóng");

        if (room.GuestId is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, "Chưa đủ 2 người chơi");

        if (!room.HostReady || !room.GuestReady)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.BadRequest, "Cả 2 người chơi phải sẵn sàng");

        room.Status = "PLAYING";
        room.LastActivityAt = _time.GetUtcNow();
        await _repo.DeclinePendingInvitesForRoomAsync(room.Id, ct);
        await _repo.SaveChangesAsync(ct);

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var guest = room.Guest ?? await _repo.FindUserByIdAsync(room.GuestId.Value, ct);
        var response = RoomManagementService.ToResponse(room, host, guest);

        if (_notifier is not null)
            await _notifier.NotifyGameStartedAsync(response, ct);

        return RoomOpResult<RoomResponse>.Ok(response);
    }

    public async Task<RoomOpResult<InviteResponse>> SendInviteAsync(
        string idOrCode,
        InviteRequest req,
        CancellationToken ct = default,
        bool requireOnline = false)
    {
        var room = await _repo.FindByIdOrCodeAsync(idOrCode, ct);
        if (room is null)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.HostId != req.HostUserId)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.Forbidden, "Chi chu phong moi co quyen moi ban");

        if (room.Status != "WAITING")
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.Conflict, "Chi moi khi dang cho doi thu");

        if (room.GuestId is not null)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.Conflict, "Phong da day");

        User? invitee;
        if (req.InviteeUserId > 0)
        {
            if (req.InviteeUserId == room.HostId)
                return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.BadRequest, "Khong the tu moi chinh minh");
            invitee = await _repo.FindUserByIdAsync(req.InviteeUserId, ct);
        }
        else if (!string.IsNullOrWhiteSpace(req.InviteeUsername))
        {
            invitee = await _repo.FindUserByUsernameAsync(req.InviteeUsername, ct);
        }
        else
        {
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.BadRequest, "Thieu InviteeUserId hoac InviteeUsername");
        }

        if (invitee is null)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.NotFound, "Nguoi duoc moi khong ton tai");

        if (invitee.Id == room.HostId)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.BadRequest, "Khong the tu moi chinh minh");

        if (requireOnline && _presence is not null && !_presence.IsOnline(invitee.Id))
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.Conflict, "Nguoi choi hien khong truc tuyen");

        if (await _repo.IsUserInActiveRoomAsync(invitee.Id, room.Id, ct))
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.BadRequest, "Nguoi nay da o phong khac");

        var now = _time.GetUtcNow();
        var existing = await _repo.FindInviteByRoomAndInviteeAsync(room.Id, invitee.Id, ct);

        RoomInvite invite;
        if (existing is not null)
        {
            bool stillActive = existing.Status == "PENDING" && existing.CreatedAt > now - InviteLifetime;
            if (stillActive)
                return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.BadRequest, "Da gui loi moi roi");

            // Tái sử dụng dòng (RoomId, InviteeId) để không vi phạm Unique Index khi mời lại sau khi hết hạn/từ chối
            existing.Status = "PENDING";
            existing.CreatedAt = now;
            invite = existing;
            await _repo.SaveChangesAsync(ct);
        }
        else
        {
            invite = new RoomInvite
            {
                RoomId = room.Id,
                Room = room,
                InviteeId = invitee.Id,
                Invitee = invitee,
                Status = "PENDING",
                CreatedAt = now
            };
            await _repo.AddInviteAsync(invite, ct);
        }

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var response = ToInviteResponse(invite, room, host, invitee);

        if (_notifier is not null)
            await _notifier.NotifyInviteReceivedAsync(invitee.Id, response, ct);

        return RoomOpResult<InviteResponse>.Ok(response);
    }

    public async Task<IReadOnlyList<InviteResponse>> GetPendingInvitesAsync(long userId, CancellationToken ct = default)
    {
        if (userId <= 0) return Array.Empty<InviteResponse>();

        var minCreatedAt = _time.GetUtcNow() - InviteLifetime;
        var invites = await _repo.GetPendingInvitesForUserAsync(userId, minCreatedAt, ct);
        return invites
            .Select(i => ToInviteResponse(i, i.Room, i.Room?.Host, i.Invitee))
            .ToList();
    }

    public async Task<RoomOpResult<RoomResponse>> AcceptInviteAsync(
        long inviteId,
        InviteActionRequest req,
        CancellationToken ct = default)
    {
        var invite = await _repo.FindInviteByIdAsync(inviteId, ct);
        if (invite is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Loi moi khong ton tai");

        if (invite.InviteeId != req.UserId)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Forbidden, "Ban khong phai nguoi duoc moi");

        var now = _time.GetUtcNow();
        if (invite.Status != "PENDING")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Loi moi da het han hoac da duoc phan hoi");

        if (invite.CreatedAt < now - InviteLifetime)
        {
            invite.Status = "DECLINED";
            await _repo.SaveChangesAsync(ct);
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Loi moi het han sau 60 giay");
        }

        var room = invite.Room ?? await _repo.FindByIdOrCodeAsync(invite.RoomId.ToString(), ct);
        if (room is null || room.Status != "WAITING")
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Phong khong con o trang thai cho");

        if (room.GuestId is not null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Phong da day");

        if (await _repo.IsUserInActiveRoomAsync(req.UserId, room.Id, ct))
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.Conflict, "Nguoi choi dang tham gia mot phong khac");

        var guest = invite.Invitee ?? await _repo.FindUserByIdAsync(req.UserId, ct);
        if (guest is null)
            return RoomOpResult<RoomResponse>.Fail(RoomOpStatus.NotFound, "Nguoi choi khong ton tai");

        invite.Status = "ACCEPTED";
        room.GuestId = guest.Id;
        room.Guest = guest;
        room.GuestReady = false;
        room.Status = "WAITING";
        room.LastActivityAt = now;

        await _repo.DeclinePendingInvitesForRoomAsync(room.Id, ct);
        await _repo.SaveChangesAsync(ct);

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var roomResponse = RoomManagementService.ToResponse(room, host, guest);

        if (_notifier is not null)
        {
            await _notifier.NotifyPlayerJoinedAsync(
                new RoomPlayerJoinedEvent(room.Id, room.Code, guest.Id, guest.Username, roomResponse),
                ct);
            await _notifier.NotifyInviteRespondedAsync(
                room.HostId,
                new RoomInviteRespondedEvent(invite.Id, room.Code, guest.Id, guest.Username, "ACCEPTED", roomResponse),
                ct);
        }

        return RoomOpResult<RoomResponse>.Ok(roomResponse);
    }

    public async Task<RoomOpResult<InviteResponse>> DeclineInviteAsync(
        long inviteId,
        InviteActionRequest req,
        CancellationToken ct = default)
    {
        var invite = await _repo.FindInviteByIdAsync(inviteId, ct);
        if (invite is null)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.NotFound, "Loi moi khong ton tai");

        if (invite.InviteeId != req.UserId)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.Forbidden, "Ban khong phai nguoi duoc moi");

        if (invite.Status != "PENDING")
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.Conflict, "Loi moi da het han");

        invite.Status = "DECLINED";
        await _repo.SaveChangesAsync(ct);

        var room = invite.Room ?? await _repo.FindByIdOrCodeAsync(invite.RoomId.ToString(), ct);
        var host = room?.Host ?? (room is not null ? await _repo.FindUserByIdAsync(room.HostId, ct) : null);
        var invitee = invite.Invitee ?? await _repo.FindUserByIdAsync(invite.InviteeId, ct);
        var response = ToInviteResponse(invite, room, host, invitee);

        if (_notifier is not null && room is not null)
        {
            await _notifier.NotifyInviteRespondedAsync(
                room.HostId,
                new RoomInviteRespondedEvent(invite.Id, room.Code, invite.InviteeId, invitee?.Username, "DECLINED", null),
                ct);
        }

        return RoomOpResult<InviteResponse>.Ok(response);
    }

    public async Task<RoomOpResult<InviteResponse>> CancelInviteAsync(
        long inviteId,
        InviteActionRequest req,
        CancellationToken ct = default)
    {
        var invite = await _repo.FindInviteByIdAsync(inviteId, ct);
        if (invite is null)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.NotFound, "Loi moi khong ton tai");

        var room = invite.Room ?? await _repo.FindByIdOrCodeAsync(invite.RoomId.ToString(), ct);
        if (room is null)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.NotFound, "Phong khong ton tai");

        if (room.HostId != req.UserId)
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.Forbidden, "Chi chu phong moi co quyen huy loi moi");

        if (invite.Status != "PENDING")
            return RoomOpResult<InviteResponse>.Fail(RoomOpStatus.Conflict, "Loi moi da het han");

        invite.Status = "DECLINED";
        await _repo.SaveChangesAsync(ct);

        var host = room.Host ?? await _repo.FindUserByIdAsync(room.HostId, ct);
        var invitee = invite.Invitee ?? await _repo.FindUserByIdAsync(invite.InviteeId, ct);
        var response = ToInviteResponse(invite, room, host, invitee);

        if (_notifier is not null)
            await _notifier.NotifyInviteCancelledAsync(invite.InviteeId, response, ct);

        return RoomOpResult<InviteResponse>.Ok(response);
    }

    private static InviteResponse ToInviteResponse(RoomInvite invite, Room? room, User? host, User? invitee) => new()
    {
        Id = invite.Id,
        RoomId = invite.RoomId,
        RoomCode = room?.Code ?? "",
        RoomName = room?.Name ?? "",
        InviteeId = invite.InviteeId,
        InviteeUsername = invitee?.Username,
        HostId = room?.HostId ?? 0,
        HostUsername = host?.Username,
        Status = invite.Status,
        CreatedAt = invite.CreatedAt,
        ExpiresAt = invite.CreatedAt.Add(InviteLifetime)
    };
}
