using CoTuong.Api.Dtos;
using CoTuong.Api.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace CoTuong.Api.Services;

public record RoomClosedEvent(long RoomId, string RoomCode, long ClosedByHostId, string Reason, DateTimeOffset ClosedAt);

public record RoomGuestKickedEvent(long RoomId, string RoomCode, long HostUserId, long KickedGuestId, RoomResponse Room);

/// <summary>Phát thông báo realtime về trạng thái phòng chơi qua SignalR RoomHub (SPAC-31 & SPAC-32).</summary>
public interface IRoomRealtimeNotifier
{
    Task NotifyRoomUpdatedAsync(RoomResponse room, CancellationToken ct = default);
    Task NotifyRoomClosedAsync(RoomClosedEvent payload, CancellationToken ct = default);
    Task NotifyGuestKickedAsync(RoomGuestKickedEvent payload, CancellationToken ct = default);
}

public class SignalRRoomRealtimeNotifier : IRoomRealtimeNotifier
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

    protected Task SendToRoomAsync(string roomCode, string eventName, object payload, CancellationToken ct)
    {
        string normalized = roomCode.Trim().ToUpperInvariant();
        return _hub.Clients.Group(RoomHub.RoomGroup(normalized)).SendAsync(eventName, payload, ct);
    }
}
