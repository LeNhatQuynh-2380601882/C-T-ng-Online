namespace CoTuong.Engine;

public static class ChariotRules
{
    private static readonly (int dr, int dc)[] Directions =
    {
        (-1, 0), (1, 0), (0, -1), (0, 1)
    };

    /// <summary>
    /// Các nước đi hợp lệ của quân Xe (SPAC-35), đã bỏ những nước làm Tướng mình bị chiếu
    /// hoặc làm hai Tướng lộ mặt.
    /// </summary>
    public static List<Move> GenerateMoves(Board board, int row, int col)
        => GeneratePseudoMoves(board, row, col)
            .Where(m => !GeneralRules.LeavesOwnGeneralInCheck(board, m))
            .ToList();

    /// <summary>
    /// Các nước đi chỉ theo cách di chuyển của Xe, chưa xét an toàn của Tướng mình.
    /// Dùng khi kiểm tra Xe có đang chiếu Tướng đối phương không: Xe bị ghim vẫn chiếu được.
    /// </summary>
    internal static List<Move> GeneratePseudoMoves(Board board, int row, int col)
    {
        var piece = board.GetPiece(row, col);
        if (piece == null || piece.Type != PieceType.Chariot)
            return new List<Move>();

        var moves = new List<Move>();
        var from = new Position(row, col);

        foreach (var (dr, dc) in Directions)
        {
            int r = row + dr;
            int c = col + dc;

            while (r >= 0 && r < Board.Rows && c >= 0 && c < Board.Cols)
            {
                var target = board.GetPiece(r, c);

                if (target == null)
                {
                    moves.Add(new Move(from, new Position(r, c)));
                }
                else if (target.Color != piece.Color)
                {
                    moves.Add(new Move(from, new Position(r, c), target));
                    break;
                }
                else
                {
                    break;
                }

                r += dr;
                c += dc;
            }
        }

        return moves;
    }

    public static bool IsValidMove(Board board, int fromRow, int fromCol, int toRow, int toCol)
    {
        var moves = GenerateMoves(board, fromRow, fromCol);
        return moves.Any(m => m.To.Row == toRow && m.To.Col == toCol);
    }
}