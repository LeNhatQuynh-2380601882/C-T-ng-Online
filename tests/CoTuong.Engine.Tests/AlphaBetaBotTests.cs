using System.Diagnostics;
using static CoTuong.Engine.Tests.T;

namespace CoTuong.Engine.Tests;

public class AlphaBetaBotTests
{
    private static AlphaBetaBot NewBot(int seed = 42) => new(new RuleEngine(), seed);

    [Theory]
    [InlineData(BotLevel.Easy)]
    [InlineData(BotLevel.Medium)]
    [InlineData(BotLevel.Hard)]
    public void FindBestMove_FromInitialPosition_ReturnsLegalMoveWithinTimeLimit(BotLevel level)
    {
        var board = Board.Initial();
        var limit = BotSettings.For(level).TimeLimit;
        var sw = Stopwatch.StartNew();
        var move = NewBot().FindBestMove(board, level, CancellationToken.None);
        sw.Stop();

        Assert.True(Rules.Validate(board, move).Ok, $"Nước {move} không hợp lệ");
        Assert.True(sw.Elapsed < limit + TimeSpan.FromMilliseconds(700), $"Quá giờ: {sw.Elapsed}");
    }

    [Theory]
    [InlineData(BotLevel.Easy)]
    [InlineData(BotLevel.Medium)]
    [InlineData(BotLevel.Hard)]
    public void FindBestMove_FindsWinInOne(BotLevel level)
    {
        // Đỏ thắng ngay trong 1 nước (ví dụ Xe (0,3) sang (4,3) chiếu bí).
        // Theo luật Cờ tướng, làm đối phương hết nước đi cũng là thắng nên chấp nhận cả NoLegalMoves.
        var board = Build(Side.Red, ("K", 5, 0), ("R", 3, 2), ("R", 0, 3), ("k", 4, 9));
        var move = NewBot().FindBestMove(board, level, CancellationToken.None);
        var status = Rules.GetStatus(Rules.Apply(board, move));
        Assert.Contains(status, new[] { GameStatus.Checkmate, GameStatus.NoLegalMoves });
    }

    [Theory]
    [InlineData(BotLevel.Medium)]
    [InlineData(BotLevel.Hard)]
    public void FindBestMove_CapturesHangingChariot(BotLevel level)
    {
        var board = Build(Side.Red, ("K", 3, 0), ("R", 0, 0), ("r", 0, 7), ("k", 5, 9));
        Assert.Equal(M(0, 0, 0, 7), NewBot().FindBestMove(board, level, CancellationToken.None));
    }

    [Theory]
    [InlineData(BotLevel.Easy)]
    [InlineData(BotLevel.Medium)]
    [InlineData(BotLevel.Hard)]
    public void FindBestMove_WhenInCheck_ReturnsLegalEscape(BotLevel level)
    {
        var board = Build(Side.Red, ("K", 4, 0), ("A", 3, 0), ("r", 4, 6), ("r", 2, 7), ("k", 5, 9));
        var move = NewBot().FindBestMove(board, level, CancellationToken.None);
        var after = Rules.Apply(board, move);
        Assert.False(Rules.IsInCheck(after, Side.Red));
    }

    [Theory]
    [InlineData(BotLevel.Easy)]
    [InlineData(BotLevel.Medium)]
    [InlineData(BotLevel.Hard)]
    public void FindBestMove_PreCancelledToken_ReturnsLegalMoveQuickly(BotLevel level)
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var board = Board.Initial();
        var sw = Stopwatch.StartNew();
        var move = NewBot().FindBestMove(board, level, cts.Token);
        sw.Stop();

        Assert.True(Rules.Validate(board, move).Ok);
        Assert.True(sw.ElapsedMilliseconds < 300, $"Mất {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Search_Hard_CancelledMidway_StopsEarlyAndReportsTimedOut()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var sw = Stopwatch.StartNew();
        var result = NewBot().Search(Board.Initial(), BotLevel.Hard, cts.Token);
        sw.Stop();

        Assert.True(result.TimedOut);
        Assert.True(sw.ElapsedMilliseconds < 1000, $"Mất {sw.ElapsedMilliseconds} ms");
        Assert.True(Rules.Validate(Board.Initial(), result.BestMove).Ok);
    }

    [Fact]
    public void Search_Medium_ReachesDepthThreeInSimpleEndgame()
    {
        var board = Build(Side.Red, ("K", 3, 0), ("R", 0, 0), ("P", 4, 5), ("k", 5, 9), ("a", 4, 8));
        var result = NewBot().Search(board, BotLevel.Medium, CancellationToken.None);
        Assert.Equal(3, result.DepthReached);
        Assert.False(result.TimedOut);
        Assert.True(result.Nodes > 0);
    }

    [Fact]
    public void Search_Hard_ReachesAtLeastDepthFourInSimpleEndgame()
    {
        var board = Build(Side.Red, ("K", 3, 0), ("R", 0, 0), ("P", 4, 5), ("k", 5, 9), ("a", 4, 8));
        var result = NewBot().Search(board, BotLevel.Hard, CancellationToken.None);
        Assert.True(result.DepthReached >= 4, $"Chỉ tới độ sâu {result.DepthReached}");
    }

    [Fact]
    public void FindBestMove_Easy_SameSeedGivesSameMove()
    {
        var board = Board.Initial();
        var a = NewBot(7).FindBestMove(board, BotLevel.Easy, CancellationToken.None);
        var b = NewBot(7).FindBestMove(board, BotLevel.Easy, CancellationToken.None);
        Assert.Equal(a, b);
    }

    [Fact]
    public void FindBestMove_Easy_RandomizesAmongGoodMoves()
    {
        var board = Board.Initial();
        var moves = Enumerable.Range(0, 12)
            .Select(seed => NewBot(seed).FindBestMove(board, BotLevel.Easy, CancellationToken.None))
            .ToHashSet();
        Assert.True(moves.Count > 1, "Easy phải chọn ngẫu nhiên trong các nước tốt");
        Assert.All(moves, m => Assert.True(Rules.Validate(board, m).Ok));
    }

    [Fact]
    public void FindBestMove_BlackToMove_ReturnsBlackMove()
    {
        var board = Rules.Apply(Board.Initial(), M(7, 2, 4, 2));
        var move = NewBot().FindBestMove(board, BotLevel.Medium, CancellationToken.None);
        Assert.Equal(Side.Black, board[move.From]!.Side);
        Assert.True(Rules.Validate(board, move).Ok);
    }

    [Fact]
    public void FindBestMove_NoLegalMoves_Throws()
    {
        var board = Build(Side.Red, ("K", 4, 0), ("r", 4, 6), ("r", 3, 7), ("k", 5, 9)); // Đỏ bị chiếu bí
        Assert.Throws<InvalidOperationException>(
            () => NewBot().FindBestMove(board, BotLevel.Easy, CancellationToken.None));
    }

    [Theory]
    [InlineData(BotLevel.Easy, 2, 500)]
    [InlineData(BotLevel.Medium, 3, 1500)]
    [InlineData(BotLevel.Hard, 4, 3000)]
    public void BotSettings_MatchLevelTableInCt18(BotLevel level, int depth, int ms)
    {
        var s = BotSettings.For(level);
        Assert.Equal(depth, s.Depth);
        Assert.Equal(TimeSpan.FromMilliseconds(ms), s.TimeLimit);
        Assert.Equal(level == BotLevel.Easy, s.RandomMargin > 0);
        Assert.Equal(level == BotLevel.Hard, s.DeepenWhileTimeLeft);
    }

    [Fact]
    public void Evaluation_InitialPositionIsBalanced()
    {
        Assert.Equal(0, Evaluation.EvaluateForRed(Board.Initial()));
    }

    [Fact]
    public void Evaluation_PieceSquareTablesAreMirroredForBlack()
    {
        var red = Evaluation.PositionBonus(new Piece(PieceType.Soldier, Side.Red), Sq(4, 6));
        var black = Evaluation.PositionBonus(new Piece(PieceType.Soldier, Side.Black), Sq(4, 3));
        Assert.Equal(red, black);
        Assert.True(red > Evaluation.PositionBonus(new Piece(PieceType.Soldier, Side.Red), Sq(4, 3)));
    }
}
