namespace CoTuong.Engine;

/// <summary>
/// Cấu hình tìm kiếm của một cấp độ.
/// </summary>
/// <param name="Depth">Độ sâu tìm kiếm mục tiêu (nửa nước).</param>
/// <param name="TimeLimit">Giới hạn thời gian mỗi nước.</param>
/// <param name="DeepenWhileTimeLeft">Còn thời gian thì tăng độ sâu vượt Depth (Hard).</param>
/// <param name="MaxDepth">Độ sâu trần khi tăng dần.</param>
/// <param name="RandomMargin">
/// Biên điểm để chọn ngẫu nhiên trong các nước tốt (0 = luôn chọn nước tốt nhất).
/// </param>
public sealed record BotSettings(int Depth, TimeSpan TimeLimit, bool DeepenWhileTimeLeft, int MaxDepth, int RandomMargin)
{
    /// <summary>Cấu hình chuẩn theo bảng cấp độ ở CT-18 Mục 5.</summary>
    public static BotSettings For(BotLevel level) => level switch
    {
        BotLevel.Easy => new BotSettings(2, TimeSpan.FromMilliseconds(500), false, 2, 50),
        BotLevel.Medium => new BotSettings(3, TimeSpan.FromMilliseconds(1500), false, 3, 0),
        BotLevel.Hard => new BotSettings(4, TimeSpan.FromSeconds(3), true, 8, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Cấp độ không hợp lệ.")
    };
}

/// <summary>Kết quả chi tiết một lần tìm kiếm (để log ILogger / kiểm thử).</summary>
/// <param name="BestMove">Nước được chọn.</param>
/// <param name="Score">Điểm của nước tốt nhất theo góc nhìn bên đi (dương là có lợi).</param>
/// <param name="DepthReached">Độ sâu cuối cùng tìm xong trọn vẹn.</param>
/// <param name="Nodes">Số nút đã duyệt.</param>
/// <param name="Elapsed">Thời gian đã dùng.</param>
/// <param name="TimedOut">Có bị dừng do hết giờ / huỷ không.</param>
public sealed record SearchResult(Move BestMove, int Score, int DepthReached, long Nodes, TimeSpan Elapsed, bool TimedOut);
