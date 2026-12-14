using System.Text;

namespace CoTuong.Engine;

/// <summary>
/// Bàn cờ 9 x 10 kèm lượt đi. Với code bên ngoài, Board là bất biến:
/// mọi thay đổi (Apply, WithPiece) trả về bản sao mới.
/// Bên trong Engine có thao tác đi/hoàn tác tại chỗ để AI tìm kiếm nhanh.
/// </summary>
public sealed class Board
{
    private readonly Piece?[] _cells;

    private Board(Piece?[] cells, Side sideToMove, int halfmoveClock, int fullmoveNumber)
    {
        _cells = cells;
        SideToMove = sideToMove;
        HalfmoveClock = halfmoveClock;
        FullmoveNumber = fullmoveNumber;
    }

    /// <summary>Bên đang tới lượt đi.</summary>
    public Side SideToMove { get; private set; }

    /// <summary>Số nửa nước kể từ lần ăn quân gần nhất (trường thứ 5 của FEN).</summary>
    public int HalfmoveClock { get; private set; }

    /// <summary>Số thứ tự nước đi, tăng sau mỗi nước của Đen (trường thứ 6 của FEN).</summary>
    public int FullmoveNumber { get; private set; }

    /// <summary>Tạo bàn cờ trống.</summary>
    public static Board Empty(Side sideToMove = Side.Red) =>
        new(new Piece?[Square.Files * Square.Ranks], sideToMove, 0, 1);

    /// <summary>Thế cờ ban đầu (FEN chuẩn).</summary>
    public static Board Initial() => FenParser.FromFen(FenParser.StartFen);

    /// <summary>Quân tại ô (null nếu trống). Ném ArgumentOutOfRangeException nếu ô ngoài bàn.</summary>
    public Piece? this[Square square]
    {
        get
        {
            EnsureOnBoard(square);
            return _cells[square.Index];
        }
    }

    /// <summary>Quân tại cột x, hàng y.</summary>
    public Piece? this[int x, int y] => this[new Square(x, y)];

    /// <summary>Trả về bản sao có đặt (hoặc xoá nếu piece = null) quân tại ô.</summary>
    public Board WithPiece(Square square, Piece? piece)
    {
        EnsureOnBoard(square);
        var copy = Clone();
        copy._cells[square.Index] = piece;
        return copy;
    }

    /// <summary>Trả về bản sao với bên tới lượt khác.</summary>
    public Board WithSideToMove(Side side)
    {
        var copy = Clone();
        copy.SideToMove = side;
        return copy;
    }

    /// <summary>Liệt kê mọi quân trên bàn kèm ô của nó.</summary>
    public IEnumerable<(Square Square, Piece Piece)> Pieces()
    {
        for (var i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] is { } piece)
            {
                yield return (Square.FromIndex(i), piece);
            }
        }
    }

    /// <summary>Tìm ô của Tướng một bên (null nếu không có).</summary>
    public Square? FindGeneral(Side side)
    {
        for (var i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] is { Type: PieceType.General } p && p.Side == side)
            {
                return Square.FromIndex(i);
            }
        }

        return null;
    }

    /// <summary>Tạo bản sao sâu của bàn cờ.</summary>
    public Board Clone() => new((Piece?[])_cells.Clone(), SideToMove, HalfmoveClock, FullmoveNumber);

    /// <summary>Vẽ bàn cờ dạng chữ để debug (hàng 9 ở trên, quân Đỏ viết hoa).</summary>
    public override string ToString()
    {
        var sb = new StringBuilder();
        for (var y = Square.Ranks - 1; y >= 0; y--)
        {
            sb.Append(y).Append(' ');
            for (var x = 0; x < Square.Files; x++)
            {
                var p = _cells[y * Square.Files + x];
                sb.Append(p is null ? '.' : FenParser.ToFenChar(p));
            }

            sb.AppendLine();
        }

        sb.Append("  012345678 ").Append(SideToMove == Side.Red ? "Do di" : "Den di");
        return sb.ToString();
    }

    // ===== Thao tác nội bộ cho Engine và AI =====

    internal Piece? GetUnchecked(int index) => _cells[index];

    internal void SetUnchecked(int index, Piece? piece) => _cells[index] = piece;

    internal void SetCounters(Side sideToMove, int halfmoveClock, int fullmoveNumber)
    {
        SideToMove = sideToMove;
        HalfmoveClock = halfmoveClock;
        FullmoveNumber = fullmoveNumber;
    }

    /// <summary>Đi quân tại chỗ (không kiểm luật), đổi lượt. Trả về trạng thái để hoàn tác.</summary>
    internal UndoInfo MakeMoveInPlace(Move move)
    {
        var from = move.From.Index;
        var to = move.To.Index;
        var undo = new UndoInfo(_cells[to], HalfmoveClock, FullmoveNumber);
        var moving = _cells[from];
        _cells[to] = moving;
        _cells[from] = null;
        HalfmoveClock = undo.Captured is null ? HalfmoveClock + 1 : 0;
        if (SideToMove == Side.Black)
        {
            FullmoveNumber++;
        }

        SideToMove = SideToMove.Opponent();
        return undo;
    }

    /// <summary>Hoàn tác nước vừa đi bằng MakeMoveInPlace.</summary>
    internal void UndoMoveInPlace(Move move, UndoInfo undo)
    {
        _cells[move.From.Index] = _cells[move.To.Index];
        _cells[move.To.Index] = undo.Captured;
        HalfmoveClock = undo.HalfmoveClock;
        FullmoveNumber = undo.FullmoveNumber;
        SideToMove = SideToMove.Opponent();
    }

    private static void EnsureOnBoard(Square square)
    {
        if (!square.IsOnBoard)
        {
            throw new ArgumentOutOfRangeException(nameof(square), square, "Ô nằm ngoài bàn cờ 9 x 10.");
        }
    }
}

/// <summary>Thông tin để hoàn tác một nước đi.</summary>
internal readonly record struct UndoInfo(Piece? Captured, int HalfmoveClock, int FullmoveNumber);
