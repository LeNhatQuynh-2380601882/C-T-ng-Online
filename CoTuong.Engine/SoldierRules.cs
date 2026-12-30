namespace CoTuong.Engine;

/// <summary>
/// Luật đi quân Tốt (SPAC-38).
/// Tọa độ theo SPAC-19: Row = y (0..9), Col = x (0..8); Đỏ tiến theo Row tăng, Đen tiến theo Row giảm.
/// </summary>
public static class SoldierRules
{
    /// <summary>
    /// Các nước đi theo quy tắc di chuyển của quân Tốt: chưa qua sông chỉ tiến 1 ô,
    /// qua sông rồi được tiến hoặc đi ngang 1 ô; không lùi, không chéo, không ăn quân cùng phe.
    /// Chưa xét an toàn của Tướng phe mình, MoveRules.GenerateMoves lọc phần đó.
    /// </summary>
    public static List<Move> GenerateMoves(Board board, int row, int col)
    {
        var piece = board.GetPiece(row, col);
        if (piece == null || piece.Type != PieceType.Soldier)
            return new List<Move>();

        var moves = new List<Move>();
        var from = new Position(row, col);
        int forward = piece.Color == PieceColor.Red ? 1 : -1;

        AddIfAllowed(row + forward, col);

        // Đã qua sông thì được đi ngang
        if (!BoardLayout.IsOwnSide(row, piece.Color))
        {
            AddIfAllowed(row, col - 1);
            AddIfAllowed(row, col + 1);
        }

        return moves;

        void AddIfAllowed(int toRow, int toCol)
        {
            if (toRow < 0 || toRow >= Board.Rows || toCol < 0 || toCol >= Board.Cols) return;

            var target = board.GetPiece(toRow, toCol);
            if (target != null && target.Color == piece.Color) return; // quân cùng phe

            moves.Add(new Move(from, new Position(toRow, toCol), target));
        }
    }
}