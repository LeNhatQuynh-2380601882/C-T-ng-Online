using Microsoft.AspNetCore.SignalR;

namespace CoTuong.Api.Hubs;

public class RoomHub : Hub
{
    public static string RoomGroup(string roomCode)
        => $"room-{roomCode.Trim().ToUpperInvariant()}";

    public static string UserGroup(long userId)
        => $"user-{userId}";

    // Đăng ký kênh thông báo cá nhân (nhận lời mời vào phòng / phản hồi lời mời realtime)
    public async Task RegisterUser(long userId)
    {
        if (userId <= 0)
            throw new HubException("UserId không hợp lệ");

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

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // Client disconnect → tự động rời group (SignalR tự xử lý)
        await base.OnDisconnectedAsync(exception);
    }
}
