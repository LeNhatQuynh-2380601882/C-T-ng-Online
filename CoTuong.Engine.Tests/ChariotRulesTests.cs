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
}