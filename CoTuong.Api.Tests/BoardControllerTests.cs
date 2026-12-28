using CoTuong.Api.Controllers;
using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace CoTuong.Api.Tests;

public class BoardControllerTests
{
    private const long Host = 1, Guest = 2;

    private readonly InMemoryGameSessionStore _sessions = new();
    private readonly GameService _games;
    private readonly BoardController _controller;

    public BoardControllerTests()
    {
        var rooms = new FakeRooms()
            .Add("AAA", Host, Guest)
            .Add("BBB", 3, 4)
            .Add("CHO", Host, null, status: "WAITING")
            .Add("DONG", Host, null, status: "CLOSED");
        _games = new GameService(rooms, _sessions);
        _controller = new BoardController(_games);
    }

    private async Task<BoardResponse> GetOk(string? roomCode)
        => Assert.IsType<BoardResponse>(Assert.IsType<OkObjectResult>(await _controller.GetBoard(roomCode)).Value);

    private async Task PlayRed(string roomCode, long userId, int fr, int fc, int tr, int tc)
        => _games.Play(await _games.JoinAsync(roomCode, userId),
            new MoveRequest { FromRow = fr, FromCol = fc, ToRow = tr, ToCol = tc });

    // Từ hàng 10 (Đen) xuống hàng 1 (Đỏ), đúng chiều của hình trong SPAC-20
    private static readonly string[] InitialRows =
    {
        "rnbakabnr",
        ".........",
        ".c.....c.",
        "p.p.p.p.p",
        ".........",
        ".........",
        "P.P.P.P.P",
        ".C.....C.",
        ".........",
        "RNBAKABNR"
    };

    private static void AssertInitial(BoardResponse board)
    {
        Assert.Equal(InitialRows, board.Board.Reverse().Select(row => string.Concat(row)).ToArray());
        Assert.Equal("RED", board.Turn);
        Assert.Equal(0, board.MoveNumber);
        Assert.False(board.IsCheck);
        Assert.Null(board.LastMove);
    }

    // Danh sách quân phải khớp từng giao điểm với ma trận
    private static void AssertPiecesMatchMatrix(BoardResponse board)
    {
        Assert.Equal(board.Board.Sum(row => row.Count(x => x != ".")), board.Pieces.Length);
        Assert.Equal(board.Pieces.Length, board.Pieces.Select(p => (p.Row, p.Col)).Distinct().Count());
        Assert.All(board.Pieces, p =>
        {
            Assert.Equal(board.Board[p.Row][p.Col], p.Letter);
            Assert.Equal(char.IsUpper(p.Letter[0]) ? "RED" : "BLACK", p.Color);
        });
    }

    // ===== Không có mã phòng =====

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task NoRoomCode_ReturnsInitialBoard(string? roomCode)
    {
        var board = await GetOk(roomCode);
        AssertInitial(board);
        AssertPiecesMatchMatrix(board);
        Assert.Null(board.RoomCode);
        Assert.Null(board.RoomStatus);
        Assert.Equal(10, board.Board.Length);
        Assert.All(board.Board, row => Assert.Equal(9, row.Length));
    }

    [Theory]
    [InlineData("Tướng", "帥", "將", 1)]
    [InlineData("Sĩ", "仕", "士", 2)]
    [InlineData("Tượng", "相", "象", 2)]
    [InlineData("Mã", "馬", "馬", 2)]
    [InlineData("Xe", "車", "車", 2)]
    [InlineData("Pháo", "炮", "砲", 2)]
    [InlineData("Tốt", "兵", "卒", 5)]
    public async Task InitialPieces_MatchTableInJira(string name, string red, string black, int perSide)
    {
        var pieces = (await GetOk(null)).Pieces;
        Assert.Equal(32, pieces.Length);
        Assert.Equal(perSide, pieces.Count(p => p.Color == "RED" && p.Name == name && p.Symbol == red));
        Assert.Equal(perSide, pieces.Count(p => p.Color == "BLACK" && p.Name == name && p.Symbol == black));
    }

    // ===== Có mã phòng =====

    [Fact]
    public async Task RoomInGame_ReturnsItsCurrentBoard()
    {
        await PlayRed("AAA", Host, 2, 1, 9, 1); // Pháo Đỏ ăn Mã Đen

        var board = await GetOk("AAA");
        AssertPiecesMatchMatrix(board);
        Assert.Equal("AAA", board.RoomCode);
        Assert.Equal("PLAYING", board.RoomStatus);
        Assert.Equal(".", board.Board[2][1]);
        Assert.Equal("C", board.Board[9][1]);
        Assert.Equal(31, board.Pieces.Length);
        Assert.Equal("BLACK", board.Turn);
        Assert.Equal(1, board.MoveNumber);
        Assert.Equal("n", board.LastMove!.Captured);
    }

    [Fact]
    public async Task OtherRoomAndInitialBoard_AreNotAffectedByAMove()
    {
        await _games.JoinAsync("BBB", 3);
        await PlayRed("AAA", Host, 0, 0, 1, 0);

        AssertInitial(await GetOk("BBB"));
        AssertInitial(await GetOk(null));
    }

    [Theory]
    [InlineData("aaa")]
    [InlineData(" AAA ")]
    public async Task RoomCode_IgnoresCaseAndSpaces(string roomCode)
    {
        await PlayRed("AAA", Host, 0, 0, 1, 0);
        var board = await GetOk(roomCode);
        Assert.Equal("AAA", board.RoomCode);
        Assert.Equal(1, board.MoveNumber);
    }

    // Phòng đang chờ, hoặc đã bắt đầu nhưng chưa ai vào ván
    [Theory]
    [InlineData("CHO", "WAITING")]
    [InlineData("AAA", "PLAYING")]
    public async Task RoomWithoutGame_ReturnsInitialBoard_AndDoesNotCreateOne(string roomCode, string status)
    {
        var board = await GetOk(roomCode);
        AssertInitial(board);
        Assert.Equal(roomCode, board.RoomCode);
        Assert.Equal(status, board.RoomStatus);
        Assert.Null(_sessions.Find(roomCode));
    }

    [Fact]
    public async Task UnknownRoom_Returns404()
        => Assert.IsType<NotFoundObjectResult>(await _controller.GetBoard("KHONGCO"));

    [Fact]
    public async Task ClosedRoom_Returns409()
        => Assert.IsType<ConflictObjectResult>(await _controller.GetBoard("DONG"));
}
