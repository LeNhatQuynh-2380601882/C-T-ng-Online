namespace CoTuong.Engine.Tests;

/// <summary>Hàm tiện ích dựng thế cờ cho test.</summary>
internal static class T
{
    public static readonly RuleEngine Rules = new();

    public static Square Sq(int x, int y) => new(x, y);

    public static Move M(int x1, int y1, int x2, int y2) => new(new Square(x1, y1), new Square(x2, y2));

    /// <summary>
    /// Dựng bàn cờ từ danh sách quân dạng ("K", x, y): chữ hoa là Đỏ, chữ thường là Đen (ký tự FEN).
    /// </summary>
    public static Board Build(Side toMove, params (string Piece, int X, int Y)[] pieces)
    {
        var board = Board.Empty(toMove);
        foreach (var (p, x, y) in pieces)
        {
            board = board.WithPiece(new Square(x, y), FenParser.FromFenChar(p[0]));
        }

        return board;
    }

    public static HashSet<Square> Targets(Board board, int x, int y) =>
        Rules.GetLegalMoves(board, new Square(x, y)).ToHashSet();

    public static HashSet<Square> Set(params (int X, int Y)[] squares) =>
        squares.Select(s => new Square(s.X, s.Y)).ToHashSet();

    /// <summary>Đếm số nút cây nước đi đến độ sâu depth (perft) để kiểm chứng bộ sinh nước.</summary>
    public static long Perft(Board board, int depth)
    {
        if (depth == 0)
        {
            return 1;
        }

        var moves = Rules.GetAllLegalMoves(board);
        if (depth == 1)
        {
            return moves.Count;
        }

        long total = 0;
        foreach (var m in moves)
        {
            total += Perft(Rules.Apply(board, m), depth - 1);
        }

        return total;
    }
}
