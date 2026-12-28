using CoTuong.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CoTuong.Api.Tests;

public class UnverifiedAccountCleanupTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class FakeAccountRow
    {
        public long Id { get; init; }
        public string Username { get; init; } = "";
        public string? Email { get; init; }
        public bool IsVerified { get; set; }
        public DateTimeOffset CreatedAt { get; init; }
        public bool ThrowOnDelete { get; set; }
    }

    private sealed class FakeUnverifiedAccountRepository : IUnverifiedAccountRepository
    {
        private readonly Dictionary<long, FakeAccountRow> _users = new();
        public Action<long>? BeforeDeleteHook { get; set; }

        public FakeUnverifiedAccountRepository Add(
            long id,
            string username,
            DateTimeOffset createdAt,
            bool isVerified = false,
            string? email = null,
            bool throwOnDelete = false)
        {
            _users[id] = new FakeAccountRow
            {
                Id = id,
                Username = username,
                Email = email,
                IsVerified = isVerified,
                CreatedAt = createdAt,
                ThrowOnDelete = throwOnDelete
            };
            return this;
        }

        public bool Contains(long id) => _users.ContainsKey(id);

        public void Activate(long id)
        {
            if (_users.TryGetValue(id, out var u))
                u.IsVerified = true;
        }

        public Task<IReadOnlyList<UnverifiedUserCandidate>> GetExpiredBatchAsync(
            DateTimeOffset createdOnOrBefore,
            IReadOnlyCollection<long> excludeIds,
            int batchSize,
            CancellationToken ct = default)
        {
            var list = _users.Values
                .Where(u => !u.IsVerified && u.CreatedAt <= createdOnOrBefore && !excludeIds.Contains(u.Id))
                .OrderBy(u => u.CreatedAt)
                .ThenBy(u => u.Id)
                .Take(batchSize)
                .Select(u => new UnverifiedUserCandidate(u.Id, u.Username, u.Email, u.CreatedAt))
                .ToList();
            return Task.FromResult<IReadOnlyList<UnverifiedUserCandidate>>(list);
        }

        public Task<IReadOnlyList<UnverifiedUserCandidate>> GetReminderCandidatesAsync(
            DateTimeOffset createdAfter,
            DateTimeOffset createdOnOrBefore,
            int maxCount,
            CancellationToken ct = default)
        {
            var list = _users.Values
                .Where(u => !u.IsVerified
                            && !string.IsNullOrWhiteSpace(u.Email)
                            && u.CreatedAt > createdAfter
                            && u.CreatedAt <= createdOnOrBefore)
                .OrderBy(u => u.CreatedAt)
                .Take(maxCount)
                .Select(u => new UnverifiedUserCandidate(u.Id, u.Username, u.Email, u.CreatedAt))
                .ToList();
            return Task.FromResult<IReadOnlyList<UnverifiedUserCandidate>>(list);
        }

        public Task<bool> DeleteIfStillUnverifiedAsync(long userId, CancellationToken ct = default)
        {
            BeforeDeleteHook?.Invoke(userId);

            if (!_users.TryGetValue(userId, out var user) || user.IsVerified)
                return Task.FromResult(false);

            if (user.ThrowOnDelete)
                throw new InvalidOperationException($"Giả lập lỗi DB khi xóa user {userId}");

            _users.Remove(userId);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeReminderSender : IActivationReminderSender
    {
        public List<(long UserId, string Email, DateTimeOffset ExpiresAt)> Sent { get; } = new();

        public Task SendReminderAsync(UnverifiedUserCandidate user, DateTimeOffset expiresAt, CancellationToken ct = default)
        {
            Sent.Add((user.Id, user.Email!, expiresAt));
            return Task.CompletedTask;
        }
    }

    private static UnverifiedAccountCleanupProcessor CreateProcessor(
        FakeUnverifiedAccountRepository repo,
        IOtpSessionStore otpStore,
        FakeTimeProvider clock,
        UnverifiedAccountCleanupOptions? options = null,
        IActivationReminderSender? reminder = null)
    {
        var opts = Options.Create(options ?? new UnverifiedAccountCleanupOptions { BatchSize = 2 });
        return new UnverifiedAccountCleanupProcessor(
            repo,
            otpStore,
            opts,
            NullLogger<UnverifiedAccountCleanupProcessor>.Instance,
            reminder,
            clock);
    }

    [Fact]
    public async Task RunOnce_DeletesOnlyUnverifiedAccountsOlderThan24h_AndClearsTheirOtps()
    {
        var clock = new FakeTimeProvider();
        var now = clock.GetUtcNow();
        var otpStore = new InMemoryOtpSessionStore();

        var repo = new FakeUnverifiedAccountRepository()
            .Add(1, "expired_unverified_1", now.AddHours(-25))
            .Add(2, "expired_unverified_2", now.AddHours(-24))       // đúng mốc 24h -> xóa
            .Add(3, "fresh_unverified", now.AddHours(-10))           // mới 10h -> giữ lại
            .Add(4, "old_but_verified", now.AddHours(-48), isVerified: true); // đã kích hoạt -> giữ lại

        otpStore.Store("expired_unverified_1", "111111", now.AddMinutes(-2));
        otpStore.Store("fresh_unverified", "333333", now.AddMinutes(-1));

        var processor = CreateProcessor(repo, otpStore, clock);
        var summary = await processor.RunOnceAsync();

        Assert.Equal(2, summary.DeletedCount);
        Assert.False(repo.Contains(1));
        Assert.False(repo.Contains(2));
        Assert.True(repo.Contains(3));
        Assert.True(repo.Contains(4));

        Assert.False(otpStore.Exists("expired_unverified_1"));
        Assert.True(otpStore.Exists("fresh_unverified"));
    }

    [Fact]
    public async Task RunOnce_RechecksStatusBeforeDelete_SkipsAccountActivatedConcurrently()
    {
        var clock = new FakeTimeProvider();
        var now = clock.GetUtcNow();
        var otpStore = new InMemoryOtpSessionStore();
        var repo = new FakeUnverifiedAccountRepository()
            .Add(10, "just_verified_in_time", now.AddHours(-26))
            .Add(11, "still_unverified", now.AddHours(-26));

        // Giả lập user 10 hoàn tất nhập OTP ngay sau khi lọt vào danh sách quét nhưng trước lệnh xóa
        repo.BeforeDeleteHook = id =>
        {
            if (id == 10) repo.Activate(10);
        };

        var processor = CreateProcessor(repo, otpStore, clock);
        var summary = await processor.RunOnceAsync();

        Assert.Equal(2, summary.ScannedCount);
        Assert.Equal(1, summary.DeletedCount);
        Assert.Equal(1, summary.SkippedActivatedCount);
        Assert.True(repo.Contains(10));  // user vừa kích hoạt không bị xóa nhầm
        Assert.False(repo.Contains(11));
    }

    [Fact]
    public async Task RunOnce_ProcessesMultipleBatches_AndIsolatesPerAccountErrors()
    {
        var clock = new FakeTimeProvider();
        var now = clock.GetUtcNow();
        var otpStore = new InMemoryOtpSessionStore();
        var repo = new FakeUnverifiedAccountRepository()
            .Add(1, "user_ok_1", now.AddHours(-30))
            .Add(2, "user_fail", now.AddHours(-29), throwOnDelete: true)
            .Add(3, "user_ok_2", now.AddHours(-28))
            .Add(4, "user_ok_3", now.AddHours(-27))
            .Add(5, "user_ok_4", now.AddHours(-26));

        // BatchSize = 2 -> cần tối thiểu 3 vòng lặp batch, lỗi ở user 2 không làm dừng batch
        var processor = CreateProcessor(
            repo,
            otpStore,
            clock,
            new UnverifiedAccountCleanupOptions { BatchSize = 2 });

        var summary = await processor.RunOnceAsync();

        Assert.Equal(5, summary.ScannedCount);
        Assert.Equal(4, summary.DeletedCount);
        Assert.Equal(1, summary.FailedCount);
        Assert.True(repo.Contains(2));
        Assert.False(repo.Contains(1));
        Assert.False(repo.Contains(5));
    }

    [Fact]
    public async Task RunOnce_SendsReminderOnce_WhenAccountApproaches24hDeadline()
    {
        var clock = new FakeTimeProvider();
        var now = clock.GetUtcNow();
        var otpStore = new InMemoryOtpSessionStore();
        var reminder = new FakeReminderSender();

        var repo = new FakeUnverifiedAccountRepository()
            .Add(20, "near_expiry", now.AddHours(-23), email: "near@example.com")  // còn 1h nữa hết hạn -> nhắc
            .Add(21, "too_early", now.AddHours(-10), email: "early@example.com")   // còn 14h -> chưa nhắc
            .Add(22, "no_email", now.AddHours(-23), email: null);                  // không có email -> bỏ qua

        var processor = CreateProcessor(
            repo,
            otpStore,
            clock,
            new UnverifiedAccountCleanupOptions
            {
                ExpirationWindow = TimeSpan.FromHours(24),
                ReminderLeadTime = TimeSpan.FromHours(2),
                EnableReminder = true
            },
            reminder);

        var firstRun = await processor.RunOnceAsync();
        Assert.Equal(1, firstRun.RemindersSentCount);
        Assert.Single(reminder.Sent);
        Assert.Equal(20, reminder.Sent[0].UserId);

        // Quét lần 2 sau 5 phút: không gửi spam email trùng lặp cho user 20
        clock.Advance(TimeSpan.FromMinutes(5));
        var secondRun = await processor.RunOnceAsync();
        Assert.Equal(0, secondRun.RemindersSentCount);
        Assert.Single(reminder.Sent);

        // Sau 2 giờ nữa (đã quá 24h): cả user 20 và user 22 đều quá 24h nên bị xóa sạch, user 21 (12h) giữ nguyên
        clock.Advance(TimeSpan.FromHours(2));
        var thirdRun = await processor.RunOnceAsync();
        Assert.Equal(2, thirdRun.DeletedCount);
        Assert.False(repo.Contains(20));
        Assert.False(repo.Contains(22));
        Assert.True(repo.Contains(21));
    }

    [Fact]
    public void OtpSessionStore_Enforces5MinuteExpiry_And5WrongAttemptsLimit()
    {
        var clock = new FakeTimeProvider();
        var store = new InMemoryOtpSessionStore();

        store.Store("player1", "123456", clock.GetUtcNow());
        for (int i = 4; i >= 0; i--)
        {
            var wrong = store.Verify("player1", "000000", clock.GetUtcNow());
            Assert.Equal(OtpVerifyStatus.WrongCode, wrong.Status);
            Assert.Equal(i, wrong.RemainingAttempts);
        }

        var lockedOut = store.Verify("player1", "123456", clock.GetUtcNow());
        Assert.Equal(OtpVerifyStatus.TooManyAttempts, lockedOut.Status);

        store.Store("player2", "654321", clock.GetUtcNow());
        clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(1, store.PurgeExpired(clock.GetUtcNow()));
        Assert.False(store.Exists("player2"));
    }
}
