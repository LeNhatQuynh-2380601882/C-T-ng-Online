namespace CoTuong.Api.Dtos;

public class RoomBoardMoveRecord
{
    public int FromRow { get; set; }
    public int FromCol { get; set; }
    public int ToRow { get; set; }
    public int ToCol { get; set; }
    public string Piece { get; set; } = "";
    public string? Captured { get; set; }
}

public class RoomBoardStateDto
{
    public string RoomCode { get; set; } = "";
    public long RedUserId { get; set; }
    public long BlackUserId { get; set; }
    public string[][] Board { get; set; } = Array.Empty<string[]>();
    public string Fen { get; set; } = "";
    public string Turn { get; set; } = "RED";
    public int MoveNumber { get; set; }
    public RoomBoardMoveRecord? LastMove { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class RoomBoardSnapshot
{
    public string RoomCode { get; set; } = "";
    public long RedUserId { get; set; }
    public long BlackUserId { get; set; }
    public string Fen { get; set; } = "";
    public int MoveNumber { get; set; }
    public RoomBoardMoveRecord? LastMove { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
