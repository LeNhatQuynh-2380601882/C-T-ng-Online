using System.Security.Claims;
using CoTuong.Api.Hubs;
using CoTuong.Api.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace CoTuong.Api.Tests;

/// <summary>Danh sách phòng giả thay cho CSDL. Tìm mã phòng không phân biệt hoa thường, giống SQL Server.</summary>
public class FakeRooms : IGameRoomReader
{
    private readonly Dictionary<string, GameRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);

    public FakeRooms Add(string code, long hostId, long? guestId, string color = "RED", string status = "PLAYING")
    {
        _rooms[code] = new GameRoom(code, status, color, hostId, guestId);
        return this;
    }

    public Task<GameRoom?> FindAsync(string roomCode)
        => Task.FromResult(_rooms.TryGetValue(roomCode, out var room) ? room : null);
}

/// <summary>Server SignalR giả: giữ group và hộp thư của từng kết nối để kiểm tra ai nhận được gì.</summary>
public class FakeServer
{
    private readonly GameService _service;
    private readonly Dictionary<string, HashSet<string>> _groups = new();
    private readonly Dictionary<string, List<(string Event, object? Payload)>> _inbox = new();

    public FakeServer(FakeRooms rooms, IRoomBoardCache? boards = null)
        => _service = new GameService(rooms, boards ?? new InMemoryRoomBoardCache());

    public FakeConnection Connect(string connectionId)
    {
        _inbox[connectionId] = new();
        return new FakeConnection(this, connectionId);
    }

    public void Disconnect(FakeConnection connection)
    {
        foreach (var members in _groups.Values) members.Remove(connection.Id);
    }

    public IReadOnlyList<(string Event, object? Payload)> InboxOf(string connectionId) => _inbox[connectionId];

    internal GameHub CreateHub(FakeContext context) => new(_service)
    {
        Context = context,
        Groups = new GroupManager(this),
        Clients = new HubClients(this)
    };

    private class GroupManager : IGroupManager
    {
        private readonly FakeServer _server;
        public GroupManager(FakeServer server) => _server = server;

        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken ct = default)
        {
            if (!_server._groups.TryGetValue(groupName, out var members))
                _server._groups[groupName] = members = new();
            members.Add(connectionId);
            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken ct = default)
        {
            if (_server._groups.TryGetValue(groupName, out var members)) members.Remove(connectionId);
            return Task.CompletedTask;
        }
    }

    private class GroupProxy : IClientProxy
    {
        private readonly FakeServer _server;
        private readonly string _group;
        public GroupProxy(FakeServer server, string group) { _server = server; _group = group; }

        public Task SendCoreAsync(string method, object?[] args, CancellationToken ct = default)
        {
            if (_server._groups.TryGetValue(_group, out var members))
                foreach (var id in members) _server._inbox[id].Add((method, args.Single()));
            return Task.CompletedTask;
        }
    }

    // GameHub chỉ được gửi theo group; gửi kiểu khác (ví dụ cho tất cả) thì test báo lỗi ngay
    private class HubClients : IHubCallerClients
    {
        private readonly FakeServer _server;
        public HubClients(FakeServer server) => _server = server;

        public IClientProxy Group(string groupName) => new GroupProxy(_server, groupName);

        public IClientProxy Caller => throw new NotSupportedException();
        public IClientProxy Others => throw new NotSupportedException();
        public IClientProxy All => throw new NotSupportedException();
        public IClientProxy OthersInGroup(string groupName) => throw new NotSupportedException();
        public IClientProxy AllExcept(IReadOnlyList<string> excluded) => throw new NotSupportedException();
        public IClientProxy Client(string connectionId) => throw new NotSupportedException();
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => throw new NotSupportedException();
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excluded) => throw new NotSupportedException();
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => throw new NotSupportedException();
        public IClientProxy User(string userId) => throw new NotSupportedException();
        public IClientProxy Users(IReadOnlyList<string> userIds) => throw new NotSupportedException();
    }
}

public class FakeContext : HubCallerContext
{
    public FakeContext(string connectionId) => ConnectionId = connectionId;

    public override string ConnectionId { get; }
    public override string? UserIdentifier => null;
    public override ClaimsPrincipal? User => null;
    public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
    public override IFeatureCollection Features { get; } = new FeatureCollection();
    public override CancellationToken ConnectionAborted => CancellationToken.None;
    public override void Abort() { }
}

/// <summary>Một thiết bị đang kết nối. SignalR tạo Hub mới cho mỗi lần gọi nên ở đây cũng vậy.</summary>
public class FakeConnection
{
    private readonly FakeServer _server;
    private readonly FakeContext _context;

    public FakeConnection(FakeServer server, string id)
    {
        _server = server;
        _context = new FakeContext(id);
    }

    public string Id => _context.ConnectionId;
    public GameHub Hub => _server.CreateHub(_context);
    public IReadOnlyList<(string Event, object? Payload)> Inbox => _server.InboxOf(Id);
}
