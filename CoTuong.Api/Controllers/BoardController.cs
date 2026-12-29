using CoTuong.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CoTuong.Api.Controllers;

[ApiController]
[Route("api/board")]
public class BoardController : ControllerBase
{
    private readonly GameService _games;

    public BoardController(GameService games) => _games = games;

    // GET /api/board               → bàn cờ ban đầu, đủ 32 quân
    // GET /api/board?roomCode=ABC  → bàn cờ hiện tại của phòng ABC (SPAC-20)
    [HttpGet]
    [ResponseCache(NoStore = true)] // bàn cờ đổi sau mỗi nước, không để trình duyệt dùng lại bản cũ
    public async Task<IActionResult> GetBoard([FromQuery] string? roomCode)
    {
        try
        {
            var board = await _games.GetBoardAsync(roomCode);
            return board is null
                ? NotFound(new { error = "Phòng không tồn tại" })
                : Ok(board);
        }
        catch (GameException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }
}
