namespace CoTuong.Api.Dtos;

// SPAC-44: ván đã lưu và lịch sử đấu. Tọa độ: Row 0..9, Col 0..8

public class SaveGameRequest
{
    public string Name { get; set; } = "";
    public string Fen { get; set; } = "";

    /// <summary>Thế cờ trước nước đi đầu tiên; bỏ trống thì hiểu là thế khai cuộc.</summary>
    public string? InitialFen { get; set; }

    public List<MoveRecord>? Moves { get; set; }
    public int? RedTimeRemainingMs { get; set; }
    public int? BlackTimeRemainingMs { get; set; }
}

public class MoveRecord
{
    public int FromRow { get; set; }
    public int FromCol { get; set; }
    public int ToRow { get; set; }
    public int ToCol { get; set; }
    public string Piece { get; set; } = "";
    public string? Captured { get; set; }
}

public class SavedGameSummaryResponse
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Fen { get; set; } = "";
    public int MoveCount { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public class SavedGameDetailResponse
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Fen { get; set; } = "";
    public string InitialFen { get; set; } = "";
    public List<MoveRecord> Moves { get; set; } = new();
    public int? RedTimeRemainingMs { get; set; }
    public int? BlackTimeRemainingMs { get; set; }
    public string Status { get; set; } = "";
    public string? Result { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class GameHistoryResponse
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Result { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int MoveCount { get; set; }
}
