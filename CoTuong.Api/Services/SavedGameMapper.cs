using System.Security.Claims;
using System.Text.Json;
using CoTuong.Api.Dtos;
using CoTuong.Data;
using CoTuong.Engine;

namespace CoTuong.Api.Services;

/// <summary>Phần dùng chung của SavedGameController và GamesController (SPAC-44).</summary>
public static class SavedGameMapper
{
    public static string DefaultInitialFen => BoardFen.Encode(BoardLayout.CreateInitial(), PieceColor.Red);

    public static bool TryGetUserId(ClaimsPrincipal user, out long userId)
    {
        var value = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        return long.TryParse(value, out userId) && userId > 0;
    }

    public static string SerializeMoves(List<MoveRecord> moves) => JsonSerializer.Serialize(moves);

    public static List<MoveRecord> ParseMoves(string? json)
        => string.IsNullOrWhiteSpace(json)
            ? new List<MoveRecord>()
            : JsonSerializer.Deserialize<List<MoveRecord>>(json) ?? new List<MoveRecord>();

    public static SavedGameDetailResponse ToDetail(SavedGame game) => new()
    {
        Id = game.Id,
        Name = game.Name,
        Fen = game.Fen,
        InitialFen = game.InitialFen ?? DefaultInitialFen,
        Moves = ParseMoves(game.MovesJson),
        RedTimeRemainingMs = game.RedTimeRemainingMs,
        BlackTimeRemainingMs = game.BlackTimeRemainingMs,
        Status = game.Status,
        Result = game.Result,
        CreatedAt = game.CreatedAt,
        UpdatedAt = game.UpdatedAt
    };
}
