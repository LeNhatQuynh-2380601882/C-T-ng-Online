using CoTuong.Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace CoTuong.Api.Hubs;

public class RoomHub : Hub
{
    private readonly OnlineUserTracker _onlineUsers;

    public RoomHub(OnlineUserTracker onlineUsers) => _onlineUsers = onlineUsers;

    public static string UserGroup(long userId) => $"user:{userId}";
    public static string RoomGroup(string roomCode) => roomCode.ToUpperInvariant();

    public override async Task OnConnectedAsync()
    {
        var http = Context.GetHttpContext();
        if (http is not null &&
            long.TryParse(http.Request.Query["userId"], out var userId) &&
            userId > 0)
        {
            await RegisterUser(userId);
        }

        await base.OnConnectedAsync();
    }

    public async Task RegisterUser(long userId)
    {
        if (userId <= 0) return;
        _onlineUsers.AddConnection(userId, Context.ConnectionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
    }

    public async Task JoinRoom(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode)) return;
        var group = RoomGroup(roomCode);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        await Clients.Group(group).SendAsync("UserJoined", Context.ConnectionId, group);
    }

    public async Task LeaveRoom(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode)) return;
        var group = RoomGroup(roomCode);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
        await Clients.Group(group).SendAsync("UserLeft", Context.ConnectionId, group);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _onlineUsers.RemoveConnection(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
