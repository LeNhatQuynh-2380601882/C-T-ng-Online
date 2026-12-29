using CoTuong.Api.Controllers;
using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace CoTuong.Api.Tests;

public class RoomManagementTests
{
    private sealed class FakeRoomRepository : IRoomRepository
    {
        private long _nextRoomId = 1;
        public Dictionary<long, User> Users { get; } = new();
        public List<Room> Rooms { get; } = new();
        public List<RoomInvite> Invites { get; } = new();

        public FakeRoomRepository AddUser(long id, string username)
        {
            Users[id] = new User { Id = id, Username = username, IsVerified = true };
            return this;
        }

        public Task<User?> FindUserByIdAsync(long userId, CancellationToken ct = default)
            => Task.FromResult(Users.TryGetValue(userId, out var u) ? u : null);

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

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeRealtimeNotifier : IRoomRealtimeNotifier
    {
        public List<RoomResponse> UpdatedEvents { get; } = new();
        public List<RoomClosedEvent> ClosedEvents { get; } = new();
        public List<RoomGuestKickedEvent> KickedEvents { get; } = new();

        public Task NotifyRoomUpdatedAsync(RoomResponse room, CancellationToken ct = default)
        {
            UpdatedEvents.Add(room);
            return Task.CompletedTask;
        }

        public Task NotifyRoomClosedAsync(RoomClosedEvent payload, CancellationToken ct = default)
        {
            ClosedEvents.Add(payload);
            return Task.CompletedTask;
        }

        public Task NotifyGuestKickedAsync(RoomGuestKickedEvent payload, CancellationToken ct = default)
        {
            KickedEvents.Add(payload);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task CreateRoom_PublicAndPrivate_ValidatesAndGeneratesShareLink()
    {
        var repo = new FakeRoomRepository().AddUser(1, "phuc1760");
        var service = new RoomManagementService(repo, new FakeRealtimeNotifier());

        var created = await service.CreateRoomAsync(new CreateRoomRequest
        {
            HostUserId = 1,
            Name = "  Phòng Cao Thủ Cờ Tướng  ",
            IsPrivate = true,
            Password = "secret",
            TimeControlMinutes = 15,
            ColorMode = "red",
            AllowChat = true,
            AllowVideoChat = true
        });

        Assert.Equal(RoomOpStatus.Created, created.Status);
        Assert.Equal("Phòng Cao Thủ Cờ Tướng", created.Data!.Name);
        Assert.Equal("RED", created.Data.ColorMode);
        Assert.Equal(15, created.Data.TimeControlMinutes);
        Assert.True(created.Data.IsPrivate);
        Assert.Equal(6, created.Data.Code.Length);
        Assert.Equal($"/rooms/{created.Data.Code}", created.Data.ShareLink);
        Assert.NotNull(repo.Rooms.Single().PasswordHash);
        Assert.NotEqual("secret", repo.Rooms.Single().PasswordHash);
    }

    [Theory]
    [InlineData(0, "Phong hop le", false, null, 10, "RED", RoomOpStatus.BadRequest)]
    [InlineData(999, "Phong hop le", false, null, 10, "RED", RoomOpStatus.NotFound)]
    [InlineData(1, "Ngan", false, null, 10, "RED", RoomOpStatus.BadRequest)]
    [InlineData(1, "Phong rieng khong pass", true, "", 10, "RED", RoomOpStatus.BadRequest)]
    [InlineData(1, "Phong sai gio", false, null, 7, "RED", RoomOpStatus.BadRequest)]
    [InlineData(1, "Phong sai mau", false, null, 10, "BLUE", RoomOpStatus.BadRequest)]
    public async Task CreateRoom_InvalidInputs_ReturnsExpectedFailure(
        long hostId, string name, bool isPrivate, string? pwd, int? time, string color, RoomOpStatus expected)
    {
        var repo = new FakeRoomRepository().AddUser(1, "phuc1760");
        var service = new RoomManagementService(repo);

        var res = await service.CreateRoomAsync(new CreateRoomRequest
        {
            HostUserId = hostId,
            Name = name,
            IsPrivate = isPrivate,
            Password = pwd,
            TimeControlMinutes = time,
            ColorMode = color
        });

        Assert.Equal(expected, res.Status);
    }

    [Fact]
    public async Task UpdateRoom_ByRoomIdOrCode_UpdatesSettings_ResetsReady_AndBroadcastsRealtime()
    {
        var repo = new FakeRoomRepository().AddUser(1, "host").AddUser(2, "guest");
        var notifier = new FakeRealtimeNotifier();
        var service = new RoomManagementService(repo, notifier);

        var created = await service.CreateRoomAsync(new CreateRoomRequest
        {
            HostUserId = 1,
            Name = "Phong ban dau",
            IsPrivate = false,
            TimeControlMinutes = 10,
            ColorMode = "RED"
        });

        var entity = repo.Rooms.Single();
        entity.GuestId = 2;
        entity.HostReady = true;
        entity.GuestReady = true;

        // Chỉnh sửa bằng ID số (theo đặc tả PUT /api/rooms/{id} của SPAC-31)
        var updated = await service.UpdateRoomAsync(entity.Id.ToString(), new UpdateRoomRequest
        {
            HostUserId = 1,
            Name = "Phong da doi sang rieng tu",
            IsPrivate = true,
            Password = "1234",
            TimeControlMinutes = 30,
            ColorMode = "BLACK",
            AllowChat = false,
            AllowVideoChat = true
        });

        Assert.Equal(RoomOpStatus.Ok, updated.Status);
        Assert.Equal("Phong da doi sang rieng tu", updated.Data!.Name);
        Assert.Equal("BLACK", updated.Data.ColorMode);
        Assert.Equal(30, updated.Data.TimeControlMinutes);
        Assert.False(updated.Data.HostReady);
        Assert.False(updated.Data.GuestReady);

        var pushed = Assert.Single(notifier.UpdatedEvents);
        Assert.Equal(created.Data!.Code, pushed.Code);
    }

    [Fact]
    public async Task UpdateRoom_NonOwnerOrPlaying_IsRejected()
    {
        var repo = new FakeRoomRepository().AddUser(1, "host").AddUser(2, "guest");
        var service = new RoomManagementService(repo);
        var created = await service.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phong test" });

        // Người không phải chủ phòng -> 403 Forbidden
        var byStranger = await service.UpdateRoomAsync(created.Data!.Code, new UpdateRoomRequest
        {
            HostUserId = 2,
            Name = "Khach doi ten"
        });
        Assert.Equal(RoomOpStatus.Forbidden, byStranger.Status);

        // Ván đấu đã bắt đầu -> 409 Conflict
        repo.Rooms.Single().Status = "PLAYING";
        var whilePlaying = await service.UpdateRoomAsync(created.Data.Code, new UpdateRoomRequest
        {
            HostUserId = 1,
            Name = "Chu phong doi khi dang dau"
        });
        Assert.Equal(RoomOpStatus.Conflict, whilePlaying.Status);
    }

    [Fact]
    public async Task DeleteRoomEndpoint_ClosesRoom_DeclinesPendingInvites_AndBroadcastsRoomClosed()
    {
        var repo = new FakeRoomRepository().AddUser(1, "host").AddUser(2, "invitee");
        var notifier = new FakeRealtimeNotifier();
        var service = new RoomManagementService(repo, notifier);

        var created = await service.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phong sap dong" });
        var room = repo.Rooms.Single();
        repo.Invites.Add(new RoomInvite { Id = 99, RoomId = room.Id, InviteeId = 2, Status = "PENDING" });

        var controller = new RoomController(null!, service);

        // Không phải chủ phòng gọi DELETE -> 403
        var forbidden = await controller.DeleteRoom(room.Id.ToString(), hostUserId: 2);
        var forbiddenStatus = Assert.IsType<ObjectResult>(forbidden);
        Assert.Equal(403, forbiddenStatus.StatusCode);

        // Chủ phòng gọi DELETE /api/rooms/{id}?hostUserId=1 -> 200 OK + phát sự kiện RoomClosed
        var ok = await controller.DeleteRoom(room.Id.ToString(), hostUserId: 1);
        Assert.IsType<OkObjectResult>(ok);
        Assert.Equal("CLOSED", room.Status);
        Assert.Equal("DECLINED", repo.Invites.Single().Status);

        var closedEvent = Assert.Single(notifier.ClosedEvents);
        Assert.Equal(room.Code, closedEvent.RoomCode);
        Assert.Equal(1, closedEvent.ClosedByHostId);
    }

    [Fact]
    public async Task CreateRoom_WhenHostAlreadyInActiveRoom_ReturnsConflict()
    {
        var repo = new FakeRoomRepository().AddUser(1, "phuc1760");
        var service = new RoomManagementService(repo);

        var first = await service.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng số 1" });
        Assert.Equal(RoomOpStatus.Created, first.Status);

        var second = await service.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng số 2 trùng người" });
        Assert.Equal(RoomOpStatus.Conflict, second.Status);
    }

    [Fact]
    public async Task KickGuest_RemovesGuestBeforeMatch_ResetsReady_AndBlocksWhenPlaying()
    {
        var repo = new FakeRoomRepository().AddUser(1, "host").AddUser(2, "guest");
        var notifier = new FakeRealtimeNotifier();
        var service = new RoomManagementService(repo, notifier);

        var created = await service.CreateRoomAsync(new CreateRoomRequest { HostUserId = 1, Name = "Phòng test kick" });
        var room = repo.Rooms.Single();
        room.GuestId = 2;
        room.HostReady = true;
        room.GuestReady = true;

        // Không phải chủ phòng -> 403
        var byGuest = await service.KickGuestAsync(room.Code, new KickGuestRequest { HostUserId = 2 });
        Assert.Equal(RoomOpStatus.Forbidden, byGuest.Status);

        // Đang thi đấu -> 409
        room.Status = "PLAYING";
        var whilePlaying = await service.KickGuestAsync(room.Code, new KickGuestRequest { HostUserId = 1 });
        Assert.Equal(RoomOpStatus.Conflict, whilePlaying.Status);

        // Đang chờ -> loại thành công, reset Ready và phát sự kiện PlayerKicked
        room.Status = "WAITING";
        var kicked = await service.KickGuestAsync(room.Code, new KickGuestRequest { HostUserId = 1 });
        Assert.Equal(RoomOpStatus.Ok, kicked.Status);
        Assert.Null(kicked.Data!.GuestId);
        Assert.False(kicked.Data.HostReady);
        Assert.Equal(2, Assert.Single(notifier.KickedEvents).KickedGuestId);
    }
}
