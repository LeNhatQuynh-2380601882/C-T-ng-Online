namespace CoTuong.Engine;

/// <summary>Lý do một nước đi bị từ chối (dùng cho event MoveRejected của GameHub).</summary>
public enum MoveRejectReason
{
    /// <summary>Không có lỗi, nước đi hợp lệ.</summary>
    None,

    /// <summary>Ô đi hoặc ô đến nằm ngoài bàn cờ.</summary>
    OutOfBoard,

    /// <summary>Ô xuất phát không có quân.</summary>
    NoPieceAtSource,

    /// <summary>Quân ở ô xuất phát không phải của bên đang tới lượt.</summary>
    NotYourTurn,

    /// <summary>Quân không đi được như vậy theo luật của nó (kể cả ăn quân mình, bị cản).</summary>
    IllegalPieceMove,

    /// <summary>Sau nước đi, Tướng của mình bị chiếu.</summary>
    LeavesGeneralInCheck,

    /// <summary>Sau nước đi, hai Tướng đối mặt trên cùng cột không có quân chắn (lộ mặt Tướng).</summary>
    GeneralsFacing
}

/// <summary>Kết quả kiểm tra nước đi: Ok và Reason (CT-18 Mục 5).</summary>
public readonly record struct MoveCheck(bool Ok, MoveRejectReason Reason)
{
    /// <summary>Nước đi hợp lệ.</summary>
    public static MoveCheck Valid { get; } = new(true, MoveRejectReason.None);

    /// <summary>Tạo kết quả từ chối với lý do cho trước.</summary>
    public static MoveCheck Fail(MoveRejectReason reason) => new(false, reason);
}

/// <summary>Ném ra khi gọi Apply với nước đi không hợp lệ.</summary>
public sealed class InvalidMoveException : InvalidOperationException
{
    public InvalidMoveException(Move move, MoveCheck check)
        : base($"Nước đi {move} không hợp lệ: {check.Reason}")
    {
        Move = move;
        Check = check;
    }

    /// <summary>Nước đi bị từ chối.</summary>
    public Move Move { get; }

    /// <summary>Kết quả kiểm tra kèm lý do.</summary>
    public MoveCheck Check { get; }
}

/// <summary>Ném ra khi chuỗi FEN không hợp lệ.</summary>
public sealed class FenFormatException : FormatException
{
    public FenFormatException(string message) : base(message)
    {
    }
}
