using Xunit;

namespace CoTuong.Engine.Tests;

public class HorseRulesTests
{
    private Board Empty() { var b = new Board(); b.Clear(); return b; }
    private void Place(Board b, int r, int c, PieceType t, PieceColor col)
        => b.SetPiece(r, c, new Piece(t, col));

    [Fact]
    public void Horse_Has8Moves_OnEmptyCenter()
    {
        var b = Empty(); Place(b, 5, 4, PieceType.Horse, PieceColor.Red);
        var m = HorseRules.GenerateMoves(b, 5, 4);
        Assert.Equal(8, m.Count);
        Assert.Contains(m, x => x.To.Row == 3 && x.To.Col == 3);
        Assert.Contains(m, x => x.To.Row == 7 && x.To.Col == 5);
    }

    [Fact]
    public void Horse_BlockedByLeg()
    {
        var b = Empty(); Place(b, 5, 4, PieceType.Horse, PieceColor.Red);
        Place(b, 4, 4, PieceType.Soldier, PieceColor.Red); // chân trên bị chặn
        var m = HorseRules.GenerateMoves(b, 5, 4);
        Assert.DoesNotContain(m, x => x.To.Row == 3 && x.To.Col == 3);
        Assert.DoesNotContain(m, x => x.To.Row == 3 && x.To.Col == 5);
    }

    [Fact]
    public void Horse_CapturesEnemy()
    {
        var b = Empty(); Place(b, 5, 4, PieceType.Horse, PieceColor.Red);
        Place(b, 3, 3, PieceType.Cannon, PieceColor.Black);
        var m = HorseRules.GenerateMoves(b, 5, 4);
        var cap = m.First(x => x.To.Row == 3 && x.To.Col == 3);
        Assert.NotNull(cap.Captured);
    }

    [Fact]
    public void Horse_CannotLandOnFriendly()
    {
        var b = Empty(); Place(b, 5, 4, PieceType.Horse, PieceColor.Red);
        Place(b, 7, 5, PieceType.General, PieceColor.Red);
        var m = HorseRules.GenerateMoves(b, 5, 4);
        Assert.DoesNotContain(m, x => x.To.Row == 7 && x.To.Col == 5);
    }

    [Fact]
    public void Horse_Corner_LimitedMoves()
    {
        var b = Empty(); Place(b, 0, 0, PieceType.Horse, PieceColor.Red);
        var m = HorseRules.GenerateMoves(b, 0, 0);
        Assert.Equal(2, m.Count); // chỉ (2,1) và (1,2)
    }

    [Fact]
    public void IsValidMove_TrueAndFalse()
    {
        var b = Empty(); Place(b, 5, 4, PieceType.Horse, PieceColor.Red);
        Assert.True(HorseRules.IsValidMove(b, 5, 4, 3, 3));
        Assert.False(HorseRules.IsValidMove(b, 5, 4, 5, 5)); // không phải chữ nhật
    }
}