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

    // ===== SPAC-37: không để Tướng mình bị chiếu sau nước đi =====
    // Đỏ ở hàng 0..4, Đen ở hàng 5..9 (theo SPAC-19)

    [Theory]
    [InlineData(PieceColor.Red, PieceColor.Black, 0, 2, 7)]
    [InlineData(PieceColor.Black, PieceColor.Red, 9, 7, 2)]
    public void Cannon_PinnedOnColumn_OnlyMovesAlongPinLine(
        PieceColor mine, PieceColor enemy, int generalRow, int cannonRow, int enemyRow)
    {
        var b = Empty();
        Place(b, generalRow, 4, PieceType.General, mine);
        Place(b, cannonRow, 4, PieceType.Cannon, mine);
        Place(b, enemyRow, 4, PieceType.Chariot, enemy);
        var m = CannonRules.GenerateMoves(b, cannonRow, 4);
        Assert.NotEmpty(m);
        Assert.DoesNotContain(m, x => x.To.Col != 4);                   // rời cột là Tướng bị chiếu
        Assert.DoesNotContain(m, x => x.To.Row == enemyRow);            // không có ngòi nên không ăn được
    }

    [Fact]
    public void Cannon_CannotExposeFacingGenerals_EvenByCapture()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 4, PieceType.General, PieceColor.Black);
        Place(b, 5, 4, PieceType.Cannon, PieceColor.Red);
        Place(b, 5, 6, PieceType.Soldier, PieceColor.Red);
        Place(b, 5, 8, PieceType.Horse, PieceColor.Black);
        Assert.False(CannonRules.IsValidMove(b, 5, 4, 5, 8)); // ăn quân nhưng lộ mặt Tướng
        Assert.True(CannonRules.IsValidMove(b, 5, 4, 7, 4));  // vẫn chắn giữa hai Tướng
    }

    [Fact]
    public void Cannon_WhenInCheck_CanBlockOrCaptureOverScreen()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 6, 4, PieceType.Chariot, PieceColor.Black); // đang chiếu
        Place(b, 3, 0, PieceType.Cannon, PieceColor.Red);
        var only = Assert.Single(CannonRules.GenerateMoves(b, 3, 0)); // chỉ còn nước chắn
        Assert.Equal(3, only.To.Row);
        Assert.Equal(4, only.To.Col);

        Place(b, 6, 0, PieceType.Cannon, PieceColor.Red);
        Place(b, 6, 2, PieceType.Soldier, PieceColor.Red);    // ngòi
        Assert.True(CannonRules.IsValidMove(b, 6, 0, 6, 4));  // ăn quân đang chiếu
        Assert.False(CannonRules.IsValidMove(b, 6, 0, 5, 0)); // không gỡ được chiếu
    }

    [Fact]
    public void Cannon_MustLeave_WhenItIsTheScreen()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 4, 4, PieceType.Cannon, PieceColor.Red);     // đang làm ngòi cho Pháo địch
        Place(b, 8, 4, PieceType.Cannon, PieceColor.Black);   // đang chiếu qua ngòi
        Assert.True(CannonRules.IsValidMove(b, 4, 4, 4, 0));  // rời cột, Pháo địch hết ngòi
        Assert.False(CannonRules.IsValidMove(b, 4, 4, 5, 4)); // vẫn là ngòi
    }

    [Fact]
    public void Cannon_CannotUnblockHorseLeg()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 2, 3, PieceType.Horse, PieceColor.Black);
        Place(b, 1, 3, PieceType.Cannon, PieceColor.Red);     // đang cản chân Mã
        Assert.Empty(CannonRules.GenerateMoves(b, 1, 3));     // đi đâu cũng mở chân Mã
    }

    [Fact]
    public void Cannon_PinnedEnemyCannon_StillGivesCheck()
    {
        var b = Empty();
        Place(b, 1, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 0, PieceType.Cannon, PieceColor.Red);
        Place(b, 9, 3, PieceType.General, PieceColor.Black);
        Place(b, 0, 3, PieceType.Chariot, PieceColor.Red);    // ghim Pháo Đen vào Tướng Đen
        Place(b, 1, 3, PieceType.Cannon, PieceColor.Black);
        // Pháo Đen sát Tướng, không có ngòi: chưa chiếu, Pháo Đỏ đi tự do
        Assert.True(CannonRules.IsValidMove(b, 9, 0, 8, 0));

        // Đổi thế: Tướng Đỏ sang cột 5, quân ở (1, 4) làm ngòi cho Pháo Đen đang bị ghim
        Place(b, 1, 4, PieceType.Advisor, PieceColor.Red);
        Place(b, 1, 5, PieceType.General, PieceColor.Red);
        Assert.False(CannonRules.IsValidMove(b, 9, 0, 8, 0)); // Pháo Đen bị ghim vẫn đang chiếu
    }

    [Fact]
    public void Cannon_GenerateMoves_DoesNotChangeBoard()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 2, 4, PieceType.Cannon, PieceColor.Red);
        Place(b, 7, 4, PieceType.Chariot, PieceColor.Black);
        CannonRules.GenerateMoves(b, 2, 4);
        Assert.Equal(PieceType.Cannon, b.GetPiece(2, 4)!.Type);
        Assert.Equal(PieceType.General, b.GetPiece(0, 4)!.Type);
        Assert.Equal(PieceType.Chariot, b.GetPiece(7, 4)!.Type);
        Assert.Null(b.GetPiece(2, 5));
    }
}
