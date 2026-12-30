namespace CoTuong.Engine;

/// <summary>
/// Cổng chung để hỏi nước đi của mọi quân (SPAC-21). Nơi gọi không cần biết quân nào dùng lớp luật nào.
/// Mọi nước trả về đều đã loại các nước làm Tướng phe mình bị chiếu hoặc lộ mặt.
/// </summary>
public static class MoveRules
{
    // Luật quân nào xong thì thêm một dòng vào đây.
    // Đã đủ các loại quân.
    private static readonly Dictionary<PieceType, Func<Board, int, int, List<Move>>> Generators = new()
    {
        [PieceType.General] = GeneralRules.GenerateMoves,
        [PieceType.Advisor] = AdvisorRules.GenerateMoves,
        [PieceType.Elephant] = ElephantRules.GenerateMoves,
        [PieceType.Horse] = HorseRules.GenerateMoves,
        [PieceType.Chariot] = ChariotRules.GenerateMoves,
        [PieceType.Cannon] = CannonRules.GenerateMoves,
        [PieceType.Soldier] = SoldierRules.GenerateMoves
    };

    /// <summary>Luật của loại quân này đã có trong Engine chưa.</summary>
    public static bool HasRulesFor(PieceType type) => Generators.ContainsKey(type);

    /// <summary>Các nước đi hợp lệ của quân ở (row, col). Ô trống hoặc quân chưa có luật thì trả về rỗng.</summary>
    public static List<Move> GenerateMoves(Board board, int row, int col)
    {
        var piece = board.GetPiece(row, col);
        if (piece == null || !Generators.TryGetValue(piece.Type, out var generate))
            return new List<Move>();

        return generate(board, row, col)
            .Where(m => !GeneralRules.LeavesOwnGeneralInCheck(board, m))
            .ToList();
    }

    /// <summary>Tìm nước đi hợp lệ từ (fr, fc) đến (tr, tc); không hợp lệ thì trả về null.</summary>
    public static Move? FindMove(Board board, int fr, int fc, int tr, int tc)
        => GenerateMoves(board, fr, fc).FirstOrDefault(m => m.To.Row == tr && m.To.Col == tc);

    public static bool IsValidMove(Board board, int fr, int fc, int tr, int tc)
        => FindMove(board, fr, fc, tr, tc) != null;

    /// <summary>Thực hiện nước đi trên chính bàn cờ này; quân ở ô đích (nếu có) bị ăn.</summary>
    public static void Apply(Board board, Move move)
    {
        var piece = board.GetPiece(move.From.Row, move.From.Col)
            ?? throw new InvalidOperationException("Ô xuất phát không có quân.");
        board.SetPiece(move.From.Row, move.From.Col, null);
        board.SetPiece(move.To.Row, move.To.Col, piece);
    }
}