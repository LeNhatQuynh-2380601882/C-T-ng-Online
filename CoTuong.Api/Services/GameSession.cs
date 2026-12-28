using CoTuong.Api.Dtos;
using CoTuong.Engine;

namespace CoTuong.Api.Services;

/// <summary>
/// Ván cờ đang diễn ra của một phòng. Server giữ bàn cờ và lượt đi, client không tự quyết định.
/// Mọi thao tác đều khóa theo ván nên hai yêu cầu đến cùng lúc vẫn được xử lý lần lượt.
/// </summary>
public class GameSession
{
    private readonly object _lock = new();
    private readonly Board _board = BoardLayout.CreateInitial();
    private PieceColor _turn = PieceColor.Red; // Đỏ đi trước
    private int _moveNumber;
    private LastMoveResponse? _lastMove;

    public string RoomCode { get; }
    public long RedUserId { get; }
    public long BlackUserId { get; }

    public GameSession(string roomCode, long redUserId, long blackUserId)
    {
        RoomCode = roomCode;
        RedUserId = redUserId;
        BlackUserId = blackUserId;
    }

    public PieceColor? ColorOf(long userId)
    {
        if (userId == RedUserId) return PieceColor.Red;
        if (userId == BlackUserId) return PieceColor.Black;
        return null;
    }

    /// <summary>Đi một nước cho phe color. Sai luật thì ném GameException và bàn cờ giữ nguyên.</summary>
    public GameStateResponse Play(PieceColor color, MoveRequest req)
    {
        lock (_lock)
        {
            if (color != _turn)
                throw new GameException("Chưa đến lượt của bạn");

            var piece = _board.GetPiece(req.FromRow, req.FromCol)
                ?? throw new GameException("Ô xuất phát không có quân");
            if (piece.Color != color)
                throw new GameException("Chỉ được đi quân của mình");
            if (!MoveRules.HasRulesFor(piece.Type))
                throw new GameException($"Chưa hỗ trợ luật đi của quân {PieceNotation.Name(piece.Type)}");

            var move = MoveRules.FindMove(_board, req.FromRow, req.FromCol, req.ToRow, req.ToCol)
                ?? throw new GameException("Nước đi không hợp lệ");

            MoveRules.Apply(_board, move);
            _turn = color == PieceColor.Red ? PieceColor.Black : PieceColor.Red;
            _moveNumber++;
            _lastMove = new LastMoveResponse
            {
                FromRow = req.FromRow,
                FromCol = req.FromCol,
                ToRow = req.ToRow,
                ToCol = req.ToCol,
                Piece = PieceNotation.Letter(piece).ToString(),
                Captured = move.Captured is null ? null : PieceNotation.Letter(move.Captured).ToString()
            };
            return BuildState();
        }
    }

    public GameStateResponse GetState()
    {
        lock (_lock) return BuildState();
    }

    public static string ColorCode(PieceColor color) => color == PieceColor.Red ? "RED" : "BLACK";

    private GameStateResponse BuildState() => new()
    {
        RoomCode = RoomCode,
        Board = Enumerable.Range(0, Board.Rows)
            .Select(r => Enumerable.Range(0, Board.Cols)
                .Select(c => _board.GetPiece(r, c) is Piece p ? PieceNotation.Letter(p).ToString() : ".")
                .ToArray())
            .ToArray(),
        Turn = ColorCode(_turn),
        MoveNumber = _moveNumber,
        IsCheck = GeneralRules.IsInCheck(_board, _turn),
        LastMove = _lastMove
    };
}
