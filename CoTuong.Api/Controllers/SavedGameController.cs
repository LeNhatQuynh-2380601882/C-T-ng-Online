using System.Globalization;
using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Data;
using CoTuong.Engine;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoTuong.Api.Controllers;

/// <summary>Quản lý ván đã lưu của người chơi đang đăng nhập (SPAC-44, FR-05).</summary>
[ApiController]
[Route("api/saved-games")]
[Authorize]
public class SavedGameController : ControllerBase
{
    private const int MaxNameLength = 100;
    private const int MaxFenLength = 500;
    private const int MaxMoves = 1000;
    private const int MaxListSize = 50;

    private readonly AppDbContext _db;

    public SavedGameController(AppDbContext db) => _db = db;

    // POST /api/saved-games → lưu thế cờ
    [HttpPost]
    public async Task<IActionResult> Save([FromBody] SaveGameRequest req)
    {
        if (!TryGetUserId(out long userId)) return Unauthorized();

        var name = req.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > MaxNameLength)
            return BadRequest(new { error = $"Tên bản lưu phải từ 1 đến {MaxNameLength} ký tự" });

        var fen = req.Fen?.Trim() ?? "";
        if (!IsValidFen(fen))
            return BadRequest(new { error = "Chuỗi FEN không hợp lệ" });

        var initialFen = string.IsNullOrWhiteSpace(req.InitialFen)
            ? SavedGameMapper.DefaultInitialFen
            : req.InitialFen.Trim();
        if (!IsValidFen(initialFen))
            return BadRequest(new { error = "Chuỗi InitialFen không hợp lệ" });

        var moves = req.Moves ?? new List<MoveRecord>();
        if (moves.Count > MaxMoves || !moves.All(IsValidMoveRecord))
            return BadRequest(new { error = "Danh sách nước đi không hợp lệ" });

        if (req.RedTimeRemainingMs < 0 || req.BlackTimeRemainingMs < 0)
            return BadRequest(new { error = "Thời gian còn lại không được âm" });

        var now = DateTimeOffset.UtcNow;
        var game = new SavedGame
        {
            UserId = userId,
            Name = name,
            Fen = fen,
            InitialFen = initialFen,
            MovesJson = SavedGameMapper.SerializeMoves(moves),
            RedTimeRemainingMs = req.RedTimeRemainingMs,
            BlackTimeRemainingMs = req.BlackTimeRemainingMs,
            Status = "SAVED",
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.SavedGames.Add(game);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, new { id = game.Id });
    }

    // GET /api/saved-games?search=&from=&to= → tối đa 50 bản lưu mới nhất
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? search = null,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null)
    {
        if (!TryGetUserId(out long userId)) return Unauthorized();

        var query = _db.SavedGames.Where(g => g.UserId == userId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim();
            query = query.Where(g => g.Name.Contains(keyword));
        }

        if (!string.IsNullOrWhiteSpace(from))
        {
            if (!TryParseDate(from, out var start, out _))
                return BadRequest(new { error = "Tham số from phải theo ISO 8601" });
            query = query.Where(g => g.CreatedAt >= start);
        }

        if (!string.IsNullOrWhiteSpace(to))
        {
            if (!TryParseDate(to, out var end, out bool dateOnly))
                return BadRequest(new { error = "Tham số to phải theo ISO 8601" });

            // Chỉ ghi ngày (yyyy-MM-dd) thì lấy trọn ngày đó
            if (dateOnly)
            {
                var nextDay = end.AddDays(1);
                query = query.Where(g => g.CreatedAt < nextDay);
            }
            else
            {
                query = query.Where(g => g.CreatedAt <= end);
            }
        }

        var games = await query
            .OrderByDescending(g => g.CreatedAt)
            .ThenByDescending(g => g.Id)
            .Take(MaxListSize)
            .ToListAsync();

        return Ok(games.Select(g => new SavedGameSummaryResponse
        {
            Id = g.Id,
            Name = g.Name,
            Fen = g.Fen,
            MoveCount = SavedGameMapper.ParseMoves(g.MovesJson).Count,
            Status = g.Status,
            CreatedAt = g.CreatedAt
        }).ToList());
    }

    // DELETE /api/saved-games/{id}
    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!TryGetUserId(out long userId)) return Unauthorized();

        var game = await FindOwnedAsync(id, userId);
        if (game is null) return NotFound();

        _db.SavedGames.Remove(game);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // POST /api/saved-games/{id}/load → trả thế cờ để chơi tiếp
    [HttpPost("{id:long}/load")]
    public async Task<IActionResult> Load(long id)
    {
        if (!TryGetUserId(out long userId)) return Unauthorized();

        var game = await FindOwnedAsync(id, userId);
        if (game is null) return NotFound();

        if (!IsValidFen(game.Fen))
            return BadRequest(new { error = "Bản lưu có chuỗi FEN không hợp lệ" });

        return Ok(SavedGameMapper.ToDetail(game));
    }

    private bool TryGetUserId(out long userId) => SavedGameMapper.TryGetUserId(User, out userId);

    // Không có hoặc của người khác đều trả null, để không lộ bản lưu có tồn tại hay không
    private async Task<SavedGame?> FindOwnedAsync(long id, long userId)
    {
        var game = await _db.SavedGames.FindAsync(id);
        return game?.UserId == userId ? game : null;
    }

    private static bool IsValidFen(string fen)
    {
        if (fen.Length > MaxFenLength) return false;
        try
        {
            BoardFen.Decode(fen);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool IsValidMoveRecord(MoveRecord? m)
        => m is not null
           && m.FromRow >= 0 && m.FromRow < Board.Rows && m.ToRow >= 0 && m.ToRow < Board.Rows
           && m.FromCol >= 0 && m.FromCol < Board.Cols && m.ToCol >= 0 && m.ToCol < Board.Cols
           && !string.IsNullOrWhiteSpace(m.Piece);

    // Không ghi múi giờ thì hiểu là UTC
    private static bool TryParseDate(string text, out DateTimeOffset value, out bool dateOnly)
    {
        var trimmed = text.Trim();
        dateOnly = DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        return DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value);
    }
}
