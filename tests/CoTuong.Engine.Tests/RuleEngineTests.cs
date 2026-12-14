using static CoTuong.Engine.Tests.T;

namespace CoTuong.Engine.Tests;

public class RuleEngineTests
{
    [Fact]
    public void InitialPosition_Has44LegalMoves()
    {
        Assert.Equal(44, Rules.GetAllLegalMoves(Board.Initial()).Count);
    }

    [Theory]
    [InlineData(1, 44)]
    [InlineData(2, 1920)]
    [InlineData(3, 79666)]
    public void Perft_FromInitialPosition_MatchesKnownValues(int depth, long expected)
    {
        Assert.Equal(expected, Perft(Board.Initial(), depth));
    }

    [Fact]
    public void GetLegalMoves_ForOpponentPieceOrEmptySquare_IsEmpty()
    {
        var b = Board.Initial();
        Assert.Empty(Rules.GetLegalMoves(b, Sq(0, 9)));   // Xe Đen khi Đỏ tới lượt
        Assert.Empty(Rules.GetLegalMoves(b, Sq(4, 4)));   // ô trống
        Assert.Empty(Rules.GetLegalMoves(b, Sq(9, 9)));   // ngoài bàn
    }

    [Fact]
    public void Validate_FlyingGeneral_RejectsMoveThatExposesGenerals()
    {
        // Mã Đỏ đang chắn giữa hai Tướng cùng cột 4
        var b = Build(Side.Red, ("K", 4, 0), ("N", 4, 4), ("k", 4, 9));
        var check = Rules.Validate(b, M(4, 4, 2, 5));
        Assert.False(check.Ok);
        Assert.Equal(MoveRejectReason.GeneralsFacing, check.Reason);
        Assert.Empty(Rules.GetLegalMoves(b, Sq(4, 4)));
    }

    [Fact]
    public void Validate_GeneralCannotStepIntoFacingFile()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("k", 4, 9));
        Assert.Equal(MoveRejectReason.GeneralsFacing, Rules.Validate(b, M(3, 0, 4, 0)).Reason);
    }

    [Fact]
    public void Validate_PinnedPiece_LeavesGeneralInCheck()
    {
        // Xe Đỏ (4,1) bị Xe Đen (4,8) ghim vào Tướng (4,0)
        var b = Build(Side.Red, ("K", 4, 0), ("R", 4, 1), ("r", 4, 8), ("k", 3, 9));
        Assert.Equal(MoveRejectReason.LeavesGeneralInCheck, Rules.Validate(b, M(4, 1, 0, 1)).Reason);
        Assert.True(Rules.Validate(b, M(4, 1, 4, 8)).Ok); // ăn quân ghim thì được
        Assert.True(Rules.Validate(b, M(4, 1, 4, 5)).Ok); // đi dọc trên đường ghim cũng được
    }

    [Fact]
    public void Validate_RejectsNotYourTurn_NoPiece_OutOfBoard_IllegalShape()
    {
        var b = Board.Initial();
        Assert.Equal(MoveRejectReason.NotYourTurn, Rules.Validate(b, M(0, 9, 0, 8)).Reason);
        Assert.Equal(MoveRejectReason.NoPieceAtSource, Rules.Validate(b, M(4, 4, 4, 5)).Reason);
        Assert.Equal(MoveRejectReason.OutOfBoard, Rules.Validate(b, M(0, 0, -1, 0)).Reason);
        Assert.Equal(MoveRejectReason.IllegalPieceMove, Rules.Validate(b, M(1, 0, 1, 1)).Reason); // Mã đi thẳng
        Assert.Equal(MoveRejectReason.IllegalPieceMove, Rules.Validate(b, M(0, 0, 1, 0)).Reason); // ăn quân mình
    }

    [Fact]
    public void Apply_ReturnsNewBoardAndKeepsOriginalUnchanged()
    {
        var b = Board.Initial();
        var next = Rules.Apply(b, M(1, 2, 4, 2));
        Assert.Equal(FenParser.StartFen, FenParser.ToFen(b));
        Assert.Null(next[1, 2]);
        Assert.Equal(PieceType.Cannon, next[4, 2]!.Type);
        Assert.Equal(Side.Black, next.SideToMove);
    }

    [Fact]
    public void Apply_Capture_RemovesVictimAndResetsHalfmoveClock()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("R", 0, 0), ("r", 0, 7), ("k", 5, 9));
        b = Rules.Apply(b, M(0, 0, 0, 7));
        Assert.Equal(new Piece(PieceType.Chariot, Side.Red), b[0, 7]);
        Assert.Equal(0, b.HalfmoveClock);
        Assert.Equal(3, b.Pieces().Count());
    }

    [Fact]
    public void Apply_IllegalMove_ThrowsWithReason()
    {
        var ex = Assert.Throws<InvalidMoveException>(() => Rules.Apply(Board.Initial(), M(0, 0, 0, 5)));
        Assert.Equal(MoveRejectReason.IllegalPieceMove, ex.Check.Reason);
    }

    [Fact]
    public void GetStatus_InitialPosition_IsOngoing()
    {
        Assert.Equal(GameStatus.Ongoing, Rules.GetStatus(Board.Initial()));
    }

    [Fact]
    public void GetStatus_ChariotCheck_IsCheck()
    {
        var b = Build(Side.Red, ("K", 4, 0), ("r", 4, 5), ("k", 3, 9));
        Assert.Equal(GameStatus.Check, Rules.GetStatus(b));
        Assert.True(Rules.IsInCheck(b, Side.Red));
    }

    [Fact]
    public void IsInCheck_CannonNeedsExactlyOneScreen()
    {
        var withScreen = Build(Side.Red, ("K", 4, 0), ("P", 4, 3), ("c", 4, 6), ("k", 3, 9));
        Assert.True(Rules.IsInCheck(withScreen, Side.Red));

        var noScreen = Build(Side.Red, ("K", 4, 0), ("c", 4, 6), ("k", 3, 9));
        Assert.False(Rules.IsInCheck(noScreen, Side.Red));
    }

    [Fact]
    public void IsInCheck_HorseCheckBlockedByLeg()
    {
        var check = Build(Side.Red, ("K", 4, 0), ("n", 3, 2), ("k", 3, 9));
        Assert.True(Rules.IsInCheck(check, Side.Red));

        var blocked = Build(Side.Red, ("K", 4, 0), ("n", 3, 2), ("P", 3, 1), ("k", 3, 9));
        Assert.False(Rules.IsInCheck(blocked, Side.Red));
    }

    [Fact]
    public void IsInCheck_SoldierAttacksForwardAndSidewaysOnly()
    {
        var front = Build(Side.Red, ("K", 4, 1), ("p", 4, 2), ("k", 3, 9));
        Assert.True(Rules.IsInCheck(front, Side.Red));

        var side = Build(Side.Red, ("K", 4, 1), ("p", 3, 1), ("k", 5, 9));
        Assert.True(Rules.IsInCheck(side, Side.Red));

        var behind = Build(Side.Red, ("K", 4, 1), ("p", 4, 0), ("k", 3, 9));
        Assert.False(Rules.IsInCheck(behind, Side.Red));
    }

    [Fact]
    public void GetStatus_Checkmate()
    {
        // Xe (4,6) chiếu, Xe (3,7) khoá cột 3, Tướng Đen (5,9) khoá cột 5 bằng luật lộ mặt Tướng
        var b = Build(Side.Red, ("K", 4, 0), ("r", 4, 6), ("r", 3, 7), ("k", 5, 9));
        Assert.Equal(GameStatus.Checkmate, Rules.GetStatus(b));
        Assert.Empty(Rules.GetAllLegalMoves(b));
    }

    [Fact]
    public void GetStatus_NoLegalMovesWithoutCheck_IsNoLegalMoves()
    {
        // Đỏ không bị chiếu nhưng cả 3 ô (3,0), (5,0), (4,1) đều bị khống chế
        var b = Build(Side.Red, ("K", 4, 0), ("r", 0, 1), ("n", 2, 2), ("k", 5, 9));
        Assert.False(Rules.IsInCheck(b, Side.Red));
        Assert.Equal(GameStatus.NoLegalMoves, Rules.GetStatus(b));
    }

    [Fact]
    public void GetStatus_InCheckButCanBlock_IsCheckNotMate()
    {
        // Sĩ (3,0) chặn được bằng cách lên (4,1)
        var b = Build(Side.Red, ("K", 4, 0), ("A", 3, 0), ("r", 4, 6), ("r", 2, 7), ("k", 5, 9));
        Assert.Equal(GameStatus.Check, Rules.GetStatus(b));
        Assert.Contains(Sq(4, 1), Rules.GetLegalMoves(b, Sq(3, 0)));
    }

    [Fact]
    public void Board_IndexerOutsideBoard_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Board.Initial()[9, 0]);
    }
}
