namespace CoTuong.Api.Dtos;

// Tọa độ trong các DTO này: Row 0..9 (hàng 1..10 trong tài liệu, Đỏ ở Row 0), Col 0..8

public class MoveRequest
{
    public int FromRow { get; set; }
    public int FromCol { get; set; }
    public int ToRow { get; set; }
    public int ToCol { get; set; }
}

public class LastMoveResponse
{
    public int FromRow { get; set; }
    public int FromCol { get; set; }
    public int ToRow { get; set; }
    public int ToCol { get; set; }
    public string Piece { get; set; } = "";
    public string? Captured { get; set; }
}

/// <summary>Toàn bộ trạng thái ván của một phòng; client chỉ cần gói này là vẽ lại được bàn cờ.</summary>
public class GameStateResponse
{
    public string RoomCode { get; set; } = "";

    /// <summary>Ma trận 10 x 9, Board[row][col]: chữ cái FEN (hoa = Đỏ, thường = Đen), "." là giao điểm trống.</summary>
    public string[][] Board { get; set; } = Array.Empty<string[]>();

    /// <summary>Phe tới lượt: RED hoặc BLACK.</summary>
    public string Turn { get; set; } = "";

    /// <summary>Số nước đã đi. Client bỏ qua gói có số nhỏ hơn hoặc bằng số đang có.</summary>
    public int MoveNumber { get; set; }

    /// <summary>Tướng của phe tới lượt có đang bị chiếu không.</summary>
    public bool IsCheck { get; set; }

    public LastMoveResponse? LastMove { get; set; }
}

public class JoinGameResponse
{
    /// <summary>Phe của người vừa vào: RED hoặc BLACK.</summary>
    public string Color { get; set; } = "";
    public GameStateResponse State { get; set; } = new();
}
