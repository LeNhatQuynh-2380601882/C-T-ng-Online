namespace CoTuong.Engine;

public enum PieceColor { Red, Black }

public enum PieceType { General, Advisor, Elephant, Horse, Chariot, Cannon, Soldier }

public class Piece
{
    public PieceType Type { get; set; }
    public PieceColor Color { get; set; }
    public Piece(PieceType type, PieceColor color) { Type = type; Color = color; }
}

public class Position
{
    public int Row { get; set; }
    public int Col { get; set; }
    public Position(int row, int col) { Row = row; Col = col; }
    public override bool Equals(object? obj) =>
        obj is Position p && p.Row == Row && p.Col == Col;
    public override int GetHashCode() => HashCode.Combine(Row, Col);
}

public class Move
{
    public Position From { get; set; }
    public Position To { get; set; }
    public Piece? Captured { get; set; }
    public Move(Position from, Position to, Piece? captured = null)
    {
        From = from; To = to; Captured = captured;
    }
}

public class Board
{
    public const int Rows = 10;
    public const int Cols = 9;
    private Piece?[,] Squares { get; }

    public Board()
    {
        Squares = new Piece?[Rows, Cols];
    }

    public Piece? GetPiece(int row, int col)
    {
        if (row < 0 || row >= Rows || col < 0 || col >= Cols) return null;
        return Squares[row, col];
    }

    public void SetPiece(int row, int col, Piece? piece)
    {
        if (row < 0 || row >= Rows || col < 0 || col >= Cols)
            throw new ArgumentOutOfRangeException();
        Squares[row, col] = piece;
    }

    public void Clear()
    {
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                Squares[r, c] = null;
    }
}