using Xunit;

namespace CoTuong.Engine.Tests;

public class GeneralRulesTests
{
    private Board Empty() { var b = new Board(); b.Clear(); return b; }

    private void Place(Board b, int r, int c, PieceType t, PieceColor col)
        => b.SetPiece(r, c, new Piece(t, col));

    // ===== Quy tắc 1: đi ngang hoặc dọc đúng 1 ô =====

    [Theory]
    [InlineData(PieceColor.Red, 1)]
    [InlineData(PieceColor.Black, 8)]
    public void General_CenterOfPalace_FourMoves(PieceColor color, int row)
    {
        var b = Empty(); Place(b, row, 4, PieceType.General, color);
        var m = GeneralRules.GenerateMoves(b, row, 4);
        Assert.Equal(4, m.Count);
        Assert.Contains(m, x => x.To.Row == row - 1 && x.To.Col == 4);
        Assert.Contains(m, x => x.To.Row == row + 1 && x.To.Col == 4);
        Assert.Contains(m, x => x.To.Row == row && x.To.Col == 3);
        Assert.Contains(m, x => x.To.Row == row && x.To.Col == 5);
    }

    [Fact]
    public void General_CannotMoveDiagonallyOrTwoSteps()
    {
        var b = Empty(); Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Assert.False(GeneralRules.IsValidMove(b, 0, 4, 1, 5)); // chéo
        Assert.False(GeneralRules.IsValidMove(b, 0, 4, 2, 4)); // 2 ô
        Assert.False(GeneralRules.IsValidMove(b, 0, 4, 0, 4)); // đứng yên
        Assert.True(GeneralRules.IsValidMove(b, 0, 4, 1, 4));
    }

    // ===== Quy tắc 2: không rời cung =====

    [Theory]
    [InlineData(PieceColor.Red, 0, 3)]
    [InlineData(PieceColor.Red, 0, 5)]
    [InlineData(PieceColor.Red, 2, 3)]
    [InlineData(PieceColor.Red, 2, 5)]
    [InlineData(PieceColor.Black, 7, 3)]
    [InlineData(PieceColor.Black, 7, 5)]
    [InlineData(PieceColor.Black, 9, 3)]
    [InlineData(PieceColor.Black, 9, 5)]
    public void General_PalaceCorner_TwoMovesInsidePalace(PieceColor color, int row, int col)
    {
        var b = Empty(); Place(b, row, col, PieceType.General, color);
        var m = GeneralRules.GenerateMoves(b, row, col);
        Assert.Equal(2, m.Count);
        Assert.All(m, x => Assert.True(GeneralRules.IsInPalace(x.To.Row, x.To.Col, color)));
    }

    // ===== Quy tắc 3: không lộ mặt Tướng =====

    [Fact]
    public void General_CannotFaceEnemyGeneral_OnOpenColumn()
    {
        var b = Empty();
        Place(b, 0, 3, PieceType.General, PieceColor.Red);
        Place(b, 9, 4, PieceType.General, PieceColor.Black);
        Assert.False(GeneralRules.IsValidMove(b, 0, 3, 0, 4));
        Assert.True(GeneralRules.IsValidMove(b, 0, 3, 1, 3));
    }

    [Fact]
    public void General_CanShareColumn_WhenPieceBetween()
    {
        var b = Empty();
        Place(b, 0, 3, PieceType.General, PieceColor.Red);
        Place(b, 9, 4, PieceType.General, PieceColor.Black);
        Place(b, 3, 4, PieceType.Soldier, PieceColor.Red); // quân chắn
        Assert.True(GeneralRules.IsValidMove(b, 0, 3, 0, 4));
        Assert.False(GeneralRules.IsFacingGeneral(b));
    }

    [Fact]
    public void General_CannotCaptureLastBlocker_IfThatExposesGenerals()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 4, PieceType.General, PieceColor.Black);
        Place(b, 1, 4, PieceType.Advisor, PieceColor.Black); // quân chắn duy nhất
        Assert.False(GeneralRules.IsValidMove(b, 0, 4, 1, 4)); // ăn xong thì lộ mặt
    }

    // ===== Quy tắc 4: ăn quân và ràng buộc an toàn =====

    [Fact]
    public void General_CapturesAdjacentEnemy()
    {
        var b = Empty();
        Place(b, 1, 4, PieceType.General, PieceColor.Red);
        Place(b, 1, 5, PieceType.Horse, PieceColor.Black);
        var cap = GeneralRules.GenerateMoves(b, 1, 4).First(x => x.To.Row == 1 && x.To.Col == 5);
        Assert.NotNull(cap.Captured);
        Assert.Equal(PieceType.Horse, cap.Captured!.Type);
    }

    [Fact]
    public void General_CannotLandOnFriendly()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 0, 3, PieceType.Advisor, PieceColor.Red);
        Assert.False(GeneralRules.IsValidMove(b, 0, 4, 0, 3));
    }

    [Fact]
    public void General_CannotCaptureProtectedPiece()
    {
        var b = Empty();
        Place(b, 1, 4, PieceType.General, PieceColor.Red);
        Place(b, 1, 5, PieceType.Horse, PieceColor.Black);
        Place(b, 6, 5, PieceType.Chariot, PieceColor.Black); // Xe giữ Mã
        Assert.False(GeneralRules.IsValidMove(b, 1, 4, 1, 5));
    }

    [Fact]
    public void General_CannotMoveIntoChariotLine_NorRetreatAlongIt()
    {
        var b = Empty();
        Place(b, 1, 4, PieceType.General, PieceColor.Red);
        Place(b, 5, 4, PieceType.Chariot, PieceColor.Black); // đang chiếu dọc cột 4
        Place(b, 5, 3, PieceType.Chariot, PieceColor.Black); // khóa cột 3
        var m = GeneralRules.GenerateMoves(b, 1, 4);
        Assert.Single(m); // chỉ còn chạy sang cột 5
        Assert.Equal(new Position(1, 5), m[0].To);
    }

    [Fact]
    public void General_CannotMoveIntoCannonAttack()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 3, PieceType.Cannon, PieceColor.Black);
        Assert.True(GeneralRules.IsValidMove(b, 0, 4, 0, 3));  // Pháo chưa có ngòi
        Place(b, 5, 3, PieceType.Soldier, PieceColor.Red);     // thêm ngòi
        Assert.False(GeneralRules.IsValidMove(b, 0, 4, 0, 3));
    }

    [Fact]
    public void General_CannotMoveIntoHorseAttack_UnlessLegBlocked()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 2, 2, PieceType.Horse, PieceColor.Black);     // Mã nhắm ô (0,3)
        Assert.False(GeneralRules.IsValidMove(b, 0, 4, 0, 3));
        Place(b, 1, 2, PieceType.Soldier, PieceColor.Red);     // cản chân Mã
        Assert.True(GeneralRules.IsValidMove(b, 0, 4, 0, 3));
    }

    [Theory]
    [InlineData(PieceColor.Red, 1, 2)]   // Đỏ ở (1,4), Tốt Đen ở hàng 2 tiến xuống
    [InlineData(PieceColor.Black, 8, 7)] // Đen ở (8,4), Tốt Đỏ ở hàng 7 tiến lên
    public void General_CannotMoveIntoSoldierAttack(PieceColor color, int row, int soldierRow)
    {
        var enemy = color == PieceColor.Red ? PieceColor.Black : PieceColor.Red;
        var b = Empty();
        Place(b, row, 4, PieceType.General, color);
        Place(b, soldierRow, 3, PieceType.Soldier, enemy);
        Assert.False(GeneralRules.IsValidMove(b, row, 4, row, 3));        // Tốt ăn thẳng
        Assert.False(GeneralRules.IsValidMove(b, row, 4, soldierRow, 4)); // Tốt ăn ngang
        Assert.True(GeneralRules.IsValidMove(b, row, 4, row, 5));
    }

    [Fact]
    public void General_CanStandBehindEnemySoldier()
    {
        var b = Empty();
        Place(b, 1, 4, PieceType.General, PieceColor.Red);
        Place(b, 0, 3, PieceType.Soldier, PieceColor.Black); // Tốt không ăn lùi
        Assert.True(GeneralRules.IsValidMove(b, 1, 4, 1, 3));
    }

    // ===== Khác =====

    [Fact]
    public void GenerateMoves_DoesNotChangeBoard()
    {
        var b = Empty();
        Place(b, 1, 4, PieceType.General, PieceColor.Red);
        Place(b, 1, 5, PieceType.Horse, PieceColor.Black);
        GeneralRules.GenerateMoves(b, 1, 4);
        Assert.Equal(PieceType.General, b.GetPiece(1, 4)!.Type);
        Assert.Equal(PieceType.Horse, b.GetPiece(1, 5)!.Type);
        Assert.Null(b.GetPiece(0, 4));
    }

    [Fact]
    public void GenerateMoves_EmptyForOtherPieceOrEmptySquare()
    {
        var b = Empty(); Place(b, 0, 0, PieceType.Chariot, PieceColor.Red);
        Assert.Empty(GeneralRules.GenerateMoves(b, 0, 0));
        Assert.Empty(GeneralRules.GenerateMoves(b, 5, 5));
    }
}
