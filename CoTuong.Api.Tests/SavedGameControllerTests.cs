using System.Security.Claims;
using CoTuong.Api.Controllers;
using CoTuong.Api.Dtos;
using CoTuong.Data;
using CoTuong.Engine;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CoTuong.Api.Tests;

public class SavedGameControllerTests
{
    private const long Me = 1, Other = 2;

    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private static ControllerContext ContextFor(long? userId)
    {
        var identity = userId is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity(new[] { new Claim("sub", userId.Value.ToString()) }, "Test");
        return new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }

    private SavedGameController Saved(long? userId = Me) => new(_db) { ControllerContext = ContextFor(userId) };

    private GamesController Games(long? userId = Me) => new(_db) { ControllerContext = ContextFor(userId) };

    private static SaveGameRequest Request(string name = "Ván 1") => new()
    {
        Name = name,
        Fen = BoardFen.InitialFen,
        Moves = new List<MoveRecord>
        {
            new() { FromRow = 2, FromCol = 1, ToRow = 2, ToCol = 4, Piece = "C" }
        },
        RedTimeRemainingMs = 60000,
        BlackTimeRemainingMs = 50000
    };

    private async Task<SavedGame> Seed(
        long userId,
        string name = "Ván",
        string status = "SAVED",
        string fen = BoardFen.InitialFen,
        DateTimeOffset? createdAt = null)
    {
        var at = createdAt ?? DateTimeOffset.UtcNow;
        var game = new SavedGame
        {
            UserId = userId, Name = name, Fen = fen, Status = status, CreatedAt = at, UpdatedAt = at
        };
        _db.SavedGames.Add(game);
        await _db.SaveChangesAsync();
        return game;
    }

    private static List<T> OkList<T>(IActionResult result)
        => Assert.IsType<List<T>>(Assert.IsType<OkObjectResult>(result).Value);

    [Fact]
    public async Task Save_ValidFen_Returns201AndStoresForTokenUser()
    {
        var result = await Saved().Save(Request());

        Assert.Equal(201, Assert.IsType<ObjectResult>(result).StatusCode);
        var game = Assert.Single(_db.SavedGames.ToList());
        Assert.Equal(Me, game.UserId);
        Assert.Equal("SAVED", game.Status);
        Assert.Equal(BoardFen.InitialFen, game.InitialFen);
    }

    [Fact]
    public async Task Save_InvalidFen_Returns400()
    {
        var req = Request();
        req.Fen = "abc";

        Assert.IsType<BadRequestObjectResult>(await Saved().Save(req));
        Assert.Empty(_db.SavedGames.ToList());
    }

    [Fact]
    public async Task Save_InvalidInitialFen_Returns400()
    {
        var req = Request();
        req.InitialFen = "abc";

        Assert.IsType<BadRequestObjectResult>(await Saved().Save(req));
    }

    [Fact]
    public async Task Save_MoveOutsideBoard_Returns400()
    {
        var req = Request();
        req.Moves![0].ToRow = 10;

        Assert.IsType<BadRequestObjectResult>(await Saved().Save(req));
    }

    [Fact]
    public async Task Save_WithoutUserClaim_Returns401()
    {
        Assert.IsType<UnauthorizedResult>(await Saved(userId: null).Save(Request()));
    }

    [Fact]
    public async Task List_ReturnsOnlyCurrentUserGames()
    {
        await Saved(Me).Save(Request("Của tôi"));
        await Seed(Other, "Của người khác");

        var item = Assert.Single(OkList<SavedGameSummaryResponse>(await Saved().List()));
        Assert.Equal("Của tôi", item.Name);
        Assert.Equal(1, item.MoveCount);
    }

    [Fact]
    public async Task List_FiltersByNameAndWholeDay()
    {
        await Seed(Me, "Khai cuoc", createdAt: new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.Zero));
        await Seed(Me, "Khai cuoc moi", createdAt: new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero));
        await Seed(Me, "Tan cuoc", createdAt: new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));

        var result = await Saved().List(search: "Khai", from: "2026-12-20", to: "2026-12-20");

        Assert.Equal("Khai cuoc", Assert.Single(OkList<SavedGameSummaryResponse>(result)).Name);
    }

    [Fact]
    public async Task List_InvalidDate_Returns400()
    {
        Assert.IsType<BadRequestObjectResult>(await Saved().List(from: "hom-qua"));
    }

    [Fact]
    public async Task Delete_OwnGame_Returns204()
    {
        var game = await Seed(Me);

        Assert.IsType<NoContentResult>(await Saved().Delete(game.Id));
        Assert.Empty(_db.SavedGames.ToList());
    }

    [Fact]
    public async Task Delete_OtherUsersGame_Returns404()
    {
        var game = await Seed(Other);

        Assert.IsType<NotFoundResult>(await Saved().Delete(game.Id));
        Assert.Single(_db.SavedGames.ToList());
    }

    [Fact]
    public async Task Load_ReturnsMovesAndTimes()
    {
        await Saved().Save(Request());
        long id = _db.SavedGames.Single().Id;

        var result = Assert.IsType<OkObjectResult>(await Saved().Load(id));
        var detail = Assert.IsType<SavedGameDetailResponse>(result.Value);
        Assert.Equal("C", Assert.Single(detail.Moves).Piece);
        Assert.Equal(60000, detail.RedTimeRemainingMs);
        Assert.Equal(BoardFen.InitialFen, detail.InitialFen);
    }

    [Fact]
    public async Task Load_InvalidStoredFen_Returns400()
    {
        var game = await Seed(Me, fen: "abc");

        Assert.IsType<BadRequestObjectResult>(await Saved().Load(game.Id));
    }

    [Fact]
    public async Task Load_OtherUsersGame_Returns404()
    {
        var game = await Seed(Other);

        Assert.IsType<NotFoundResult>(await Saved().Load(game.Id));
    }

    [Fact]
    public async Task History_ReturnsOnlyOwnCompletedGames_Paged()
    {
        var day = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        await Seed(Me, "Cũ", "COMPLETED", createdAt: day);
        await Seed(Me, "Mới", "COMPLETED", createdAt: day.AddDays(1));
        await Seed(Me, "Đang lưu");
        await Seed(Other, "Người khác", "COMPLETED");

        var page1 = OkList<GameHistoryResponse>(await Games().History(page: 1, pageSize: 1));
        var page2 = OkList<GameHistoryResponse>(await Games().History(page: 2, pageSize: 1));

        Assert.Equal("Mới", Assert.Single(page1).Name);
        Assert.Equal("Cũ", Assert.Single(page2).Name);
    }

    [Fact]
    public async Task History_InvalidPageSize_Returns400()
    {
        Assert.IsType<BadRequestObjectResult>(await Games().History(page: 1, pageSize: 0));
    }

    [Fact]
    public async Task Detail_OtherUsersGame_Returns404()
    {
        var game = await Seed(Other);

        Assert.IsType<NotFoundResult>(await Games().Detail(game.Id));
    }
}
