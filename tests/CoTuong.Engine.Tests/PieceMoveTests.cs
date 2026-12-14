using static CoTuong.Engine.Tests.T;

namespace CoTuong.Engine.Tests;

/// <summary>Luật đi của 7 loại quân. Tướng Đỏ (3,0) và Tướng Đen (5,9) để lệch cột, không lộ mặt.</summary>
public class PieceMoveTests
{
    [Fact]
    public void General_MovesOneStepOrthogonallyInsidePalace()
    {
        // Tốt Đỏ ở (3,5) chắn cột 3 để Tướng sang (3,1) không bị lộ mặt
        var b = Build(Side.Red, ("K", 4, 1), ("k", 3, 9), ("P", 3, 5));
        Assert.Equal(Set((3, 1), (5, 1), (4, 0), (4, 2)), Targets(b, 4, 1));
    }

    [Fact]
    public void General_CannotLeavePalace()
    {
        var b = Build(Side.Red, ("K", 5, 2), ("k", 3, 9));
        var t = Targets(b, 5, 2);
        Assert.DoesNotContain(Sq(6, 2), t);
        Assert.DoesNotContain(Sq(5, 3), t);
        Assert.Equal(Set((4, 2), (5, 1)), t);
    }

    [Fact]
    public void Advisor_MovesDiagonallyInsidePalace()
    {
        var b = Build(Side.Red, ("K", 4, 0), ("A", 4, 1), ("k", 3, 9));
        Assert.Equal(Set((3, 0), (5, 0), (3, 2), (5, 2)), Targets(b, 4, 1));
    }

    [Fact]
    public void Advisor_InCornerHasOnlyCenterSquare()
    {
        var b = Build(Side.Red, ("K", 4, 0), ("A", 3, 0), ("k", 3, 9));
        Assert.Equal(Set((4, 1)), Targets(b, 3, 0));
    }

    [Fact]
    public void Elephant_MovesTwoDiagonally()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("B", 2, 0), ("k", 5, 9));
        Assert.Equal(Set((0, 2), (4, 2)), Targets(b, 2, 0));
    }

    [Fact]
    public void Elephant_BlockedByElephantEye()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("B", 2, 0), ("P", 3, 1), ("k", 5, 9));
        Assert.Equal(Set((0, 2)), Targets(b, 2, 0));
    }

    [Fact]
    public void Elephant_RedCannotCrossRiver()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("B", 2, 4), ("k", 5, 9));
        Assert.Equal(Set((0, 2), (4, 2)), Targets(b, 2, 4));
    }

    [Fact]
    public void Elephant_BlackCannotCrossRiver()
    {
        var b = Build(Side.Black, ("K", 3, 0), ("b", 6, 5), ("k", 5, 9));
        Assert.Equal(Set((4, 7), (8, 7)), Targets(b, 6, 5));
    }

    [Fact]
    public void Horse_InOpenCenterHasEightMoves()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("N", 4, 4), ("k", 5, 9));
        Assert.Equal(8, Targets(b, 4, 4).Count);
    }

    [Fact]
    public void Horse_LegBlockedRemovesTwoMoves()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("N", 4, 4), ("p", 4, 5), ("k", 5, 9));
        var t = Targets(b, 4, 4);
        Assert.Equal(6, t.Count);
        Assert.DoesNotContain(Sq(3, 6), t);
        Assert.DoesNotContain(Sq(5, 6), t);
    }

    [Fact]
    public void Horse_InCornerHasTwoMoves()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("N", 0, 0), ("k", 5, 9));
        Assert.Equal(Set((1, 2), (2, 1)), Targets(b, 0, 0));
    }

    [Fact]
    public void Chariot_SlidesUntilBlocked_CapturesEnemyButNotOwn()
    {
        // Xe (0,0): lên tới (0,4) rồi gặp quân Đen ở (0,5) ăn được; sang phải tới (2,0), (3,0) là Tướng mình
        var b = Build(Side.Red, ("K", 3, 0), ("R", 0, 0), ("p", 0, 5), ("k", 5, 9));
        Assert.Equal(Set((0, 1), (0, 2), (0, 3), (0, 4), (0, 5), (1, 0), (2, 0)), Targets(b, 0, 0));
    }

    [Fact]
    public void Cannon_MovesLikeChariotWithoutCapturing()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("C", 0, 0), ("p", 0, 5), ("k", 5, 9));
        var t = Targets(b, 0, 0);
        Assert.Contains(Sq(0, 4), t);
        Assert.DoesNotContain(Sq(0, 5), t); // không có ngòi, không ăn được
    }

    [Fact]
    public void Cannon_CapturesOverExactlyOneScreen()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("C", 0, 0), ("P", 0, 3), ("r", 0, 7), ("k", 5, 9));
        var t = Targets(b, 0, 0);
        Assert.Contains(Sq(0, 7), t);
        Assert.DoesNotContain(Sq(0, 3), t);
        Assert.DoesNotContain(Sq(0, 5), t); // sau ngòi không đi thường được
    }

    [Fact]
    public void Cannon_CannotCaptureOverTwoScreens()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("C", 0, 0), ("P", 0, 3), ("p", 0, 5), ("r", 0, 7), ("k", 5, 9));
        var t = Targets(b, 0, 0);
        Assert.Contains(Sq(0, 5), t);    // ăn quân ngay sau ngòi thứ nhất
        Assert.DoesNotContain(Sq(0, 7), t);
    }

    [Fact]
    public void Cannon_CannotCaptureOwnPieceBehindScreen()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("C", 0, 0), ("p", 0, 3), ("R", 0, 7), ("k", 5, 9));
        Assert.DoesNotContain(Sq(0, 7), Targets(b, 0, 0));
    }

    [Fact]
    public void Soldier_BeforeRiver_OnlyForward()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("P", 4, 3), ("k", 5, 9));
        Assert.Equal(Set((4, 4)), Targets(b, 4, 3));
    }

    [Fact]
    public void Soldier_AfterRiver_ForwardAndSideways_NeverBackward()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("P", 4, 5), ("k", 5, 9));
        var t = Targets(b, 4, 5);
        Assert.Equal(Set((4, 6), (3, 5), (5, 5)), t);
        Assert.DoesNotContain(Sq(4, 4), t);
    }

    [Fact]
    public void Soldier_OnLastRank_OnlySideways()
    {
        var b = Build(Side.Red, ("K", 3, 0), ("P", 0, 9), ("k", 5, 9));
        Assert.Equal(Set((1, 9)), Targets(b, 0, 9));
    }

    [Fact]
    public void Soldier_BlackMovesDownward()
    {
        var b = Build(Side.Black, ("K", 3, 0), ("p", 4, 6), ("p", 2, 4), ("k", 5, 9));
        Assert.Equal(Set((4, 5)), Targets(b, 4, 6));
        Assert.Equal(Set((2, 3), (1, 4), (3, 4)), Targets(b, 2, 4));
    }
}
