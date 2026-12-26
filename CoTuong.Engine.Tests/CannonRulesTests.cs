using Xunit;

namespace CoTuong.Engine.Tests;

public class CannonRulesTests
{
    private Board Empty() { var b = new Board(); b.Clear(); return b; }
    private void Place(Board b, int r, int c, PieceType t, PieceColor col)
        => b.SetPiece(r, c, new Piece(t, col));

    [Fact]
    public void Cannon_MovesLikeChariot_OnEmptyPath()
    {
        var b = Empty(); Place(b, 5, 4, PieceType.Cannon, PieceColor.Red);
        var m = CannonRules.GenerateMoves(b, 5, 4);
        Assert.Contains(m, x => x.To.Row == 5 && x.To.Col == 0);
        Assert.Contains(m, x => x.To.Row == 0 && x.To.Col == 4);
    }

    [Fact]
    public void Cannon_CannotCaptureWithoutScreen()
    {
        var b = Empty();
        Place(b, 5, 4, PieceType.Cannon, PieceColor.Red);
        Place(b, 5, 7, PieceType.Horse, PieceColor.Black);
        var m = CannonRules.GenerateMoves(b, 5, 4);
        // không ăn được trực tiếp
        Assert.DoesNotContain(m, x => x.To.Row == 5 && x.To.Col == 7);
    }

    [Fact]
    public void Cannon_CapturesOverScreen()
    {
        var b = Empty();
        Place(b, 5, 4, PieceType.Cannon, PieceColor.Red);
        Place(b, 5, 6, PieceType.Soldier, PieceColor.Red);   // ngòi
        Place(b, 5, 8, PieceType.Horse, PieceColor.Black);   // mục tiêu
        var m = CannonRules.GenerateMoves(b, 5, 4);
        var cap = m.First(x => x.To.Row == 5 && x.To.Col == 8);
        Assert.NotNull(cap.Captured);
    }

    [Fact]
    public void Cannon_CannotLandOnScreen()
    {
        var b = Empty();
        Place(b, 5, 4, PieceType.Cannon, PieceColor.Red);
        Place(b, 5, 6, PieceType.Horse, PieceColor.Black);
        var m = CannonRules.GenerateMoves(b, 5, 4);
        Assert.DoesNotContain(m, x => x.To.Row == 5 && x.To.Col == 6);
    }

    [Fact]
    public void Cannon_NeedExactlyOneScreen()
    {
        var b = Empty();
        Place(b, 5, 4, PieceType.Cannon, PieceColor.Red);
        Place(b, 5, 6, PieceType.Soldier, PieceColor.Red);   // ngòi 1
        Place(b, 5, 7, PieceType.Soldier, PieceColor.Red);   // ngòi 2 → chặn
        Place(b, 5, 8, PieceType.Horse, PieceColor.Black);
        var m = CannonRules.GenerateMoves(b, 5, 4);
        Assert.DoesNotContain(m, x => x.To.Row == 5 && x.To.Col == 8);
    }

    [Fact]
    public void IsValidMove_Cannon()
    {
        var b = Empty();
        Place(b, 5, 4, PieceType.Cannon, PieceColor.Red);
        Place(b, 5, 6, PieceType.Soldier, PieceColor.Red);
        Place(b, 5, 8, PieceType.Horse, PieceColor.Black);
        Assert.True(CannonRules.IsValidMove(b, 5, 4, 5, 8));
        Assert.False(CannonRules.IsValidMove(b, 5, 4, 6, 5)); // không đi chéo
    }
}