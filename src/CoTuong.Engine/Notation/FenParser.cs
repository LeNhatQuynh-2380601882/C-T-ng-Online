using System.Globalization;
using System.Text;

namespace CoTuong.Engine;

/// <summary>
/// Đọc / ghi chuỗi FEN cờ tướng.
/// Dạng: "rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1".
/// Hàng đầu tiên trong chuỗi là hàng 9 (phía Đen), hàng cuối là hàng 0 (phía Đỏ).
/// Chữ hoa là quân Đỏ, chữ thường là quân Đen.
/// K = Tướng, A = Sĩ, B (hoặc E) = Tượng, N (hoặc H) = Mã, R = Xe, C = Pháo, P = Tốt.
/// Lượt: "w" (hoặc "r") là Đỏ, "b" là Đen.
/// </summary>
public static class FenParser
{
    /// <summary>FEN thế cờ ban đầu.</summary>
    public const string StartFen = "rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1";

    /// <summary>Đọc FEN thành Board. Ném FenFormatException nếu chuỗi sai.</summary>
    public static Board FromFen(string fen)
    {
        if (string.IsNullOrWhiteSpace(fen))
        {
            throw new FenFormatException("Chuỗi FEN rỗng.");
        }

        var fields = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 2 || fields.Length > 6)
        {
            throw new FenFormatException("FEN phải có từ 2 đến 6 trường cách nhau bởi dấu cách.");
        }

        var rows = fields[0].Split('/');
        if (rows.Length != Square.Ranks)
        {
            throw new FenFormatException($"FEN phải có đúng 10 hàng, nhận được {rows.Length}.");
        }

        var board = Board.Empty();
        for (var r = 0; r < Square.Ranks; r++)
        {
            var y = Square.Ranks - 1 - r; // hàng đầu tiên của FEN là hàng 9
            var x = 0;
            foreach (var ch in rows[r])
            {
                if (ch is >= '1' and <= '9')
                {
                    x += ch - '0';
                }
                else
                {
                    var piece = FromFenChar(ch)
                        ?? throw new FenFormatException($"Ký tự quân không hợp lệ '{ch}' ở hàng {y}.");
                    if (x >= Square.Files)
                    {
                        throw new FenFormatException($"Hàng {y} có quá 9 ô.");
                    }

                    board.SetUnchecked(new Square(x, y).Index, piece);
                    x++;
                }

                if (x > Square.Files)
                {
                    throw new FenFormatException($"Hàng {y} có quá 9 ô.");
                }
            }

            if (x != Square.Files)
            {
                throw new FenFormatException($"Hàng {y} có {x} ô, cần đúng 9 ô.");
            }
        }

        var side = fields[1] switch
        {
            "w" or "r" or "W" or "R" => Side.Red,
            "b" or "B" => Side.Black,
            _ => throw new FenFormatException($"Trường lượt đi không hợp lệ '{fields[1]}' (cần w hoặc b).")
        };

        var halfmove = fields.Length >= 5 ? ParseCounter(fields[4], "halfmove") : 0;
        var fullmove = fields.Length >= 6 ? ParseCounter(fields[5], "fullmove") : 1;
        if (fullmove < 1)
        {
            throw new FenFormatException("Số thứ tự nước đi phải từ 1 trở lên.");
        }

        board.SetCounters(side, halfmove, fullmove);
        ValidatePosition(board);
        return board;
    }

    /// <summary>Ghi Board ra FEN đủ 6 trường.</summary>
    public static string ToFen(Board board)
    {
        ArgumentNullException.ThrowIfNull(board);
        var sb = new StringBuilder();
        for (var y = Square.Ranks - 1; y >= 0; y--)
        {
            var empty = 0;
            for (var x = 0; x < Square.Files; x++)
            {
                var p = board[x, y];
                if (p is null)
                {
                    empty++;
                    continue;
                }

                if (empty > 0)
                {
                    sb.Append(empty);
                    empty = 0;
                }

                sb.Append(ToFenChar(p));
            }

            if (empty > 0)
            {
                sb.Append(empty);
            }

            if (y > 0)
            {
                sb.Append('/');
            }
        }

        sb.Append(board.SideToMove == Side.Red ? " w" : " b");
        sb.Append(" - - ").Append(board.HalfmoveClock).Append(' ').Append(board.FullmoveNumber);
        return sb.ToString();
    }

    /// <summary>Thử đọc FEN, trả về false nếu chuỗi sai.</summary>
    public static bool TryFromFen(string fen, out Board? board)
    {
        try
        {
            board = FromFen(fen);
            return true;
        }
        catch (FenFormatException)
        {
            board = null;
            return false;
        }
    }

    /// <summary>Ký tự FEN của một quân.</summary>
    public static char ToFenChar(Piece piece)
    {
        var c = piece.Type switch
        {
            PieceType.General => 'k',
            PieceType.Advisor => 'a',
            PieceType.Elephant => 'b',
            PieceType.Horse => 'n',
            PieceType.Chariot => 'r',
            PieceType.Cannon => 'c',
            PieceType.Soldier => 'p',
            _ => throw new ArgumentOutOfRangeException(nameof(piece))
        };
        return piece.Side == Side.Red ? char.ToUpperInvariant(c) : c;
    }

    /// <summary>Quân tương ứng ký tự FEN (null nếu ký tự không hợp lệ).</summary>
    public static Piece? FromFenChar(char ch)
    {
        var side = char.IsUpper(ch) ? Side.Red : Side.Black;
        PieceType? type = char.ToLowerInvariant(ch) switch
        {
            'k' => PieceType.General,
            'a' => PieceType.Advisor,
            'b' or 'e' => PieceType.Elephant,
            'n' or 'h' => PieceType.Horse,
            'r' => PieceType.Chariot,
            'c' => PieceType.Cannon,
            'p' => PieceType.Soldier,
            _ => null
        };
        return type is null ? null : new Piece(type.Value, side);
    }

    private static int ParseCounter(string text, string name)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            throw new FenFormatException($"Trường {name} không phải số nguyên không âm: '{text}'.");
        }

        return value;
    }

    /// <summary>Kiểm tra thế cờ hợp lý: mỗi bên đúng 1 Tướng trong cung, số quân không vượt chuẩn.</summary>
    private static void ValidatePosition(Board board)
    {
        var counts = new Dictionary<(Side, PieceType), int>();
        foreach (var (square, piece) in board.Pieces())
        {
            var key = (piece.Side, piece.Type);
            counts[key] = counts.GetValueOrDefault(key) + 1;

            if (piece.Type == PieceType.General && !RuleEngine.IsInPalace(square, piece.Side))
            {
                throw new FenFormatException($"Tướng {piece.Side} ở {square} nằm ngoài cung.");
            }
        }

        foreach (var side in new[] { Side.Red, Side.Black })
        {
            if (counts.GetValueOrDefault((side, PieceType.General)) != 1)
            {
                throw new FenFormatException($"Bên {side} phải có đúng 1 Tướng.");
            }

            CheckMax(side, PieceType.Advisor, 2);
            CheckMax(side, PieceType.Elephant, 2);
            CheckMax(side, PieceType.Horse, 2);
            CheckMax(side, PieceType.Chariot, 2);
            CheckMax(side, PieceType.Cannon, 2);
            CheckMax(side, PieceType.Soldier, 5);
        }

        void CheckMax(Side side, PieceType type, int max)
        {
            if (counts.GetValueOrDefault((side, type)) > max)
            {
                throw new FenFormatException($"Bên {side} có quá {max} quân {type}.");
            }
        }
    }
}
