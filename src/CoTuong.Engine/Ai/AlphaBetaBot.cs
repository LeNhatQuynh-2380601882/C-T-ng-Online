using System.Diagnostics;

namespace CoTuong.Engine;

/// <summary>
/// AI Minimax + cắt tỉa Alpha-Beta (dạng negamax) có sắp xếp nước (ăn quân, chiếu trước),
/// tìm kiếm tĩnh (quiescence) cho chuỗi ăn quân và tăng dần độ sâu (iterative deepening).
/// Không giữ trạng thái giữa các lần gọi nên dùng chung một instance cho nhiều ván được.
/// </summary>
public sealed class AlphaBetaBot : IBot
{
    private const int Infinity = 1_000_000;
    private const int MaxQuiescencePly = 8;

    private readonly RuleEngine _rules;
    private readonly int? _seed;

    /// <summary>Tạo bot với luật mặc định, chọn ngẫu nhiên không cố định.</summary>
    public AlphaBetaBot() : this(new RuleEngine())
    {
    }

    /// <param name="rules">Engine luật.</param>
    /// <param name="seed">Hạt giống ngẫu nhiên (cố định để test lặp lại được); null = ngẫu nhiên thật.</param>
    public AlphaBetaBot(RuleEngine rules, int? seed = null)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _seed = seed;
    }

    public Move FindBestMove(Board board, BotLevel level, CancellationToken ct) =>
        Search(board, BotSettings.For(level), ct).BestMove;

    /// <summary>Tìm kiếm theo cấp độ, trả về kết quả chi tiết.</summary>
    public SearchResult Search(Board board, BotLevel level, CancellationToken ct) =>
        Search(board, BotSettings.For(level), ct);

    /// <summary>
    /// Tìm kiếm với cấu hình tuỳ chỉnh. Ném InvalidOperationException nếu bên tới lượt không còn nước hợp lệ.
    /// </summary>
    public SearchResult Search(Board board, BotSettings settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Depth < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "Độ sâu phải từ 1 trở lên.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(settings.TimeLimit);
        var searcher = new Searcher(_rules, board.Clone(), timeout.Token);
        var random = _seed is { } s ? new Random(s) : Random.Shared;
        return searcher.Run(settings, random);
    }

    /// <summary>Trạng thái của một lần tìm kiếm (không dùng chung giữa các luồng).</summary>
    private sealed class Searcher
    {
        private readonly RuleEngine _rules;
        private readonly Board _board;
        private readonly CancellationToken _token;
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private long _nodes;
        private bool _aborted;

        public Searcher(RuleEngine rules, Board board, CancellationToken token)
        {
            _rules = rules;
            _board = board;
            _token = token;
        }

        public SearchResult Run(BotSettings settings, Random random)
        {
            var rootMoves = _rules.GenerateLegalMovesInPlace(_board);
            if (rootMoves.Count == 0)
            {
                throw new InvalidOperationException("Bên tới lượt không còn nước đi hợp lệ, không thể tìm nước.");
            }

            OrderMoves(rootMoves, null);

            // Dự phòng: nếu chưa xong độ sâu 1 đã hết giờ, vẫn trả về một nước hợp lệ (ưu tiên ăn quân)
            var best = rootMoves[0];
            var bestScore = -Infinity;
            var depthReached = 0;
            var maxDepth = settings.DeepenWhileTimeLeft ? Math.Max(settings.MaxDepth, settings.Depth) : settings.Depth;

            for (var depth = 1; depth <= maxDepth; depth++)
            {
                // Vượt độ sâu mục tiêu chỉ khi còn nhiều thời gian (mỗi tầng tốn gấp nhiều lần tầng trước)
                if (depth > settings.Depth && _watch.Elapsed > settings.TimeLimit / 3)
                {
                    break;
                }

                var collectAll = settings.RandomMargin > 0 && depth == maxDepth;
                var scores = new int[rootMoves.Count];
                var alpha = -Infinity;
                var iterationBest = rootMoves[0];
                var iterationBestScore = -Infinity;

                for (var i = 0; i < rootMoves.Count; i++)
                {
                    var move = rootMoves[i];
                    var undo = _board.MakeMoveInPlace(move);
                    // Khi cần điểm của mọi nước (chọn ngẫu nhiên) thì không thu hẹp cửa sổ ở gốc
                    var score = -Negamax(depth - 1, -Infinity, collectAll ? Infinity : -alpha, 1);
                    _board.UndoMoveInPlace(move, undo);

                    if (_aborted)
                    {
                        break;
                    }

                    scores[i] = score;
                    if (score > iterationBestScore)
                    {
                        iterationBestScore = score;
                        iterationBest = move;
                    }

                    if (score > alpha)
                    {
                        alpha = score;
                    }
                }

                if (_aborted)
                {
                    break; // bỏ tầng dở dang, giữ kết quả tầng trước
                }

                best = iterationBest;
                bestScore = iterationBestScore;
                depthReached = depth;

                if (collectAll)
                {
                    // Easy: chọn ngẫu nhiên trong các nước có điểm gần nước tốt nhất
                    var good = new List<Move>();
                    for (var i = 0; i < rootMoves.Count; i++)
                    {
                        if (scores[i] >= bestScore - settings.RandomMargin)
                        {
                            good.Add(rootMoves[i]);
                        }
                    }

                    best = good[random.Next(good.Count)];
                    bestScore = scores[rootMoves.IndexOf(best)];
                }

                // Đưa nước tốt nhất lên đầu cho tầng sau (PV-first)
                rootMoves.Remove(iterationBest);
                rootMoves.Insert(0, iterationBest);

                // Đã tìm ra chiếu bí thì không cần sâu hơn
                if (Math.Abs(iterationBestScore) >= Evaluation.MateScore - 100)
                {
                    break;
                }
            }

            return new SearchResult(best, bestScore, depthReached, _nodes, _watch.Elapsed, _aborted);
        }

        private int Negamax(int depth, int alpha, int beta, int ply)
        {
            if (CheckAbort())
            {
                return 0;
            }

            _nodes++;
            if (depth <= 0)
            {
                return Quiescence(alpha, beta, ply, 0);
            }

            var moves = _rules.GenerateLegalMovesInPlace(_board);
            if (moves.Count == 0)
            {
                // Bị chiếu bí hoặc hết nước đi: cả hai đều thua theo luật Cờ tướng
                return -Evaluation.MateScore + ply;
            }

            OrderMoves(moves, null);
            var best = -Infinity;
            foreach (var move in moves)
            {
                var undo = _board.MakeMoveInPlace(move);
                var score = -Negamax(depth - 1, -beta, -alpha, ply + 1);
                _board.UndoMoveInPlace(move, undo);

                if (_aborted)
                {
                    return 0;
                }

                if (score > best)
                {
                    best = score;
                }

                if (score > alpha)
                {
                    alpha = score;
                }

                if (alpha >= beta)
                {
                    break; // cắt tỉa beta
                }
            }

            return best;
        }

        /// <summary>
        /// Tìm kiếm tĩnh: chỉ xét nước ăn quân để tránh "hiệu ứng chân trời".
        /// Riêng khi bên tới lượt đang bị chiếu thì không được "đứng yên" (stand pat):
        /// phải xét mọi nước thoát chiếu, kể cả nước yên lặng; không còn nước nào là chiếu bí.
        /// </summary>
        private int Quiescence(int alpha, int beta, int ply, int qply)
        {
            if (CheckAbort())
            {
                return 0;
            }

            _nodes++;
            if (_rules.IsInCheck(_board, _board.SideToMove))
            {
                return QuiescenceInCheck(alpha, beta, ply, qply);
            }

            var standPat = Evaluation.EvaluateForSideToMove(_board);
            if (qply >= MaxQuiescencePly)
            {
                return standPat;
            }

            if (standPat >= beta)
            {
                return standPat;
            }

            if (standPat > alpha)
            {
                alpha = standPat;
            }

            var pseudo = new List<Move>(32);
            RuleEngine.GeneratePseudoMoves(_board, _board.SideToMove, pseudo);
            var captures = new List<Move>();
            foreach (var m in pseudo)
            {
                if (_board.GetUnchecked(m.To.Index) is not null && _rules.IsLegalInPlace(_board, m))
                {
                    captures.Add(m);
                }
            }

            SortByMvvLva(captures);
            var best = standPat;
            foreach (var move in captures)
            {
                var undo = _board.MakeMoveInPlace(move);
                var score = -Quiescence(-beta, -alpha, ply + 1, qply + 1);
                _board.UndoMoveInPlace(move, undo);

                if (_aborted)
                {
                    return 0;
                }

                if (score > best)
                {
                    best = score;
                }

                if (score > alpha)
                {
                    alpha = score;
                }

                if (alpha >= beta)
                {
                    break;
                }
            }

            return best;
        }

        /// <summary>Quiescence khi bên tới lượt đang bị chiếu: duyệt mọi nước thoát chiếu hợp lệ.</summary>
        private int QuiescenceInCheck(int alpha, int beta, int ply, int qply)
        {
            var evasions = _rules.GenerateLegalMovesInPlace(_board);
            if (evasions.Count == 0)
            {
                // Bị chiếu mà không còn nước thoát: chiếu bí (ply nhỏ hơn = bị bí sớm hơn = tệ hơn)
                return -Evaluation.MateScore + ply;
            }

            if (qply >= MaxQuiescencePly)
            {
                // Hết giới hạn tìm kiếm tĩnh: biết là còn nước thoát, đành dùng điểm tĩnh
                return Evaluation.EvaluateForSideToMove(_board);
            }

            OrderMoves(evasions, null);
            var best = -Infinity;
            foreach (var move in evasions)
            {
                var undo = _board.MakeMoveInPlace(move);
                var score = -Quiescence(-beta, -alpha, ply + 1, qply + 1);
                _board.UndoMoveInPlace(move, undo);

                if (_aborted)
                {
                    return 0;
                }

                if (score > best)
                {
                    best = score;
                }

                if (score > alpha)
                {
                    alpha = score;
                }

                if (alpha >= beta)
                {
                    break; // cắt tỉa beta
                }
            }

            return best;
        }

        /// <summary>Sắp xếp nước: ăn quân (MVV-LVA) trước, rồi nước chiếu, rồi nước thường.</summary>
        private void OrderMoves(List<Move> moves, Move? first)
        {
            var keys = new Dictionary<Move, int>(moves.Count);
            foreach (var move in moves)
            {
                var key = 0;
                var victim = _board.GetUnchecked(move.To.Index);
                var attacker = _board.GetUnchecked(move.From.Index)!;
                if (victim is not null)
                {
                    key += 100_000 + 10 * Evaluation.PieceValue(victim.Type) - Evaluation.PieceValue(attacker.Type);
                }

                if (GivesCheck(move))
                {
                    key += 50_000;
                }

                if (first is not null && move == first)
                {
                    key += 1_000_000;
                }

                keys[move] = key;
            }

            moves.Sort((a, b) => keys[b].CompareTo(keys[a]));
        }

        private void SortByMvvLva(List<Move> captures)
        {
            captures.Sort((a, b) => Mvv(b).CompareTo(Mvv(a)));

            int Mvv(Move m) =>
                10 * Evaluation.PieceValue(_board.GetUnchecked(m.To.Index)!.Type)
                - Evaluation.PieceValue(_board.GetUnchecked(m.From.Index)!.Type);
        }

        private bool GivesCheck(Move move)
        {
            var mover = _board.SideToMove;
            var undo = _board.MakeMoveInPlace(move);
            var check = _rules.IsInCheck(_board, mover.Opponent());
            _board.UndoMoveInPlace(move, undo);
            return check;
        }

        private bool CheckAbort()
        {
            if (!_aborted && (_nodes & 255) == 0 && _token.IsCancellationRequested)
            {
                _aborted = true;
            }

            return _aborted;
        }
    }
}
