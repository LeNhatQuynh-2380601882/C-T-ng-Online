using CoTuong.Api.Dtos;
using CoTuong.Api.Hubs;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.SignalR;
using Xunit;

namespace CoTuong.Api.Tests;

public class RoomDiscoveryAndInviteTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class FakeLobbyRepository : IRoomLobbyRepository
    {
        private long _nextRoomId = 1;
        private long _nextInviteId = 1;

        public Dictionary<long, User> Users { get; } = new();
        public List<Room> Rooms { get; } = new();
        public List<RoomInvite> Invites { get; } = new();

        public FakeLobbyRepository AddUser(long id, string username)
        {
            Users[id] = new User { Id = id, Username = username, IsVerified = true };
            return this;
        }

        public Task<User?> FindUserByIdAsync(long userId, CancellationToken ct = default)
            => Task.FromResult(Users.TryGetValue(userId, out var u) ? u : null);

        public Task<User?> FindUserByUsernameAsync(string username, CancellationToken ct = default)
            => Task.FromResult(Users.Values.FirstOrDefault(u =>
                string.Equals(u.Username, username.Trim(), StringComparison.OrdinalIgnoreCase)));

        public Task<IReadOnlyList<User>> SearchUsersAsync(string? query, int limit, CancellationToken ct = default)
        {
            var q = Users.Values.Where(u => u.IsVerified);
            if (!string.IsNullOrWhiteSpace(query))
            {
                string term = query.Trim();
                q = q.Where(u => u.Username.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            var list = q.OrderBy(u => u.Username).Take(Math.Clamp(limit, 1, 50)).ToList();
            return Task.FromResult<IReadOnlyList<User>>(list);
        }

        public Task<bool> IsUserInActiveRoomAsync(long userId, long? excludeRoomId = null, CancellationToken ct = default)
        {
            bool busy = Rooms.Any(r =>
                (r.HostId == userId || r.GuestId == userId) &&
                (r.Status == "WAITING" || r.Status == "PLAYING") &&
                (!excludeRoomId.HasValue || r.Id != excludeRoomId.Value));
            return Task.FromResult(busy);
        }

        public Task<bool> RoomCodeExistsAsync(string code, CancellationToken ct = default)
            => Task.FromResult(Rooms.Any(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase)));

        public Task<Room?> FindByIdOrCodeAsync(string idOrCode, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(idOrCode))
                return Task.FromResult<Room?>(null);

            string trimmed = idOrCode.Trim();
            if (long.TryParse(trimmed, out long id))
            {
                var byId = Rooms.FirstOrDefault(r => r.Id == id);
                if (byId is not null) return Task.FromResult<Room?>(byId);
            }

            return Task.FromResult(
                Rooms.FirstOrDefault(r => string.Equals(r.Code, trimmed, StringComparison.OrdinalIgnoreCase)));
        }

        public Task AddRoomAsync(Room room, CancellationToken ct = default)
        {
            room.Id = _nextRoomId++;
            Rooms.Add(room);
            return Task.CompletedTask;
        }

        public Task DeclinePendingInvitesForRoomAsync(long roomId, CancellationToken ct = default)
        {
            foreach (var inv in Invites.Where(i => i.RoomId == roomId && i.Status == "PENDING"))
                inv.Status = "DECLINED";
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Room>> SearchWaitingRoomsAsync(
            string? search,
            int? timeControlMinutes,
            bool includePrivate,
            int limit,
            string? status = null,
            CancellationToken ct = default)
        {
            string? term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
            string? upper = term?.ToUpperInvariant();
            string normalizedStatus = string.IsNullOrWhiteSpace(status) ? "WAITING" : status.Trim().ToUpperInvariant();

            var q = normalizedStatus switch
            {
                "PLAYING" => Rooms.Where(r => r.Status == "PLAYING"),
                "ALL" => Rooms.Where(r => r.Status == "WAITING" || r.Status == "PLAYING"),
                _ => Rooms.Where(r => r.Status == "WAITING" && r.GuestId == null)
            };

            if (!includePrivate)
            {
                q = upper is not null
                    ? q.Where(r => !r.IsPrivate || string.Equals(r.Code, upper, StringComparison.OrdinalIgnoreCase))
                    : q.Where(r => !r.IsPrivate);
            }

            if (term is not null && upper is not null)
            {
                q = q.Where(r =>
                    r.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    r.Code.Contains(upper, StringComparison.OrdinalIgnoreCase));
            }

            if (timeControlMinutes is int t)
                q = q.Where(r => r.TimeControlMinutes == t);

            var list = q.OrderByDescending(r => r.CreatedAt).Take(Math.Clamp(limit, 1, 100)).ToList();
            return Task.FromResult<IReadOnlyList<Room>>(list);
        }

        public Task<RoomInvite?> FindInviteByRoomAndInviteeAsync(long roomId, long inviteeUserId, CancellationToken ct = default)
            => Task.FromResult(Invites.FirstOrDefault(i => i.RoomId == roomId && i.InviteeId == inviteeUserId));

        public Task<RoomInvite?> FindInviteByIdAsync(long inviteId, CancellationToken ct = default)
            => Task.FromResult(Invites.FirstOrDefault(i => i.Id == inviteId));

        public Task<IReadOnlyList<RoomInvite>> GetPendingInvitesForUserAsync(
            long userId,
            DateTimeOffset minCreatedAt,
            CancellationToken ct = default)
        {
            var list = Invites
                .Where(i => i.InviteeId == userId
                            && i.Status == "PENDING"
                            && i.CreatedAt > minCreatedAt
                            && i.Room is { Status: "WAITING", GuestId: null })
                .OrderByDescending(i => i.CreatedAt)
                .ToList();
            return Task.FromResult<IReadOnlyList<RoomInvite>>(list);
        }

        public Task AddInviteAsync(RoomInvite invite, CancellationToken ct = default)
        {
            invite.Id = _nextInviteId++;
            Invites.Add(invite);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeLobbyNotifier : IRoomLobbyRealtimeNotifier
    {
        public List<RoomResponse> Updated { get; } = new();
        public List<RoomClosedEvent> Closed { get; } = new();
        public List<RoomGuestKickedEvent> Kicked { get; } = new();
        public List<RoomPlayerJoinedEvent> Joined { get; } = new();
        public List<RoomPlayerLeftEvent> Left { get; } = new();
        public List<RoomResponse> ReadyChanged { get; } = new();
        public List<RoomResponse> Started { get; } = new();
        public List<(long InviteeId, InviteResponse Invite)> InvitesReceived { get; } = new();
        public List<(long HostId, RoomInviteRespondedEvent Payload)> InvitesResponded { get; } = new();
        public List<(long InviteeId, InviteResponse Invite)> InvitesCancelled { get; } = new();

        public Task NotifyRoomUpdatedAsync(RoomResponse room, CancellationToken ct = default) { Updated.Add(room); return Task.CompletedTask; }
        public Task NotifyRoomClosedAsync(RoomClosedEvent payload, CancellationToken ct = default) { Closed.Add(payload); return Task.CompletedTask; }
        public Task NotifyGuestKickedAsync(RoomGuestKickedEvent payload, CancellationToken ct = default) { Kicked.Add(payload); return Task.CompletedTask; }
        public Task NotifyPlayerJoinedAsync(RoomPlayerJoinedEvent payload, CancellationToken ct = default) { Joined.Add(payload); return Task.CompletedTask; }
        public Task NotifyPlayerLeftAsync(RoomPlayerLeftEvent payload, CancellationToken ct = default) { Left.Add(payload); return Task.CompletedTask; }
        public Task NotifyReadyChangedAsync(RoomResponse room, CancellationToken ct = default) { ReadyChanged.Add(room); return Task.CompletedTask; }
        public Task NotifyGameStartedAsync(RoomResponse room, CancellationToken ct = default) { Started.Add(room); return Task.CompletedTask; }
        public Task NotifyInviteReceivedAsync(long inviteeUserId, InviteResponse invite, CancellationToken ct = default) { InvitesReceived.Add((inviteeUserId, invite)); return Task.CompletedTask; }
        public Task NotifyInviteRespondedAsync(long hostUserId, RoomInviteRespondedEvent payload, CancellationToken ct = default) { InvitesResponded.Add((hostUserId, payload)); return Task.CompletedTask; }
        public Task NotifyInviteCancelledAsync(long inviteeUserId, InviteResponse invite, CancellationToken ct = default) { InvitesCancelled.Add((inviteeUserId, invite)); return Task.CompletedTask; }
    }

    private static (FakeLobbyRepository Repo, FakeLobbyNotifier Notifier, FakeTimeProvider Clock, InMemoryOnlinePresenceTracker Presence, RoomManagementService Mgmt, RoomLobbyService Lobby) Setup()
    {
        var repo = new FakeLobbyRepository()
            .AddUser(1, "host_quynh")
            .AddUser(2, "guest_phuc")
            .AddUser(3, "friend_huy");
        var notifier = new FakeLobbyNotifier();
        var clock = new FakeTimeProvider();
        var presence = new InMemoryOnlinePresenceTracker();
        var mgmt = new RoomManagementService(repo, notifier, clock);
        var lobby = new RoomLobbyService(repo, notifier, clock, presence);
        return (repo, notifier, clock, presence, mgmt, lobby);
    }

    [Fact]
    public async Task ListRooms_SearchesByNameOrCode_HidesPrivateInLobby_ButFindsExactPrivateCode()
    {
        var (_, _, _, _, mgmt, lobby) = Setup();
        var pub1 = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Cờ Nhanh Giao Hữu", TimeControlMinutes = 5 })).Data!;
        var pub2 = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 2, Name = "Đấu Giải Mùa Đông", TimeControlMinutes = 15 })).Data!;
        var priv = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 3, Name = "Phòng Bí Mật", IsPrivate = true, Password = "9999", TimeControlMinutes = 15 })).Data!;

        // Sảnh mặc định chỉ hiển thị phòng công khai đang chờ
        var allPublic = await lobby.ListRoomsAsync();
        Assert.Equal(2, allPublic.Count);
        Assert.DoesNotContain(allPublic, r => r.Code == priv.Code);

        // Lọc theo tên + thời gian
        var filtered = await lobby.ListRoomsAsync(search: "Giao Hữu", time: 5);
        Assert.Equal(pub1.Code, Assert.Single(filtered).Code);

        // Nhập đúng mã phòng riêng tư vào ô tìm kiếm thì tìm thấy để bấm Join & nhập mật khẩu
        var exactPrivate = await lobby.ListRoomsAsync(search: priv.Code.ToLowerInvariant());
        Assert.Equal(priv.Code, Assert.Single(exactPrivate).Code);

        // Chia sẻ link phòng
        var share = await lobby.GetShareInfoAsync(pub2.Code);
        Assert.Equal($"/rooms/{pub2.Code}", share.Data!.ShareLink);
    }

    [Fact]
    public async Task JoinRoom_EnforcesPasswordForPrivate_RejectsClosedOrFull_AndBroadcastsPlayerJoined()
    {
        var (_, notifier, _, _, mgmt, lobby) = Setup();
        var priv = (await mgmt.CreateRoomAsync(new CreateRoomRequest
        {
            HostUserId = 1,
            Name = "Phòng Có Mật Khẩu",
            IsPrivate = true,
            Password = "abcd"
        })).Data!;

        // Sai mật khẩu -> 401 Unauthorized
        var wrongPwd = await lobby.JoinRoomAsync(priv.Code, new JoinRoomRequest { GuestUserId = 2, Password = "wrong" });
        Assert.Equal(RoomOpStatus.Unauthorized, wrongPwd.Status);

        // Chủ phòng tự join -> 400 BadRequest
        var selfJoin = await lobby.JoinRoomAsync(priv.Code, new JoinRoomRequest { GuestUserId = 1, Password = "abcd" });
        Assert.Equal(RoomOpStatus.BadRequest, selfJoin.Status);

        // Đúng mật khẩu -> vào phòng thành công + bắn sự kiện realtime PlayerJoined
        var joined = await lobby.JoinRoomAsync(priv.Code.ToLowerInvariant(), new JoinRoomRequest { GuestUserId = 2, Password = "abcd" });
        Assert.Equal(RoomOpStatus.Ok, joined.Status);
        Assert.Equal(2, joined.Data!.GuestId);
        Assert.Equal("guest_phuc", joined.Data.GuestUsername);
        Assert.Single(notifier.Joined);

        // Người thứ 3 vào phòng đã đầy -> 409 Conflict
        var full = await lobby.JoinRoomAsync(priv.Code, new JoinRoomRequest { GuestUserId = 3, Password = "abcd" });
        Assert.Equal(RoomOpStatus.Conflict, full.Status);
    }

    [Fact]
    public async Task LeaveRoom_TransfersHostOrClosesEmptyRoom_AndBroadcastsRealtime()
    {
        var (_, notifier, _, _, mgmt, lobby) = Setup();
        var room = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng Test Rời" })).Data!;
        await lobby.JoinRoomAsync(room.Code, new JoinRoomRequest { GuestUserId = 2 });

        // Chủ phòng (1) rời khi có khách (2) -> khách (2) được chuyển làm chủ phòng mới
        var afterHostLeaves = await lobby.LeaveRoomAsync(room.Code, new LeaveRequest { UserId = 1 });
        Assert.Equal(RoomOpStatus.Ok, afterHostLeaves.Status);
        Assert.Equal(2, afterHostLeaves.Data!.HostId);
        Assert.Null(afterHostLeaves.Data.GuestId);
        Assert.Equal("WAITING", afterHostLeaves.Data.Status);
        Assert.Equal(2, notifier.Left.Single().NewHostId);

        // Chủ phòng mới (2) rời khi phòng không còn ai -> tự động đóng phòng
        var afterLastLeaves = await lobby.LeaveRoomAsync(room.Code, new LeaveRequest { UserId = 2 });
        Assert.Equal("CLOSED", afterLastLeaves.Data!.Status);
        Assert.Single(notifier.Closed);

        // Phòng đã đóng không cho phép join lại
        var joinClosed = await lobby.JoinRoomAsync(room.Code, new JoinRoomRequest { GuestUserId = 3 });
        Assert.Equal(RoomOpStatus.Conflict, joinClosed.Status);
    }

    [Fact]
    public async Task ReadyAndStartGame_RequiresBothPlayersReady_AndBroadcastsGameStarted()
    {
        var (_, notifier, _, _, mgmt, lobby) = Setup();
        var room = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng Bắt Đầu Ván" })).Data!;
        await lobby.JoinRoomAsync(room.Code, new JoinRoomRequest { GuestUserId = 2 });

        await lobby.SetReadyAsync(room.Code, new ReadyRequest { UserId = 1, Ready = true });
        var prematureStart = await lobby.StartGameAsync(room.Code, new StartRequest { HostUserId = 1 });
        Assert.Equal(RoomOpStatus.BadRequest, prematureStart.Status);

        await lobby.SetReadyAsync(room.Code, new ReadyRequest { UserId = 2, Ready = true });
        Assert.Equal(2, notifier.ReadyChanged.Count);

        var started = await lobby.StartGameAsync(room.Code, new StartRequest { HostUserId = 1 });
        Assert.Equal(RoomOpStatus.Ok, started.Status);
        Assert.Equal("PLAYING", started.Data!.Status);
        Assert.Single(notifier.Started);
    }

    [Fact]
    public async Task FriendInvites_ViaServiceAndHub_SupportReinviteAfterDecline_AndAutoJoinPrivateRoom()
    {
        var (repo, notifier, clock, _, mgmt, lobby) = Setup();
        var priv = (await mgmt.CreateRoomAsync(new CreateRoomRequest
        {
            HostUserId = 1,
            Name = "Phòng Riêng Mời Bạn",
            IsPrivate = true,
            Password = "7777"
        })).Data!;

        var hub = new RoomHub(lobby);

        // Gửi lời mời lần 1 qua Hub -> invitee (3) nhận sự kiện RoomInviteReceived
        var invite1 = await hub.SendInvite(priv.Code, hostUserId: 1, inviteeUserId: 3);
        Assert.Equal("PENDING", invite1.Status);
        Assert.Equal("host_quynh", invite1.HostUsername);
        Assert.Single(notifier.InvitesReceived);
        Assert.Single(await lobby.GetPendingInvitesAsync(3));

        // Invitee từ chối qua Hub -> chủ phòng nhận sự kiện RoomInviteResponded(DECLINED)
        await hub.DeclineInvite(invite1.Id, userId: 3);
        Assert.Equal("DECLINED", notifier.InvitesResponded.Single().Payload.Decision);
        Assert.Empty(await lobby.GetPendingInvitesAsync(3));

        // Gửi mời lại lần 2 cho cùng người vào cùng phòng -> tái sử dụng bản ghi, không đụng Unique Index
        clock.Advance(TimeSpan.FromSeconds(5));
        var invite2 = await hub.SendInvite(priv.Code, hostUserId: 1, inviteeUserId: 3);
        Assert.Equal(invite1.Id, invite2.Id);
        Assert.Single(repo.Invites);

        // Invitee chấp nhận -> tự động vào phòng riêng không cần mật khẩu + báo realtime cho cả phòng và chủ phòng
        var acceptedRoom = await hub.AcceptInvite(invite2.Id, userId: 3);
        Assert.Equal(3, acceptedRoom.GuestId);
        Assert.Single(notifier.Joined);
        Assert.Equal("ACCEPTED", notifier.InvitesResponded.Last().Payload.Decision);
    }

    [Fact]
    public async Task ExpiredInvite_CannotBeAccepted_AndCancelNotifiesInvitee()
    {
        var (_, notifier, clock, _, mgmt, lobby) = Setup();
        var room = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng Hết Hạn Mời" })).Data!;

        var inv1 = (await lobby.SendInviteAsync(room.Code, new InviteRequest { HostUserId = 1, InviteeUserId = 3 })).Data!;
        clock.Advance(TimeSpan.FromSeconds(65)); // quá 60s

        Assert.Empty(await lobby.GetPendingInvitesAsync(3));
        var expiredAccept = await lobby.AcceptInviteAsync(inv1.Id, new InviteActionRequest { UserId = 3 });
        Assert.Equal(RoomOpStatus.Conflict, expiredAccept.Status);

        // Gửi lại lời mời mới rồi chủ phòng bấm hủy -> invitee nhận RoomInviteCancelled
        var inv2 = (await lobby.SendInviteAsync(room.Code, new InviteRequest { HostUserId = 1, InviteeUserId = 3 })).Data!;
        var cancelled = await lobby.CancelInviteAsync(inv2.Id, new InviteActionRequest { UserId = 1 });
        Assert.Equal(RoomOpStatus.Ok, cancelled.Status);
        Assert.Single(notifier.InvitesCancelled);
    }

    [Fact]
    public async Task ListRooms_FiltersByStatus_WaitingPlayingAndAll()
    {
        var (repo, _, _, _, mgmt, lobby) = Setup();
        repo.AddUser(4, "other_dat");

        var waitingRoom = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng Chờ" })).Data!;
        var playingRoom = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 2, Name = "Phòng Đang Đấu" })).Data!;
        await lobby.JoinRoomAsync(playingRoom.Code, new JoinRoomRequest { GuestUserId = 4 });
        await lobby.SetReadyAsync(playingRoom.Code, new ReadyRequest { UserId = 2, Ready = true });
        await lobby.SetReadyAsync(playingRoom.Code, new ReadyRequest { UserId = 4, Ready = true });
        await lobby.StartGameAsync(playingRoom.Code, new StartRequest { HostUserId = 2 });

        var waitingOnly = await lobby.ListRoomsAsync(status: "WAITING");
        Assert.Equal(waitingRoom.Code, Assert.Single(waitingOnly).Code);

        var playingOnly = await lobby.ListRoomsAsync(status: "PLAYING");
        Assert.Equal(playingRoom.Code, Assert.Single(playingOnly).Code);

        var allActive = await lobby.ListRoomsAsync(status: "ALL");
        Assert.Equal(2, allActive.Count);
    }

    [Fact]
    public async Task InviteByUsername_SupportsHubAndOptionalRequireOnline_WithMultiDevicePresence()
    {
        var (_, notifier, _, presence, mgmt, lobby) = Setup();
        var room = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng Mời Username" })).Data!;

        // RequireOnline = true khi người chơi chưa kết nối -> 409 Conflict
        var offlineRejected = await lobby.SendInviteAsync(
            room.Code,
            new InviteRequest { HostUserId = 1, InviteeUsername = "FRIEND_HUY" },
            requireOnline: true);
        Assert.Equal(RoomOpStatus.Conflict, offlineRejected.Status);

        // Đa thiết bị: user 3 mở 2 tab -> đóng 1 tab vẫn còn online
        presence.TrackConnection(3, "conn-tab-1");
        presence.TrackConnection(3, "conn-tab-2");
        presence.RemoveConnection("conn-tab-1");
        Assert.True(presence.IsOnline(3));
        Assert.Equal(1, presence.GetConnectionCount(3));

        // Tìm kiếm người chơi phản ánh đúng trạng thái online & trong phòng
        var players = await lobby.SearchPlayersAsync("huy");
        var huy = Assert.Single(players);
        Assert.True(huy.IsOnline);
        Assert.False(huy.IsInActiveRoom);

        var hostSearch = await lobby.SearchPlayersAsync("quynh");
        Assert.True(Assert.Single(hostSearch).IsInActiveRoom);

        // Gửi lời mời bằng username qua Hub khi requireOnline = true -> thành công
        var hub = new RoomHub(lobby, presence);
        var inv = await hub.SendInviteByUsername(room.Code, hostUserId: 1, inviteeUsername: "friend_huy", requireOnline: true);
        Assert.Equal(3, inv.InviteeId);
        Assert.Equal("friend_huy", inv.InviteeUsername);
        Assert.Single(notifier.InvitesReceived);

        // Đóng tab cuối cùng -> user 3 chuyển offline
        presence.RemoveConnection("conn-tab-2");
        Assert.False(presence.IsOnline(3));
        Assert.Equal(0, presence.GetConnectionCount(3));
    }

    [Fact]
    public async Task KickGuest_RestoredFromSpac31_WorksWithLobbyAndNotifies()
    {
        var (_, notifier, _, _, mgmt, lobby) = Setup();
        var room = (await mgmt.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng Kick Khách" })).Data!;
        await lobby.JoinRoomAsync(room.Code, new JoinRoomRequest { GuestUserId = 2 });

        var kicked = await mgmt.KickGuestAsync(room.Code, new KickGuestRequest { HostUserId = 1 });
        Assert.Equal(RoomOpStatus.Ok, kicked.Status);
        Assert.Null(kicked.Data!.GuestId);
        Assert.Equal(2, Assert.Single(notifier.Kicked).KickedGuestId);
    }
}
