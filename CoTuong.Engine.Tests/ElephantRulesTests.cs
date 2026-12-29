using Xunit;

namespace CoTuong.Engine.Tests;

public class ElephantRulesTests
{
    private static Board Empty()
    {
        var board = new Board();
        board.Clear();
        return board;
    }

    private static void Place(Board board, int r, int c, PieceType t, PieceColor color)
        => board.SetPiece(r, c, new Piece(t, color));

    // ===== 1. Di chuyển cơ bản theo hình chữ Điền (±2, ±2) =====

    [Fact]
    public void RedElephant_AtCenter2_4_Has4Moves_OnEmptyBoard()
    {
        var b = Empty();
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);

        var moves = ElephantRules.GenerateMoves(b, 2, 4);

        Assert.Equal(4, moves.Count);
        Assert.Contains(moves, m => m.To.Row == 0 && m.To.Col == 2);
        Assert.Contains(moves, m => m.To.Row == 0 && m.To.Col == 6);
        Assert.Contains(moves, m => m.To.Row == 4 && m.To.Col == 2);
        Assert.Contains(moves, m => m.To.Row == 4 && m.To.Col == 6);
        Assert.All(moves, m => Assert.Null(m.Captured));
    }

    [Fact]
    public void BlackElephant_AtCenter7_4_Has4Moves_OnEmptyBoard()
    {
        var b = Empty();
        Place(b, 7, 4, PieceType.Elephant, PieceColor.Black);

        var moves = ElephantRules.GenerateMoves(b, 7, 4);

        Assert.Equal(4, moves.Count);
        Assert.Contains(moves, m => m.To.Row == 5 && m.To.Col == 2);
        Assert.Contains(moves, m => m.To.Row == 5 && m.To.Col == 6);
        Assert.Contains(moves, m => m.To.Row == 9 && m.To.Col == 2);
        Assert.Contains(moves, m => m.To.Row == 9 && m.To.Col == 6);
    }

    [Theory]
    [InlineData(PieceColor.Red, 0, 2, 2, 0, 2, 4)]
    [InlineData(PieceColor.Red, 0, 6, 2, 4, 2, 8)]
    [InlineData(PieceColor.Red, 2, 0, 0, 2, 4, 2)]
    [InlineData(PieceColor.Red, 2, 8, 0, 6, 4, 6)]
    [InlineData(PieceColor.Black, 9, 2, 7, 0, 7, 4)]
    [InlineData(PieceColor.Black, 9, 6, 7, 4, 7, 8)]
    [InlineData(PieceColor.Black, 7, 0, 5, 2, 9, 2)]
    [InlineData(PieceColor.Black, 7, 8, 5, 6, 9, 6)]
    public void Elephant_AtBackOrSideEdge_HasExactly2Moves(
        PieceColor color, int row, int col, int r1, int c1, int r2, int c2)
    {
        var b = Empty();
        Place(b, row, col, PieceType.Elephant, color);

        var moves = ElephantRules.GenerateMoves(b, row, col);

        Assert.Equal(2, moves.Count);
        Assert.Contains(moves, m => m.To.Row == r1 && m.To.Col == c1);
        Assert.Contains(moves, m => m.To.Row == r2 && m.To.Col == c2);
    }

    [Fact]
    public void Elephant_RejectsNonDienMoves_AndInvalidSources()
    {
        var b = Empty();
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 0, 0, PieceType.Chariot, PieceColor.Red);

        Assert.False(ElephantRules.IsValidMove(b, 2, 4, 1, 3)); // chéo 1 ô (như Sĩ)
        Assert.False(ElephantRules.IsValidMove(b, 2, 4, 2, 6)); // đi ngang 2 ô
        Assert.False(ElephantRules.IsValidMove(b, 2, 4, 4, 4)); // đi dọc 2 ô
        Assert.False(ElephantRules.IsValidMove(b, 2, 4, 2, 4)); // đứng yên

        Assert.Empty(ElephantRules.GenerateMoves(b, 4, 4));     // ô trống
        Assert.Empty(ElephantRules.GenerateMoves(b, 0, 0));     // không phải quân Tượng
        Assert.Empty(ElephantRules.GenerateMoves(b, -1, 0));    // ngoài bàn cờ
    }

    // ===== 2. Ranh giới sông (Đỏ: 0..4, Đen: 5..9 — không được qua sông) =====

    [Fact]
    public void RedElephant_AtRiverBank_CannotCrossRiver()
    {
        var b = Empty();
        Place(b, 4, 2, PieceType.Elephant, PieceColor.Red);

        var moves = ElephantRules.GenerateMoves(b, 4, 2);

        Assert.Equal(2, moves.Count);
        Assert.Contains(moves, m => m.To.Row == 2 && m.To.Col == 0);
        Assert.Contains(moves, m => m.To.Row == 2 && m.To.Col == 4);
        Assert.DoesNotContain(moves, m => m.To.Row >= 5);
        Assert.False(ElephantRules.IsValidMove(b, 4, 2, 6, 0));
        Assert.False(ElephantRules.IsValidMove(b, 4, 2, 6, 4));
    }

    [Fact]
    public void BlackElephant_AtRiverBank_CannotCrossRiver()
    {
        var b = Empty();
        Place(b, 5, 6, PieceType.Elephant, PieceColor.Black);

        var moves = ElephantRules.GenerateMoves(b, 5, 6);

        Assert.Equal(2, moves.Count);
        Assert.Contains(moves, m => m.To.Row == 7 && m.To.Col == 4);
        Assert.Contains(moves, m => m.To.Row == 7 && m.To.Col == 8);
        Assert.DoesNotContain(moves, m => m.To.Row <= 4);
        Assert.False(ElephantRules.IsValidMove(b, 5, 6, 3, 4));
        Assert.False(ElephantRules.IsValidMove(b, 5, 6, 3, 8));
    }

    [Fact]
    public void Elephant_NearRiverRow3OrRow6_CannotJumpAcrossRiver()
    {
        var b = Empty();
        Place(b, 3, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 6, 4, PieceType.Elephant, PieceColor.Black);

        var redMoves = ElephantRules.GenerateMoves(b, 3, 4);
        Assert.Equal(2, redMoves.Count);
        Assert.All(redMoves, m => Assert.Equal(1, m.To.Row)); // chỉ lùi về hàng 1, không sang hàng 5

        var blackMoves = ElephantRules.GenerateMoves(b, 6, 4);
        Assert.Equal(2, blackMoves.Count);
        Assert.All(blackMoves, m => Assert.Equal(8, m.To.Row)); // chỉ lùi về hàng 8, không sang hàng 4
    }

    [Fact]
    public void Elephant_IllegallyPlacedAcrossRiver_HasNoMoves()
    {
        var b = Empty();
        Place(b, 7, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Black);

        Assert.Empty(ElephantRules.GenerateMoves(b, 7, 4));
        Assert.Empty(ElephantRules.GenerateMoves(b, 2, 4));
    }

    // ===== 3. Kiểm tra cản mắt Tượng =====

    [Fact]
    public void Elephant_BlockedByFriendlyOrEnemyAtEye_CannotJumpThatDirection()
    {
        var b = Empty();
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 1, 3, PieceType.Advisor, PieceColor.Red);    // quân mình cản mắt hướng (0, 2)
        Place(b, 3, 5, PieceType.Soldier, PieceColor.Black);  // quân địch cản mắt hướng (4, 6)
        Place(b, 4, 6, PieceType.Cannon, PieceColor.Black);   // có quân địch ở (4, 6) cũng không ăn được

        var moves = ElephantRules.GenerateMoves(b, 2, 4);

        Assert.Equal(2, moves.Count);
        Assert.DoesNotContain(moves, m => m.To.Row == 0 && m.To.Col == 2);
        Assert.DoesNotContain(moves, m => m.To.Row == 4 && m.To.Col == 6);
        Assert.Contains(moves, m => m.To.Row == 0 && m.To.Col == 6);
        Assert.Contains(moves, m => m.To.Row == 4 && m.To.Col == 2);
    }

    [Fact]
    public void Elephant_AllFourEyesBlocked_HasNoMoves()
    {
        var b = Empty();
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 1, 3, PieceType.Soldier, PieceColor.Red);
        Place(b, 1, 5, PieceType.Soldier, PieceColor.Red);
        Place(b, 3, 3, PieceType.Soldier, PieceColor.Black);
        Place(b, 3, 5, PieceType.Soldier, PieceColor.Black);

        Assert.Empty(ElephantRules.GenerateMoves(b, 2, 4));
    }

    // ===== 4. Ăn quân đối phương & không đi vào ô quân cùng phe =====

    [Fact]
    public void Elephant_CapturesEnemy_AndSetsCapturedPiece()
    {
        var b = Empty();
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 4, 6, PieceType.Horse, PieceColor.Black);

        var moves = ElephantRules.GenerateMoves(b, 2, 4);
        var capture = Assert.Single(moves, m => m.To.Row == 4 && m.To.Col == 6);

        Assert.NotNull(capture.Captured);
        Assert.Equal(PieceType.Horse, capture.Captured!.Type);
        Assert.Equal(PieceColor.Black, capture.Captured.Color);
    }

    [Fact]
    public void Elephant_CannotLandOnFriendlyPiece()
    {
        var b = Empty();
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 0, 2, PieceType.Elephant, PieceColor.Red);
        Place(b, 4, 6, PieceType.Soldier, PieceColor.Red);

        var moves = ElephantRules.GenerateMoves(b, 2, 4);

        Assert.Equal(2, moves.Count);
        Assert.DoesNotContain(moves, m => m.To.Row == 0 && m.To.Col == 2);
        Assert.DoesNotContain(moves, m => m.To.Row == 4 && m.To.Col == 6);
    }

    // ===== 5. Không để Tướng phe mình bị chiếu hoặc lộ mặt =====

    [Theory]
    [InlineData(PieceColor.Red, PieceColor.Black, 0, 2, 7)]
    [InlineData(PieceColor.Black, PieceColor.Red, 9, 7, 2)]
    public void Elephant_PinnedByEnemyChariot_CannotMoveOffColumn(
        PieceColor mine, PieceColor enemy, int generalRow, int elephantRow, int chariotRow)
    {
        var b = Empty();
        Place(b, generalRow, 4, PieceType.General, mine);
        Place(b, elephantRow, 4, PieceType.Elephant, mine);
        Place(b, chariotRow, 4, PieceType.Chariot, enemy);

        Assert.Empty(ElephantRules.GenerateMoves(b, elephantRow, 4));
    }

    [Fact]
    public void Elephant_CannotExposeFacingGenerals()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 4, PieceType.General, PieceColor.Black);
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red); // quân duy nhất chắn giữa hai Tướng

        Assert.Empty(ElephantRules.GenerateMoves(b, 2, 4));
    }

    [Fact]
    public void Elephant_CannotLeaveSingleScreenForEnemyCannon()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 1, 4, PieceType.Advisor, PieceColor.Red);
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red); // đang là quân chắn thứ 2
        Place(b, 8, 4, PieceType.Cannon, PieceColor.Black);

        Assert.Empty(ElephantRules.GenerateMoves(b, 2, 4));
    }

    [Fact]
    public void Elephant_CannotBecomeScreenForEnemyCannon()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 8, 4, PieceType.Cannon, PieceColor.Black);
        Place(b, 0, 2, PieceType.Elephant, PieceColor.Red);

        Assert.False(ElephantRules.IsValidMove(b, 0, 2, 2, 4)); // nhảy vào (2,4) sẽ tự làm ngòi cho Pháo địch
        Assert.True(ElephantRules.IsValidMove(b, 0, 2, 2, 0));  // nhảy sang (2,0) an toàn
    }

    [Fact]
    public void Elephant_CannotUnblockEnemyHorseLeg_ExposingGeneral()
    {
        var b = Empty();
        Place(b, 1, 5, PieceType.General, PieceColor.Red);
        Place(b, 2, 3, PieceType.Horse, PieceColor.Black);    // muốn nhảy qua chân (2, 4) chiếu (1, 5)
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);   // đang cản chân Mã

        Assert.Empty(ElephantRules.GenerateMoves(b, 2, 4));
    }

    [Fact]
    public void Elephant_WhenGeneralInCheck_OnlyMovesThatResolveCheckAreValid()
    {
        // Trường hợp 1: nhảy vào chắn đường chiếu của Xe
        var b1 = Empty();
        Place(b1, 0, 4, PieceType.General, PieceColor.Red);
        Place(b1, 7, 4, PieceType.Chariot, PieceColor.Black); // đang chiếu dọc cột 4
        Place(b1, 0, 2, PieceType.Elephant, PieceColor.Red);

        var blockChariot = Assert.Single(ElephantRules.GenerateMoves(b1, 0, 2));
        Assert.Equal(new Position(2, 4), blockChariot.To);

        // Trường hợp 2: nhảy vào cản chân Mã đang chiếu Tướng
        var b2 = Empty();
        Place(b2, 1, 5, PieceType.General, PieceColor.Red);
        Place(b2, 2, 3, PieceType.Horse, PieceColor.Black);   // đang chiếu (1, 5) qua chân trống (2, 4)
        Place(b2, 0, 2, PieceType.Elephant, PieceColor.Red);

        var blockHorseLeg = Assert.Single(ElephantRules.GenerateMoves(b2, 0, 2));
        Assert.Equal(new Position(2, 4), blockHorseLeg.To);

        // Trường hợp 3: ăn luôn quân Tốt địch đang chiếu Tướng
        var b3 = Empty();
        Place(b3, 1, 4, PieceType.General, PieceColor.Red);
        Place(b3, 2, 4, PieceType.Soldier, PieceColor.Black); // Tốt Đen tiến xuống chiếu (1, 4)
        Place(b3, 0, 2, PieceType.Elephant, PieceColor.Red);

        var captureSoldier = Assert.Single(ElephantRules.GenerateMoves(b3, 0, 2));
        Assert.Equal(new Position(2, 4), captureSoldier.To);
        Assert.Equal(PieceType.Soldier, captureSoldier.Captured!.Type);
    }

    [Fact]
    public void Elephant_PinnedEnemyChariot_StillGivesCheck()
    {
        var b = Empty();
        Place(b, 2, 4, PieceType.General, PieceColor.Red);
        Place(b, 9, 3, PieceType.General, PieceColor.Black);
        Place(b, 2, 3, PieceType.Chariot, PieceColor.Black); // đang chiếu ngang Tướng Đỏ, dù bị Xe Đỏ ở (0,3) ghim
        Place(b, 0, 3, PieceType.Chariot, PieceColor.Red);
        Place(b, 0, 6, PieceType.Elephant, PieceColor.Red);

        Assert.Empty(ElephantRules.GenerateMoves(b, 0, 6));  // không nước đi nào của Tượng gỡ được chiếu này
    }

    [Fact]
    public void GenerateMoves_DoesNotMutateBoard()
    {
        var b = Empty();
        Place(b, 0, 4, PieceType.General, PieceColor.Red);
        Place(b, 2, 4, PieceType.Elephant, PieceColor.Red);
        Place(b, 4, 6, PieceType.Horse, PieceColor.Black);

        _ = ElephantRules.GenerateMoves(b, 2, 4);

        Assert.Equal(PieceType.General, b.GetPiece(0, 4)!.Type);
        Assert.Equal(PieceType.Elephant, b.GetPiece(2, 4)!.Type);
        Assert.Equal(PieceType.Horse, b.GetPiece(4, 6)!.Type);
        Assert.Null(b.GetPiece(0, 2));
    }
}
