using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace CoTuong.Api.Hubs;

public class RoomHub : Hub
{
    private readonly RoomLobbyService? _lobby;
    private readonly IOnlinePresenceTracker? _presence;

    public RoomHub(RoomLobbyService? lobby = null, IOnlinePresenceTracker? presence = null)
    {
        _lobby = lobby;
        _presence = presence;
    }

    public static string RoomGroup(string roomCode)
        => $"room-{roomCode.Trim().ToUpperInvariant()}";

    public static string UserGroup(long userId)
        => $"user-{userId}";

    // Đăng ký kênh thông báo cá nhân để nhận lời mời vào phòng / phản hồi lời mời realtime (SPAC-32)
    public async Task RegisterUser(long userId)
    {
        if (userId <= 0)
            throw new HubException("UserId không hợp lệ");

        _presence?.TrackConnection(userId, Context.ConnectionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
    }

    // Client gọi khi join room group
    public async Task JoinRoom(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            throw new HubException("Mã phòng không hợp lệ");

        string normalized = roomCode.Trim().ToUpperInvariant();
        await Groups.AddToGroupAsync(Context.ConnectionId, normalized);
        await Groups.AddToGroupAsync(Context.ConnectionId, RoomGroup(normalized));
        await Clients.Group(RoomGroup(normalized)).SendAsync("UserJoined", Context.ConnectionId, normalized);
    }

    public async Task LeaveRoom(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            return;

        string normalized = roomCode.Trim().ToUpperInvariant();
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, normalized);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, RoomGroup(normalized));
        await Clients.Group(RoomGroup(normalized)).SendAsync("UserLeft", Context.ConnectionId, normalized);
    }

    // Gửi lời mời bạn trực tuyến ngay qua SignalR Hub (SPAC-32)
    public async Task<InviteResponse> SendInvite(string roomCode, long hostUserId, long inviteeUserId)
    {
        var lobby = RequireLobbyService();
        var result = await lobby.SendInviteAsync(roomCode, new InviteRequest
        {
            HostUserId = hostUserId,
            InviteeUserId = inviteeUserId
        });

        if (result.Status != RoomOpStatus.Ok || result.Data is null)
            throw new HubException(result.Error ?? "Không thể gửi lời mời");

        return result.Data;
    }

    // Gửi lời mời bạn trực tuyến bằng username qua SignalR Hub (SPAC-32 / SPAC-14)
    public async Task<InviteResponse> SendInviteByUsername(string roomCode, long hostUserId, string inviteeUsername, bool requireOnline = false)
    {
        var lobby = RequireLobbyService();
        var result = await lobby.SendInviteAsync(roomCode, new InviteRequest
        {
            HostUserId = hostUserId,
            InviteeUsername = inviteeUsername
        }, requireOnline: requireOnline);

        if (result.Status != RoomOpStatus.Ok || result.Data is null)
            throw new HubException(result.Error ?? "Không thể gửi lời mời");

        return result.Data;
    }

    // Phản hồi chấp nhận lời mời trực tiếp qua SignalR Hub (SPAC-32)
    public async Task<RoomResponse> AcceptInvite(long inviteId, long userId)
    {
        var lobby = RequireLobbyService();
        var result = await lobby.AcceptInviteAsync(inviteId, new InviteActionRequest { UserId = userId });
        if (result.Status != RoomOpStatus.Ok || result.Data is null)
            throw new HubException(result.Error ?? "Không thể chấp nhận lời mời");

        return result.Data;
    }

    // Từ chối lời mời trực tiếp qua SignalR Hub (SPAC-32)
    public async Task DeclineInvite(long inviteId, long userId)
    {
        var lobby = RequireLobbyService();
        var result = await lobby.DeclineInviteAsync(inviteId, new InviteActionRequest { UserId = userId });
        if (result.Status != RoomOpStatus.Ok)
            throw new HubException(result.Error ?? "Không thể từ chối lời mời");
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _presence?.RemoveConnection(Context.ConnectionId);
        // Client disconnect → tự động rời group (SignalR tự xử lý)
        await base.OnDisconnectedAsync(exception);
    }

    private RoomLobbyService RequireLobbyService()
        => _lobby ?? throw new HubException("Dịch vụ phòng chơi chưa sẵn sàng");
}
