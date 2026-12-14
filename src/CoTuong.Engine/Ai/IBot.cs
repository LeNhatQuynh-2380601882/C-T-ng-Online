namespace CoTuong.Engine;

/// <summary>Máy đánh cờ (CT-18 Mục 5).</summary>
public interface IBot
{
    /// <summary>
    /// Tìm nước đi tốt nhất cho bên đang tới lượt theo cấp độ.
    /// Hết giới hạn thời gian của cấp độ hoặc ct bị huỷ thì dừng và trả về nước tốt nhất đã tìm được.
    /// </summary>
    Move FindBestMove(Board board, BotLevel level, CancellationToken ct);
}
