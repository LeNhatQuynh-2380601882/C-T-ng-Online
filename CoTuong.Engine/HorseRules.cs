namespace CoTuong.Engine;

public static class HorseRules
{
    // 4 hướng "chân mã": lên, xuống, trái, phải
    private static readonly (int dr, int dc)[] Legs =
    {
        (-1, 0), (1, 0), (0, -1), (0, 1)
    };

    public static List<Move> GenerateMoves(Board board, int row, int col)
    {
        var piece = board.GetPiece(row, col);
        if (piece == null || piece.Type != PieceType.Horse)
            return new List<Move>();

        var moves = new List<Move>();
        var from = new Position(row, col);

        foreach (var (ld, lc) in Legs)
        {
            int legR = row + ld, legC = col + lc;
            if (legR < 0 || legR >= Board.Rows || legC < 0 || legC >= Board.Cols) continue;
            if (board.GetPiece(legR, legC) != null) continue; // kẹt chân mã

            // 2 ô đích của hướng này
            (int r, int c)[] dests = ld != 0
                ? new[] { (row + 2 * ld, col + 1), (row + 2 * ld, col - 1) }
                : new[] { (row + 1, col + 2 * lc), (row - 1, col + 2 * lc) };

            foreach (var (dr, dc) in dests)
            {
                if (dr < 0 || dr >= Board.Rows || dc < 0 || dc >= Board.Cols) continue;
                var target = board.GetPiece(dr, dc);
                if (target == null)
                    moves.Add(new Move(from, new Position(dr, dc)));
                else if (target.Color != piece.Color)
                    moves.Add(new Move(from, new Position(dr, dc), target));
                // quân cùng màu → không đi/ăn được
            }
        }
        return moves;
    }

    public static bool IsValidMove(Board board, int fr, int fc, int tr, int tc)
        => GenerateMoves(board, fr, fc).Any(m => m.To.Row == tr && m.To.Col == tc);
}