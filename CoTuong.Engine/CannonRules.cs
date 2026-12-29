namespace CoTuong.Engine;

public static class CannonRules
{
    private static readonly (int dr, int dc)[] Directions =
    { (-1, 0), (1, 0), (0, -1), (0, 1) };

    /// <summary>
    /// Các nước đi hợp lệ của quân Pháo (SPAC-37), đã bỏ những nước làm Tướng mình bị chiếu
    /// hoặc làm hai Tướng lộ mặt.
    /// </summary>
    public static List<Move> GenerateMoves(Board board, int row, int col)
        => GeneratePseudoMoves(board, row, col)
            .Where(m => !GeneralRules.LeavesOwnGeneralInCheck(board, m))
            .ToList();

    /// <summary>
    /// Các nước đi chỉ theo cách di chuyển của Pháo, chưa xét an toàn của Tướng mình.
    /// Dùng khi kiểm tra Pháo có đang chiếu Tướng đối phương không: Pháo bị ghim vẫn chiếu được.
    /// </summary>
    internal static List<Move> GeneratePseudoMoves(Board board, int row, int col)
    {
        var piece = board.GetPiece(row, col);
        if (piece == null || piece.Type != PieceType.Cannon)
            return new List<Move>();

        var moves = new List<Move>();
        var from = new Position(row, col);

        foreach (var (dr, dc) in Directions)
        {
            int r = row + dr, c = col + dc;
            bool hasScreen = false;

            while (r >= 0 && r < Board.Rows && c >= 0 && c < Board.Cols)
            {
                var target = board.GetPiece(r, c);

                if (!hasScreen)
                {
                    if (target == null)
                        moves.Add(new Move(from, new Position(r, c)));
                    else
                        hasScreen = true;
                }
                else
                {
                    if (target != null)
                    {
                        if (target.Color != piece.Color)
                            moves.Add(new Move(from, new Position(r, c), target));
                        break;
                    }
                }

                r += dr;
                c += dc;
            }
        }

        return moves;
    }

    public static bool IsValidMove(Board board, int fr, int fc, int tr, int tc)
        => GenerateMoves(board, fr, fc).Any(m => m.To.Row == tr && m.To.Col == tc);
}