using Xunit;

namespace CoTuong.Engine.Tests;

public class MoveRulesTests
{
    private static Board Empty() { var b = new Board(); b.Clear(); return b; }

    private static void Place(Board b, int r, int c, PieceType t, PieceColor col)
        => b.SetPiece(r, c, new Piece(t, col));

    // ===== Thế cờ ban đầu =====

    [Theory]
    [InlineData(0, 0, 2)]  // Xe
    [InlineData(0, 1, 2)]  // Mã
    [InlineData(0, 2, 2)]  // Tượng
    [InlineData(2, 1, 12)] // Pháo
    [InlineData(0, 4, 1)]  // Tướng
    public void Initial_MoveCount_SameForBothSides(int redRow, int col, int expected)
    {
        var b = BoardLayout.CreateInitial();
        Assert.Equal(expected, MoveRules.GenerateMoves(b, redRow, col).Count);
        Assert.Equal(expected, MoveRules.GenerateMoves(b, 9 - redRow, col).Count);
    }

    [Fact]
    public void EmptyPoint_NoMoves()
        => Assert.Empty(MoveRules.GenerateMoves(BoardLayout.CreateInitial(), 4, 4));

    // ===== Mã: đủ 8 vị trí, cản chân, ăn quân =====

    [Fact]
    public void Horse_OpenBoard_EightDestinations()
    {
        var b = Empty(); Place(b, 4, 4, PieceType.Horse, PieceColor.Red);
        var m = MoveRules.GenerateMoves(b, 4, 4);
        Assert.Equal(8, m.Count);
        Assert.Equal(8, m.Select(x => x.To).Distinct().Count());
    }

    [Fact]
    public void Horse_BlockedLeg_CannotMoveOrCaptureThatWay()
    {
        var b = Empty(); Place(b, 4, 4, PieceType.Horse, PieceColor.Red);
        Place(b, 5, 4, PieceType.Soldier, PieceColor.Black);  // cản chân hướng lên
        Place(b, 6, 5, PieceType.Chariot, PieceColor.Black);  // quân sau chân bị cản
        Place(b, 5, 6, PieceType.Cannon, PieceColor.Black);   // hướng ngang, không bị cản
        Assert.False(MoveRules.IsValidMove(b, 4, 4, 6, 5));
        Assert.False(MoveRules.IsValidMove(b, 4, 4, 6, 3));
        Assert.Equal(PieceType.Cannon, MoveRules.FindMove(b, 4, 4, 5, 6)!.Captured!.Type);
    }

    [Fact]
    public void Horse_PinnedByChariot_CannotLeaveColumn()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 3, PieceType.General, PieceColor.Black);
        Place(b, 3, 4, PieceType.Horse, PieceColor.Red);
        Place(b, 8, 4, PieceType.Chariot, PieceColor.Black);
        Assert.Empty(MoveRules.GenerateMoves(b, 3, 4));
    }

    // ===== Tượng (SPAC-34) đi qua cổng chung =====

    [Fact]
    public void Elephant_StaysOnOwnSide_AndCannotLeaveWhenPinned()
    {
        var b = Empty(); Place(b, 4, 2, PieceType.Elephant, PieceColor.Red);
        Assert.Equal(2, MoveRules.GenerateMoves(b, 4, 2).Count); // chỉ hai nước lùi, không qua sông

        b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 3, PieceType.General, PieceColor.Black);
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 8, 4, PieceType.Chariot, PieceColor.Black);
        Assert.Empty(MoveRules.GenerateMoves(b, 2, 4)); // đang che Tướng khỏi Xe Đen
    }

    // ===== Chiếu =====

    [Fact]
    public void Initial_NobodyInCheck()
    {
        var b = BoardLayout.CreateInitial();
        Assert.False(GeneralRules.IsInCheck(b, PieceColor.Red));
        Assert.False(GeneralRules.IsInCheck(b, PieceColor.Black));
    }

    [Fact]
    public void Check_OnlyMovesThatStopItAreValid()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 3, PieceType.General, PieceColor.Black);
        Place(b, 8, 4, PieceType.Chariot, PieceColor.Black);
        Place(b, 5, 0, PieceType.Chariot, PieceColor.Red);
        Assert.True(GeneralRules.IsInCheck(b, PieceColor.Red));
        Assert.False(GeneralRules.IsInCheck(b, PieceColor.Black));

        var m = MoveRules.GenerateMoves(b, 5, 0);
        Assert.Equal(new Position(5, 4), Assert.Single(m).To); // chỉ còn nước chắn
    }

    // ===== Đi quân =====

    [Fact]
    public void Apply_MovesPieceAndCaptures()
    {
        var b = BoardLayout.CreateInitial();
        var move = MoveRules.FindMove(b, 2, 1, 9, 1); // Pháo Đỏ ăn Mã Đen qua ngòi là Pháo Đen
        Assert.NotNull(move);
        Assert.Equal(PieceType.Horse, move!.Captured!.Type);

        MoveRules.Apply(b, move);
        Assert.Null(b.GetPiece(2, 1));
        Assert.Equal(PieceType.Cannon, b.GetPiece(9, 1)!.Type);
        Assert.Equal(PieceColor.Red, b.GetPiece(9, 1)!.Color);
    }

    [Fact]
    public void Apply_FromEmptyPoint_Throws()
        => Assert.Throws<InvalidOperationException>(() =>
            MoveRules.Apply(Empty(), new Move(new Position(4, 4), new Position(5, 4))));

    [Fact]
    public void GenerateMoves_DoesNotChangeBoard()
    {
        var b = BoardLayout.CreateInitial();
        for (int r = 0; r < Board.Rows; r++)
            for (int c = 0; c < Board.Cols; c++)
                MoveRules.GenerateMoves(b, r, c);

        var fresh = BoardLayout.CreateInitial();
        for (int r = 0; r < Board.Rows; r++)
            for (int c = 0; c < Board.Cols; c++)
            {
                Assert.Equal(fresh.GetPiece(r, c)?.Type, b.GetPiece(r, c)?.Type);
                Assert.Equal(fresh.GetPiece(r, c)?.Color, b.GetPiece(r, c)?.Color);
            }
    }

    // Quân chưa có luật thì không có nước nào, thay vì cho đi sai luật
    [Fact]
    public void PieceWithoutRules_HasNoMoves()
    {
        foreach (var type in Enum.GetValues<PieceType>().Where(t => !MoveRules.HasRulesFor(t)))
        {
            var b = Empty(); Place(b, 1, 4, type, PieceColor.Red);
            Assert.Empty(MoveRules.GenerateMoves(b, 1, 4));
        }
    }
}
