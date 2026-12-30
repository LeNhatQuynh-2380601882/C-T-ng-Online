using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoTuong.Api.Controllers;

/// <summary>Lịch sử đấu và dữ liệu replay của người chơi đang đăng nhập (SPAC-44, FR-05).</summary>
[ApiController]
[Route("api/games")]
[Authorize]
public class GamesController : ControllerBase
{
    private const int MaxPageSize = 100;

    private readonly AppDbContext _db;

    public GamesController(AppDbContext db) => _db = db;

    // GET /api/games/history?page=&pageSize=
    [HttpGet("history")]
    public async Task<IActionResult> History([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        if (!SavedGameMapper.TryGetUserId(User, out long userId)) return Unauthorized();
        if (page < 1 || pageSize < 1 || pageSize > MaxPageSize)
            return BadRequest(new { error = $"page phải từ 1, pageSize từ 1 đến {MaxPageSize}" });

        // Tránh tràn số khi page quá lớn
        int skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);

        var games = await _db.SavedGames
            .Where(g => g.UserId == userId && g.Status == "COMPLETED")
            .OrderByDescending(g => g.CreatedAt)
            .ThenByDescending(g => g.Id)
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync();

        return Ok(games.Select(g => new GameHistoryResponse
        {
            Id = g.Id,
            Name = g.Name,
            Status = g.Status,
            Result = g.Result,
            CreatedAt = g.CreatedAt,
            MoveCount = SavedGameMapper.ParseMoves(g.MovesJson).Count
        }).ToList());
    }

    // GET /api/games/{id} → chi tiết ván để replay
    [HttpGet("{id:long}")]
    public async Task<IActionResult> Detail(long id)
    {
        if (!SavedGameMapper.TryGetUserId(User, out long userId)) return Unauthorized();

        var game = await _db.SavedGames.FindAsync(id);
        if (game is null || game.UserId != userId) return NotFound();

        return Ok(SavedGameMapper.ToDetail(game));
    }
}
