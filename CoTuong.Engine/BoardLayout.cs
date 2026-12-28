namespace CoTuong.Engine;

/// <summary>
/// Bố cục bàn cờ (SPAC-21): 9 đường dọc x 10 đường ngang, 32 quân ở thế cờ ban đầu, sông giữa hàng 5 và hàng 6.
/// Hàng 1..10 trong tài liệu ứng với Row 0..9 trong code; Đỏ ở phía Row 0, Đen ở phía Row 9.
/// Cung Tướng xem GeneralRules.IsInPalace.
/// </summary>
public static class BoardLayout
{
    // Hàng cuối của phần sân Đỏ (hàng 5 trong tài liệu); từ Row 5 trở lên là sân Đen
    private const int RedLastRow = 4;

    private static readonly PieceType[] BackRow =
    {
        PieceType.Chariot, PieceType.Horse, PieceType.Elephant, PieceType.Advisor, PieceType.General,
        PieceType.Advisor, PieceType.Elephant, PieceType.Horse, PieceType.Chariot
    };

    /// <summary>Tạo bàn cờ mới với đủ 32 quân ở vị trí ban đầu.</summary>
    public static Board CreateInitial()
    {
        var board = new Board();
        PlaceSide(board, PieceColor.Red);
        PlaceSide(board, PieceColor.Black);
        return board;
    }

    /// <summary>Hàng row có thuộc phần sân (chưa qua sông) của phe color không.</summary>
    public static bool IsOwnSide(int row, PieceColor color)
        => color == PieceColor.Red
            ? row >= 0 && row <= RedLastRow
            : row > RedLastRow && row < Board.Rows;

    private static void PlaceSide(Board board, PieceColor color)
    {
        // Đen đối xứng với Đỏ qua sông
        int RowOf(int redRow) => color == PieceColor.Red ? redRow : Board.Rows - 1 - redRow;

        for (int c = 0; c < Board.Cols; c++)
            board.SetPiece(RowOf(0), c, new Piece(BackRow[c], color));

        board.SetPiece(RowOf(2), 1, new Piece(PieceType.Cannon, color));
        board.SetPiece(RowOf(2), 7, new Piece(PieceType.Cannon, color));

        for (int c = 0; c < Board.Cols; c += 2)
            board.SetPiece(RowOf(3), c, new Piece(PieceType.Soldier, color));
    }
}
