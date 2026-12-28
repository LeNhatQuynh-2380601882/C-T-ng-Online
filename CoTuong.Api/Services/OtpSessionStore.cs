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

/// <summary>Quản lý phiên OTP kích hoạt tài khoản tạm thời trong vùng nhớ (SPAC-17).</summary>
public interface IOtpSessionStore
{
    void Store(string username, string otp, DateTimeOffset createdAt);
    OtpVerifyResult Verify(string username, string otp, DateTimeOffset now);
    bool Remove(string username);
    bool Exists(string username);
    int PurgeExpired(DateTimeOffset now);
}

public class InMemoryOtpSessionStore : IOtpSessionStore
{
    public static readonly InMemoryOtpSessionStore Shared = new();

    private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(5);
    private const int MaxWrongAttempts = 5;

    private readonly ConcurrentDictionary<string, (string Otp, DateTimeOffset CreatedAt, int WrongCount)> _otps =
        new(StringComparer.OrdinalIgnoreCase);

    public void Store(string username, string otp, DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new ArgumentException("Username không hợp lệ.", nameof(username));
        _otps[username.Trim()] = (otp, createdAt, 0);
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
            _otps[key] = (entry.Otp, entry.CreatedAt, nextWrong);
            return new OtpVerifyResult(OtpVerifyStatus.WrongCode, Math.Max(0, MaxWrongAttempts - nextWrong));
        }

        _otps.TryRemove(key, out _);
        return new OtpVerifyResult(OtpVerifyStatus.Success);
    }

    public bool Remove(string username)
        => !string.IsNullOrWhiteSpace(username) && _otps.TryRemove(username.Trim(), out _);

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
