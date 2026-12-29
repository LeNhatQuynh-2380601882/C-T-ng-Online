using System.Text;

namespace CoTuong.Engine;

/// <summary>
/// Khởi tạo bàn cờ chuẩn 32 quân (SPAC-19) và mã hóa/giải mã chuỗi FEN 9x10 (SPAC-22).
/// Quy ước tọa độ theo SPAC-19: Row = y (0..9), Col = x (0..8); Đỏ ở hàng 0..4, Đen ở hàng 5..9.
/// </summary>
public static class BoardFen
{
    public const string InitialFen = "rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w";

    private static readonly PieceType[] BackRowLayout =
    {
        PieceType.Chariot, PieceType.Horse, PieceType.Elephant, PieceType.Advisor, PieceType.General,
        PieceType.Advisor, PieceType.Elephant, PieceType.Horse, PieceType.Chariot
    };

    public static Board CreateInitialBoard()
    {
        var board = new Board();
        PlaceSide(board, PieceColor.Red);
        PlaceSide(board, PieceColor.Black);
        return board;
    }

    public static char PieceToLetter(Piece piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        char upper = piece.Type switch
        {
            PieceType.General => 'K',
            PieceType.Advisor => 'A',
            PieceType.Elephant => 'B',
            PieceType.Horse => 'N',
            PieceType.Chariot => 'R',
            PieceType.Cannon => 'C',
            PieceType.Soldier => 'P',
            _ => throw new ArgumentOutOfRangeException(nameof(piece))
        };
        return piece.Color == PieceColor.Red ? upper : char.ToLowerInvariant(upper);
    }

    public static bool TryLetterToPiece(char letter, out Piece? piece)
    {
        PieceColor color = char.IsUpper(letter) ? PieceColor.Red : PieceColor.Black;
        PieceType? type = char.ToUpperInvariant(letter) switch
        {
            'K' => PieceType.General,
            'A' => PieceType.Advisor,
            'B' => PieceType.Elephant,
            'N' => PieceType.Horse,
            'R' => PieceType.Chariot,
            'C' => PieceType.Cannon,
            'P' => PieceType.Soldier,
            _ => null
        };

        if (type is null)
        {
            piece = null;
            return false;
        }

        piece = new Piece(type.Value, color);
        return true;
    }

    public static string Encode(Board board, PieceColor turn)
    {
        ArgumentNullException.ThrowIfNull(board);

        var sb = new StringBuilder(64);
        for (int r = Board.Rows - 1; r >= 0; r--)
        {
            int emptyCount = 0;
            for (int c = 0; c < Board.Cols; c++)
            {
                var piece = board.GetPiece(r, c);
                if (piece is null)
                {
                    emptyCount++;
                }
                else
                {
                    if (emptyCount > 0)
                    {
                        sb.Append(emptyCount);
                        emptyCount = 0;
                    }
                    sb.Append(PieceToLetter(piece));
                }
            }

            if (emptyCount > 0)
                sb.Append(emptyCount);

            if (r > 0)
                sb.Append('/');
        }

        sb.Append(' ');
        sb.Append(turn == PieceColor.Red ? 'w' : 'b');
        return sb.ToString();
    }

    public static (Board Board, PieceColor Turn) Decode(string fen)
    {
        if (string.IsNullOrWhiteSpace(fen))
            throw new FormatException("Chuỗi FEN không được để trống.");

        var parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            throw new FormatException("Chuỗi FEN thiếu thông tin lượt đi.");

        PieceColor turn = parts[1].ToLowerInvariant() switch
        {
            "w" or "r" => PieceColor.Red,
            "b" => PieceColor.Black,
            _ => throw new FormatException($"Ký hiệu lượt đi '{parts[1]}' trong FEN không hợp lệ.")
        };

        var ranks = parts[0].Split('/');
        if (ranks.Length != Board.Rows)
            throw new FormatException($"Chuỗi FEN phải có đúng {Board.Rows} hàng.");

        var board = new Board();
        for (int i = 0; i < Board.Rows; i++)
        {
            int row = Board.Rows - 1 - i;
            string rank = ranks[i];
            int col = 0;

            foreach (char ch in rank)
            {
                if (ch >= '1' && ch <= '9')
                {
                    col += ch - '0';
                    if (col > Board.Cols)
                        throw new FormatException($"Hàng FEN '{rank}' vượt quá {Board.Cols} cột.");
                }
                else if (TryLetterToPiece(ch, out var piece) && piece is not null)
                {
                    if (col >= Board.Cols)
                        throw new FormatException($"Hàng FEN '{rank}' vượt quá {Board.Cols} cột.");
                    board.SetPiece(row, col, piece);
                    col++;
                }
                else
                {
                    throw new FormatException($"Ký tự '{ch}' trong chuỗi FEN không hợp lệ.");
                }
            }

            if (col != Board.Cols)
                throw new FormatException($"Hàng FEN '{rank}' không đủ {Board.Cols} cột.");
        }

        return (board, turn);
    }

    private static void PlaceSide(Board board, PieceColor color)
    {
        int RowOf(int redRow) => color == PieceColor.Red ? redRow : Board.Rows - 1 - redRow;

        for (int c = 0; c < Board.Cols; c++)
            board.SetPiece(RowOf(0), c, new Piece(BackRowLayout[c], color));

        board.SetPiece(RowOf(2), 1, new Piece(PieceType.Cannon, color));
        board.SetPiece(RowOf(2), 7, new Piece(PieceType.Cannon, color));

        for (int c = 0; c < Board.Cols; c += 2)
            board.SetPiece(RowOf(3), c, new Piece(PieceType.Soldier, color));
    }
}
