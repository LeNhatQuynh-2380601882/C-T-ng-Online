namespace CoTuong.Engine.Tests;

public class SoldierRulesTests
{
    private static Board Empty() => new Board();

    private static void Place(Board board, int row, int col, PieceType type, PieceColor color)
        => board.SetPiece(row, col, new Piece(type, color));

    // So sánh tập ô đích, không phụ thuộc thứ tự sinh nước
    private static void AssertTargets(List<Move> moves, params (int row, int col)[] expected)
        => Assert.Equal(
            expected.OrderBy(t => t.row).ThenBy(t => t.col),
            moves.Select(m => (row: m.To.Row, col: m.To.Col)).OrderBy(t => t.row).ThenBy(t => t.col));

    private static Board WithSoldier(int row, int col, PieceColor color)
    {
        var b = Empty();
        Place(b, row, col, PieceType.Soldier, color);
        return b;
    }

    [Fact]
    public void Red_BeforeRiver_OnlyForward()
    {
        var b = WithSoldier(3, 4, PieceColor.Red);
        AssertTargets(SoldierRules.GenerateMoves(b, 3, 4), (4, 4));
    }

    [Fact]
    public void Red_AfterRiver_ForwardAndSideways()
    {
        var b = WithSoldier(6, 4, PieceColor.Red);
        AssertTargets(SoldierRules.GenerateMoves(b, 6, 4), (7, 4), (6, 3), (6, 5));
    }

    [Fact]
    public void Black_BeforeRiver_OnlyForward()
    {
        var b = WithSoldier(6, 4, PieceColor.Black);
        AssertTargets(SoldierRules.GenerateMoves(b, 6, 4), (5, 4));
    }

    [Fact]
    public void Black_AfterRiver_ForwardAndSideways()
    {
        var b = WithSoldier(3, 4, PieceColor.Black);
        AssertTargets(SoldierRules.GenerateMoves(b, 3, 4), (2, 4), (3, 3), (3, 5));
    }

    // Hai hàng sát sông: kiểm tra đúng ranh giới qua sông của cả hai phe
    [Theory]
    [InlineData(PieceColor.Red, 4, 1)]
    [InlineData(PieceColor.Red, 5, 3)]
    [InlineData(PieceColor.Black, 5, 1)]
    [InlineData(PieceColor.Black, 4, 3)]
    public void RiverBoundary_DecidesSidewaysMoves(PieceColor color, int row, int expectedCount)
    {
        var b = WithSoldier(row, 4, color);
        Assert.Equal(expectedCount, SoldierRules.GenerateMoves(b, row, 4).Count);
    }

    [Fact]
    public void LeftEdge_NoLeftMove()
    {
        var b = WithSoldier(6, 0, PieceColor.Red);
        AssertTargets(SoldierRules.GenerateMoves(b, 6, 0), (7, 0), (6, 1));
    }

    [Fact]
    public void RightEdge_NoRightMove()
    {
        var b = WithSoldier(6, 8, PieceColor.Red);
        AssertTargets(SoldierRules.GenerateMoves(b, 6, 8), (7, 8), (6, 7));
    }

    [Fact]
    public void Red_OnLastRow_OnlySideways()
    {
        var b = WithSoldier(9, 4, PieceColor.Red);
        AssertTargets(SoldierRules.GenerateMoves(b, 9, 4), (9, 3), (9, 5));
    }

    [Fact]
    public void Black_OnLastRow_OnlySideways()
    {
        var b = WithSoldier(0, 4, PieceColor.Black);
        AssertTargets(SoldierRules.GenerateMoves(b, 0, 4), (0, 3), (0, 5));
    }

    [Fact]
    public void CannotCaptureOwnPiece()
    {
        var b = WithSoldier(6, 4, PieceColor.Red);
        Place(b, 7, 4, PieceType.Horse, PieceColor.Red);
        AssertTargets(SoldierRules.GenerateMoves(b, 6, 4), (6, 3), (6, 5));
    }

    [Theory]
    [InlineData(7, 4)] // ăn thẳng
    [InlineData(6, 3)] // ăn ngang trái
    [InlineData(6, 5)] // ăn ngang phải
    public void CapturesEnemyPiece(int targetRow, int targetCol)
    {
        var b = WithSoldier(6, 4, PieceColor.Red);
        Place(b, targetRow, targetCol, PieceType.Horse, PieceColor.Black);

        var move = Assert.Single(
            SoldierRules.GenerateMoves(b, 6, 4),
            m => m.To.Row == targetRow && m.To.Col == targetCol);
        Assert.Equal(PieceType.Horse, move.Captured!.Type);
    }

    [Fact]
    public void EmptyOrNonSoldierSquare_NoMoves()
    {
        var b = Empty();
        Place(b, 0, 0, PieceType.Chariot, PieceColor.Red);

        Assert.Empty(SoldierRules.GenerateMoves(b, 4, 4));
        Assert.Empty(SoldierRules.GenerateMoves(b, 0, 0));
    }

    [Fact]
    public void MoveThatExposesGeneral_IsFilteredByMoveRules()
    {
        var b = WithSoldier(5, 4, PieceColor.Red);
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 4, PieceType.Chariot, PieceColor.Black);

        // Đi ngang sẽ mở đường cho Xe Đen, chỉ còn nước tiến trên cùng cột
        AssertTargets(MoveRules.GenerateMoves(b, 5, 4), (6, 4));
    }

    [Theory]
    [InlineData(3, 0, 4)]
    [InlineData(6, 0, 5)]
    public void InitialBoard_SoldierHasOneForwardMove(int row, int col, int targetRow)
    {
        var b = BoardLayout.CreateInitial();
        AssertTargets(MoveRules.GenerateMoves(b, row, col), (targetRow, col));
    }
}