using System.Collections.Concurrent;
using CoTuong.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoTuong.Api.Services;

/// <summary>Cấu hình tiến trình định kỳ dọn tài khoản chưa kích hoạt sau 24h (SPAC-17).</summary>
public class UnverifiedAccountCleanupOptions
{
    public const string SectionName = "AccountCleanup";

    /// <summary>Chu kỳ quét định kỳ (mặc định 5 phút/lần).</summary>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Thời hạn tối đa để kích hoạt tài khoản kể từ lúc tạo (mặc định 24 giờ).</summary>
    public TimeSpan ExpirationWindow { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Số lượng tài khoản xử lý tối đa trong mỗi lô (batch) để tránh khóa bảng lâu.</summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>Bật/tắt gửi thông báo nhắc kích hoạt trước khi tài khoản hết hạn 24h.</summary>
    public bool EnableReminder { get; set; } = true;

    /// <summary>Khoảng thời gian nhắc trước khi chạm mốc hết hạn 24h (mặc định trước 2 giờ).</summary>
    public TimeSpan ReminderLeadTime { get; set; } = TimeSpan.FromHours(2);
}

public record UnverifiedUserCandidate(long Id, string Username, string? Email, DateTimeOffset CreatedAt);

public record AccountCleanupRunSummary(
    int ScannedCount,
    int DeletedCount,
    int SkippedActivatedCount,
    int FailedCount,
    int RemindersSentCount,
    int PurgedOtpCount);

/// <summary>Truy xuất và xóa an toàn tài khoản chưa kích hoạt kèm dữ liệu tạm liên quan (SPAC-17).</summary>
public interface IUnverifiedAccountRepository
{
    Task<IReadOnlyList<UnverifiedUserCandidate>> GetExpiredBatchAsync(
        DateTimeOffset createdOnOrBefore,
        IReadOnlyCollection<long> excludeIds,
        int batchSize,
        CancellationToken ct = default);

    Task<IReadOnlyList<UnverifiedUserCandidate>> GetReminderCandidatesAsync(
        DateTimeOffset createdAfter,
        DateTimeOffset createdOnOrBefore,
        int maxCount,
        CancellationToken ct = default);

    /// <summary>
    /// Kiểm tra lại trạng thái ngay trước khi xóa: nếu tài khoản vừa kích hoạt kịp thời thì bỏ qua (trả về false).
    /// Đồng thời dọn sạch lời mời/phòng tạm liên quan trước khi xóa bản ghi User.
    /// </summary>
    Task<bool> DeleteIfStillUnverifiedAsync(long userId, CancellationToken ct = default);
}

public class EfUnverifiedAccountRepository : IUnverifiedAccountRepository
{
    private readonly AppDbContext _db;

    public EfUnverifiedAccountRepository(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<UnverifiedUserCandidate>> GetExpiredBatchAsync(
        DateTimeOffset createdOnOrBefore,
        IReadOnlyCollection<long> excludeIds,
        int batchSize,
        CancellationToken ct = default)
    {
        var query = _db.Users
            .AsNoTracking()
            .Where(u => !u.IsVerified && u.CreatedAt <= createdOnOrBefore);

        if (excludeIds.Count > 0)
            query = query.Where(u => !excludeIds.Contains(u.Id));

        return await query
            .OrderBy(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .Take(batchSize)
            .Select(u => new UnverifiedUserCandidate(u.Id, u.Username, u.Email, u.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<UnverifiedUserCandidate>> GetReminderCandidatesAsync(
        DateTimeOffset createdAfter,
        DateTimeOffset createdOnOrBefore,
        int maxCount,
        CancellationToken ct = default)
    {
        return await _db.Users
            .AsNoTracking()
            .Where(u => !u.IsVerified
                        && u.Email != null
                        && u.Email != ""
                        && u.CreatedAt > createdAfter
                        && u.CreatedAt <= createdOnOrBefore)
            .OrderBy(u => u.CreatedAt)
            .Take(maxCount)
            .Select(u => new UnverifiedUserCandidate(u.Id, u.Username, u.Email, u.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<bool> DeleteIfStillUnverifiedAsync(long userId, CancellationToken ct = default)
    {
        // Tải tươi từ CSDL ngay trước khi xóa để không xóa nhầm tài khoản vừa xác thực OTP xong
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.IsVerified)
            return false;

        // Dọn dữ liệu tạm liên quan để tránh lỗi ràng buộc khóa ngoại (Restrict)
        var relatedInvites = await _db.RoomInvites
            .Where(i => i.InviteeId == userId)
            .ToListAsync(ct);
        if (relatedInvites.Count > 0)
            _db.RoomInvites.RemoveRange(relatedInvites);

        var guestRooms = await _db.Rooms
            .Where(r => r.GuestId == userId && r.Status != "PLAYING")
            .ToListAsync(ct);
        foreach (var room in guestRooms)
        {
            room.GuestId = null;
            room.GuestReady = false;
        }

        var hostedNonPlayingRooms = await _db.Rooms
            .Where(r => r.HostId == userId && r.Status != "PLAYING" && r.GuestId == null)
            .ToListAsync(ct);
        if (hostedNonPlayingRooms.Count > 0)
        {
            var roomIds = hostedNonPlayingRooms.Select(r => r.Id).ToList();
            var roomInvites = await _db.RoomInvites.Where(i => roomIds.Contains(i.RoomId)).ToListAsync(ct);
            if (roomInvites.Count > 0)
                _db.RoomInvites.RemoveRange(roomInvites);
            _db.Rooms.RemoveRange(hostedNonPlayingRooms);
        }

        _db.Users.Remove(user);
        await _db.SaveChangesAsync(ct);
        return true;
    }
}

/// <summary>Gửi thông báo nhắc người dùng kích hoạt tài khoản trước khi bị xóa sau 24h (SPAC-17).</summary>
public interface IActivationReminderSender
{
    Task SendReminderAsync(UnverifiedUserCandidate user, DateTimeOffset expiresAt, CancellationToken ct = default);
}

public class LoggingActivationReminderSender : IActivationReminderSender
{
    private readonly ILogger<LoggingActivationReminderSender> _logger;

    public LoggingActivationReminderSender(ILogger<LoggingActivationReminderSender> logger) => _logger = logger;

    public Task SendReminderAsync(UnverifiedUserCandidate user, DateTimeOffset expiresAt, CancellationToken ct = default)
    {
        _logger.LogInformation(
            "[SPAC-17] Gửi nhắc kích hoạt tới {Email} (username: {Username}, hết hạn lúc: {ExpiresAt:O})",
            user.Email,
            user.Username,
            expiresAt);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Bộ xử lý nghiệp vụ dọn tài khoản chưa kích hoạt sau 24h (SPAC-17):
/// quét theo lô, kiểm tra lại trạng thái trước khi xóa, dọn OTP/phiên xác thực và gửi nhắc trước hạn.
/// </summary>
public class UnverifiedAccountCleanupProcessor
{
    private readonly IUnverifiedAccountRepository _repository;
    private readonly IOtpSessionStore _otpStore;
    private readonly IActivationReminderSender? _reminderSender;
    private readonly UnverifiedAccountCleanupOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<UnverifiedAccountCleanupProcessor> _logger;

    // Đánh dấu các user đã được gửi email nhắc để không gửi trùng lặp ở các chu kỳ quét kế tiếp
    private readonly ConcurrentDictionary<long, DateTimeOffset> _remindedUsers;

    public UnverifiedAccountCleanupProcessor(
        IUnverifiedAccountRepository repository,
        IOtpSessionStore otpStore,
        IOptions<UnverifiedAccountCleanupOptions> options,
        ILogger<UnverifiedAccountCleanupProcessor> logger,
        IActivationReminderSender? reminderSender = null,
        TimeProvider? timeProvider = null,
        ConcurrentDictionary<long, DateTimeOffset>? remindedTracker = null)
    {
        _repository = repository;
        _otpStore = otpStore;
        _options = options.Value;
        _logger = logger;
        _reminderSender = reminderSender;
        _time = timeProvider ?? TimeProvider.System;
        _remindedUsers = remindedTracker ?? new ConcurrentDictionary<long, DateTimeOffset>();

        if (_options.BatchSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "BatchSize phải lớn hơn 0.");
        if (_options.ExpirationWindow <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options), "ExpirationWindow phải lớn hơn 0.");
    }

    public async Task<AccountCleanupRunSummary> RunOnceAsync(CancellationToken ct = default)
    {
        var now = _time.GetUtcNow();
        var expirationCutoff = now - _options.ExpirationWindow;

        int purgedOtps = _otpStore.PurgeExpired(now);
        int remindersSent = await ProcessRemindersAsync(expirationCutoff, ct);

        int scanned = 0;
        int deleted = 0;
        int skippedActivated = 0;
        int failed = 0;
        var visitedIds = new HashSet<long>();

        while (!ct.IsCancellationRequested)
        {
            var batch = await _repository.GetExpiredBatchAsync(
                expirationCutoff,
                visitedIds,
                _options.BatchSize,
                ct);

            if (batch.Count == 0)
                break;

            foreach (var candidate in batch)
            {
                ct.ThrowIfCancellationRequested();
                visitedIds.Add(candidate.Id);
                scanned++;

                try
                {
                    bool wasDeleted = await _repository.DeleteIfStillUnverifiedAsync(candidate.Id, ct);
                    if (wasDeleted)
                    {
                        _otpStore.Remove(candidate.Username);
                        _remindedUsers.TryRemove(candidate.Id, out _);
                        deleted++;
                    }
                    else
                    {
                        skippedActivated++;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed++;
                    _logger.LogError(
                        ex,
                        "[SPAC-17] Lỗi khi xóa tài khoản chưa kích hoạt Id={UserId}, Username={Username}",
                        candidate.Id,
                        candidate.Username);
                }
            }

            if (batch.Count < _options.BatchSize)
                break;
        }

        if (scanned > 0 || remindersSent > 0 || purgedOtps > 0)
        {
            _logger.LogInformation(
                "[SPAC-17] Hoàn tất chu kỳ dọn tài khoản: Quét={Scanned}, Đã xóa={Deleted}, Bỏ qua do đã kích hoạt={Skipped}, Lỗi={Failed}, Nhắc hẹn={Reminded}, OTP hết hạn={PurgedOtps}",
                scanned,
                deleted,
                skippedActivated,
                failed,
                remindersSent,
                purgedOtps);
        }

        return new AccountCleanupRunSummary(
            scanned,
            deleted,
            skippedActivated,
            failed,
            remindersSent,
            purgedOtps);
    }

    private async Task<int> ProcessRemindersAsync(DateTimeOffset expirationCutoff, CancellationToken ct)
    {
        if (!_options.EnableReminder || _reminderSender is null || _options.ReminderLeadTime <= TimeSpan.Zero)
            return 0;

        var reminderCutoff = expirationCutoff + _options.ReminderLeadTime;
        var candidates = await _repository.GetReminderCandidatesAsync(
            expirationCutoff,
            reminderCutoff,
            _options.BatchSize,
            ct);

        int sent = 0;
        foreach (var user in candidates)
        {
            if (!_remindedUsers.TryAdd(user.Id, _time.GetUtcNow()))
                continue;

            try
            {
                var expiresAt = user.CreatedAt + _options.ExpirationWindow;
                await _reminderSender.SendReminderAsync(user, expiresAt, ct);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _remindedUsers.TryRemove(user.Id, out _);
                _logger.LogWarning(
                    ex,
                    "[SPAC-17] Không gửi được thông báo nhắc kích hoạt cho Username={Username}",
                    user.Username);
            }
        }

        return sent;
    }
}

/// <summary>BackgroundService chạy định kỳ theo lịch để xóa tài khoản chưa kích hoạt sau 24h (SPAC-17).</summary>
public class UnverifiedAccountCleanupHostedService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly UnverifiedAccountCleanupOptions _options;
    private readonly ILogger<UnverifiedAccountCleanupHostedService> _logger;
    private readonly ConcurrentDictionary<long, DateTimeOffset> _remindedTracker = new();

    public UnverifiedAccountCleanupHostedService(
        IServiceProvider serviceProvider,
        IOptions<UnverifiedAccountCleanupOptions> options,
        ILogger<UnverifiedAccountCleanupHostedService> logger)
    {
        _serviceProvider = serviceProvider;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = _options.CheckInterval > TimeSpan.Zero
            ? _options.CheckInterval
            : TimeSpan.FromMinutes(5);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<IUnverifiedAccountRepository>();
                var otpStore = scope.ServiceProvider.GetRequiredService<IOtpSessionStore>();
                var opts = scope.ServiceProvider.GetRequiredService<IOptions<UnverifiedAccountCleanupOptions>>();
                var procLogger = scope.ServiceProvider.GetRequiredService<ILogger<UnverifiedAccountCleanupProcessor>>();
                var reminder = scope.ServiceProvider.GetService<IActivationReminderSender>();
                var time = scope.ServiceProvider.GetService<TimeProvider>();

                var processor = new UnverifiedAccountCleanupProcessor(
                    repo,
                    otpStore,
                    opts,
                    procLogger,
                    reminder,
                    time,
                    _remindedTracker);

                await processor.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[SPAC-17] Lỗi không mong muốn trong tiến trình nền dọn tài khoản chưa kích hoạt.");
            }

            await Task.Delay(interval, stoppingToken);
        }
    }
}
