using CoTuong.Api.Dtos;
using CoTuong.Engine;

namespace CoTuong.Api.Services;

/// <summary>
/// Đổi trạng thái trong bộ nhớ đệm bàn cờ (SPAC-22) sang gói gửi cho client (SPAC-20, SPAC-25).
/// Thế cờ được dựng lại từ FEN của đúng gói đó, nên phần chiếu Tướng và danh sách quân
/// luôn khớp với ma trận, kể cả khi ván vừa có thêm nước mới.
/// </summary>
public static class GameStateMapper
{
    public static string ColorCode(PieceColor color) => color == PieceColor.Red ? "RED" : "BLACK";

    public static GameStateResponse ToGameState(RoomBoardStateDto state)
    {
        var (board, turn) = BoardFen.Decode(state.Fen);
        return new GameStateResponse
        {
            RoomCode = state.RoomCode,
            Board = state.Board,
            Turn = state.Turn,
            MoveNumber = state.MoveNumber,
            IsCheck = GeneralRules.IsInCheck(board, turn),
            LastMove = ToLastMove(state.LastMove)
        };
    }

    public static BoardResponse ToBoard(RoomBoardStateDto state)
    {
        var (board, turn) = BoardFen.Decode(state.Fen);
        return new BoardResponse
        {
            RoomCode = state.RoomCode,
            Board = state.Board,
            Pieces = ToPieces(board),
            Turn = state.Turn,
            MoveNumber = state.MoveNumber,
            IsCheck = GeneralRules.IsInCheck(board, turn),
            LastMove = ToLastMove(state.LastMove)
        };
    }

    private static LastMoveResponse? ToLastMove(RoomBoardMoveRecord? move)
        => move is null
            ? null
            : new LastMoveResponse
            {
                FromRow = move.FromRow,
                FromCol = move.FromCol,
                ToRow = move.ToRow,
                ToCol = move.ToCol,
                Piece = move.Piece,
                Captured = move.Captured
            };

    private static PieceResponse[] ToPieces(Board board)
    {
        var pieces = new List<PieceResponse>();
        for (int r = 0; r < Board.Rows; r++)
            for (int c = 0; c < Board.Cols; c++)
                if (board.GetPiece(r, c) is Piece p)
                    pieces.Add(new PieceResponse
                    {
                        Row = r,
                        Col = c,
                        Color = ColorCode(p.Color),
                        Letter = PieceNotation.Letter(p).ToString(),
                        Name = PieceNotation.Name(p.Type),
                        Symbol = PieceNotation.Symbol(p)
                    });
        return pieces.ToArray();
    }
}
