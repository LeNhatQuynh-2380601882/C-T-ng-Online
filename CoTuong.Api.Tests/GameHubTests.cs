using CoTuong.Api.Dtos;
using CoTuong.Api.Hubs;
using Microsoft.AspNetCore.SignalR;
using Xunit;

namespace CoTuong.Api.Tests;

public class GameHubTests
{
    private const long Host = 1, Guest = 2, Stranger = 99;

    private static MoveRequest Move(int fr, int fc, int tr, int tc)
        => new() { FromRow = fr, FromCol = fc, ToRow = tr, ToCol = tc };

    // Phòng AAA: chủ phòng cầm Đỏ
    private static async Task<(FakeServer Server, FakeConnection Red, FakeConnection Black)> StartRoom()
    {
        var server = new FakeServer(new FakeRooms().Add("AAA", Host, Guest));
        var red = server.Connect("red");
        var black = server.Connect("black");
        await red.Hub.JoinGame("AAA", Host);
        await black.Hub.JoinGame("AAA", Guest);
        return (server, red, black);
    }

    // ===== Vào ván =====

    [Fact]
    public async Task Join_ReturnsColorAndInitialBoard()
    {
        var server = new FakeServer(new FakeRooms().Add("AAA", Host, Guest));
        var red = await server.Connect("a").Hub.JoinGame("AAA", Host);
        var black = await server.Connect("b").Hub.JoinGame("AAA", Guest);

        Assert.Equal("RED", red.Color);
        Assert.Equal("BLACK", black.Color);
        Assert.Equal("RED", red.State.Turn);
        Assert.Equal(0, red.State.MoveNumber);
        Assert.Null(red.State.LastMove);
        Assert.Equal(10, red.State.Board.Length);
        Assert.Equal("RNBAKABNR", string.Concat(red.State.Board[0]));
        Assert.Equal("rnbakabnr", string.Concat(red.State.Board[9]));
        Assert.Equal(32, red.State.Board.Sum(row => row.Count(x => x != ".")));
    }

    [Theory]
    [InlineData("KHONGCO", Host, "không tồn tại")]
    [InlineData("", Host, "không tồn tại")]
    [InlineData("AAA", Stranger, "không phải thành viên")]
    [InlineData("CHO", Host, "chưa bắt đầu")]
    [InlineData("MOTMINH", Host, "chưa bắt đầu")]
    public async Task Join_Rejected(string code, long userId, string reason)
    {
        var server = new FakeServer(new FakeRooms()
            .Add("AAA", Host, Guest)
            .Add("CHO", Host, Guest, status: "WAITING")
            .Add("MOTMINH", Host, null));
        var connection = server.Connect("a");

        var ex = await Assert.ThrowsAsync<HubException>(() => connection.Hub.JoinGame(code, userId));
        Assert.Contains(reason, ex.Message);
        await Assert.ThrowsAsync<HubException>(() => connection.Hub.MakeMove(Move(0, 0, 1, 0)));
    }

    [Fact]
    public async Task Join_HostChoseBlack_GuestIsRed()
    {
        var server = new FakeServer(new FakeRooms().Add("AAA", Host, Guest, "BLACK"));
        Assert.Equal("BLACK", (await server.Connect("a").Hub.JoinGame("AAA", Host)).Color);
        Assert.Equal("RED", (await server.Connect("b").Hub.JoinGame("AAA", Guest)).Color);
    }

    [Fact]
    public async Task Join_RandomColor_TwoSidesDiffer_AndStayTheSameAfterRejoin()
    {
        for (int i = 0; i < 20; i++)
        {
            var server = new FakeServer(new FakeRooms().Add("AAA", Host, Guest, "RANDOM"));
            var host = (await server.Connect("a").Hub.JoinGame("AAA", Host)).Color;
            var guest = (await server.Connect("b").Hub.JoinGame("AAA", Guest)).Color;
            Assert.NotEqual(host, guest);
            Assert.Equal(host, (await server.Connect("c").Hub.JoinGame("AAA", Host)).Color);
        }
    }

    // ===== Lan truyền nước đi =====

    [Fact]
    public async Task ValidMove_BothPlayersReceiveSameNewState()
    {
        var (_, red, black) = await StartRoom();
        await red.Hub.MakeMove(Move(0, 0, 1, 0)); // Xe Đỏ lên 1

        foreach (var player in new[] { red, black })
        {
            var (name, payload) = Assert.Single(player.Inbox);
            var state = (GameStateResponse)payload!;
            Assert.Equal("MoveMade", name);
            Assert.Equal("AAA", state.RoomCode);
            Assert.Equal(1, state.MoveNumber);
            Assert.Equal("BLACK", state.Turn);
            Assert.Equal(".", state.Board[0][0]);
            Assert.Equal("R", state.Board[1][0]);
            Assert.Equal("R", state.LastMove!.Piece);
            Assert.Null(state.LastMove.Captured);
        }
    }

    [Fact]
    public async Task Capture_IsReported()
    {
        var (_, red, black) = await StartRoom();
        await red.Hub.MakeMove(Move(2, 1, 9, 1)); // Pháo Đỏ ăn Mã Đen
        var state = (GameStateResponse)black.Inbox.Single().Payload!;
        Assert.Equal("n", state.LastMove!.Captured);
        Assert.Equal(31, state.Board.Sum(row => row.Count(x => x != ".")));
    }

    [Fact]
    public async Task Check_IsReportedForSideToMove()
    {
        var (_, red, black) = await StartRoom();
        await red.Hub.MakeMove(Move(2, 1, 2, 4));   // Pháo vào giữa
        await black.Hub.MakeMove(Move(9, 0, 8, 0));
        await red.Hub.MakeMove(Move(2, 4, 6, 4));   // ăn Tốt giữa, trước mặt Tướng nhưng chưa có ngòi
        await black.Hub.MakeMove(Move(8, 0, 9, 0));
        await red.Hub.MakeMove(Move(2, 7, 2, 4));   // Pháo thứ hai vào giữa
        await black.Hub.MakeMove(Move(9, 0, 8, 0));
        Assert.All(red.Inbox, m => Assert.False(((GameStateResponse)m.Payload!).IsCheck));

        await red.Hub.MakeMove(Move(6, 4, 6, 3));   // tránh ra: Pháo sau chiếu qua ngòi là Tốt giữa của Đỏ
        var state = (GameStateResponse)black.Inbox[^1].Payload!;
        Assert.True(state.IsCheck);
        Assert.Equal("BLACK", state.Turn);

        // Đang bị chiếu thì không được đi nước không giải chiếu
        await Assert.ThrowsAsync<HubException>(() => black.Hub.MakeMove(Move(8, 0, 7, 0)));
        await black.Hub.MakeMove(Move(8, 0, 8, 4)); // Xe về chắn
        Assert.False(((GameStateResponse)red.Inbox[^1].Payload!).IsCheck);
    }

    [Fact]
    public async Task TwoRooms_MovesNeverCrossOver()
    {
        var server = new FakeServer(new FakeRooms().Add("AAA", 1, 2).Add("BBB", 3, 4));
        var a1 = server.Connect("a1"); var a2 = server.Connect("a2");
        var b1 = server.Connect("b1"); var b2 = server.Connect("b2");
        await a1.Hub.JoinGame("AAA", 1); await a2.Hub.JoinGame("AAA", 2);
        await b1.Hub.JoinGame("BBB", 3); await b2.Hub.JoinGame("BBB", 4);

        await a1.Hub.MakeMove(Move(0, 0, 1, 0));

        Assert.Single(a1.Inbox); Assert.Single(a2.Inbox);
        Assert.Empty(b1.Inbox); Assert.Empty(b2.Inbox);
        Assert.Equal(0, b1.Hub.GetState().MoveNumber);
    }

    [Fact]
    public async Task OneUserTwoDevices_BothReceiveMoves()
    {
        var (server, red, black) = await StartRoom();
        var phone = server.Connect("red-phone");
        Assert.Equal("RED", (await phone.Hub.JoinGame("AAA", Host)).Color);

        await phone.Hub.MakeMove(Move(0, 0, 1, 0));
        Assert.Single(red.Inbox); Assert.Single(phone.Inbox); Assert.Single(black.Inbox);

        server.Disconnect(phone); // rớt điện thoại không ảnh hưởng máy tính
        await black.Hub.MakeMove(Move(9, 0, 8, 0));
        Assert.Equal(2, red.Inbox.Count);
        Assert.Single(phone.Inbox);
    }

    [Fact]
    public async Task RoomCodeInOtherCase_IsTheSameGame()
    {
        var server = new FakeServer(new FakeRooms().Add("AAA", Host, Guest));
        var red = server.Connect("a"); var black = server.Connect("b");
        await red.Hub.JoinGame("aaa", Host);
        await black.Hub.JoinGame(" AAA ", Guest);
        await red.Hub.MakeMove(Move(0, 0, 1, 0));
        Assert.Single(black.Inbox);
    }

    // ===== Nước đi bị từ chối: không gửi cho ai, bàn cờ giữ nguyên =====

    [Theory]
    [InlineData(0, 0, 1, 1, "không hợp lệ")]     // Xe đi chéo
    [InlineData(0, 0, 3, 0, "ăn quân cùng màu")] // Xe đè lên Tốt mình
    [InlineData(0, 0, -1, 0, "ngoài bàn cờ")]
    [InlineData(-5, 0, 0, 0, "ngoài bàn cờ")]
    [InlineData(0, 0, 0, 0, "phải khác")]        // đứng yên
    [InlineData(4, 4, 5, 4, "không có quân")]    // giao điểm trống
    [InlineData(9, 0, 8, 0, "quân của phe mình")] // đi quân đối phương
    public async Task InvalidMove_Rejected_NothingChanges(int fr, int fc, int tr, int tc, string reason)
    {
        var (_, red, black) = await StartRoom();
        var ex = await Assert.ThrowsAsync<HubException>(() => red.Hub.MakeMove(Move(fr, fc, tr, tc)));
        Assert.Contains(reason, ex.Message);
        Assert.Empty(red.Inbox);
        Assert.Empty(black.Inbox);
        Assert.Equal(0, red.Hub.GetState().MoveNumber);
        Assert.Equal("RED", red.Hub.GetState().Turn);
    }

    [Fact]
    public async Task OutOfTurn_Rejected()
    {
        var (_, red, black) = await StartRoom();
        await Assert.ThrowsAsync<HubException>(() => black.Hub.MakeMove(Move(9, 0, 8, 0)));
        await red.Hub.MakeMove(Move(0, 0, 1, 0));
        var ex = await Assert.ThrowsAsync<HubException>(() => red.Hub.MakeMove(Move(1, 0, 2, 0)));
        Assert.Contains("Chưa đến lượt", ex.Message);
        Assert.Equal(1, red.Hub.GetState().MoveNumber);
    }

    [Fact]
    public async Task MissingMove_Rejected()
    {
        var (_, red, _) = await StartRoom();
        await Assert.ThrowsAsync<HubException>(() => red.Hub.MakeMove(null!));
    }

    [Fact]
    public async Task SameMoveSentManyTimesAtOnce_OnlyOneIsAccepted()
    {
        var server = new FakeServer(new FakeRooms().Add("AAA", Host, Guest));
        var devices = Enumerable.Range(0, 16).Select(i => server.Connect($"d{i}")).ToList();
        foreach (var d in devices) await d.Hub.JoinGame("AAA", Host);
        var watcher = server.Connect("watcher");
        await watcher.Hub.JoinGame("AAA", Guest);
        foreach (var d in devices) server.Disconnect(d); // chỉ để watcher nhận, hộp thư giả không khóa luồng

        var results = await Task.WhenAll(devices.Select(d => Task.Run(async () =>
        {
            try { await d.Hub.MakeMove(Move(0, 0, 1, 0)); return true; }
            catch (HubException) { return false; }
        })));

        Assert.Equal(1, results.Count(ok => ok));
        Assert.Single(watcher.Inbox);
        Assert.Equal(1, watcher.Hub.GetState().MoveNumber);
    }

    // ===== Kết nối lại =====

    [Fact]
    public async Task Reconnect_RestoresCurrentState_AndReceivesNextMoves()
    {
        var (server, red, black) = await StartRoom();
        await red.Hub.MakeMove(Move(0, 0, 1, 0));
        server.Disconnect(red);
        await black.Hub.MakeMove(Move(9, 0, 8, 0)); // xảy ra lúc Đỏ mất mạng
        Assert.Single(red.Inbox);

        var again = server.Connect("red-2"); // SignalR cấp ConnectionId mới
        var joined = await again.Hub.JoinGame("AAA", Host);
        Assert.Equal("RED", joined.Color);
        Assert.Equal(2, joined.State.MoveNumber);
        Assert.Equal("RED", joined.State.Turn);
        Assert.Equal("R", joined.State.Board[1][0]);
        Assert.Equal("r", joined.State.Board[8][0]);
        Assert.Equal(8, joined.State.LastMove!.ToRow);

        await again.Hub.MakeMove(Move(1, 0, 1, 3));
        Assert.Single(again.Inbox);
        Assert.Equal(2, black.Inbox.Count(m => ((GameStateResponse)m.Payload!).LastMove!.Piece == "R"));
    }

    [Fact]
    public async Task NewConnectionWithoutJoin_CannotPlayOrRead()
    {
        var (server, _, _) = await StartRoom();
        var other = server.Connect("x");
        await Assert.ThrowsAsync<HubException>(() => other.Hub.MakeMove(Move(0, 0, 1, 0)));
        Assert.Throws<HubException>(() => { other.Hub.GetState(); });
    }

    // ===== Rời ván, đổi phòng =====

    [Fact]
    public async Task Leave_StopsReceiving_GameContinues()
    {
        var (_, red, black) = await StartRoom();
        await black.Hub.LeaveGame();
        await red.Hub.MakeMove(Move(0, 0, 1, 0));
        Assert.Empty(black.Inbox);

        Assert.Equal(1, (await black.Hub.JoinGame("AAA", Guest)).State.MoveNumber);
    }

    [Fact]
    public async Task JoinAnotherRoom_LeavesTheOldOne()
    {
        var server = new FakeServer(new FakeRooms().Add("AAA", 1, 2).Add("BBB", 1, 3));
        var one = server.Connect("one"); var two = server.Connect("two");
        await one.Hub.JoinGame("AAA", 1); await two.Hub.JoinGame("AAA", 2);
        await one.Hub.JoinGame("BBB", 1);

        await one.Hub.MakeMove(Move(0, 0, 1, 0)); // nước này thuộc phòng BBB
        Assert.Empty(two.Inbox);
        Assert.Equal("BBB", ((GameStateResponse)one.Inbox.Single().Payload!).RoomCode);
        Assert.Equal(0, two.Hub.GetState().MoveNumber);
    }

    [Fact]
    public void GroupName_IsPerRoom()
        => Assert.NotEqual(GameHub.GroupName("AAA"), GameHub.GroupName("BBB"));
}
