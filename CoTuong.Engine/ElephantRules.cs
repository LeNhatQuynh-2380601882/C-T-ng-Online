namespace CoTuong.Engine;

/// <summary>
/// Luật đi quân Tượng (SPAC-34).
/// Tọa độ theo SPAC-19: Row = y (0..9), Col = x (0..8); Đỏ ở hàng 0..4, Đen ở hàng 5..9.
/// </summary>
public static class ElephantRules
{
    // Hàng cuối của phần sân Đỏ (sông nằm giữa hàng 4 và hàng 5)
    private const int RedLastRow = 4;

    // 4 hướng mắt Tượng; ô đích cách đúng 2 bước chéo theo hình chữ Điền (±2, ±2)
    private static readonly (int er, int ec)[] EyeOffsets =
    {
        (-1, -1), (-1, 1), (1, -1), (1, 1)
    };

    private static readonly (int dr, int dc)[] OrthogonalDirections =
    {
        (-1, 0), (1, 0), (0, -1), (0, 1)
    };

    private static readonly (int dr, int dc)[] HorseOffsets =
    {
        (-2, -1), (-2, 1), (2, -1), (2, 1),
        (-1, -2), (-1, 2), (1, -2), (1, 2)
    };

    /// <summary>
    /// Các nước đi hợp lệ của quân Tượng (SPAC-34), đã loại bỏ những nước làm Tướng phe mình
    /// rơi vào thế bị chiếu hoặc làm hai Tướng lộ mặt.
    /// </summary>
    public static List<Move> GenerateMoves(Board board, int row, int col)
        => GeneratePseudoMoves(board, row, col)
            .Where(m => !LeavesOwnGeneralInCheck(board, m))
            .ToList();

    /// <summary>
    /// Các nước đi theo quy tắc di chuyển của quân Tượng (chéo 2 ô chữ Điền, không qua sông,
    /// không bị cản mắt Tượng, không ăn quân cùng phe), chưa xét an toàn của Tướng phe mình.
    /// </summary>
    internal static List<Move> GeneratePseudoMoves(Board board, int row, int col)
    {
        var piece = board.GetPiece(row, col);
        if (piece == null || piece.Type != PieceType.Elephant)
            return new List<Move>();

        if (!IsOwnSide(row, piece.Color))
            return new List<Move>();

        var moves = new List<Move>();
        var from = new Position(row, col);

        foreach (var (er, ec) in EyeOffsets)
        {
            int toRow = row + 2 * er;
            int toCol = col + 2 * ec;

            if (toCol < 0 || toCol >= Board.Cols) continue;
            if (!IsOwnSide(toRow, piece.Color)) continue; // không qua sông và không ra ngoài biên

            int eyeRow = row + er;
            int eyeCol = col + ec;
            if (board.GetPiece(eyeRow, eyeCol) != null) continue; // bị cản mắt Tượng

            var target = board.GetPiece(toRow, toCol);
            if (target == null)
            {
                moves.Add(new Move(from, new Position(toRow, toCol)));
            }
            else if (target.Color != piece.Color)
            {
                moves.Add(new Move(from, new Position(toRow, toCol), target));
            }
            // Quân cùng màu ở ô đích -> không được đi vào
        }

        return moves;
    }

    public static bool IsValidMove(Board board, int fromRow, int fromCol, int toRow, int toCol)
        => GenerateMoves(board, fromRow, fromCol).Any(m => m.To.Row == toRow && m.To.Col == toCol);

    /// <summary>Hàng row có thuộc phần sân (chưa qua sông) của phe color không.</summary>
    public static bool IsOwnSide(int row, PieceColor color)
        => color == PieceColor.Red
            ? row >= 0 && row <= RedLastRow
            : row > RedLastRow && row < Board.Rows;

    private static bool LeavesOwnGeneralInCheck(Board board, Move move)
    {
        var piece = board.GetPiece(move.From.Row, move.From.Col);
        if (piece == null) return false;

        var after = CopyBoard(board);
        after.SetPiece(move.From.Row, move.From.Col, null);
        after.SetPiece(move.To.Row, move.To.Col, piece);

        if (IsFacingGeneral(after)) return true;

        var general = FindGeneral(after, piece.Color);
        return general != null && IsSquareAttacked(after, general.Row, general.Col, piece.Color);
    }

    private static bool IsFacingGeneral(Board board)
    {
        for (int c = 0; c < Board.Cols; c++)
        {
            Piece? previous = null;
            for (int r = 0; r < Board.Rows; r++)
            {
                var current = board.GetPiece(r, c);
                if (current == null) continue;
                if (previous?.Type == PieceType.General
                    && current.Type == PieceType.General
                    && previous.Color != current.Color)
                {
                    return true;
                }
                previous = current;
            }
        }
        return false;
    }

    private static Position? FindGeneral(Board board, PieceColor color)
    {
        for (int r = 0; r < Board.Rows; r++)
            for (int c = 0; c < Board.Cols; c++)
            {
                var p = board.GetPiece(r, c);
                if (p != null && p.Type == PieceType.General && p.Color == color)
                    return new Position(r, c);
            }
        return null;
    }

    private static bool IsSquareAttacked(Board board, int targetRow, int targetCol, PieceColor defenderColor)
    {
        // 1. Xe (không quân chắn) và Pháo (đúng 1 ngòi chắn) trên 4 tia ngang/dọc
        foreach (var (dr, dc) in OrthogonalDirections)
        {
            int r = targetRow + dr;
            int c = targetCol + dc;
            int screens = 0;

            while (r >= 0 && r < Board.Rows && c >= 0 && c < Board.Cols)
            {
                var p = board.GetPiece(r, c);
                if (p != null)
                {
                    if (screens == 0)
                    {
                        if (p.Color != defenderColor && p.Type == PieceType.Chariot)
                            return true;
                        screens = 1;
                    }
                    else
                    {
                        if (p.Color != defenderColor && p.Type == PieceType.Cannon)
                            return true;
                        break;
                    }
                }

                r += dr;
                c += dc;
            }
        }

        // 2. Mã địch (chân Mã tính từ vị trí đứng của Mã không bị cản)
        foreach (var (dr, dc) in HorseOffsets)
        {
            int hr = targetRow + dr;
            int hc = targetCol + dc;
            var attacker = board.GetPiece(hr, hc);
            if (attacker == null || attacker.Color == defenderColor || attacker.Type != PieceType.Horse)
                continue;

            int legRow = Math.Abs(dr) == 2 ? targetRow + dr / 2 : hr;
            int legCol = Math.Abs(dc) == 2 ? targetCol + dc / 2 : hc;
            if (board.GetPiece(legRow, legCol) == null)
                return true;
        }

        // 3. Tốt địch (tiến thẳng 1 ô, hoặc ăn ngang 1 ô khi đã qua sông)
        PieceColor enemyColor = defenderColor == PieceColor.Red ? PieceColor.Black : PieceColor.Red;
        int enemyForward = enemyColor == PieceColor.Red ? 1 : -1;

        var frontPiece = board.GetPiece(targetRow - enemyForward, targetCol);
        if (frontPiece != null && frontPiece.Color == enemyColor && frontPiece.Type == PieceType.Soldier)
            return true;

        if (!IsOwnSide(targetRow, enemyColor))
        {
            if (IsEnemySoldier(board, targetRow, targetCol - 1, enemyColor) ||
                IsEnemySoldier(board, targetRow, targetCol + 1, enemyColor))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsEnemySoldier(Board board, int row, int col, PieceColor enemyColor)
    {
        var p = board.GetPiece(row, col);
        return p != null && p.Color == enemyColor && p.Type == PieceType.Soldier;
    }

    private static Board CopyBoard(Board board)
    {
        var copy = new Board();
        for (int r = 0; r < Board.Rows; r++)
            for (int c = 0; c < Board.Cols; c++)
                copy.SetPiece(r, c, board.GetPiece(r, c));
        return copy;
    }
}
