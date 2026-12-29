using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using CoTuong.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoTuong.Api.Services;

public class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinSecretByteLength = 32;
    public const int MaxRememberMeDays = 30;
    public const string SecretEnvVarName = "JWT_SECRET_KEY";

    /// <summary>
    /// Bắt buộc cung cấp qua cấu hình an toàn (Jwt:SecretKey / Jwt__SecretKey) hoặc biến môi trường JWT_SECRET_KEY.
    /// Tuyệt đối không hardcode giá trị mặc định.
    /// </summary>
    public string SecretKey { get; set; } = "";
    public string Issuer { get; set; } = "CoTuong.Api";
    public string Audience { get; set; } = "CoTuong.Client";

    /// <summary>Thời hạn tuyệt đối của JWT phiên thường (mặc định 480 phút = 8 giờ).</summary>
    public int AccessTokenMinutes { get; set; } = 480;

    /// <summary>Thời gian không hoạt động tối đa trước khi tự động hết phiên (mặc định 30 phút).</summary>
    public int IdleTimeoutMinutes { get; set; } = 30;

    /// <summary>Thời hạn tối đa khi chọn Ghi nhớ đăng nhập (mặc định và tối đa 30 ngày).</summary>
    public int RememberMeDays { get; set; } = MaxRememberMeDays;
}

public record IssuedJwtToken(string Token, string Jti, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt);

public interface IJwtTokenService
{
    IssuedJwtToken GenerateToken(User user, bool rememberMe, DateTimeOffset now);

    ClaimsPrincipal? ValidateToken(string token, DateTimeOffset now, Func<long, bool>? isUserInActiveMatch = null);

    Task<ClaimsPrincipal?> ValidateTokenAsync(
        string token,
        DateTimeOffset now,
        Func<long, CancellationToken, Task<bool>>? isUserInActiveMatch = null,
        CancellationToken ct = default);
}

/// <summary>
/// Tạo và xác thực JWT Bearer chuẩn RFC 7519 (HS256) không cần cài thêm NuGet ngoài.
/// Phân biệt rõ thời hạn JWT tuyệt đối (exp), thời gian không hoạt động (30 phút, miễn khi đang thi đấu)
/// và Remember Me (tối đa 30 ngày). Đồng bộ thu hồi phiên với IAuthSecurityStateStore (SPAC-28, SPAC-30).
/// </summary>
public class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _options;
    private readonly IAuthSecurityStateStore _securityState;
    private readonly byte[] _signingKeyBytes;

    public JwtTokenService(IOptions<JwtOptions> options, IAuthSecurityStateStore securityState)
    {
        _options = options.Value;
        _securityState = securityState;
        _signingKeyBytes = ResolveAndValidateSigningKey(_options);
    }

    public static bool HasValidSecret(JwtOptions options)
    {
        var raw = ResolveRawSecret(options);
        return !string.IsNullOrWhiteSpace(raw) &&
               Encoding.UTF8.GetByteCount(raw) >= JwtOptions.MinSecretByteLength;
    }

    private static string ResolveRawSecret(JwtOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.SecretKey))
            return options.SecretKey.Trim();

        var envSecret = Environment.GetEnvironmentVariable(JwtOptions.SecretEnvVarName);
        return string.IsNullOrWhiteSpace(envSecret) ? "" : envSecret.Trim();
    }

    private static byte[] ResolveAndValidateSigningKey(JwtOptions options)
    {
        var raw = ResolveRawSecret(options);
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new InvalidOperationException(
                $"Thiếu cấu hình bảo mật JWT: vui lòng thiết lập 'Jwt:SecretKey' (hoặc biến môi trường 'Jwt__SecretKey' / '{JwtOptions.SecretEnvVarName}') với độ dài tối thiểu {JwtOptions.MinSecretByteLength} byte.");
        }

        var bytes = Encoding.UTF8.GetBytes(raw);
        if (bytes.Length < JwtOptions.MinSecretByteLength)
        {
            throw new InvalidOperationException(
                $"Cấu hình 'Jwt:SecretKey' quá ngắn (tối thiểu {JwtOptions.MinSecretByteLength} byte cho HS256).");
        }

        return bytes;
    }

    public IssuedJwtToken GenerateToken(User user, bool rememberMe, DateTimeOffset now)
    {
        var jti = Guid.NewGuid().ToString("N");
        int clampedRememberDays = Math.Clamp(_options.RememberMeDays, 1, JwtOptions.MaxRememberMeDays);
        var expiresAt = rememberMe
            ? now.AddDays(clampedRememberDays)
            : now.AddMinutes(Math.Max(5, _options.AccessTokenMinutes));

        var headerJson = JsonSerializer.Serialize(new { alg = "HS256", typ = "JWT" });
        var payloadJson = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["sub"] = user.Id.ToString(),
            ["unique_name"] = user.Username,
            ["email"] = user.Email ?? "",
            ["jti"] = jti,
            ["rem"] = rememberMe,
            ["iss"] = _options.Issuer,
            ["aud"] = _options.Audience,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["iat_ms"] = now.ToUnixTimeMilliseconds(),
            ["exp"] = expiresAt.ToUnixTimeSeconds()
        });

        string headerB64 = Base64UrlEncode(Encoding.UTF8.GetBytes(headerJson));
        string payloadB64 = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
        string signingInput = $"{headerB64}.{payloadB64}";
        string signatureB64 = Base64UrlEncode(ComputeHmacSha256(signingInput));

        _securityState.RegisterSession(jti, user.Id, now, expiresAt, rememberMe);

        return new IssuedJwtToken($"{signingInput}.{signatureB64}", jti, now, expiresAt);
    }

    public ClaimsPrincipal? ValidateToken(string token, DateTimeOffset now, Func<long, bool>? isUserInActiveMatch = null)
    {
        if (!TryParseVerifiedPayload(token, now, out var parsed))
            return null;

        if (!parsed.RememberMe)
        {
            var idleTimeout = TimeSpan.FromMinutes(Math.Max(1, _options.IdleTimeoutMinutes));
            bool inActiveMatch = isUserInActiveMatch?.Invoke(parsed.UserId) ?? false;
            if (!_securityState.TryTouchSession(
                    parsed.Jti,
                    parsed.UserId,
                    parsed.IssuedAt,
                    parsed.ExpiresAt,
                    now,
                    idleTimeout,
                    inActiveMatch))
            {
                return null;
            }
        }

        return BuildPrincipal(parsed);
    }

    public async Task<ClaimsPrincipal?> ValidateTokenAsync(
        string token,
        DateTimeOffset now,
        Func<long, CancellationToken, Task<bool>>? isUserInActiveMatch = null,
        CancellationToken ct = default)
    {
        if (!TryParseVerifiedPayload(token, now, out var parsed))
            return null;

        if (!parsed.RememberMe)
        {
            var idleTimeout = TimeSpan.FromMinutes(Math.Max(1, _options.IdleTimeoutMinutes));
            bool inActiveMatch = isUserInActiveMatch is not null
                && await isUserInActiveMatch(parsed.UserId, ct);

            if (!_securityState.TryTouchSession(
                    parsed.Jti,
                    parsed.UserId,
                    parsed.IssuedAt,
                    parsed.ExpiresAt,
                    now,
                    idleTimeout,
                    inActiveMatch))
            {
                return null;
            }
        }

        return BuildPrincipal(parsed);
    }

    private sealed record ParsedJwt(
        long UserId,
        string Username,
        string Email,
        string Jti,
        bool RememberMe,
        DateTimeOffset IssuedAt,
        DateTimeOffset ExpiresAt,
        long IatUnix,
        long ExpUnix);

    private bool TryParseVerifiedPayload(string token, DateTimeOffset now, out ParsedJwt parsed)
    {
        parsed = null!;
        if (string.IsNullOrWhiteSpace(token)) return false;

        var parts = token.Split('.');
        if (parts.Length != 3) return false;

        string signingInput = $"{parts[0]}.{parts[1]}";
        byte[] expectedSig = ComputeHmacSha256(signingInput);
        byte[] actualSig;
        try
        {
            actualSig = Base64UrlDecode(parts[2]);
        }
        catch
        {
            return false;
        }

        if (actualSig.Length != expectedSig.Length ||
            !CryptographicOperations.FixedTimeEquals(actualSig, expectedSig))
        {
            return false;
        }

        try
        {
            var payloadBytes = Base64UrlDecode(parts[1]);
            using var doc = JsonDocument.Parse(payloadBytes);
            var root = doc.RootElement;

            if (!root.TryGetProperty("iss", out var issEl) || issEl.GetString() != _options.Issuer)
                return false;
            if (!root.TryGetProperty("aud", out var audEl) || audEl.GetString() != _options.Audience)
                return false;
            if (!root.TryGetProperty("exp", out var expEl) || !expEl.TryGetInt64(out long expUnix))
                return false;
            if (!root.TryGetProperty("iat", out var iatEl) || !iatEl.TryGetInt64(out long iatUnix))
                return false;
            if (!root.TryGetProperty("sub", out var subEl) || !long.TryParse(subEl.GetString(), out long userId))
                return false;

            // 1. Thời hạn tuyệt đối của JWT (exp)
            var expiresAt = DateTimeOffset.FromUnixTimeSeconds(expUnix);
            if (now >= expiresAt)
                return false;

            var issuedAt = root.TryGetProperty("iat_ms", out var iatMsEl) && iatMsEl.TryGetInt64(out long iatMs)
                ? DateTimeOffset.FromUnixTimeMilliseconds(iatMs)
                : DateTimeOffset.FromUnixTimeSeconds(iatUnix);

            string jti = root.TryGetProperty("jti", out var jtiEl) ? (jtiEl.GetString() ?? "") : "";
            string username = root.TryGetProperty("unique_name", out var nameEl) ? (nameEl.GetString() ?? "") : "";
            string email = root.TryGetProperty("email", out var emailEl) ? (emailEl.GetString() ?? "") : "";
            bool rememberMe = root.TryGetProperty("rem", out var remEl) && remEl.ValueKind == JsonValueKind.True;

            // 2. Kiểm tra thu hồi phiên (logout / đổi mật khẩu / reset mật khẩu) và trạng thái đình chỉ
            if (_securityState.IsTokenRevoked(userId, jti, issuedAt) || _securityState.IsAccountSuspended(userId))
                return false;

            parsed = new ParsedJwt(userId, username, email, jti, rememberMe, issuedAt, expiresAt, iatUnix, expUnix);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static ClaimsPrincipal BuildPrincipal(ParsedJwt parsed)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, parsed.UserId.ToString()),
            new("sub", parsed.UserId.ToString()),
            new(ClaimTypes.Name, parsed.Username),
            new(ClaimTypes.Email, parsed.Email),
            new("jti", parsed.Jti),
            new("rem", parsed.RememberMe ? "true" : "false"),
            new("exp", parsed.ExpUnix.ToString()),
            new("iat", parsed.IatUnix.ToString()),
            new("iat_ms", parsed.IssuedAt.ToUnixTimeMilliseconds().ToString())
        };

        var identity = new ClaimsIdentity(claims, JwtBearerAuthHandler.SchemeName);
        return new ClaimsPrincipal(identity);
    }

    private byte[] ComputeHmacSha256(string input)
    {
        using var hmac = new HMACSHA256(_signingKeyBytes);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(input));
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static byte[] Base64UrlDecode(string input)
    {
        string padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}

public class JwtBearerAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Bearer";

    private readonly IJwtTokenService _jwtService;
    private readonly IActiveMatchChecker? _activeMatchChecker;
    private readonly TimeProvider _time;

    public JwtBearerAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IJwtTokenService jwtService,
        IActiveMatchChecker? activeMatchChecker = null,
        TimeProvider? timeProvider = null)
        : base(options, logger, encoder)
    {
        _jwtService = jwtService;
        _activeMatchChecker = activeMatchChecker;
        _time = timeProvider ?? TimeProvider.System;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authHeader = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authHeader))
            return AuthenticateResult.NoResult();

        if (!authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.Fail("Header Authorization không đúng định dạng Bearer.");

        var token = authHeader["Bearer ".Length..].Trim();
        var principal = await _jwtService.ValidateTokenAsync(
            token,
            _time.GetUtcNow(),
            _activeMatchChecker is not null
                ? (uid, ct) => _activeMatchChecker.IsUserInActiveMatchAsync(uid, ct)
                : null,
            Context.RequestAborted);

        if (principal is null)
            return AuthenticateResult.Fail("Token không hợp lệ, đã hết hạn hoặc đã bị thu hồi.");

        var ticket = new AuthenticationTicket(principal, SchemeName);
        return AuthenticateResult.Success(ticket);
    }
}
