using CoTuong.Api.Controllers;
using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Engine;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Xunit;

namespace CoTuong.Api.Tests;

/// <summary>Hub và API bàn cờ (SPAC-25, SPAC-20) chạy trên bộ nhớ đệm bàn cờ theo phòng (SPAC-22).</summary>
public class GameWithBoardCacheTests
{
    private const long Host = 1, Guest = 2, NewGuest = 3;

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private static MoveRequest Move(int fr, int fc, int tr, int tc)
        => new() { FromRow = fr, FromCol = fc, ToRow = tr, ToCol = tc };

    private static async Task<string> Rejected(Task call)
        => (await Assert.ThrowsAsync<HubException>(() => call)).Message;

    // ===== Khởi động lại server =====

    [Fact]
    public async Task ServerRestart_PlayersRejoin_AndContinueTheSameGame()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"cotuong-spac25-{Guid.NewGuid():N}");
        try
        {
            var rooms = new FakeRooms().Add("AAA", Host, Guest, "RANDOM");
            var before = new FakeServer(rooms, new InMemoryRoomBoardCache(new FileRoomBoardSnapshotStore(dir)));
            var host = before.Connect("host");
            var guest = before.Connect("guest");
            var hostColor = (await host.Hub.JoinGame("AAA", Host)).Color;
            await guest.Hub.JoinGame("AAA", Guest);
            var (red, black) = hostColor == "RED" ? (host, guest) : (guest, host);
            await red.Hub.MakeMove(Move(2, 1, 9, 1));   // Pháo Đỏ ăn Mã Đen
            await black.Hub.MakeMove(Move(9, 0, 9, 1)); // Xe Đen ăn lại

            // Server mới, RAM trống, chỉ còn tệp sao lưu
            var boards = new InMemoryRoomBoardCache(new FileRoomBoardSnapshotStore(dir));
            var after = new FakeServer(rooms, boards);
            var hostAgain = after.Connect("host-2");
            var guestAgain = after.Connect("guest-2");
            var joined = await hostAgain.Hub.JoinGame("AAA", Host);
            await guestAgain.Hub.JoinGame("AAA", Guest);

            Assert.Equal(hostColor, joined.Color); // không bốc thăm lại màu
            Assert.Equal(2, joined.State.MoveNumber);
            Assert.Equal("RED", joined.State.Turn);
            Assert.Equal("r", joined.State.Board[9][1]);
            Assert.Equal("C", joined.State.LastMove!.Captured);

            await (hostColor == "RED" ? hostAgain : guestAgain).Hub.MakeMove(Move(0, 0, 1, 0));
            Assert.Equal(3, ((GameStateResponse)hostAgain.Inbox.Single().Payload!).MoveNumber);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ServerRestart_BoardApiReadsTheSavedGame_BeforeAnyoneRejoins()
    {
        var snapshots = new InMemoryRoomBoardSnapshotStore();
        var rooms = new FakeRooms().Add("AAA", Host, Guest);
        var games = new GameService(rooms, new InMemoryRoomBoardCache(snapshots));
        games.Play(await games.JoinAsync("AAA", Host), Move(2, 1, 9, 1));

        var controller = new BoardController(new GameService(rooms, new InMemoryRoomBoardCache(snapshots)));
        var board = Assert.IsType<BoardResponse>(Assert.IsType<OkObjectResult>(await controller.GetBoard("AAA")).Value);

        Assert.Equal(1, board.MoveNumber);
        Assert.Equal("BLACK", board.Turn);
        Assert.Equal(31, board.Pieces.Length);
        Assert.Equal("C", board.Board[9][1]);
    }

    // ===== Luật đi: không quân nào đi được tới mọi ô =====

    [Theory]
    [InlineData(0, 4, 5, 4)] // Tướng ra khỏi cung
    [InlineData(0, 3, 5, 3)] // Sĩ
    [InlineData(0, 2, 5, 2)] // Tượng qua sông
    [InlineData(3, 0, 5, 1)] // Tốt
    [InlineData(0, 1, 5, 1)] // Mã
    [InlineData(0, 0, 5, 5)] // Xe
    [InlineData(2, 1, 5, 2)] // Pháo
    public async Task WrongMove_IsRejected_ThroughHubAndDirectlyOnTheBoard(int fr, int fc, int tr, int tc)
    {
        var red = new FakeServer(new FakeRooms().Add("AAA", Host, Guest)).Connect("red");
        await red.Hub.JoinGame("AAA", Host);
        await Rejected(red.Hub.MakeMove(Move(fr, fc, tr, tc)));
        Assert.Equal(0, red.Hub.GetState().MoveNumber);

        // Gọi thẳng bàn cờ mà không truyền hàm kiểm tra luật thì cũng không được đi sai
        var session = new RoomBoardSession("AAA", Host, Guest);
        Assert.Throws<InvalidOperationException>(() => { session.ApplyMove(PieceColor.Red, fr, fc, tr, tc); });
        Assert.Equal(BoardFen.InitialFen, session.GetState().Fen);
    }

    [Fact]
    public void PinnedPiece_CannotExposeItsGeneral_EvenWithoutCustomValidator()
    {
        // Xe Đỏ (3, 4) đang che Tướng Đỏ khỏi Xe Đen (8, 4)
        var session = RoomBoardSession.FromSnapshot(new RoomBoardSnapshot
        {
            RoomCode = "GHIM", RedUserId = Host, BlackUserId = Guest,
            Fen = "3k5/4r4/9/9/9/9/4R4/9/9/4K4 w"
        });

        Assert.Throws<InvalidOperationException>(() => { session.ApplyMove(PieceColor.Red, 3, 4, 3, 0); });
        Assert.Equal("r", session.ApplyMove(PieceColor.Red, 3, 4, 8, 4).LastMove!.Captured);
    }

    [Fact]
    public async Task Elephant_CanMove()
    {
        var red = new FakeServer(new FakeRooms().Add("AAA", Host, Guest)).Connect("red");
        await red.Hub.JoinGame("AAA", Host);
        await red.Hub.MakeMove(Move(0, 2, 2, 4));
        Assert.Equal("B", red.Hub.GetState().Board[2][4]);
    }

    // Tự bỏ qua quân nào đã có luật, nên không phải sửa test khi SPAC-24, SPAC-38 xong
    [Fact]
    public async Task PieceWithoutRules_IsReportedByName()
    {
        var initial = BoardFen.CreateInitialBoard();
        foreach (var (row, col) in new[] { (0, 3), (3, 0) }) // Sĩ, Tốt
        {
            var type = initial.GetPiece(row, col)!.Type;
            if (MoveRules.HasRulesFor(type)) continue;

            var red = new FakeServer(new FakeRooms().Add("AAA", Host, Guest)).Connect("red");
            await red.Hub.JoinGame("AAA", Host);
            var message = await Rejected(red.Hub.MakeMove(Move(row, col, row + 1, col)));
            Assert.Contains($"Chưa hỗ trợ luật đi của quân {PieceNotation.Name(type)}", message);
        }
    }

    // ===== Ván mới trong cùng phòng =====

    [Fact]
    public async Task SecondGame_AfterRemove_StartsFresh_AndOldConnectionTakesItsNewColor()
    {
        var boards = new InMemoryRoomBoardCache(new InMemoryRoomBoardSnapshotStore());
        var rooms = new FakeRooms().Add("AAA", Host, Guest, "RED");
        var server = new FakeServer(rooms, boards);
        var host = server.Connect("host");
        var guest = server.Connect("guest");
        await host.Hub.JoinGame("AAA", Host);
        await guest.Hub.JoinGame("AAA", Guest);
        await host.Hub.MakeMove(Move(0, 0, 1, 0));

        // Phòng bắt đầu ván hai, chủ phòng đổi sang Đen
        boards.Remove("AAA");
        rooms.Add("AAA", Host, Guest, "BLACK");
        Assert.Contains("vào lại phòng", await Rejected(host.Hub.MakeMove(Move(1, 0, 2, 0))));

        var joined = await guest.Hub.JoinGame("AAA", Guest);
        Assert.Equal("RED", joined.Color);
        Assert.Equal(0, joined.State.MoveNumber);
        Assert.Null(joined.State.LastMove);

        // Kết nối cũ của chủ phòng không được dùng màu Đỏ của ván trước để đi hộ đối thủ
        Assert.Contains("Chưa đến lượt", await Rejected(host.Hub.MakeMove(Move(0, 0, 1, 0))));
        await guest.Hub.MakeMove(Move(0, 0, 1, 0));
        await host.Hub.MakeMove(Move(9, 0, 8, 0));
        Assert.Equal(2, guest.Hub.GetState().MoveNumber);
    }

    [Fact]
    public async Task NewOpponent_GetsFreshBoard_AndOldGuestIsLockedOut()
    {
        var rooms = new FakeRooms().Add("AAA", Host, Guest);
        var server = new FakeServer(rooms);
        var host = server.Connect("host");
        var oldGuest = server.Connect("old");
        await host.Hub.JoinGame("AAA", Host);
        await oldGuest.Hub.JoinGame("AAA", Guest);
        await host.Hub.MakeMove(Move(0, 0, 1, 0));

        rooms.Add("AAA", Host, NewGuest);
        var joined = await server.Connect("new").Hub.JoinGame("AAA", NewGuest);
        Assert.Equal("BLACK", joined.Color);
        Assert.Equal(0, joined.State.MoveNumber);
        Assert.Contains("không phải thành viên", await Rejected(oldGuest.Hub.MakeMove(Move(9, 0, 8, 0))));
        Assert.Throws<HubException>(() => { oldGuest.Hub.GetState(); });
    }

    [Fact]
    public async Task NewPair_JoiningAtTheSameTime_AllGetTheSameBoard()
    {
        for (int round = 0; round < 200; round++)
        {
            var boards = new InMemoryRoomBoardCache();
            boards.GetOrCreate("AAA", () => new RoomBoardSession("AAA", 8, 9)); // ván của cặp cũ
            using var gate = new Barrier(8);

            var sessions = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(() =>
            {
                gate.SignalAndWait();
                return boards.GetOrCreateForPlayers("AAA", Host, Guest, () => new RoomBoardSession("AAA", Host, Guest));
            }, TaskCreationOptions.LongRunning)));

            var current = boards.Find("AAA");
            Assert.All(sessions, s => Assert.Same(current, s));
        }
    }

    // ===== Hết hạn =====

    // Ghi lại hành vi hiện tại của SPAC-22: hai giờ không ai đi, không ai đọc thì ván bị bỏ, vào lại là ván mới
    [Fact]
    public async Task IdleTwoHours_GameIsDropped_RejoinStartsFromInitialBoard()
    {
        var clock = new ManualTimeProvider();
        var server = new FakeServer(
            new FakeRooms().Add("AAA", Host, Guest),
            new InMemoryRoomBoardCache(new InMemoryRoomBoardSnapshotStore(), timeProvider: clock));
        var red = server.Connect("red");
        await red.Hub.JoinGame("AAA", Host);
        await red.Hub.MakeMove(Move(0, 0, 1, 0));

        clock.Advance(TimeSpan.FromMinutes(119));
        Assert.Equal(1, red.Hub.GetState().MoveNumber);

        clock.Advance(TimeSpan.FromMinutes(120));
        Assert.Contains("vào lại phòng", Assert.Throws<HubException>(() => { red.Hub.GetState(); }).Message);
        Assert.Equal(0, (await red.Hub.JoinGame("AAA", Host)).State.MoveNumber);
    }
}
