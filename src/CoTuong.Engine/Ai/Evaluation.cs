namespace CoTuong.Engine;

/// <summary>
/// Hàm đánh giá: giá trị quân cộng bảng điểm vị trí (Piece-Square Tables).
/// Bảng viết theo góc nhìn Đỏ, chỉ số [y, x] với y = 0 là hàng cuối phía Đỏ; quân Đen lấy đối xứng y' = 9 - y.
/// </summary>
public static class Evaluation
{
    /// <summary>Điểm chiếu bí (lớn hơn mọi tổng giá trị quân).</summary>
    public const int MateScore = 100_000;

    /// <summary>Điểm cộng thêm khi Tốt đã qua sông (Tốt 100 → 200 theo AC CT-56).</summary>
    public const int SoldierCrossedRiverBonus = 100;

    /// <summary>
    /// Giá trị quân cơ bản theo AC CT-56: Xe 900, Pháo 450, Mã 400, Tượng 200, Sĩ 200, Tốt 100 (qua sông 200).
    /// Tướng "vô cực": mất Tướng = chiếu bí (MateScore); ở đây chỉ để một số lớn cho việc sắp xếp nước đi,
    /// không ảnh hưởng tổng điểm vì hai bên luôn còn Tướng.
    /// </summary>
    public static int PieceValue(PieceType type) => type switch
    {
        PieceType.General => 10_000,
        PieceType.Chariot => 900,
        PieceType.Cannon => 450,
        PieceType.Horse => 400,
        PieceType.Advisor => 200,
        PieceType.Elephant => 200,
        PieceType.Soldier => 100,
        _ => 0
    };

    private static readonly int[,] GeneralTable =
    {
        { 0, 0, 0,  0,  4,  0, 0, 0, 0 },
        { 0, 0, 0, -4, -2, -4, 0, 0, 0 },
        { 0, 0, 0, -8, -6, -8, 0, 0, 0 },
        { 0, 0, 0,  0,  0,  0, 0, 0, 0 },
        { 0, 0, 0,  0,  0,  0, 0, 0, 0 },
        { 0, 0, 0,  0,  0,  0, 0, 0, 0 },
        { 0, 0, 0,  0,  0,  0, 0, 0, 0 },
        { 0, 0, 0,  0,  0,  0, 0, 0, 0 },
        { 0, 0, 0,  0,  0,  0, 0, 0, 0 },
        { 0, 0, 0,  0,  0,  0, 0, 0, 0 },
    };

    private static readonly int[,] AdvisorTable =
    {
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 3, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
    };

    private static readonly int[,] ElephantTable =
    {
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
        { -2, 0, 0, 0, 3, 0, 0, 0, -2 },
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
        {  0, 0, 0, 0, 0, 0, 0, 0,  0 },
    };

    private static readonly int[,] HorseTable =
    {
        { 0, -4,  0,  0,  0,  0,  0, -4, 0 },
        { 0,  2,  4,  4, -2,  4,  4,  2, 0 },
        { 4,  2,  8,  8,  4,  8,  8,  2, 4 },
        { 2,  6,  8,  6, 10,  6,  8,  6, 2 },
        { 4, 12, 16, 14, 12, 14, 16, 12, 4 },
        { 6, 16, 14, 18, 16, 18, 14, 16, 6 },
        { 8, 24, 18, 24, 20, 24, 18, 24, 8 },
        { 12, 14, 16, 20, 18, 20, 16, 14, 12 },
        { 4, 10, 28, 16,  8, 16, 28, 10, 4 },
        { 4,  8, 16, 12,  4, 12, 16,  8, 4 },
    };

    private static readonly int[,] ChariotTable =
    {
        { -2, 10,  6, 14, 12, 14,  6, 10, -2 },
        {  8,  4,  8, 16,  8, 16,  8,  4,  8 },
        {  4,  8,  6, 14, 12, 14,  6,  8,  4 },
        {  6, 10,  8, 14, 14, 14,  8, 10,  6 },
        { 12, 16, 14, 20, 20, 20, 14, 16, 12 },
        { 12, 14, 12, 18, 18, 18, 12, 14, 12 },
        { 12, 18, 16, 22, 22, 22, 16, 18, 12 },
        { 12, 12, 12, 18, 18, 18, 12, 12, 12 },
        { 16, 20, 18, 24, 26, 24, 18, 20, 16 },
        { 14, 14, 12, 18, 16, 18, 12, 14, 14 },
    };

    private static readonly int[,] CannonTable =
    {
        {  0, 0,  2,   6,   6,   6,  2, 0,  0 },
        {  0, 2,  4,   6,   6,   6,  4, 2,  0 },
        {  4, 0,  8,   6,  10,   6,  8, 0,  4 },
        {  0, 0,  0,   2,   4,   2,  0, 0,  0 },
        { -2, 0,  4,   2,   6,   2,  4, 0, -2 },
        {  0, 0,  0,   2,   8,   2,  0, 0,  0 },
        {  0, 0, -2,   4,  10,   4, -2, 0,  0 },
        {  2, 2,  0, -10,  -8, -10,  0, 2,  2 },
        {  2, 2,  0,  -4, -14,  -4,  0, 2,  2 },
        {  6, 4,  0, -10, -12, -10,  0, 4,  6 },
    };

    // Tốt: phần thưởng qua sông (+100) tính riêng ở PositionBonus; bảng này chỉ còn chênh lệch vị trí,
    // gần cung đối phương cao nhất, hàng đáy đối phương thấp (Tốt hết đường tiến).
    private static readonly int[,] SoldierTable =
    {
        {  0,   0,  0,  0,  0,  0,  0,   0,  0 },
        {  0,   0,  0,  0,  0,  0,  0,   0,  0 },
        {  0,   0,  0,  0,  0,  0,  0,   0,  0 },
        {  0,   0, -2,  0,  4,  0, -2,   0,  0 },
        {  2,   0,  8,  0,  8,  0,  8,   0,  2 },
        {  0,   4, 10, 15, 20, 15, 10,   4,  0 },
        { 10,  20, 30, 36, 40, 36, 30,  20, 10 },
        { 14,  26, 40, 56, 70, 56, 40,  26, 14 },
        { 18,  36, 50, 70, 90, 70, 50,  36, 18 },
        { -10, -6,  0,  6, 10,  6,  0,  -6, -10 },
    };

    /// <summary>Điểm vị trí của quân tại ô.</summary>
    public static int PositionBonus(Piece piece, Square square)
    {
        var y = piece.Side == Side.Red ? square.Y : Square.Ranks - 1 - square.Y;
        var x = square.X;
        var table = piece.Type switch
        {
            PieceType.General => GeneralTable,
            PieceType.Advisor => AdvisorTable,
            PieceType.Elephant => ElephantTable,
            PieceType.Horse => HorseTable,
            PieceType.Chariot => ChariotTable,
            PieceType.Cannon => CannonTable,
            PieceType.Soldier => SoldierTable,
            _ => throw new ArgumentOutOfRangeException(nameof(piece))
        };
        var bonus = table[y, x];
        if (piece.Type == PieceType.Soldier && y >= Square.Ranks / 2)
        {
            bonus += SoldierCrossedRiverBonus; // hàng 5..9 theo góc nhìn bên mình = đã qua sông
        }

        return bonus;
    }

    /// <summary>Đánh giá thế cờ theo góc nhìn bên Đỏ (dương = Đỏ lợi).</summary>
    public static int EvaluateForRed(Board board)
    {
        var score = 0;
        for (var i = 0; i < Square.Files * Square.Ranks; i++)
        {
            if (board.GetUnchecked(i) is not { } piece)
            {
                continue;
            }

            var value = PieceValue(piece.Type) + PositionBonus(piece, Square.FromIndex(i));
            score += piece.Side == Side.Red ? value : -value;
        }

        return score;
    }

    /// <summary>Đánh giá theo góc nhìn bên đang tới lượt (dùng cho negamax).</summary>
    public static int EvaluateForSideToMove(Board board)
    {
        var s = EvaluateForRed(board);
        return board.SideToMove == Side.Red ? s : -s;
    }
}
