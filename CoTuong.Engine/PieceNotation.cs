namespace CoTuong.Engine;

/// <summary>Tên và ký hiệu của quân cờ theo bảng trong SPAC-21.</summary>
public static class PieceNotation
{
    /// <summary>Tên tiếng Việt, ví dụ "Tướng".</summary>
    public static string Name(PieceType type) => type switch
    {
        PieceType.General => "Tướng",
        PieceType.Advisor => "Sĩ",
        PieceType.Elephant => "Tượng",
        PieceType.Horse => "Mã",
        PieceType.Chariot => "Xe",
        PieceType.Cannon => "Pháo",
        PieceType.Soldier => "Tốt",
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    /// <summary>Chữ Hán in trên quân cờ; Đỏ và Đen dùng chữ khác nhau ở một số quân.</summary>
    public static string Symbol(Piece piece)
    {
        bool red = piece.Color == PieceColor.Red;
        return piece.Type switch
        {
            PieceType.General => red ? "帥" : "將",
            PieceType.Advisor => red ? "仕" : "士",
            PieceType.Elephant => red ? "相" : "象",
            PieceType.Horse => "馬",
            PieceType.Chariot => "車",
            PieceType.Cannon => red ? "炮" : "砲",
            PieceType.Soldier => red ? "兵" : "卒",
            _ => throw new ArgumentOutOfRangeException(nameof(piece))
        };
    }

    /// <summary>Một chữ cái theo chuẩn FEN: chữ hoa là quân Đỏ, chữ thường là quân Đen.</summary>
    public static char Letter(Piece piece)
    {
        char letter = piece.Type switch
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
        return piece.Color == PieceColor.Red ? letter : char.ToLowerInvariant(letter);
    }
}
