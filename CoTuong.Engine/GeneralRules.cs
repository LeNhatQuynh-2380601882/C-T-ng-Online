namespace CoTuong.Engine;

/// <summary>
/// Luật đi quân Tướng (SPAC-23).
/// Tọa độ theo SPAC-19: Row = y (0..9), Col = x (0..8); Đỏ ở hàng 0..4, Đen ở hàng 5..9.
/// </summary>
public static class GeneralRules
{
    // Cung Tướng 3x3: cột 3..5; Đỏ hàng 0..2, Đen hàng 7..9
    private const int PalaceMinCol = 3, PalaceMaxCol = 5;
    private const int RedPalaceMaxRow = 2, BlackPalaceMinRow = 7;

    // Chỉ đi ngang hoặc dọc, không đi chéo
    private static readonly (int dr, int dc)[] Directions =
    {
        (-1, 0), (1, 0), (0, -1), (0, 1)
    };

    public static List<Move> GenerateMoves(Board board, int row, int col)
    {
        var piece = board.GetPiece(row, col);
        if (piece == null || piece.Type != PieceType.General)
            return new List<Move>();

        var moves = new List<Move>();
        var from = new Position(row, col);

        foreach (var (dr, dc) in Directions)
        {
            int r = row + dr, c = col + dc;
            if (!IsInPalace(r, c, piece.Color)) continue; // không rời cung

            var target = board.GetPiece(r, c);
            if (target != null && target.Color == piece.Color) continue; // không ăn quân cùng phe

            // Thử đi trên bản sao để không làm thay đổi bàn cờ của phòng đang chơi
            var after = CopyBoard(board);
            after.SetPiece(row, col, null);
            after.SetPiece(r, c, piece);

            if (IsFacingGeneral(after)) continue;                   // lộ mặt Tướng
            if (IsAttacked(after, r, c, piece.Color)) continue;     // đi vào ô bị chiếu

            moves.Add(new Move(from, new Position(r, c), target));
        }

        return moves;
    }

    public static bool IsValidMove(Board board, int fr, int fc, int tr, int tc)
        => GenerateMoves(board, fr, fc).Any(m => m.To.Row == tr && m.To.Col == tc);

    /// <summary>Ô (row, col) có nằm trong cung Tướng của phe color không.</summary>
    public static bool IsInPalace(int row, int col, PieceColor color)
    {
        if (col < PalaceMinCol || col > PalaceMaxCol) return false;
        return color == PieceColor.Red
            ? row >= 0 && row <= RedPalaceMaxRow
            : row >= BlackPalaceMinRow && row < Board.Rows;
    }

    /// <summary>Hai Tướng có đang đối mặt trên cùng một cột, ở giữa không có quân chắn không.</summary>
    public static bool IsFacingGeneral(Board board)
    {
        for (int c = PalaceMinCol; c <= PalaceMaxCol; c++)
        {
            Piece? previous = null; // quân gần nhất đã gặp khi duyệt dọc cột
            for (int r = 0; r < Board.Rows; r++)
            {
                var current = board.GetPiece(r, c);
                if (current == null) continue;
                if (previous?.Type == PieceType.General && current.Type == PieceType.General)
                    return true;
                previous = current;
            }
        }
        return false;
    }

    /// <summary>Tướng phe color có đang bị chiếu không, tức là đối phương có thể ăn Tướng ở lượt kế tiếp.</summary>
    public static bool IsInCheck(Board board, PieceColor color)
    {
        var general = FindGeneral(board, color);
        return general != null && IsAttacked(board, general.Row, general.Col, color);
    }

    /// <summary>
    /// Sau nước đi move, Tướng cùng phe với quân vừa đi có bị chiếu hoặc bị lộ mặt không.
    /// Thử trên bản sao nên không làm thay đổi bàn cờ của phòng.
    /// Bàn cờ chưa đặt Tướng phe đó (ví dụ trong unit test) thì coi như không vi phạm.
    /// </summary>
    internal static bool LeavesOwnGeneralInCheck(Board board, Move move)
    {
        var piece = board.GetPiece(move.From.Row, move.From.Col);
        if (piece == null) return false;

        var after = CopyBoard(board);
        after.SetPiece(move.From.Row, move.From.Col, null);
        after.SetPiece(move.To.Row, move.To.Col, piece);

        if (IsFacingGeneral(after)) return true;

        return IsInCheck(after, piece.Color);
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

    // Tướng phe color đứng ở (row, col) có bị quân đối phương ăn ở lượt kế tiếp không.
    // Sĩ và Tượng không qua sông nên không bao giờ chiếu được Tướng đối phương.
    // Xe và Pháo dùng nước đi chưa lọc: quân đang bị ghim vẫn chiếu được, và tránh gọi lặp vô hạn.
    // Khi luật Mã (SPAC-36) cũng lọc như vậy thì dòng Horse bên dưới phải đổi sang nước đi chưa lọc.
    private static bool IsAttacked(Board board, int row, int col, PieceColor color)
    {
        for (int r = 0; r < Board.Rows; r++)
        {
            for (int c = 0; c < Board.Cols; c++)
            {
                var enemy = board.GetPiece(r, c);
                if (enemy == null || enemy.Color == color) continue;

                bool attacks = enemy.Type switch
                {
                    PieceType.Chariot => Reaches(ChariotRules.GeneratePseudoMoves(board, r, c), row, col),
                    PieceType.Horse => HorseRules.IsValidMove(board, r, c, row, col),
                    PieceType.Cannon => Reaches(CannonRules.GeneratePseudoMoves(board, r, c), row, col),
                    PieceType.Soldier => SoldierAttacks(r, c, enemy.Color, row, col),
                    _ => false
                };
                if (attacks) return true;
            }
        }
        return false;
    }

    private static bool Reaches(List<Move> moves, int row, int col)
        => moves.Any(m => m.To.Row == row && m.To.Col == col);

    // Tốt ăn thẳng về phía trước (Đỏ: hàng tăng, Đen: hàng giảm) hoặc ăn ngang.
    // Tốt đứng cùng hàng với Tướng đối phương thì chắc chắn đã qua sông nên không cần kiểm tra sông.
    private static bool SoldierAttacks(int r, int c, PieceColor soldierColor, int row, int col)
    {
        int forward = soldierColor == PieceColor.Red ? 1 : -1;
        bool ahead = row == r + forward && col == c;
        bool sideways = row == r && Math.Abs(col - c) == 1;
        return ahead || sideways;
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
