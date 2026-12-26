using Microsoft.AspNetCore.SignalR;

namespace CoTuong.Api.Hubs;

public class RoomHub : Hub
{
    // Client gọi khi join room group
    public async Task JoinRoom(string roomCode)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, roomCode);
        await Clients.Group(roomCode).SendAsync("UserJoined", Context.ConnectionId, roomCode);
    }

    public async Task LeaveRoom(string roomCode)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, roomCode);
        await Clients.Group(roomCode).SendAsync("UserLeft", Context.ConnectionId, roomCode);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // Client disconnect → tự động rời group (SignalR tự xử lý)
        await base.OnDisconnectedAsync(exception);
    }
}