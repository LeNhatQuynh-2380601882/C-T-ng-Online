using Xunit;

namespace CoTuong.Engine.Tests;

public class BoardFenTests
{
    [Fact]
    public void CreateInitialBoard_Has32Pieces_AndMatchesStandardXiangqiFen()
    {
        var board = BoardFen.CreateInitialBoard();

        string fen = BoardFen.Encode(board, PieceColor.Red);

        Assert.Equal(BoardFen.InitialFen, fen);
        Assert.Equal(PieceType.General, board.GetPiece(0, 4)!.Type);
        Assert.Equal(PieceColor.Red, board.GetPiece(0, 4)!.Color);
        Assert.Equal(PieceType.General, board.GetPiece(9, 4)!.Type);
        Assert.Equal(PieceColor.Black, board.GetPiece(9, 4)!.Color);
    }

    [Fact]
    public void Decode_ThenEncode_RoundTripsAccurately()
    {
        const string midGameFen = "r1bakabnr/9/1cn4c1/p1p1p1p1p/9/9/P1P1P1P1P/1C2C4/9/RNBAKABNR b";
        var (board, turn) = BoardFen.Decode(midGameFen);

        Assert.Equal(PieceColor.Black, turn);
        Assert.Equal(midGameFen, BoardFen.Encode(board, turn));
        Assert.Equal(PieceType.Horse, board.GetPiece(7, 2)!.Type);
        Assert.Equal(PieceColor.Black, board.GetPiece(7, 2)!.Color);
    }

    [Theory]
    [InlineData("")]
    [InlineData("9/9/9/9/9/9/9/9/9/9")]
    [InlineData("9/9/9/9/9/9/9/9/9/9 z")]
    [InlineData("9/9/9/9/9/9/9/9/9 w")]
    [InlineData("9/9/9/9/9/9/9/9/9/8 w")]
    [InlineData("9/9/9/9/9/9/9/9/9/5R4 w")]
    [InlineData("9/9/9/9/9/9/9/9/9/4Q4 w")]
    public void Decode_InvalidFen_ThrowsFormatException(string invalidFen)
    {
        Assert.Throws<FormatException>(() => BoardFen.Decode(invalidFen));
    }
}
