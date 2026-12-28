using static CoTuong.Engine.Tests.T;

namespace CoTuong.Engine.Tests;

/// <summary>
/// Kiểm thử tìm kiếm tĩnh (Quiescence) ở cuối độ sâu khi bên tới lượt đang bị chiếu
/// (góp ý review PR #2): bên bị chiếu không được "đứng yên" (stand pat), phải xét mọi nước
/// thoát chiếu, và không còn nước thoát thì là chiếu bí.
/// </summary>
public class QuiescenceTests
{
    // Độ sâu 1, không tăng dần: nước của Đỏ ở gốc, thế sau đó đi thẳng vào Quiescence
    private static readonly BotSettings Depth1 = new(1, TimeSpan.FromSeconds(10), false, 1, 0);

    private static SearchResult SearchDepth1(Board board) =>
        new AlphaBetaBot(new RuleEngine(), 42).Search(board, Depth1, CancellationToken.None);

    [Fact]
    public void Depth1_RedMateInOne_ScoresAsMate()
    {
        // Xe (0,3) sang (4,3) chiếu bí: Tướng Đen không còn nước thoát
        var board = Build(Side.Red, ("K", 5, 0), ("R", 3, 2), ("R", 0, 3), ("k", 4, 9));

        var result = SearchDepth1(board);

        Assert.True(result.Score >= Evaluation.MateScore - 100, $"Điểm {result.Score} chưa phải điểm chiếu bí");
        Assert.Equal(GameStatus.Checkmate, Rules.GetStatus(Rules.Apply(board, result.BestMove)));
    }

    [Fact]
    public void Depth1_BlackMateInOne_ScoresAsMate()
    {
        // Thế đối xứng với test trên, Đen đi: Xe (8,6) sang (4,6) chiếu bí
        var board = Build(Side.Black, ("k", 3, 9), ("r", 5, 7), ("r", 8, 6), ("K", 4, 0));

        var result = SearchDepth1(board);

        Assert.True(result.Score >= Evaluation.MateScore - 100, $"Điểm {result.Score} chưa phải điểm chiếu bí");
        Assert.Equal(GameStatus.Checkmate, Rules.GetStatus(Rules.Apply(board, result.BestMove)));
    }

    [Fact]
    public void Depth1_PrefersMateOverCapture()
    {
        // Có thể ăn Tốt Đen ở (0,8), nhưng chiếu bí bằng Xe (0,3) sang (4,3) phải được chọn
        var board = Build(Side.Red, ("K", 5, 0), ("R", 3, 2), ("R", 0, 3), ("p", 0, 8), ("k", 4, 9));

        var result = SearchDepth1(board);

        Assert.Equal(M(0, 3, 4, 3), result.BestMove);
    }

    [Fact]
    public void Depth1_CheckWithQuietEscape_IsNotScoredAsMate()
    {
        // Xe chiếu ở cột 4 nhưng Tướng Đen thoát được bằng nước yên lặng sang (5,9)
        var board = Build(Side.Red, ("K", 3, 0), ("R", 0, 3), ("k", 4, 9));

        var result = SearchDepth1(board);

        Assert.True(result.Score < Evaluation.MateScore - 100, $"Điểm {result.Score} bị tính nhầm là chiếu bí");
    }
}
