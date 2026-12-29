using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace CoTuong.Api.Services;

public record LoginLockoutCheck(bool IsLockedOut, int RemainingMinutes);

public record FailedLoginOutcome(bool IsNowLockedOut, int RemainingAttempts, int LockoutMinutes);

public enum ResetOtpRequestStatus
{
    Allowed,
    CooldownActive,
    HourlyLimitExceeded
}

public record ResetOtpRequestCheck(ResetOtpRequestStatus Status, int RetryAfterSeconds = 0);

public enum ResetOtpVerifyStatus
{
    Success,
    NotFound,
    Expired,
    TooManyAttempts,
    WrongCode
}

public record ResetOtpVerifyResult(ResetOtpVerifyStatus Status, int RemainingAttempts = 0, string? ResetToken = null);

/// <summary>
/// Lưu trạng thái bảo mật phiên đăng nhập, khóa 15 phút, tài khoản bị đình chỉ,
/// và quy trình OTP/token đặt lại mật khẩu cho SPAC-28 (không thay đổi DB schema).
/// </summary>
public interface IAuthSecurityStateStore
{
    // Lockout 15 phút sau 5 lần sai liên tiếp
    LoginLockoutCheck CheckLoginLockout(long userId, DateTimeOffset now);
    FailedLoginOutcome RecordFailedLogin(long userId, DateTimeOffset now);
    void ResetFailedLogins(long userId);

    // Trạng thái đình chỉ/khóa tài khoản
    bool IsAccountSuspended(long userId);
    void SetAccountSuspended(long userId, bool suspended);

    // Thu hồi phiên JWT (logout & đổi/đặt lại mật khẩu) và theo dõi idle timeout 30 phút
    void RegisterSession(string jti, long userId, DateTimeOffset issuedAt, DateTimeOffset absoluteExpiresAt, bool rememberMe);
    bool TryTouchSession(string jti, long userId, DateTimeOffset issuedAt, DateTimeOffset absoluteExpiresAt, DateTimeOffset now, TimeSpan idleTimeout, bool isInActiveMatch);
    bool TouchSessionActivity(string jti, long userId, DateTimeOffset issuedAt, DateTimeOffset absoluteExpiresAt, DateTimeOffset now);
    DateTimeOffset? GetSessionLastActivity(string jti);
    void RevokeToken(string jti, DateTimeOffset expiresAt);
    void RevokeAllUserSessions(long userId, DateTimeOffset revokedAt);
    bool IsTokenRevoked(long userId, string jti, DateTimeOffset issuedAt);

    // Quên mật khẩu: rate limit 5 lần/giờ, cooldown 60s, OTP 5p (5 lần sai), reset token 10p
    ResetOtpRequestCheck CheckAndRecordResetOtpRequest(string email, DateTimeOffset now);
    void StoreResetOtp(string email, long userId, string otp, DateTimeOffset now);
    ResetOtpVerifyResult VerifyResetOtp(string email, string otp, DateTimeOffset now);
    bool TryValidateResetToken(string email, string resetToken, DateTimeOffset now, out long userId);
    void ConsumeResetToken(string email);
}

public class InMemoryAuthSecurityStateStore : IAuthSecurityStateStore
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public const int MaxResetRequestsPerHour = 5;
    public static readonly TimeSpan ResetHourlyWindow = TimeSpan.FromHours(1);
    public static readonly TimeSpan ResetCooldown = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan ResetOtpLifetime = TimeSpan.FromMinutes(5);
    public const int MaxResetOtpWrongAttempts = 5;
    public static readonly TimeSpan ResetTokenLifetime = TimeSpan.FromMinutes(10);

    private sealed class LoginLockState
    {
        public int FailedCount { get; set; }
        public DateTimeOffset? LockoutEnd { get; set; }
    }

    private sealed class ResetOtpEntry
    {
        public long UserId { get; init; }
        public string Otp { get; init; } = "";
        public DateTimeOffset CreatedAt { get; init; }
        public int WrongCount { get; set; }
    }

    private sealed class ResetTokenEntry
    {
        public long UserId { get; init; }
        public string Token { get; init; } = "";
        public DateTimeOffset ExpiresAt { get; init; }
    }

    private sealed class SessionActivityState
    {
        public long UserId { get; init; }
        public DateTimeOffset LastActivityAt { get; set; }
        public DateTimeOffset AbsoluteExpiresAt { get; init; }
        public bool RememberMe { get; init; }
    }

    private readonly ConcurrentDictionary<long, LoginLockState> _loginLocks = new();
    private readonly ConcurrentDictionary<long, bool> _suspendedUsers = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _revokedJtis = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SessionActivityState> _sessionActivities = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<long, DateTimeOffset> _userSessionsRevokedBefore = new();

    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _resetRequestHistory =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ResetOtpEntry> _resetOtps =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ResetTokenEntry> _resetTokens =
        new(StringComparer.OrdinalIgnoreCase);

    public LoginLockoutCheck CheckLoginLockout(long userId, DateTimeOffset now)
    {
        if (!_loginLocks.TryGetValue(userId, out var state))
            return new LoginLockoutCheck(false, 0);

        lock (state)
        {
            if (state.LockoutEnd is null)
                return new LoginLockoutCheck(false, 0);

            if (now >= state.LockoutEnd.Value)
            {
                state.FailedCount = 0;
                state.LockoutEnd = null;
                return new LoginLockoutCheck(false, 0);
            }

            int remainingMinutes = Math.Max(1, (int)Math.Ceiling((state.LockoutEnd.Value - now).TotalMinutes));
            return new LoginLockoutCheck(true, remainingMinutes);
        }
    }

    public FailedLoginOutcome RecordFailedLogin(long userId, DateTimeOffset now)
    {
        var state = _loginLocks.GetOrAdd(userId, _ => new LoginLockState());
        lock (state)
        {
            if (state.LockoutEnd.HasValue && now >= state.LockoutEnd.Value)
            {
                state.FailedCount = 0;
                state.LockoutEnd = null;
            }

            state.FailedCount++;
            if (state.FailedCount >= MaxFailedLogins)
            {
                state.LockoutEnd = now.Add(LockoutDuration);
                state.FailedCount = 0;
                return new FailedLoginOutcome(true, 0, (int)LockoutDuration.TotalMinutes);
            }

            return new FailedLoginOutcome(false, MaxFailedLogins - state.FailedCount, 0);
        }
    }

    public void ResetFailedLogins(long userId)
        => _loginLocks.TryRemove(userId, out _);

    public bool IsAccountSuspended(long userId)
        => _suspendedUsers.TryGetValue(userId, out var suspended) && suspended;

    public void SetAccountSuspended(long userId, bool suspended)
    {
        if (suspended)
            _suspendedUsers[userId] = true;
        else
            _suspendedUsers.TryRemove(userId, out _);
    }

    public void RegisterSession(string jti, long userId, DateTimeOffset issuedAt, DateTimeOffset absoluteExpiresAt, bool rememberMe)
    {
        if (string.IsNullOrWhiteSpace(jti)) return;

        _sessionActivities[jti] = new SessionActivityState
        {
            UserId = userId,
            LastActivityAt = issuedAt,
            AbsoluteExpiresAt = absoluteExpiresAt,
            RememberMe = rememberMe
        };
    }

    public bool TryTouchSession(
        string jti,
        long userId,
        DateTimeOffset issuedAt,
        DateTimeOffset absoluteExpiresAt,
        DateTimeOffset now,
        TimeSpan idleTimeout,
        bool isInActiveMatch)
    {
        if (string.IsNullOrWhiteSpace(jti))
            return false;

        var session = _sessionActivities.GetOrAdd(jti, _ => new SessionActivityState
        {
            UserId = userId,
            LastActivityAt = issuedAt,
            AbsoluteExpiresAt = absoluteExpiresAt,
            RememberMe = false
        });

        lock (session)
        {
            var idleDuration = now - session.LastActivityAt;
            if (idleDuration >= idleTimeout)
            {
                if (isInActiveMatch)
                {
                    // Ngoại lệ khi đang thi đấu: không tự động hết phiên và cập nhật lại mốc hoạt động
                    session.LastActivityAt = now;
                    return true;
                }

                // Hết hạn do không hoạt động -> thu hồi ngay phiên này
                _sessionActivities.TryRemove(jti, out _);
                _revokedJtis[jti] = absoluteExpiresAt;
                return false;
            }

            session.LastActivityAt = now;
            return true;
        }
    }

    public bool TouchSessionActivity(string jti, long userId, DateTimeOffset issuedAt, DateTimeOffset absoluteExpiresAt, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(jti) || IsTokenRevoked(userId, jti, issuedAt) || IsAccountSuspended(userId))
            return false;

        var session = _sessionActivities.GetOrAdd(jti, _ => new SessionActivityState
        {
            UserId = userId,
            LastActivityAt = issuedAt,
            AbsoluteExpiresAt = absoluteExpiresAt,
            RememberMe = false
        });

        lock (session)
        {
            if (session.UserId != userId)
                return false;

            session.LastActivityAt = now;
            return true;
        }
    }

    public DateTimeOffset? GetSessionLastActivity(string jti)
    {
        if (string.IsNullOrWhiteSpace(jti) || !_sessionActivities.TryGetValue(jti, out var session))
            return null;

        lock (session)
        {
            return session.LastActivityAt;
        }
    }

    public void RevokeToken(string jti, DateTimeOffset expiresAt)
    {
        if (!string.IsNullOrWhiteSpace(jti))
        {
            _sessionActivities.TryRemove(jti, out _);
            _revokedJtis[jti] = expiresAt;
        }
    }

    public void RevokeAllUserSessions(long userId, DateTimeOffset revokedAt)
    {
        _userSessionsRevokedBefore.AddOrUpdate(
            userId,
            revokedAt,
            (_, existing) => revokedAt > existing ? revokedAt : existing);
    }

    public bool IsTokenRevoked(long userId, string jti, DateTimeOffset issuedAt)
    {
        if (!string.IsNullOrWhiteSpace(jti) && _revokedJtis.ContainsKey(jti))
            return true;

        if (_userSessionsRevokedBefore.TryGetValue(userId, out var revokedAt) && issuedAt <= revokedAt)
            return true;

        return false;
    }

    public ResetOtpRequestCheck CheckAndRecordResetOtpRequest(string email, DateTimeOffset now)
    {
        string key = email.Trim();
        var history = _resetRequestHistory.GetOrAdd(key, _ => new List<DateTimeOffset>());

        lock (history)
        {
            var cutoff = now - ResetHourlyWindow;
            history.RemoveAll(t => t <= cutoff);

            if (history.Count > 0)
            {
                var last = history[^1];
                var elapsed = now - last;
                if (elapsed < ResetCooldown)
                {
                    int retry = Math.Max(1, (int)Math.Ceiling((ResetCooldown - elapsed).TotalSeconds));
                    return new ResetOtpRequestCheck(ResetOtpRequestStatus.CooldownActive, retry);
                }
            }

            if (history.Count >= MaxResetRequestsPerHour)
            {
                var oldest = history[0];
                int retry = Math.Max(1, (int)Math.Ceiling((oldest.Add(ResetHourlyWindow) - now).TotalSeconds));
                return new ResetOtpRequestCheck(ResetOtpRequestStatus.HourlyLimitExceeded, retry);
            }

            history.Add(now);
            return new ResetOtpRequestCheck(ResetOtpRequestStatus.Allowed);
        }
    }

    public void StoreResetOtp(string email, long userId, string otp, DateTimeOffset now)
    {
        string key = email.Trim();
        // OTP mới vô hiệu hóa ngay OTP cũ (và reset token cũ nếu có)
        _resetTokens.TryRemove(key, out _);
        _resetOtps[key] = new ResetOtpEntry
        {
            UserId = userId,
            Otp = otp,
            CreatedAt = now,
            WrongCount = 0
        };
    }

    public ResetOtpVerifyResult VerifyResetOtp(string email, string otp, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(email))
            return new ResetOtpVerifyResult(ResetOtpVerifyStatus.NotFound);

        string key = email.Trim();
        if (!_resetOtps.TryGetValue(key, out var entry))
            return new ResetOtpVerifyResult(ResetOtpVerifyStatus.NotFound);

        lock (entry)
        {
            if (entry.CreatedAt < now - ResetOtpLifetime)
            {
                _resetOtps.TryRemove(key, out _);
                return new ResetOtpVerifyResult(ResetOtpVerifyStatus.Expired);
            }

            if (entry.WrongCount >= MaxResetOtpWrongAttempts)
            {
                _resetOtps.TryRemove(key, out _);
                return new ResetOtpVerifyResult(ResetOtpVerifyStatus.TooManyAttempts);
            }

            if (!string.Equals(entry.Otp, otp?.Trim(), StringComparison.Ordinal))
            {
                entry.WrongCount++;
                int remaining = Math.Max(0, MaxResetOtpWrongAttempts - entry.WrongCount);
                if (entry.WrongCount >= MaxResetOtpWrongAttempts)
                {
                    // Lần sai thứ 5 vô hiệu hóa OTP ngay lập tức
                    _resetOtps.TryRemove(key, out _);
                    return new ResetOtpVerifyResult(ResetOtpVerifyStatus.TooManyAttempts, 0);
                }

                return new ResetOtpVerifyResult(ResetOtpVerifyStatus.WrongCode, remaining);
            }

            // OTP chỉ dùng một lần -> xóa ngay và cấp resetToken hiệu lực 10 phút
            _resetOtps.TryRemove(key, out _);
            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .Replace("+", "-")
                .Replace("/", "_")
                .TrimEnd('=');

            _resetTokens[key] = new ResetTokenEntry
            {
                UserId = entry.UserId,
                Token = token,
                ExpiresAt = now.Add(ResetTokenLifetime)
            };

            return new ResetOtpVerifyResult(ResetOtpVerifyStatus.Success, 0, token);
        }
    }

    public bool TryValidateResetToken(string email, string resetToken, DateTimeOffset now, out long userId)
    {
        userId = 0;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(resetToken))
            return false;

        string key = email.Trim();
        if (!_resetTokens.TryGetValue(key, out var entry))
            return false;

        if (now > entry.ExpiresAt)
        {
            _resetTokens.TryRemove(key, out _);
            return false;
        }

        var expectedBytes = System.Text.Encoding.UTF8.GetBytes(entry.Token);
        var actualBytes = System.Text.Encoding.UTF8.GetBytes(resetToken.Trim());
        if (expectedBytes.Length != actualBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
        {
            return false;
        }

        userId = entry.UserId;
        return true;
    }

    public void ConsumeResetToken(string email)
    {
        if (!string.IsNullOrWhiteSpace(email))
            _resetTokens.TryRemove(email.Trim(), out _);
    }
}
