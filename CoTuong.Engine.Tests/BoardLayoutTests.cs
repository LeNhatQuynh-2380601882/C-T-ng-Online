using Xunit;

namespace CoTuong.Engine.Tests;

public class BoardLayoutTests
{
    private static List<(int Row, int Col, Piece Piece)> Pieces(Board b)
    {
        var list = new List<(int, int, Piece)>();
        for (int r = 0; r < Board.Rows; r++)
            for (int c = 0; c < Board.Cols; c++)
                if (b.GetPiece(r, c) is Piece p) list.Add((r, c, p));
        return list;
    }

    [Fact]
    public void Initial_Has90PointsAnd32Pieces_16EachSide()
    {
        var pieces = Pieces(BoardLayout.CreateInitial());
        Assert.Equal(90, Board.Rows * Board.Cols);
        Assert.Equal(32, pieces.Count);
        Assert.Equal(16, pieces.Count(p => p.Piece.Color == PieceColor.Red));
        Assert.Equal(16, pieces.Count(p => p.Piece.Color == PieceColor.Black));
    }

    [Theory]
    [InlineData(PieceType.General, 1)]
    [InlineData(PieceType.Advisor, 2)]
    [InlineData(PieceType.Elephant, 2)]
    [InlineData(PieceType.Horse, 2)]
    [InlineData(PieceType.Chariot, 2)]
    [InlineData(PieceType.Cannon, 2)]
    [InlineData(PieceType.Soldier, 5)]
    public void Initial_PieceCountMatchesTable(PieceType type, int perSide)
    {
        var pieces = Pieces(BoardLayout.CreateInitial());
        Assert.Equal(perSide, pieces.Count(p => p.Piece.Type == type && p.Piece.Color == PieceColor.Red));
        Assert.Equal(perSide, pieces.Count(p => p.Piece.Type == type && p.Piece.Color == PieceColor.Black));
    }

    // Chữ hoa là Đỏ, chữ thường là Đen, '.' là giao điểm trống
    [Theory]
    [InlineData(9, "rnbakabnr")]
    [InlineData(8, ".........")]
    [InlineData(7, ".c.....c.")]
    [InlineData(6, "p.p.p.p.p")]
    [InlineData(5, ".........")]
    [InlineData(4, ".........")]
    [InlineData(3, "P.P.P.P.P")]
    [InlineData(2, ".C.....C.")]
    [InlineData(1, ".........")]
    [InlineData(0, "RNBAKABNR")]
    public void Initial_EveryRowIsInPlace(int row, string expected)
    {
        var b = BoardLayout.CreateInitial();
        var actual = string.Concat(Enumerable.Range(0, Board.Cols)
            .Select(c => b.GetPiece(row, c) is Piece p ? PieceNotation.Letter(p) : '.'));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Initial_ReturnsNewBoardEachTime()
    {
        var a = BoardLayout.CreateInitial();
        var b = BoardLayout.CreateInitial();
        a.SetPiece(0, 0, null);
        Assert.NotNull(b.GetPiece(0, 0));
    }

    // Sông nằm giữa hàng 5 và hàng 6, tức là giữa Row 4 và Row 5
    [Theory]
    [InlineData(0, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(9, false)]
    public void River_SplitsTheTwoSides(int row, bool redSide)
    {
        Assert.Equal(redSide, BoardLayout.IsOwnSide(row, PieceColor.Red));
        Assert.Equal(!redSide, BoardLayout.IsOwnSide(row, PieceColor.Black));
    }

    [Fact]
    public void Palace_Has9PointsEachSide()
    {
        foreach (var color in new[] { PieceColor.Red, PieceColor.Black })
        {
            int count = 0;
            for (int r = 0; r < Board.Rows; r++)
                for (int c = 0; c < Board.Cols; c++)
                    if (GeneralRules.IsInPalace(r, c, color)) count++;
            Assert.Equal(9, count);
        }
    }

    [Theory]
    [InlineData(PieceType.General, "Tướng", "帥", "將")]
    [InlineData(PieceType.Advisor, "Sĩ", "仕", "士")]
    [InlineData(PieceType.Elephant, "Tượng", "相", "象")]
    [InlineData(PieceType.Horse, "Mã", "馬", "馬")]
    [InlineData(PieceType.Chariot, "Xe", "車", "車")]
    [InlineData(PieceType.Cannon, "Pháo", "炮", "砲")]
    [InlineData(PieceType.Soldier, "Tốt", "兵", "卒")]
    public void Notation_MatchesTable(PieceType type, string name, string red, string black)
    {
        Assert.Equal(name, PieceNotation.Name(type));
        Assert.Equal(red, PieceNotation.Symbol(new Piece(type, PieceColor.Red)));
        Assert.Equal(black, PieceNotation.Symbol(new Piece(type, PieceColor.Black)));
    }
}
