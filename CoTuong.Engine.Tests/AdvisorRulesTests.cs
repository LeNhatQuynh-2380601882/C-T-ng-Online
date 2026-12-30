using Xunit;

namespace CoTuong.Engine.Tests;

// Mọi tọa độ trong file này theo thứ tự (row, col)
public class AdvisorRulesTests
{
    private static Board Empty() => new();

    private static void Place(Board b, int r, int c, PieceType t, PieceColor color)
        => b.SetPiece(r, c, new Piece(t, color));

    private static (int Row, int Col)[] Targets(Board b, int r, int c)
        => MoveRules.GenerateMoves(b, r, c)
            .Select(m => (m.To.Row, m.To.Col))
            .OrderBy(p => p.Row).ThenBy(p => p.Col)
            .ToArray();

    // Đủ 4 góc khi đứng ở tâm cung; không có nước đi thẳng hay ngang
    [Theory]
    [InlineData(1, PieceColor.Red)]
    [InlineData(8, PieceColor.Black)]
    public void Center_MovesToFourCorners(int row, PieceColor color)
    {
        var b = Empty();
        Place(b, row, 4, PieceType.Advisor, color);

        Assert.Equal(
            new[] { (row - 1, 3), (row - 1, 5), (row + 1, 3), (row + 1, 5) },
            Targets(b, row, 4));
    }

    // Từ góc cung chỉ quay về tâm, không đi ra ngoài cung
    [Theory]
    [InlineData(0, 3, 1, PieceColor.Red)]
    [InlineData(0, 5, 1, PieceColor.Red)]
    [InlineData(2, 3, 1, PieceColor.Red)]
    [InlineData(2, 5, 1, PieceColor.Red)]
    [InlineData(9, 3, 8, PieceColor.Black)]
    [InlineData(7, 5, 8, PieceColor.Black)]
    public void Corner_OnlyMovesToCenter(int row, int col, int centerRow, PieceColor color)
    {
        var b = Empty();
        Place(b, row, col, PieceType.Advisor, color);

        Assert.Equal(new[] { (centerRow, 4) }, Targets(b, row, col));
    }

    // Sĩ đặt sai điểm (ví dụ từ FEN tự nhập) không được đi tiếp tới điểm sai khác
    [Fact]
    public void OffPoint_NeverMovesToAnotherOffPoint()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.Advisor, PieceColor.Red);

        Assert.Empty(Targets(b, 0, 4));
    }

    [Fact]
    public void CapturesEnemy_ButNotOwnPiece()
    {
        var b = Empty();
        Place(b, 1, 4, PieceType.Advisor, PieceColor.Red);
        Place(b, 2, 3, PieceType.Horse, PieceColor.Black);
        Place(b, 0, 3, PieceType.Horse, PieceColor.Red);

        var moves = MoveRules.GenerateMoves(b, 1, 4);

        Assert.Equal(3, moves.Count);
        Assert.Equal(PieceType.Horse, MoveRules.FindMove(b, 1, 4, 2, 3)!.Captured!.Type);
        Assert.False(MoveRules.IsValidMove(b, 1, 4, 0, 3));
    }

    [Fact]
    public void BlockingAdvisor_CannotExposeGeneral()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 3, PieceType.General, PieceColor.Black);
        Place(b, 1, 4, PieceType.Advisor, PieceColor.Red);
        Place(b, 8, 4, PieceType.Chariot, PieceColor.Black);

        Assert.Empty(MoveRules.GenerateMoves(b, 1, 4));
    }

    [Fact]
    public void InCheck_OnlyBlockingMoveIsValid()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 3, PieceType.General, PieceColor.Black);
        Place(b, 0, 3, PieceType.Advisor, PieceColor.Red);
        Place(b, 8, 4, PieceType.Chariot, PieceColor.Black);

        Assert.Equal(new[] { (1, 4) }, Targets(b, 0, 3));
    }

    [Fact]
    public void Initial_MoveAndApply_UpdatesBoard()
    {
        var b = BoardLayout.CreateInitial();
        var move = Assert.Single(MoveRules.GenerateMoves(b, 0, 3));

        MoveRules.Apply(b, move);

        Assert.Null(b.GetPiece(0, 3));
        Assert.Equal(PieceType.Advisor, b.GetPiece(1, 4)!.Type);
        Assert.Equal(PieceColor.Red, b.GetPiece(1, 4)!.Color);
    }
}