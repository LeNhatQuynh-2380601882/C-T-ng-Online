namespace CoTuong.Engine;

/// <summary>
/// Luật cờ tướng: FEN, sinh nước hợp lệ, kiểm tra, áp dụng nước đi và trạng thái ván.
/// Giao diện công khai theo CT-18 Mục 5.
/// </summary>
public interface IRuleEngine
{
    /// <summary>Đọc FEN thành bàn cờ.</summary>
    Board FromFen(string fen);

    /// <summary>Ghi bàn cờ ra FEN.</summary>
    string ToFen(Board board);

    /// <summary>Các ô đến hợp lệ của quân tại ô from (rỗng nếu ô trống hoặc không phải quân của bên tới lượt).</summary>
    IReadOnlyList<Square> GetLegalMoves(Board board, Square from);

    /// <summary>Kiểm tra nước đi: Ok và Reason.</summary>
    MoveCheck Validate(Board board, Move move);

    /// <summary>Áp dụng nước đi hợp lệ, trả về bàn cờ mới (bàn cũ không đổi). Ném InvalidMoveException nếu sai luật.</summary>
    Board Apply(Board board, Move move);

    /// <summary>Trạng thái ván với bên đang tới lượt: Ongoing, Check, Checkmate, NoLegalMoves.</summary>
    GameStatus GetStatus(Board board);
}
