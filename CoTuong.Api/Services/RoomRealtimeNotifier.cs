using CoTuong.Api.Dtos;
using CoTuong.Api.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace CoTuong.Api.Services;

public record RoomClosedEvent(long RoomId, string RoomCode, long ClosedByHostId, string Reason, DateTimeOffset ClosedAt);

public record RoomGuestKickedEvent(long RoomId, string RoomCode, long HostUserId, long KickedGuestId, RoomResponse Room);

public record RoomPlayerJoinedEvent(long RoomId, string RoomCode, long GuestUserId, string? GuestUsername, RoomResponse Room);

public record RoomPlayerLeftEvent(long RoomId, string RoomCode, long LeftUserId, long? NewHostId, bool RoomClosed, RoomResponse Room);

public record RoomInviteRespondedEvent(long InviteId, string RoomCode, long InviteeUserId, string? InviteeUsername, string Decision, RoomResponse? Room);

/// <summary>Phát thông báo realtime cho các thao tác quản lý phòng của chủ phòng (SPAC-31).</summary>
public interface IRoomRealtimeNotifier
{
    Task NotifyRoomUpdatedAsync(RoomResponse room, CancellationToken ct = default);
    Task NotifyRoomClosedAsync(RoomClosedEvent payload, CancellationToken ct = default);
    Task NotifyGuestKickedAsync(RoomGuestKickedEvent payload, CancellationToken ct = default);
}

/// <summary>Phát thông báo realtime tham gia/rời phòng, sẵn sàng, bắt đầu ván và mời bạn qua RoomHub (SPAC-32).</summary>
public interface IRoomLobbyRealtimeNotifier : IRoomRealtimeNotifier
{
    Task NotifyPlayerJoinedAsync(RoomPlayerJoinedEvent payload, CancellationToken ct = default);
    Task NotifyPlayerLeftAsync(RoomPlayerLeftEvent payload, CancellationToken ct = default);
    Task NotifyReadyChangedAsync(RoomResponse room, CancellationToken ct = default);
    Task NotifyGameStartedAsync(RoomResponse room, CancellationToken ct = default);
    Task NotifyInviteReceivedAsync(long inviteeUserId, InviteResponse invite, CancellationToken ct = default);
    Task NotifyInviteRespondedAsync(long hostUserId, RoomInviteRespondedEvent payload, CancellationToken ct = default);
    Task NotifyInviteCancelledAsync(long inviteeUserId, InviteResponse invite, CancellationToken ct = default);
}

public class SignalRRoomRealtimeNotifier : IRoomLobbyRealtimeNotifier
{
    private readonly IHubContext<RoomHub> _hub;

    public SignalRRoomRealtimeNotifier(IHubContext<RoomHub> hub) => _hub = hub;

    public Task NotifyRoomUpdatedAsync(RoomResponse room, CancellationToken ct = default)
        => SendToRoomAsync(room.Code, "RoomUpdated", room, ct);

    public Task NotifyRoomClosedAsync(RoomClosedEvent payload, CancellationToken ct = default)
        => SendToRoomAsync(payload.RoomCode, "RoomClosed", payload, ct);

    public async Task NotifyGuestKickedAsync(RoomGuestKickedEvent payload, CancellationToken ct = default)
    {
        await SendToRoomAsync(payload.RoomCode, "PlayerKicked", payload, ct);
        await _hub.Clients.Group(RoomHub.UserGroup(payload.KickedGuestId)).SendAsync("PlayerKicked", payload, ct);
    }

    public Task NotifyPlayerJoinedAsync(RoomPlayerJoinedEvent payload, CancellationToken ct = default)
        => SendToRoomAsync(payload.RoomCode, "PlayerJoined", payload, ct);

    public Task NotifyPlayerLeftAsync(RoomPlayerLeftEvent payload, CancellationToken ct = default)
        => SendToRoomAsync(payload.RoomCode, "PlayerLeft", payload, ct);

    public Task NotifyReadyChangedAsync(RoomResponse room, CancellationToken ct = default)
        => SendToRoomAsync(room.Code, "PlayerReadyChanged", room, ct);

    public Task NotifyGameStartedAsync(RoomResponse room, CancellationToken ct = default)
        => SendToRoomAsync(room.Code, "GameStarted", room, ct);

    public Task NotifyInviteReceivedAsync(long inviteeUserId, InviteResponse invite, CancellationToken ct = default)
        => SendToUserAsync(inviteeUserId, "RoomInviteReceived", invite, ct);

    public Task NotifyInviteRespondedAsync(long hostUserId, RoomInviteRespondedEvent payload, CancellationToken ct = default)
        => SendToUserAsync(hostUserId, "RoomInviteResponded", payload, ct);

    public Task NotifyInviteCancelledAsync(long inviteeUserId, InviteResponse invite, CancellationToken ct = default)
        => SendToUserAsync(inviteeUserId, "RoomInviteCancelled", invite, ct);

    private Task SendToRoomAsync(string roomCode, string eventName, object payload, CancellationToken ct)
    {
        string normalized = roomCode.Trim().ToUpperInvariant();
        return _hub.Clients.Group(RoomHub.RoomGroup(normalized)).SendAsync(eventName, payload, ct);
    }

    private Task SendToUserAsync(long userId, string eventName, object payload, CancellationToken ct)
        => _hub.Clients.Group(RoomHub.UserGroup(userId)).SendAsync(eventName, payload, ct);
}
