using System.Collections.Concurrent;

namespace CoTuong.Api.Services;

public enum OtpVerifyStatus
{
    Success,
    NotFound,
    Expired,
    TooManyAttempts,
    WrongCode
}

public record OtpVerifyResult(OtpVerifyStatus Status, int RemainingAttempts = 0);

/// <summary>Quản lý phiên OTP kích hoạt tài khoản tạm thời trong vùng nhớ (SPAC-15, SPAC-16, SPAC-17).</summary>
public interface IOtpSessionStore
{
    void Store(string username, string otp, DateTimeOffset createdAt);
    OtpVerifyResult Verify(string username, string otp, DateTimeOffset now);
    bool Remove(string username);
    bool Exists(string username);
    int PurgeExpired(DateTimeOffset now);

    /// <summary>Kiểm tra thời gian chờ 60 giây trước khi gửi lại OTP (SPAC-15 / SPAC-16).</summary>
    bool CanResend(string username, DateTimeOffset now, out int retryAfterSeconds)
    {
        retryAfterSeconds = 0;
        return true;
    }
}

public class InMemoryOtpSessionStore : IOtpSessionStore
{
    public static readonly InMemoryOtpSessionStore Shared = new();

    private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    private const int MaxWrongAttempts = 5;

    private readonly ConcurrentDictionary<string, (string Otp, DateTimeOffset CreatedAt, int WrongCount)> _otps =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastSentAt =
        new(StringComparer.OrdinalIgnoreCase);

    public void Store(string username, string otp, DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new ArgumentException("Username không hợp lệ.", nameof(username));

        string key = username.Trim();
        _otps[key] = (otp, createdAt, 0);
        _lastSentAt[key] = createdAt;
    }

    public OtpVerifyResult Verify(string username, string otp, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(username) || !_otps.TryGetValue(username.Trim(), out var entry))
            return new OtpVerifyResult(OtpVerifyStatus.NotFound);

        string key = username.Trim();

        if (entry.CreatedAt < now - OtpLifetime)
        {
            _otps.TryRemove(key, out _);
            return new OtpVerifyResult(OtpVerifyStatus.Expired);
        }

        if (entry.WrongCount >= MaxWrongAttempts)
        {
            _otps.TryRemove(key, out _);
            return new OtpVerifyResult(OtpVerifyStatus.TooManyAttempts);
        }

        if (entry.Otp != otp)
        {
            int nextWrong = entry.WrongCount + 1;
            // Giữ tương thích với test SPAC-17 (trả WrongCode, RemainingAttempts = 0 ở lần sai thứ 5),
            // đồng thời từ thời điểm này WrongCount >= MaxWrongAttempts nên OTP đã bị vô hiệu hóa không thể dùng đúng được nữa.
            _otps[key] = (entry.Otp, entry.CreatedAt, nextWrong);
            return new OtpVerifyResult(OtpVerifyStatus.WrongCode, Math.Max(0, MaxWrongAttempts - nextWrong));
        }

        _otps.TryRemove(key, out _);
        _lastSentAt.TryRemove(key, out _);
        return new OtpVerifyResult(OtpVerifyStatus.Success);
    }

    public bool CanResend(string username, DateTimeOffset now, out int retryAfterSeconds)
    {
        retryAfterSeconds = 0;
        if (string.IsNullOrWhiteSpace(username))
            return true;

        string key = username.Trim();
        if (!_lastSentAt.TryGetValue(key, out var lastSent))
            return true;

        var elapsed = now - lastSent;
        if (elapsed >= ResendCooldown)
            return true;

        retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((ResendCooldown - elapsed).TotalSeconds));
        return false;
    }

    public bool Remove(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
            return false;

        string key = username.Trim();
        _lastSentAt.TryRemove(key, out _);
        return _otps.TryRemove(key, out _);
    }

    public bool Exists(string username)
        => !string.IsNullOrWhiteSpace(username) && _otps.ContainsKey(username.Trim());

    public int PurgeExpired(DateTimeOffset now)
    {
        int removed = 0;
        var cutoff = now - OtpLifetime;

        foreach (var kvp in _otps)
        {
            if ((kvp.Value.CreatedAt < cutoff || kvp.Value.WrongCount >= MaxWrongAttempts) &&
                ((ICollection<KeyValuePair<string, (string, DateTimeOffset, int)>>)_otps).Remove(kvp))
            {
                removed++;
            }
        }

        return removed;
    }
}
