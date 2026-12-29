using Xunit;

namespace CoTuong.Engine.Tests;

public class ChariotRulesTests
{
    private Board CreateEmptyBoard()
    {
        var board = new Board();
        board.Clear();
        return board;
    }

    private void Place(Board board, int r, int c, PieceType t, PieceColor color)
        => board.SetPiece(r, c, new Piece(t, color));

    [Fact]
    public void Chariot_MovesHorizontallyAndVertically_OnEmptyBoard()
    {
        var b = CreateEmptyBoard();
        Place(b, 5, 4, PieceType.Chariot, PieceColor.Red);
        var moves = ChariotRules.GenerateMoves(b, 5, 4);
        Assert.Contains(moves, m => m.To.Row == 5 && m.To.Col == 0);
        Assert.Contains(moves, m => m.To.Row == 5 && m.To.Col == 8);
        Assert.Contains(moves, m => m.To.Row == 0 && m.To.Col == 4);
        Assert.Contains(moves, m => m.To.Row == 9 && m.To.Col == 4);
    }

    [Fact]
    public void Chariot_CannotJumpOverFriendlyPiece()
    {
        var b = CreateEmptyBoard();
        Place(b, 5, 4, PieceType.Chariot, PieceColor.Red);
        Place(b, 5, 6, PieceType.Horse, PieceColor.Red);
        var moves = ChariotRules.GenerateMoves(b, 5, 4);
        Assert.Contains(moves, m => m.To.Row == 5 && m.To.Col == 5);
        Assert.DoesNotContain(moves, m => m.To.Row == 5 && m.To.Col == 6);
        Assert.DoesNotContain(moves, m => m.To.Row == 5 && m.To.Col == 7);
    }

    [Fact]
    public void Chariot_CapturesEnemy_AndStops()
    {
        var b = CreateEmptyBoard();
        Place(b, 5, 4, PieceType.Chariot, PieceColor.Red);
        Place(b, 5, 7, PieceType.Horse, PieceColor.Black);
        var moves = ChariotRules.GenerateMoves(b, 5, 4);
        var cap = moves.First(m => m.To.Row == 5 && m.To.Col == 7);
        Assert.NotNull(cap.Captured);
        Assert.Equal(PieceType.Horse, cap.Captured!.Type);
        Assert.DoesNotContain(moves, m => m.To.Row == 5 && m.To.Col == 8);
    }

    [Fact]
    public void Chariot_CannotMoveOntoFriendlyPiece()
    {
        var b = CreateEmptyBoard();
        Place(b, 5, 4, PieceType.Chariot, PieceColor.Red);
        Place(b, 5, 5, PieceType.General, PieceColor.Red);
        var moves = ChariotRules.GenerateMoves(b, 5, 4);
        Assert.DoesNotContain(moves, m => m.To.Row == 5 && m.To.Col == 5);
    }

    [Fact]
    public void IsValidMove_TrueForValid()
    {
        var b = CreateEmptyBoard();
        Place(b, 0, 0, PieceType.Chariot, PieceColor.Red);
        Assert.True(ChariotRules.IsValidMove(b, 0, 0, 0, 5));
        Assert.True(ChariotRules.IsValidMove(b, 0, 0, 5, 0));
    }

    [Fact]
    public void IsValidMove_FalseForDiagonal()
    {
        var b = CreateEmptyBoard();
        Place(b, 5, 5, PieceType.Chariot, PieceColor.Red);
        Assert.False(ChariotRules.IsValidMove(b, 5, 5, 6, 6));
    }

    [Fact]
    public void Chariot_BlockedAllFourDirections_NoMoves()
    {
        var b = CreateEmptyBoard();
        Place(b, 5, 5, PieceType.Chariot, PieceColor.Red);
        Place(b, 4, 5, PieceType.Horse, PieceColor.Red);
        Place(b, 6, 5, PieceType.Horse, PieceColor.Red);
        Place(b, 5, 4, PieceType.Horse, PieceColor.Red);
        Place(b, 5, 6, PieceType.Horse, PieceColor.Red);
        Assert.Empty(ChariotRules.GenerateMoves(b, 5, 5));
    }

    // ===== SPAC-35: không để Tướng mình bị chiếu sau nước đi =====
    // Đỏ ở hàng 0..4, Đen ở hàng 5..9 (theo SPAC-19)

    [Theory]
    [InlineData(PieceColor.Red, PieceColor.Black, 0, 2, 7)]
    [InlineData(PieceColor.Black, PieceColor.Red, 9, 7, 2)]
    public void Chariot_PinnedOnColumn_OnlyMovesAlongPinLine(
        PieceColor mine, PieceColor enemy, int generalRow, int chariotRow, int enemyRow)
    {
        var b = CreateEmptyBoard();
        Place(b, generalRow, 4, PieceType.General, mine);
        Place(b, chariotRow, 4, PieceType.Chariot, mine);
        Place(b, enemyRow, 4, PieceType.Chariot, enemy);
        var moves = ChariotRules.GenerateMoves(b, chariotRow, 4);
        Assert.NotEmpty(moves);
        Assert.DoesNotContain(moves, m => m.To.Col != 4);                   // rời cột là Tướng bị chiếu
        Assert.Contains(moves, m => m.To.Row == enemyRow && m.To.Col == 4); // ăn quân đang ghim thì được
    }

    [Fact]
    public void Chariot_CannotExposeFacingGenerals()
    {
        var b = CreateEmptyBoard();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 4, PieceType.General, PieceColor.Black);
        Place(b, 5, 4, PieceType.Chariot, PieceColor.Red);
        Assert.False(ChariotRules.IsValidMove(b, 5, 4, 5, 0)); // lộ mặt Tướng
        Assert.True(ChariotRules.IsValidMove(b, 5, 4, 7, 4));  // vẫn chắn giữa hai Tướng
    }

    [Fact]
    public void Chariot_WhenInCheck_MustBlockOrCapture()
    {
        var b = CreateEmptyBoard();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 6, 4, PieceType.Chariot, PieceColor.Black); // đang chiếu
        Place(b, 3, 0, PieceType.Chariot, PieceColor.Red);
        var moves = ChariotRules.GenerateMoves(b, 3, 0);
        var only = Assert.Single(moves);                     // chỉ còn nước chắn
        Assert.Equal(3, only.To.Row);
        Assert.Equal(4, only.To.Col);

        Place(b, 3, 0, PieceType.Soldier, PieceColor.Red);
        Place(b, 6, 0, PieceType.Chariot, PieceColor.Red);
        Assert.True(ChariotRules.IsValidMove(b, 6, 0, 6, 4)); // ăn quân đang chiếu
        Assert.False(ChariotRules.IsValidMove(b, 6, 0, 6, 3));
    }

    [Fact]
    public void Chariot_CannotUnblockHorseLeg()
    {
        var b = CreateEmptyBoard();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 2, 3, PieceType.Horse, PieceColor.Black);
        Place(b, 1, 3, PieceType.Chariot, PieceColor.Red);     // đang cản chân Mã
        Assert.False(ChariotRules.IsValidMove(b, 1, 3, 1, 0)); // mở chân Mã là bị chiếu
        Assert.True(ChariotRules.IsValidMove(b, 1, 3, 2, 3));  // ăn luôn quân Mã
    }

    [Fact]
    public void Chariot_CannotBecomeScreenForEnemyCannon()
    {
        var b = CreateEmptyBoard();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 8, 4, PieceType.Cannon, PieceColor.Black);
        Place(b, 4, 0, PieceType.Chariot, PieceColor.Red);
        Assert.False(ChariotRules.IsValidMove(b, 4, 0, 4, 4)); // tự làm ngòi cho Pháo địch
        Assert.True(ChariotRules.IsValidMove(b, 4, 0, 4, 3));
    }

    [Fact]
    public void Chariot_PinnedEnemyChariot_StillGivesCheck()
    {
        var b = CreateEmptyBoard();
        Place(b, 1, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 3, PieceType.General, PieceColor.Black);
        Place(b, 1, 3, PieceType.Chariot, PieceColor.Black);   // đang chiếu, dù bị Xe Đỏ ở (0, 3) ghim
        Place(b, 0, 3, PieceType.Chariot, PieceColor.Red);
        Place(b, 5, 0, PieceType.Chariot, PieceColor.Red);
        Assert.Empty(ChariotRules.GenerateMoves(b, 5, 0));     // không nước nào gỡ được chiếu
        Assert.True(ChariotRules.IsValidMove(b, 0, 3, 1, 3));  // phải ăn quân đang chiếu
    }

    [Fact]
    public void Chariot_GenerateMoves_DoesNotChangeBoard()
    {
        var b = CreateEmptyBoard();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 2, 4, PieceType.Chariot, PieceColor.Red);
        Place(b, 7, 4, PieceType.Chariot, PieceColor.Black);
        ChariotRules.GenerateMoves(b, 2, 4);
        Assert.Equal(PieceType.General, b.GetPiece(0, 4)!.Type);
        Assert.Equal(PieceColor.Red, b.GetPiece(2, 4)!.Color);
        Assert.Equal(PieceColor.Black, b.GetPiece(7, 4)!.Color);
        Assert.Null(b.GetPiece(2, 5));
    }
}
