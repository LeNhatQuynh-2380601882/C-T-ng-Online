using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Engine;
using Xunit;

namespace CoTuong.Api.Tests;

public class RoomBoardCacheTests
{
    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class ThrowingSnapshotStore : IRoomBoardSnapshotStore
    {
        public int SaveAttempts { get; private set; }

        public void Save(RoomBoardSnapshot snapshot)
        {
            SaveAttempts++;
            throw new IOException("Giả lập lỗi ổ đĩa khi ghi snapshot");
        }

        public RoomBoardSnapshot? TryLoad(string roomCode) => null;
        public void Remove(string roomCode) => throw new IOException("Giả lập lỗi ổ đĩa khi xóa snapshot");
    }

    [Fact]
    public void GetOrCreate_CaseInsensitiveAndTrimmed_ReturnsSameCachedBoard()
    {
        var cache = new InMemoryRoomBoardCache();

        var s1 = cache.GetOrCreate("ab12cd", () => new RoomBoardSession("AB12CD", 1, 2));
        var s2 = cache.GetOrCreate(" AB12CD ", () => new RoomBoardSession("AB12CD", 9, 10));

        Assert.Same(s1, s2);
        Assert.Same(s1, cache.Find("Ab12Cd"));
        Assert.Equal(1, cache.ActiveCount);
    }

    [Fact]
    public async Task GetOrCreate_ConcurrentCallsForSameRoom_CreatesSessionExactlyOnce()
    {
        var cache = new InMemoryRoomBoardCache();
        int factoryCalls = 0;
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, 32).Select(_ => Task.Run(async () =>
        {
            await barrier.Task;
            return cache.GetOrCreate("RACE01", () =>
            {
                Interlocked.Increment(ref factoryCalls);
                Thread.SpinWait(5000);
                return new RoomBoardSession("RACE01", 10, 20);
            });
        })).ToArray();

        barrier.SetResult();
        var sessions = await Task.WhenAll(tasks);

        Assert.Equal(1, factoryCalls);
        Assert.All(sessions, s => Assert.Same(sessions[0], s));
    }

    [Fact]
    public void GetOrCreate_WhenFactoryFails_EvictsFaultedEntry_AndAllowsRetry()
    {
        var cache = new InMemoryRoomBoardCache();

        Assert.Throws<InvalidOperationException>(() =>
            cache.GetOrCreate("ERR01", () => throw new InvalidOperationException("Lỗi khởi tạo tạm")));

        Assert.Null(cache.Find("ERR01"));
        var ok = cache.GetOrCreate("ERR01", () => new RoomBoardSession("ERR01", 1, 2));
        Assert.NotNull(ok);
        Assert.Equal(1, cache.ActiveCount);
    }

    [Fact]
    public async Task ConcurrentMovesOnSameRoom_OnlyOneTurnWins_NoDataInconsistency()
    {
        var cache = new InMemoryRoomBoardCache();
        var session = cache.GetOrCreate("SYNC01", () => new RoomBoardSession("SYNC01", 1, 2));

        // 16 luồng cùng gửi nước đi đầu tiên của Đỏ cùng lúc: đúng 1 luồng thắng, 15 luồng còn lại bị chặn vì lượt đã chuyển sang Đen
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
        {
            try
            {
                session.ApplyMove(PieceColor.Red, 0, 0, 1, 0);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        })));

        Assert.Equal(1, results.Count(x => x));
        var state = session.GetState();
        Assert.Equal(1, state.MoveNumber);
        Assert.Equal("BLACK", state.Turn);
        Assert.Equal("R", state.Board[1][0]);
        Assert.Equal(".", state.Board[0][0]);
    }

    [Fact]
    public void InvalidMove_RollsBackCleanly_BoardRemainsUnchanged()
    {
        var session = new RoomBoardSession("VAL01", 1, 2);

        // Xe Đỏ ở (0, 0) không thể đi đè lên Tốt Đỏ ở (3, 0)
        Assert.Throws<InvalidOperationException>(() => session.ApplyMove(PieceColor.Red, 0, 0, 3, 0));

        var state = session.GetState();
        Assert.Equal(0, state.MoveNumber);
        Assert.Equal("RED", state.Turn);
        Assert.Equal(BoardFen.InitialFen, state.Fen);
    }

    [Fact]
    public void SlidingExpiration_RefreshesOnMove_AndPurgesIdleRooms()
    {
        var clock = new ManualTimeProvider();
        var snapshots = new InMemoryRoomBoardSnapshotStore();
        var cache = new InMemoryRoomBoardCache(
            snapshots,
            new RoomBoardCacheOptions { IdleTimeout = TimeSpan.FromMinutes(30) },
            clock);

        var active = cache.GetOrCreate("ACTIVE", () => new RoomBoardSession("ACTIVE", 1, 2));
        _ = cache.GetOrCreate("IDLE", () => new RoomBoardSession("IDLE", 3, 4));

        clock.Advance(TimeSpan.FromMinutes(20));
        active.ApplyMove(PieceColor.Red, 0, 0, 1, 0);

        clock.Advance(TimeSpan.FromMinutes(15));
        int purged = cache.PurgeExpired();

        Assert.Equal(1, purged);
        Assert.Null(cache.Find("IDLE"));
        Assert.Null(snapshots.TryLoad("IDLE"));
        Assert.NotNull(cache.Find("ACTIVE"));
        Assert.Equal(1, cache.Find("ACTIVE")!.GetState().MoveNumber);
    }

    [Fact]
    public void FileSnapshotRecovery_RestoresExactBoardTurnAndPlayers_AfterServerCrash()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cotuong-spac22-{Guid.NewGuid():N}");
        try
        {
            var cacheBeforeCrash = new InMemoryRoomBoardCache(new FileRoomBoardSnapshotStore(tempDir));
            var session1 = cacheBeforeCrash.GetOrCreate("CRASH1", () => new RoomBoardSession("CRASH1", 22, 11));

            session1.ApplyMove(PieceColor.Red, 2, 1, 9, 1);   // Pháo Đỏ ăn Mã Đen
            session1.ApplyMove(PieceColor.Black, 9, 0, 9, 1); // Xe Đen ăn lại Pháo Đỏ

            // Mô phỏng server khởi động lại: RAM trống hoàn toàn, tự khôi phục từ file snapshot FEN
            var cacheAfterRestart = new InMemoryRoomBoardCache(new FileRoomBoardSnapshotStore(tempDir));
            var recovered = cacheAfterRestart.GetOrCreateForPlayers(
                "CRASH1",
                hostId: 11,
                guestId: 22,
                () => throw new InvalidOperationException("Phải khôi phục từ snapshot chứ không tạo mới"));

            var state = recovered.GetState();
            Assert.Equal(22, state.RedUserId);
            Assert.Equal(11, state.BlackUserId);
            Assert.Equal(2, state.MoveNumber);
            Assert.Equal("RED", state.Turn);
            Assert.Equal("r", state.Board[9][1]);
            Assert.Equal("C", state.LastMove!.Captured);

            // Đánh tiếp nước thứ 3 bình thường
            var move3 = recovered.ApplyMove(PieceColor.Red, 0, 0, 1, 0);
            Assert.Equal(3, move3.MoveNumber);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void BackupStorageFailure_IsIsolated_AndCorruptedSnapshotFallsBackCleanly()
    {
        var failingStore = new ThrowingSnapshotStore();
        var cache = new InMemoryRoomBoardCache(failingStore);
        var session = cache.GetOrCreate("SAFE1", () => new RoomBoardSession("SAFE1", 1, 2));

        var state = session.ApplyMove(PieceColor.Red, 0, 0, 1, 0);
        Assert.Equal(1, state.MoveNumber);
        Assert.True(failingStore.SaveAttempts >= 2);

        string tempDir = Path.Combine(Path.GetTempPath(), $"cotuong-corrupt-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(Path.Combine(tempDir, "BROKEN.json"), "{ broken json");

            var diskCache = new InMemoryRoomBoardCache(new FileRoomBoardSnapshotStore(tempDir));
            Assert.Null(diskCache.Find("BROKEN"));
            var fresh = diskCache.GetOrCreate("BROKEN", () => new RoomBoardSession("BROKEN", 1, 2));
            Assert.Equal(0, fresh.GetState().MoveNumber);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
