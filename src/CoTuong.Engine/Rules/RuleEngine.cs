namespace CoTuong.Engine;

/// <summary>
/// Cài đặt luật Cờ tướng đủ 7 loại quân, luật tự chiếu, lộ mặt Tướng,
/// chiếu / chiếu bí / hết nước đi hợp lệ. Không lưu trạng thái nên dùng chung được (thread-safe).
/// </summary>
public sealed class RuleEngine : IRuleEngine
{
    // 4 hướng thẳng và 4 hướng chéo
    private static readonly (int Dx, int Dy)[] Orthogonal = { (1, 0), (-1, 0), (0, 1), (0, -1) };
    private static readonly (int Dx, int Dy)[] Diagonal = { (1, 1), (1, -1), (-1, 1), (-1, -1) };

    // 8 bước nhảy của Mã
    private static readonly (int Dx, int Dy)[] HorseJumps =
    {
        (1, 2), (-1, 2), (1, -2), (-1, -2), (2, 1), (2, -1), (-2, 1), (-2, -1)
    };

    public Board FromFen(string fen) => FenParser.FromFen(fen);

    public string ToFen(Board board) => FenParser.ToFen(board);

    public IReadOnlyList<Square> GetLegalMoves(Board board, Square from)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (!from.IsOnBoard || board[from] is not { } piece || piece.Side != board.SideToMove)
        {
            return Array.Empty<Square>();
        }

        var work = board.Clone();
        var pseudo = new List<Move>(17);
        GeneratePseudoMovesFrom(work, from, piece, pseudo);
        var result = new List<Square>(pseudo.Count);
        foreach (var move in pseudo)
        {
            if (IsLegalInPlace(work, move))
            {
                result.Add(move.To);
            }
        }

        return result;
    }

    /// <summary>Mọi nước đi hợp lệ của bên đang tới lượt.</summary>
    public IReadOnlyList<Move> GetAllLegalMoves(Board board)
    {
        ArgumentNullException.ThrowIfNull(board);
        return GenerateLegalMovesInPlace(board.Clone());
    }

    public MoveCheck Validate(Board board, Move move)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(move);

        if (!move.From.IsOnBoard || !move.To.IsOnBoard)
        {
            return MoveCheck.Fail(MoveRejectReason.OutOfBoard);
        }

        if (board[move.From] is not { } piece)
        {
            return MoveCheck.Fail(MoveRejectReason.NoPieceAtSource);
        }

        if (piece.Side != board.SideToMove)
        {
            return MoveCheck.Fail(MoveRejectReason.NotYourTurn);
        }

        var pseudo = new List<Move>(17);
        GeneratePseudoMovesFrom(board, move.From, piece, pseudo);
        if (!pseudo.Contains(move))
        {
            return MoveCheck.Fail(MoveRejectReason.IllegalPieceMove);
        }

        var work = board.Clone();
        var undo = work.MakeMoveInPlace(move);
        try
        {
            if (GeneralsFacing(work))
            {
                return MoveCheck.Fail(MoveRejectReason.GeneralsFacing);
            }

            if (IsInCheck(work, piece.Side))
            {
                return MoveCheck.Fail(MoveRejectReason.LeavesGeneralInCheck);
            }
        }
        finally
        {
            work.UndoMoveInPlace(move, undo);
        }

        return MoveCheck.Valid;
    }

    public Board Apply(Board board, Move move)
    {
        var check = Validate(board, move);
        if (!check.Ok)
        {
            throw new InvalidMoveException(move, check);
        }

        var next = board.Clone();
        next.MakeMoveInPlace(move);
        return next;
    }

    public GameStatus GetStatus(Board board)
    {
        ArgumentNullException.ThrowIfNull(board);
        var work = board.Clone();
        var inCheck = IsInCheck(work, work.SideToMove);
        var hasMove = HasAnyLegalMoveInPlace(work);

        if (!hasMove)
        {
            return inCheck ? GameStatus.Checkmate : GameStatus.NoLegalMoves;
        }

        return inCheck ? GameStatus.Check : GameStatus.Ongoing;
    }

    /// <summary>Tướng của bên side có đang bị chiếu không (gồm cả lộ mặt Tướng).</summary>
    public bool IsInCheck(Board board, Side side)
    {
        ArgumentNullException.ThrowIfNull(board);
        var general = board.FindGeneral(side);
        return general is null || IsAttacked(board, general.Value, side.Opponent());
    }

    /// <summary>Hai Tướng đang đối mặt trên cùng cột, giữa không có quân.</summary>
    public static bool GeneralsFacing(Board board)
    {
        var red = board.FindGeneral(Side.Red);
        var black = board.FindGeneral(Side.Black);
        if (red is null || black is null || red.Value.X != black.Value.X)
        {
            return false;
        }

        var x = red.Value.X;
        var lo = Math.Min(red.Value.Y, black.Value.Y);
        var hi = Math.Max(red.Value.Y, black.Value.Y);
        for (var y = lo + 1; y < hi; y++)
        {
            if (board.GetUnchecked(y * Square.Files + x) is not null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Ô có nằm trong cung 3 x 3 của bên side.</summary>
    public static bool IsInPalace(Square s, Side side) =>
        s.X >= 3 && s.X <= 5 && (side == Side.Red ? s.Y <= 2 : s.Y >= 7);

    /// <summary>Ô có thuộc nửa bàn (bên này sông) của bên side.</summary>
    public static bool IsOwnHalf(Square s, Side side) => side == Side.Red ? s.Y <= 4 : s.Y >= 5;

    // ===================== Nội bộ: dùng cho Engine và AI =====================

    /// <summary>Sinh nước hợp lệ trên bàn làm việc (bàn được sửa tạm rồi trả lại nguyên trạng).</summary>
    internal List<Move> GenerateLegalMovesInPlace(Board work)
    {
        var pseudo = new List<Move>(64);
        GeneratePseudoMoves(work, work.SideToMove, pseudo);
        var legal = new List<Move>(pseudo.Count);
        foreach (var move in pseudo)
        {
            if (IsLegalInPlace(work, move))
            {
                legal.Add(move);
            }
        }

        return legal;
    }

    internal bool HasAnyLegalMoveInPlace(Board work)
    {
        var pseudo = new List<Move>(64);
        GeneratePseudoMoves(work, work.SideToMove, pseudo);
        foreach (var move in pseudo)
        {
            if (IsLegalInPlace(work, move))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Nước giả hợp lệ có để Tướng mình an toàn không (thử đi rồi hoàn tác).</summary>
    internal bool IsLegalInPlace(Board work, Move move)
    {
        var side = work.SideToMove;
        var undo = work.MakeMoveInPlace(move);
        var safe = !IsInCheck(work, side);
        work.UndoMoveInPlace(move, undo);
        return safe;
    }

    /// <summary>Sinh nước "giả hợp lệ" (đúng cách đi của quân, chưa xét tự chiếu) cho cả một bên.</summary>
    internal static void GeneratePseudoMoves(Board board, Side side, List<Move> output)
    {
        for (var i = 0; i < Square.Files * Square.Ranks; i++)
        {
            if (board.GetUnchecked(i) is { } piece && piece.Side == side)
            {
                GeneratePseudoMovesFrom(board, Square.FromIndex(i), piece, output);
            }
        }
    }

    internal static void GeneratePseudoMovesFrom(Board board, Square from, Piece piece, List<Move> output)
    {
        switch (piece.Type)
        {
            case PieceType.General:
                foreach (var (dx, dy) in Orthogonal)
                {
                    var to = new Square(from.X + dx, from.Y + dy);
                    if (IsInPalace(to, piece.Side))
                    {
                        AddIfTargetOk(board, from, to, piece.Side, output);
                    }
                }

                break;

            case PieceType.Advisor:
                foreach (var (dx, dy) in Diagonal)
                {
                    var to = new Square(from.X + dx, from.Y + dy);
                    if (IsInPalace(to, piece.Side))
                    {
                        AddIfTargetOk(board, from, to, piece.Side, output);
                    }
                }

                break;

            case PieceType.Elephant:
                foreach (var (dx, dy) in Diagonal)
                {
                    var to = new Square(from.X + 2 * dx, from.Y + 2 * dy);
                    var eye = new Square(from.X + dx, from.Y + dy);
                    // Không qua sông, mắt Tượng không bị cản
                    if (to.IsOnBoard && IsOwnHalf(to, piece.Side) && board.GetUnchecked(eye.Index) is null)
                    {
                        AddIfTargetOk(board, from, to, piece.Side, output);
                    }
                }

                break;

            case PieceType.Horse:
                foreach (var (dx, dy) in HorseJumps)
                {
                    var to = new Square(from.X + dx, from.Y + dy);
                    if (!to.IsOnBoard)
                    {
                        continue;
                    }

                    // Chân Mã: ô kề theo hướng đi 2 bước
                    var leg = Math.Abs(dx) == 2
                        ? new Square(from.X + dx / 2, from.Y)
                        : new Square(from.X, from.Y + dy / 2);
                    if (board.GetUnchecked(leg.Index) is null)
                    {
                        AddIfTargetOk(board, from, to, piece.Side, output);
                    }
                }

                break;

            case PieceType.Chariot:
                foreach (var (dx, dy) in Orthogonal)
                {
                    var to = new Square(from.X + dx, from.Y + dy);
                    while (to.IsOnBoard)
                    {
                        var target = board.GetUnchecked(to.Index);
                        if (target is null)
                        {
                            output.Add(new Move(from, to));
                        }
                        else
                        {
                            if (target.Side != piece.Side)
                            {
                                output.Add(new Move(from, to));
                            }

                            break;
                        }

                        to = new Square(to.X + dx, to.Y + dy);
                    }
                }

                break;

            case PieceType.Cannon:
                foreach (var (dx, dy) in Orthogonal)
                {
                    var to = new Square(from.X + dx, from.Y + dy);
                    var jumped = false;
                    while (to.IsOnBoard)
                    {
                        var target = board.GetUnchecked(to.Index);
                        if (!jumped)
                        {
                            if (target is null)
                            {
                                output.Add(new Move(from, to)); // đi thường
                            }
                            else
                            {
                                jumped = true; // gặp ngòi
                            }
                        }
                        else if (target is not null)
                        {
                            if (target.Side != piece.Side)
                            {
                                output.Add(new Move(from, to)); // ăn qua đúng 1 ngòi
                            }

                            break;
                        }

                        to = new Square(to.X + dx, to.Y + dy);
                    }
                }

                break;

            case PieceType.Soldier:
                var forward = piece.Side == Side.Red ? 1 : -1;
                AddIfTargetOk(board, from, new Square(from.X, from.Y + forward), piece.Side, output);
                if (!IsOwnHalf(from, piece.Side))
                {
                    // Qua sông được đi ngang
                    AddIfTargetOk(board, from, new Square(from.X - 1, from.Y), piece.Side, output);
                    AddIfTargetOk(board, from, new Square(from.X + 1, from.Y), piece.Side, output);
                }

                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(piece), piece.Type, "Loại quân không hợp lệ.");
        }
    }

    /// <summary>Ô sq có bị bên bySide tấn công không (kể cả Tướng đối mặt).</summary>
    internal static bool IsAttacked(Board board, Square sq, Side bySide)
    {
        // Xe, Tướng đối mặt (theo cột), Pháo: dò 4 hướng
        foreach (var (dx, dy) in Orthogonal)
        {
            var s = new Square(sq.X + dx, sq.Y + dy);
            var screens = 0;
            while (s.IsOnBoard)
            {
                var p = board.GetUnchecked(s.Index);
                if (p is not null)
                {
                    if (screens == 0)
                    {
                        if (p.Side == bySide)
                        {
                            if (p.Type == PieceType.Chariot)
                            {
                                return true;
                            }

                            if (p.Type == PieceType.General && dx == 0)
                            {
                                return true; // lộ mặt Tướng
                            }
                        }

                        screens = 1;
                    }
                    else
                    {
                        if (p.Side == bySide && p.Type == PieceType.Cannon)
                        {
                            return true;
                        }

                        break;
                    }
                }

                s = new Square(s.X + dx, s.Y + dy);
            }
        }

        // Mã: Mã ở h nhảy (-dx,-dy) tới sq, chân Mã tính từ h
        foreach (var (dx, dy) in HorseJumps)
        {
            var h = new Square(sq.X + dx, sq.Y + dy);
            if (!h.IsOnBoard || board.GetUnchecked(h.Index) is not { Type: PieceType.Horse } horse || horse.Side != bySide)
            {
                continue;
            }

            var leg = Math.Abs(dx) == 2
                ? new Square(h.X - dx / 2, h.Y)
                : new Square(h.X, h.Y - dy / 2);
            if (board.GetUnchecked(leg.Index) is null)
            {
                return true;
            }
        }

        // Tốt
        var back = bySide == Side.Red ? -1 : 1; // Tốt tấn công từ phía sau ô theo hướng đi của nó
        if (IsSoldierOf(board, new Square(sq.X, sq.Y + back), bySide))
        {
            return true;
        }

        foreach (var sx in new[] { sq.X - 1, sq.X + 1 })
        {
            var s = new Square(sx, sq.Y);
            if (IsSoldierOf(board, s, bySide) && !IsOwnHalf(s, bySide))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSoldierOf(Board board, Square s, Side side) =>
        s.IsOnBoard && board.GetUnchecked(s.Index) is { Type: PieceType.Soldier } p && p.Side == side;

    private static void AddIfTargetOk(Board board, Square from, Square to, Side side, List<Move> output)
    {
        if (!to.IsOnBoard)
        {
            return;
        }

        var target = board.GetUnchecked(to.Index);
        if (target is null || target.Side != side)
        {
            output.Add(new Move(from, to));
        }
    }
}
