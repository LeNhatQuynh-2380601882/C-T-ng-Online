namespace CoTuong.Engine;

/// <summary>
/// Ô trên bàn cờ theo hợp đồng SignalR (CT-18 Mục 5):
/// X là cột 0..8, Y là hàng 0..9, hàng 0 phía Đỏ.
/// </summary>
public readonly record struct Square(int X, int Y)
{
    /// <summary>Số cột của bàn cờ.</summary>
    public const int Files = 9;

    /// <summary>Số hàng của bàn cờ.</summary>
    public const int Ranks = 10;

    /// <summary>Ô có nằm trong bàn cờ 9 x 10 hay không.</summary>
    public bool IsOnBoard => X >= 0 && X < Files && Y >= 0 && Y < Ranks;

    /// <summary>Chỉ số trong mảng phẳng 90 phần tử (y * 9 + x).</summary>
    internal int Index => Y * Files + X;

    internal static Square FromIndex(int index) => new(index % Files, index / Files);

    public override string ToString() => $"({X},{Y})";
}

/// <summary>Bên cầm quân.</summary>
public enum Side
{
    Red,
    Black
}

/// <summary>7 loại quân cờ tướng.</summary>
public enum PieceType
{
    General,  // Tướng
    Advisor,  // Sĩ
    Elephant, // Tượng
    Horse,    // Mã
    Chariot,  // Xe
    Cannon,   // Pháo
    Soldier   // Tốt
}

/// <summary>Một quân cờ: loại quân và bên sở hữu.</summary>
public record Piece(PieceType Type, Side Side);

/// <summary>Một nước đi từ ô From tới ô To.</summary>
public record Move(Square From, Square To)
{
    public override string ToString() => $"{From}->{To}";
}

/// <summary>Trạng thái ván nhìn từ bên đang tới lượt.</summary>
public enum GameStatus
{
    /// <summary>Ván đang tiếp tục, bên tới lượt không bị chiếu.</summary>
    Ongoing,

    /// <summary>Bên tới lượt đang bị chiếu nhưng còn nước thoát.</summary>
    Check,

    /// <summary>Bên tới lượt bị chiếu bí, thua.</summary>
    Checkmate,

    /// <summary>
    /// Bên tới lượt không bị chiếu nhưng hết nước đi hợp lệ.
    /// Theo luật Cờ tướng bên này bị xử thua (reason Stalemate trong hợp đồng hub).
    /// </summary>
    NoLegalMoves
}

/// <summary>Cấp độ máy (CT-18 Mục 5).</summary>
public enum BotLevel
{
    Easy,
    Medium,
    Hard
}

/// <summary>Đổi bên.</summary>
public static class SideExtensions
{
    /// <summary>Trả về bên đối phương.</summary>
    public static Side Opponent(this Side side) => side == Side.Red ? Side.Black : Side.Red;
}
