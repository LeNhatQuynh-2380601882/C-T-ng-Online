using static CoTuong.Engine.Tests.T;

namespace CoTuong.Engine.Tests;

public class FenParserTests
{
    [Fact]
    public void StartFen_RoundTrip_GivesSameString()
    {
        var board = FenParser.FromFen(FenParser.StartFen);
        Assert.Equal(FenParser.StartFen, FenParser.ToFen(board));
    }

    [Fact]
    public void StartFen_PlacesPiecesWithRedOnRowZero()
    {
        var b = Board.Initial();
        Assert.Equal(new Piece(PieceType.Chariot, Side.Red), b[0, 0]);
        Assert.Equal(new Piece(PieceType.General, Side.Red), b[4, 0]);
        Assert.Equal(new Piece(PieceType.Cannon, Side.Red), b[1, 2]);
        Assert.Equal(new Piece(PieceType.Soldier, Side.Red), b[0, 3]);
        Assert.Equal(new Piece(PieceType.General, Side.Black), b[4, 9]);
        Assert.Equal(new Piece(PieceType.Horse, Side.Black), b[7, 9]);
        Assert.Equal(new Piece(PieceType.Soldier, Side.Black), b[8, 6]);
        Assert.Null(b[4, 4]);
        Assert.Equal(Side.Red, b.SideToMove);
        Assert.Equal(32, b.Pieces().Count());
    }

    [Fact]
    public void FromFen_ReadsBlackToMoveAndCounters()
    {
        var b = FenParser.FromFen("rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C2C4/9/RNBAKABNR b - - 1 1");
        Assert.Equal(Side.Black, b.SideToMove);
        Assert.Equal(1, b.HalfmoveClock);
        Assert.Equal(1, b.FullmoveNumber);
        Assert.Equal(PieceType.Cannon, b[4, 2]!.Type);
    }

    [Fact]
    public void FromFen_AcceptsAlternativeLettersHAndE()
    {
        var b = FenParser.FromFen("rheakaehr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RHEAKAEHR w");
        Assert.Equal(FenParser.ToFen(Board.Initial()), FenParser.ToFen(b));
    }

    [Theory]
    [InlineData("")]
    [InlineData("rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9 w - - 0 1")]          // 9 hàng
    [InlineData("rnbakabnrr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1")] // hàng 10 ô
    [InlineData("rnbakabn/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1")]   // hàng 8 ô
    [InlineData("rnbakabnx/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1")]  // ký tự lạ
    [InlineData("rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR x - - 0 1")]  // lượt sai
    [InlineData("rnba1abnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1")]  // Đen thiếu Tướng
    [InlineData("4k4/9/9/9/9/9/9/9/9/K8 w - - 0 1")]                                       // Tướng ngoài cung
    [InlineData("rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - -1 1")] // số âm
    [InlineData("rnbakabnr")]
    public void FromFen_InvalidString_Throws(string fen)
    {
        Assert.Throws<FenFormatException>(() => FenParser.FromFen(fen));
    }

    [Fact]
    public void TryFromFen_ReturnsFalseForBadFen_TrueForGood()
    {
        Assert.False(FenParser.TryFromFen("abc w", out var bad));
        Assert.Null(bad);
        Assert.True(FenParser.TryFromFen(FenParser.StartFen, out var good));
        Assert.NotNull(good);
    }

    [Fact]
    public void ToFen_AfterRedAndBlackMove_UpdatesSideAndFullmove()
    {
        var b = Rules.Apply(Board.Initial(), M(7, 2, 4, 2));   // Pháo 2 bình 5
        Assert.EndsWith(" b - - 1 1", FenParser.ToFen(b));
        b = Rules.Apply(b, M(7, 9, 6, 7));                       // Mã 8 tiến 7
        Assert.Equal("rnbakab1r/9/1c4nc1/p1p1p1p1p/9/9/P1P1P1P1P/1C2C4/9/RNBAKABNR w - - 2 2", FenParser.ToFen(b));
    }

    [Fact]
    public void RuleEngine_FromFenAndToFen_DelegateToParser()
    {
        var b = Rules.FromFen(FenParser.StartFen);
        Assert.Equal(FenParser.StartFen, Rules.ToFen(b));
    }
}
