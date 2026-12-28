using System.Collections.Concurrent;
using CoTuong.Api.Dtos;
using CoTuong.Engine;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CoTuong.Api.Services;

/// <summary>Cấu hình bộ nhớ đệm bàn cờ theo phòng (SPAC-22).</summary>
public class RoomBoardCacheOptions
{
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromHours(2);
    public TimeSpan CleanupInterval { get; init; } = TimeSpan.FromMinutes(5);
}

/// <summary>
/// Trạng thái bàn cờ trong vùng nhớ của một phòng đấu đang diễn ra (SPAC-22).
/// Mọi thao tác đọc/ghi trên bàn cờ đều được đồng bộ bằng khóa theo từng phòng để tránh lệch dữ liệu.
/// </summary>
public class RoomBoardSession
{
    private readonly object _lock = new();
    private readonly Board _board;
    private PieceColor _turn;
    private int _moveNumber;
    private RoomBoardMoveRecord? _lastMove;

    public string RoomCode { get; }
    public long RedUserId { get; }
    public long BlackUserId { get; }

    internal Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;
    internal Action<RoomBoardSnapshot>? SnapshotChanged { get; set; }

    public RoomBoardSession(string roomCode, long redUserId, long blackUserId)
        : this(roomCode, redUserId, blackUserId, BoardFen.CreateInitialBoard(), PieceColor.Red, 0, null)
    {
    }

    private RoomBoardSession(
        string roomCode,
        long redUserId,
        long blackUserId,
        Board board,
        PieceColor turn,
        int moveNumber,
        RoomBoardMoveRecord? lastMove)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            throw new ArgumentException("Mã phòng không được để trống.", nameof(roomCode));
        if (redUserId <= 0 || blackUserId <= 0 || redUserId == blackUserId)
            throw new ArgumentException("Thông tin hai người chơi không hợp lệ.");

        RoomCode = roomCode.Trim().ToUpperInvariant();
        RedUserId = redUserId;
        BlackUserId = blackUserId;
        _board = board;
        _turn = turn;
        _moveNumber = moveNumber;
        _lastMove = CloneMove(lastMove);
    }

    public PieceColor? ColorOf(long userId)
    {
        if (userId == RedUserId) return PieceColor.Red;
        if (userId == BlackUserId) return PieceColor.Black;
        return null;
    }

    /// <summary>
    /// Thực hiện một nước đi nguyên tử trong vùng nhớ. Nếu sai lượt, sai tọa độ hoặc vi phạm luật,
    /// ném ngoại lệ và giữ nguyên 100% trạng thái bàn cờ trước đó.
    /// </summary>
    public RoomBoardStateDto ApplyMove(
        PieceColor actorColor,
        int fromRow,
        int fromCol,
        int toRow,
        int toCol,
        Func<Board, int, int, int, int, bool>? customRuleValidator = null)
    {
        RoomBoardStateDto state;
        RoomBoardSnapshot snapshot;

        lock (_lock)
        {
            if (actorColor != _turn)
                throw new InvalidOperationException("Chưa đến lượt của bạn");

            if (fromRow < 0 || fromRow >= Board.Rows || fromCol < 0 || fromCol >= Board.Cols ||
                toRow < 0 || toRow >= Board.Rows || toCol < 0 || toCol >= Board.Cols)
            {
                throw new InvalidOperationException("Tọa độ nước đi nằm ngoài bàn cờ");
            }

            if (fromRow == toRow && fromCol == toCol)
                throw new InvalidOperationException("Ô đích phải khác ô xuất phát");

            var piece = _board.GetPiece(fromRow, fromCol)
                ?? throw new InvalidOperationException("Ô xuất phát không có quân");

            if (piece.Color != actorColor)
                throw new InvalidOperationException("Chỉ được đi quân của phe mình");

            var target = _board.GetPiece(toRow, toCol);
            if (target is not null && target.Color == actorColor)
                throw new InvalidOperationException("Không thể ăn quân cùng màu");

            bool ruleOk = customRuleValidator is not null
                ? customRuleValidator(_board, fromRow, fromCol, toRow, toCol)
                : ValidateExistingEngineRules(_board, piece, fromRow, fromCol, toRow, toCol);

            if (!ruleOk)
                throw new InvalidOperationException("Nước đi không hợp lệ");

            _board.SetPiece(fromRow, fromCol, null);
            _board.SetPiece(toRow, toCol, piece);
            _turn = actorColor == PieceColor.Red ? PieceColor.Black : PieceColor.Red;
            _moveNumber++;
            _lastMove = new RoomBoardMoveRecord
            {
                FromRow = fromRow,
                FromCol = fromCol,
                ToRow = toRow,
                ToCol = toCol,
                Piece = BoardFen.PieceToLetter(piece).ToString(),
                Captured = target is null ? null : BoardFen.PieceToLetter(target).ToString()
            };

            var now = Clock();
            state = BuildStateLocked(now);
            snapshot = BuildSnapshotLocked(now);
        }

        SnapshotChanged?.Invoke(snapshot);
        return state;
    }

    public RoomBoardStateDto GetState()
    {
        lock (_lock)
        {
            return BuildStateLocked(Clock());
        }
    }

    public RoomBoardSnapshot CreateSnapshot(DateTimeOffset? timestamp = null)
    {
        lock (_lock)
        {
            return BuildSnapshotLocked(timestamp ?? Clock());
        }
    }

    public static RoomBoardSession FromSnapshot(RoomBoardSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (string.IsNullOrWhiteSpace(snapshot.RoomCode))
            throw new FormatException("Snapshot thiếu mã phòng.");
        if (snapshot.MoveNumber < 0)
            throw new FormatException("Số nước đi trong snapshot không hợp lệ.");
        if (snapshot.RedUserId <= 0 || snapshot.BlackUserId <= 0 || snapshot.RedUserId == snapshot.BlackUserId)
            throw new FormatException("Thông tin người chơi trong snapshot không hợp lệ.");

        var (board, turn) = BoardFen.Decode(snapshot.Fen);
        return new RoomBoardSession(
            snapshot.RoomCode,
            snapshot.RedUserId,
            snapshot.BlackUserId,
            board,
            turn,
            snapshot.MoveNumber,
            snapshot.LastMove);
    }

    private static bool ValidateExistingEngineRules(Board board, Piece piece, int fr, int fc, int tr, int tc)
        => piece.Type switch
        {
            PieceType.Chariot => ChariotRules.IsValidMove(board, fr, fc, tr, tc),
            PieceType.Horse => HorseRules.IsValidMove(board, fr, fc, tr, tc),
            PieceType.Cannon => CannonRules.IsValidMove(board, fr, fc, tr, tc),
            _ => true
        };

    private RoomBoardStateDto BuildStateLocked(DateTimeOffset timestamp)
    {
        string fen = BoardFen.Encode(_board, _turn);
        var matrix = Enumerable.Range(0, Board.Rows)
            .Select(r => Enumerable.Range(0, Board.Cols)
                .Select(c => _board.GetPiece(r, c) is Piece p ? BoardFen.PieceToLetter(p).ToString() : ".")
                .ToArray())
            .ToArray();

        return new RoomBoardStateDto
        {
            RoomCode = RoomCode,
            RedUserId = RedUserId,
            BlackUserId = BlackUserId,
            Board = matrix,
            Fen = fen,
            Turn = _turn == PieceColor.Red ? "RED" : "BLACK",
            MoveNumber = _moveNumber,
            LastMove = CloneMove(_lastMove),
            UpdatedAt = timestamp
        };
    }

    private RoomBoardSnapshot BuildSnapshotLocked(DateTimeOffset timestamp) => new()
    {
        RoomCode = RoomCode,
        RedUserId = RedUserId,
        BlackUserId = BlackUserId,
        Fen = BoardFen.Encode(_board, _turn),
        MoveNumber = _moveNumber,
        LastMove = CloneMove(_lastMove),
        UpdatedAt = timestamp
    };

    private static RoomBoardMoveRecord? CloneMove(RoomBoardMoveRecord? src)
        => src is null
            ? null
            : new RoomBoardMoveRecord
            {
                FromRow = src.FromRow,
                FromCol = src.FromCol,
                ToRow = src.ToRow,
                ToCol = src.ToCol,
                Piece = src.Piece,
                Captured = src.Captured
            };
}

/// <summary>Giao diện bộ nhớ đệm lưu trữ bàn cờ theo phòng (SPAC-22).</summary>
public interface IRoomBoardCache
{
    RoomBoardSession GetOrCreate(string roomCode, Func<RoomBoardSession> create);
    RoomBoardSession GetOrCreateForPlayers(string roomCode, long hostId, long guestId, Func<RoomBoardSession> create);
    RoomBoardSession? Find(string roomCode);
    bool Remove(string roomCode);
    int PurgeExpired();
    int ActiveCount { get; }
}

/// <summary>
/// Bộ nhớ đệm bàn cờ theo phòng trong vùng nhớ RAM (SPAC-22):
/// - Giảm độ trễ đọc/ghi trong suốt trận đấu (O(1) trên RAM, không truy vấn CSDL mỗi nước đi).
/// - Đảm bảo nhất quán dữ liệu khi truy cập đồng thời bằng Lazy(ExecutionAndPublication) và khóa theo phòng.
/// - Tự động thu hồi các bàn cờ quá hạn không hoạt động (Sliding TTL) và khôi phục nguyên trạng từ bản sao lưu FEN sau sự cố.
/// </summary>
public class InMemoryRoomBoardCache : IRoomBoardCache
{
    private readonly ConcurrentDictionary<string, Lazy<CacheEntry>> _entries =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly IRoomBoardSnapshotStore? _snapshotStore;
    private readonly RoomBoardCacheOptions _options;
    private readonly TimeProvider _time;

    public InMemoryRoomBoardCache(
        IRoomBoardSnapshotStore? snapshotStore = null,
        RoomBoardCacheOptions? options = null,
        TimeProvider? timeProvider = null)
    {
        _options = options ?? new RoomBoardCacheOptions();
        if (_options.IdleTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options), "IdleTimeout phải lớn hơn 0.");

        _snapshotStore = snapshotStore;
        _time = timeProvider ?? TimeProvider.System;
    }

    public int ActiveCount
    {
        get
        {
            var now = _time.GetUtcNow();
            int count = 0;
            foreach (var kvp in _entries)
            {
                if (kvp.Value.IsValueCreated && !kvp.Value.Value.IsExpired(now, _options.IdleTimeout))
                    count++;
            }
            return count;
        }
    }

    public RoomBoardSession GetOrCreate(string roomCode, Func<RoomBoardSession> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        string key = NormalizeRequiredKey(roomCode);

        for (int attempt = 0; attempt < 3; attempt++)
        {
            var now = _time.GetUtcNow();

            if (_entries.TryGetValue(key, out var existingLazy))
            {
                var existing = ResolveEntryOrEvictOnFault(key, existingLazy);
                if (!existing.IsExpired(now, _options.IdleTimeout))
                {
                    existing.Touch(now);
                    return existing.Session;
                }

                EvictExact(key, existingLazy, removeSnapshot: true);
            }

            var candidate = new Lazy<CacheEntry>(
                () => CreateOrRestoreEntry(key, create),
                LazyThreadSafetyMode.ExecutionAndPublication);

            var winningLazy = _entries.GetOrAdd(key, candidate);
            var entry = ResolveEntryOrEvictOnFault(key, winningLazy);

            now = _time.GetUtcNow();
            if (!entry.IsExpired(now, _options.IdleTimeout))
            {
                entry.Touch(now);
                return entry.Session;
            }

            EvictExact(key, winningLazy, removeSnapshot: true);
        }

        throw new InvalidOperationException("Không thể khởi tạo bàn cờ của phòng trong vùng nhớ.");
    }

    public RoomBoardSession GetOrCreateForPlayers(
        string roomCode,
        long hostId,
        long guestId,
        Func<RoomBoardSession> create)
    {
        var session = GetOrCreate(roomCode, create);
        bool samePair = (session.RedUserId == hostId && session.BlackUserId == guestId)
                        || (session.RedUserId == guestId && session.BlackUserId == hostId);
        if (!samePair)
        {
            Remove(roomCode);
            session = GetOrCreate(roomCode, create);
        }
        return session;
    }

    public RoomBoardSession? Find(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            return null;

        string key = roomCode.Trim().ToUpperInvariant();
        var now = _time.GetUtcNow();

        if (_entries.TryGetValue(key, out var existingLazy))
        {
            var existing = ResolveEntryOrEvictOnFault(key, existingLazy);
            if (!existing.IsExpired(now, _options.IdleTimeout))
            {
                existing.Touch(now);
                return existing.Session;
            }

            EvictExact(key, existingLazy, removeSnapshot: true);
            return null;
        }

        var restoredSession = TryLoadValidSnapshotSession(key, now);
        if (restoredSession is null)
            return null;

        var restoredEntry = AttachEntry(restoredSession, now);
        var restoredLazy = new Lazy<CacheEntry>(() => restoredEntry, LazyThreadSafetyMode.ExecutionAndPublication);
        var winningLazy = _entries.GetOrAdd(key, restoredLazy);
        var entry = ResolveEntryOrEvictOnFault(key, winningLazy);

        if (entry.IsExpired(now, _options.IdleTimeout))
        {
            EvictExact(key, winningLazy, removeSnapshot: true);
            return null;
        }

        entry.Touch(now);
        return entry.Session;
    }

    public bool Remove(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            return false;

        string key = roomCode.Trim().ToUpperInvariant();
        bool removedFromRam = _entries.TryRemove(key, out _);
        SafeRemoveSnapshot(key);
        return removedFromRam;
    }

    public int PurgeExpired()
    {
        var now = _time.GetUtcNow();
        int evicted = 0;

        foreach (var kvp in _entries)
        {
            if (!kvp.Value.IsValueCreated)
                continue;

            CacheEntry entry;
            try
            {
                entry = kvp.Value.Value;
            }
            catch
            {
                if (EvictExact(kvp.Key, kvp.Value, removeSnapshot: false))
                    evicted++;
                continue;
            }

            if (entry.IsExpired(now, _options.IdleTimeout) &&
                EvictExact(kvp.Key, kvp.Value, removeSnapshot: true))
            {
                evicted++;
            }
        }

        return evicted;
    }

    private CacheEntry CreateOrRestoreEntry(string key, Func<RoomBoardSession> create)
    {
        var now = _time.GetUtcNow();

        var restored = TryLoadValidSnapshotSession(key, now);
        if (restored is not null)
            return AttachEntry(restored, now);

        var created = create() ?? throw new InvalidOperationException("Hàm tạo RoomBoardSession trả về null.");
        var entry = AttachEntry(created, now);
        SafeSaveSnapshot(created.CreateSnapshot(now));
        return entry;
    }

    private RoomBoardSession? TryLoadValidSnapshotSession(string key, DateTimeOffset now)
    {
        if (_snapshotStore is null)
            return null;

        RoomBoardSnapshot? snapshot;
        try
        {
            snapshot = _snapshotStore.TryLoad(key);
        }
        catch
        {
            return null;
        }

        if (snapshot is null)
            return null;

        if (now - snapshot.UpdatedAt >= _options.IdleTimeout)
        {
            SafeRemoveSnapshot(key);
            return null;
        }

        try
        {
            return RoomBoardSession.FromSnapshot(snapshot);
        }
        catch
        {
            SafeRemoveSnapshot(key);
            return null;
        }
    }

    private CacheEntry AttachEntry(RoomBoardSession session, DateTimeOffset now)
    {
        var entry = new CacheEntry(session, now);
        session.Clock = () => _time.GetUtcNow();
        session.SnapshotChanged = snapshot =>
        {
            entry.Touch(snapshot.UpdatedAt);
            SafeSaveSnapshot(snapshot);
        };
        return entry;
    }

    private CacheEntry ResolveEntryOrEvictOnFault(string key, Lazy<CacheEntry> lazy)
    {
        try
        {
            return lazy.Value;
        }
        catch
        {
            EvictExact(key, lazy, removeSnapshot: false);
            throw;
        }
    }

    private bool EvictExact(string key, Lazy<CacheEntry> lazy, bool removeSnapshot)
    {
        bool removed = ((ICollection<KeyValuePair<string, Lazy<CacheEntry>>>)_entries)
            .Remove(new KeyValuePair<string, Lazy<CacheEntry>>(key, lazy));

        if (removeSnapshot)
            SafeRemoveSnapshot(key);

        return removed;
    }

    private void SafeSaveSnapshot(RoomBoardSnapshot snapshot)
    {
        if (_snapshotStore is null) return;
        try
        {
            _snapshotStore.Save(snapshot);
        }
        catch
        {
            // Cô lập lỗi ghi sao lưu để không làm gián đoạn ván cờ đang đấu trên RAM
        }
    }

    private void SafeRemoveSnapshot(string key)
    {
        if (_snapshotStore is null) return;
        try
        {
            _snapshotStore.Remove(key);
        }
        catch
        {
            // Bỏ qua lỗi I/O khi dọn bản sao lưu
        }
    }

    private static string NormalizeRequiredKey(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            throw new ArgumentException("Mã phòng không được để trống.", nameof(roomCode));
        return roomCode.Trim().ToUpperInvariant();
    }

    private sealed class CacheEntry
    {
        private long _lastTouchedUtcTicks;

        public RoomBoardSession Session { get; }

        public CacheEntry(RoomBoardSession session, DateTimeOffset initialTouch)
        {
            Session = session;
            _lastTouchedUtcTicks = initialTouch.UtcTicks;
        }

        public void Touch(DateTimeOffset timestamp)
            => Interlocked.Exchange(ref _lastTouchedUtcTicks, timestamp.UtcTicks);

        public bool IsExpired(DateTimeOffset now, TimeSpan idleTimeout)
        {
            long ticks = Interlocked.Read(ref _lastTouchedUtcTicks);
            var lastTouched = new DateTimeOffset(ticks, TimeSpan.Zero);
            return now - lastTouched >= idleTimeout;
        }
    }
}

/// <summary>Tiến trình nền giải phóng định kỳ các bàn cờ không còn hoạt động khỏi vùng nhớ (SPAC-22).</summary>
public class RoomBoardCacheCleanupService : BackgroundService
{
    private readonly IRoomBoardCache _cache;
    private readonly RoomBoardCacheOptions _options;
    private readonly ILogger<RoomBoardCacheCleanupService> _logger;

    public RoomBoardCacheCleanupService(
        IRoomBoardCache cache,
        ILogger<RoomBoardCacheCleanupService> logger,
        RoomBoardCacheOptions? options = null)
    {
        _cache = cache;
        _logger = logger;
        _options = options ?? new RoomBoardCacheOptions();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = _options.CleanupInterval > TimeSpan.Zero
            ? _options.CleanupInterval
            : TimeSpan.FromMinutes(5);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int evicted = _cache.PurgeExpired();
                if (evicted > 0)
                    _logger.LogInformation("[SPAC-22] Đã giải phóng {Evicted} bàn cờ hết hạn khỏi vùng nhớ.", evicted);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[SPAC-22] Lỗi khi dọn bộ nhớ đệm bàn cờ.");
            }

            await Task.Delay(interval, stoppingToken);
        }
    }
}
