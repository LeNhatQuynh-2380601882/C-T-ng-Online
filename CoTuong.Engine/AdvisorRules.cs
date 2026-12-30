namespace CoTuong.Engine;

/// <summary>
/// Luật đi quân Sĩ (SPAC-24).
/// Tọa độ theo SPAC-19: Row = y (0..9), Col = x (0..8); Đỏ ở hàng 0..4, Đen ở hàng 5..9.
/// </summary>
public static class AdvisorRules
{
    private const int PalaceCenterCol = 4;
    private const int RedPalaceCenterRow = 1, BlackPalaceCenterRow = 8;

    // Đi chéo đúng 1 giao điểm
    private static readonly (int dr, int dc)[] Directions =
    {
        (-1, -1), (-1, 1), (1, -1), (1, 1)
    };

    /// <summary>
    /// Các nước đi theo luật di chuyển của Sĩ, chưa xét an toàn của Tướng.
    /// Gọi qua MoveRules.GenerateMoves để loại các nước làm Tướng phe mình bị chiếu.
    /// </summary>
    public static List<Move> GenerateMoves(Board board, int row, int col)
    {
        var piece = board.GetPiece(row, col);
        if (piece == null || piece.Type != PieceType.Advisor)
            return new List<Move>();

        var moves = new List<Move>();
        var from = new Position(row, col);

        foreach (var (dr, dc) in Directions)
        {
            int r = row + dr, c = col + dc;
            if (!IsAdvisorPoint(r, c, piece.Color)) continue;

            var target = board.GetPiece(r, c);
            if (target != null && target.Color == piece.Color) continue; // không ăn quân cùng phe

            moves.Add(new Move(from, new Position(r, c), target));
        }

        return moves;
    }

    // 5 điểm của Sĩ: tâm cung và 4 góc cung
    private static bool IsAdvisorPoint(int row, int col, PieceColor color)
    {
        if (!GeneralRules.IsInPalace(row, col, color)) return false;
        int centerRow = color == PieceColor.Red ? RedPalaceCenterRow : BlackPalaceCenterRow;
        return Math.Abs(row - centerRow) == Math.Abs(col - PalaceCenterCol);
    }
}