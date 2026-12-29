using System.Security.Claims;
using System.Security.Cryptography;
using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoTuong.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private static readonly TimeSpan RegistrationOtpLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan UnverifiedAccountWindow = TimeSpan.FromHours(24);
    private const string GenericForgotPasswordMessage =
        "Nếu email hợp lệ và đã kích hoạt, hệ thống đã gửi mã OTP đặt lại mật khẩu.";

    private readonly IAuthUserRepository _users;
    private readonly IOtpSessionStore _otpStore;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IAuthEmailSender _emailSender;
    private readonly IJwtTokenService _jwtService;
    private readonly IAuthSecurityStateStore _securityState;
    private readonly TimeProvider _time;
    private readonly ILogger<AuthController> _logger;
    private readonly string _defaultAvatarUrl;

    public AuthController(
        IAuthUserRepository users,
        IOtpSessionStore otpStore,
        IPasswordHasher passwordHasher,
        IAuthEmailSender emailSender,
        IJwtTokenService jwtService,
        IAuthSecurityStateStore securityState,
        IConfiguration configuration,
        ILogger<AuthController> logger,
        TimeProvider? timeProvider = null)
    {
        _users = users;
        _otpStore = otpStore;
        _passwordHasher = passwordHasher;
        _emailSender = emailSender;
        _jwtService = jwtService;
        _securityState = securityState;
        _logger = logger;
        _time = timeProvider ?? TimeProvider.System;
        _defaultAvatarUrl = string.IsNullOrWhiteSpace(configuration["Auth:DefaultAvatarUrl"])
            ? AuthValidation.DefaultAvatarFallback
            : configuration["Auth:DefaultAvatarUrl"]!.Trim();
    }

    // ==================== SPAC-15: ĐĂNG KÝ TÀI KHOẢN ====================

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req, CancellationToken ct = default)
    {
        var errors = new List<string>();
        var now = _time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        if (!AuthValidation.IsValidUsername(req.Username))
            errors.Add("Tên đăng nhập phải từ 6–30 ký tự, chỉ gồm chữ, số và dấu gạch dưới (_).");

        if (!AuthValidation.IsValidPassword(req.Password))
            errors.Add("Mật khẩu phải từ 8–64 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt (không chứa khoảng trắng).");

        if (req.Password != req.ConfirmPassword)
            errors.Add("Xác nhận mật khẩu không khớp.");

        if (!AuthValidation.IsValidFullName(req.FullName))
            errors.Add("Họ và tên là bắt buộc (1–100 ký tự).");

        if (!AuthValidation.IsValidEmail(req.Email))
            errors.Add("Email là bắt buộc và phải đúng định dạng.");

        if (!req.AcceptTerms)
            errors.Add("Bạn phải đồng ý với điều khoản sử dụng.");

        if (!AuthValidation.IsValidOptionalPhone(req.Phone))
            errors.Add("Số điện thoại không hợp lệ.");

        if (!AuthValidation.TryParseOptionalBirthDate(req.BirthDate, today, out var birthDate, out var birthDateError))
            errors.Add(birthDateError!);

        if (!AuthValidation.IsValidOptionalGender(req.Gender))
            errors.Add("Giới tính không hợp lệ (chấp nhận: Nam, Nữ, Khác).");

        if (!AuthValidation.IsValidOptionalAvatarUrl(req.AvatarUrl))
            errors.Add("Đường dẫn ảnh đại diện không hợp lệ.");

        if (errors.Count > 0)
            return BadRequest(new { errors });

        string username = req.Username.Trim();
        string email = req.Email!.Trim();

        if (await _users.ExistsByUsernameAsync(username, ct))
            return Conflict(new { error = "Tên đăng nhập đã tồn tại." });

        if (await _users.ExistsByEmailAsync(email, ct))
            return Conflict(new { error = "Email đã được sử dụng." });

        var avatarUrl = string.IsNullOrWhiteSpace(req.AvatarUrl)
            ? _defaultAvatarUrl
            : req.AvatarUrl.Trim();

        var user = new User
        {
            Username = username,
            PasswordHash = _passwordHasher.HashPassword(req.Password),
            FullName = req.FullName!.Trim(),
            Email = email,
            Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim(),
            BirthDate = birthDate,
            Gender = string.IsNullOrWhiteSpace(req.Gender) ? null : req.Gender.Trim(),
            AvatarUrl = avatarUrl,
            IsVerified = false,
            CreatedAt = now
        };

        await _users.AddAsync(user, ct);

        var otp = GenerateSixDigitOtp();
        _otpStore.Store(user.Username, otp, now);

        try
        {
            await _emailSender.SendRegistrationOtpAsync(email, user.Username, otp, RegistrationOtpLifetime, ct);
        }
        catch (EmailDeliveryException ex)
        {
            // Không giả lập thành công khi SMTP thất bại; dọn bản ghi chưa kích hoạt vừa tạo và phiên OTP
            _otpStore.Remove(user.Username);
            await _users.DeleteAsync(user, ct);
            return StatusCode(503, new { error = ex.Message });
        }

        _logger.LogInformation("Đã tạo tài khoản chờ kích hoạt cho username {Username}.", user.Username);

        return StatusCode(201, new RegisterResponse
        {
            UserId = user.Id,
            Username = user.Username,
            Email = email,
            AvatarUrl = avatarUrl,
            IsVerified = false,
            Message = "Đăng ký thành công. Vui lòng kiểm tra email để nhập mã OTP kích hoạt tài khoản trong vòng 5 phút."
        });
    }

    // ==================== SPAC-16: XÁC THỰC OTP & GỬI LẠI OTP ====================

    [HttpPost("verify-otp")]
    public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Otp))
            return BadRequest(new { error = "Vui lòng nhập tên đăng nhập và mã OTP." });

        string username = req.Username.Trim();
        string otp = req.Otp.Trim();
        if (otp.Length != 6 || !otp.All(char.IsDigit))
            return BadRequest(new { error = "Mã OTP phải gồm đúng 6 chữ số." });

        var user = await _users.FindByUsernameAsync(username, ct);
        if (user is null)
            return NotFound(new { error = "Tài khoản không tồn tại hoặc đã hết hạn." });

        if (user.IsVerified)
            return BadRequest(new { error = "Tài khoản đã được kích hoạt trước đó." });

        var now = _time.GetUtcNow();
        if (now - user.CreatedAt >= UnverifiedAccountWindow)
        {
            _otpStore.Remove(user.Username);
            return BadRequest(new { error = "Tài khoản chưa xác thực đã quá hạn 24 giờ. Vui lòng đăng ký lại." });
        }

        var verifyResult = _otpStore.Verify(user.Username, otp, now);
        switch (verifyResult.Status)
        {
            case OtpVerifyStatus.NotFound:
                return BadRequest(new { error = "Không tìm thấy phiên OTP hoặc OTP đã được sử dụng/hủy." });
            case OtpVerifyStatus.Expired:
                return BadRequest(new { error = "Mã OTP đã hết hạn sau 5 phút. Vui lòng yêu cầu gửi lại OTP." });
            case OtpVerifyStatus.TooManyAttempts:
                return BadRequest(new { error = "Bạn đã nhập sai quá 5 lần, mã OTP đã bị vô hiệu hóa. Vui lòng gửi lại OTP mới." });
            case OtpVerifyStatus.WrongCode:
                if (verifyResult.RemainingAttempts <= 0)
                {
                    // Vô hiệu hóa ngay OTP sau lần sai thứ 5
                    _otpStore.Remove(user.Username);
                    return BadRequest(new { error = "Bạn đã nhập sai 5 lần, mã OTP đã bị vô hiệu hóa. Vui lòng gửi lại OTP mới." });
                }
                return BadRequest(new
                {
                    error = $"Mã OTP không chính xác. Còn {verifyResult.RemainingAttempts} lần thử.",
                    remainingAttempts = verifyResult.RemainingAttempts
                });
        }

        user.IsVerified = true;
        _otpStore.Remove(user.Username);
        await _users.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "Xác thực OTP và kích hoạt tài khoản thành công.",
            username = user.Username
        });
    }

    [HttpPost("resend-otp")]
    public async Task<IActionResult> ResendOtp([FromBody] ResendOtpRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Username) && string.IsNullOrWhiteSpace(req.Email))
            return BadRequest(new { error = "Vui lòng cung cấp tên đăng nhập hoặc email." });

        User? user = !string.IsNullOrWhiteSpace(req.Username)
            ? await _users.FindByUsernameAsync(req.Username.Trim(), ct)
            : await _users.FindByEmailAsync(req.Email!.Trim(), ct);

        if (user is null)
            return NotFound(new { error = "Không tìm thấy tài khoản chờ kích hoạt." });

        if (!string.IsNullOrWhiteSpace(req.Email) &&
            !string.Equals(user.Email, req.Email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "Thông tin tài khoản và email không khớp." });
        }

        if (user.IsVerified)
            return BadRequest(new { error = "Tài khoản đã được kích hoạt." });

        if (string.IsNullOrWhiteSpace(user.Email))
            return BadRequest(new { error = "Tài khoản chưa có email để nhận mã OTP." });

        var now = _time.GetUtcNow();
        if (now - user.CreatedAt >= UnverifiedAccountWindow)
        {
            _otpStore.Remove(user.Username);
            return BadRequest(new { error = "Tài khoản chưa xác thực đã quá hạn 24 giờ. Vui lòng đăng ký lại." });
        }

        if (!_otpStore.CanResend(user.Username, now, out int retryAfterSeconds))
        {
            return StatusCode(429, new
            {
                error = $"Vui lòng đợi {retryAfterSeconds} giây trước khi gửi lại mã OTP.",
                retryAfterSeconds
            });
        }

        var newOtp = GenerateSixDigitOtp();
        try
        {
            await _emailSender.SendRegistrationOtpAsync(user.Email, user.Username, newOtp, RegistrationOtpLifetime, ct);
        }
        catch (EmailDeliveryException ex)
        {
            return StatusCode(503, new { error = ex.Message });
        }

        // OTP mới ghi đè và vô hiệu hóa OTP cũ
        _otpStore.Store(user.Username, newOtp, now);

        return Ok(new
        {
            message = "Đã gửi lại mã OTP mới qua email. Mã có hiệu lực trong 5 phút.",
            retryAfterSeconds = 60
        });
    }

    // ==================== SPAC-28: ĐĂNG NHẬP, ĐĂNG XUẤT, QUÊN/ĐỔI MẬT KHẨU ====================

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req, CancellationToken ct = default)
    {
        var identifier = !string.IsNullOrWhiteSpace(req.Identifier)
            ? req.Identifier.Trim()
            : req.Username?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrEmpty(req.Password))
            return BadRequest(new { error = "Vui lòng nhập tên đăng nhập/email và mật khẩu." });

        var user = await _users.FindByUsernameOrEmailAsync(identifier, ct);
        if (user is null)
            return Unauthorized(new { error = "Tên đăng nhập/email hoặc mật khẩu không chính xác." });

        var now = _time.GetUtcNow();

        if (!user.IsVerified)
            return StatusCode(403, new { error = "Tài khoản chưa được kích hoạt. Vui lòng xác thực OTP qua email." });

        if (_securityState.IsAccountSuspended(user.Id))
            return StatusCode(403, new { error = "Tài khoản của bạn hiện đang bị khóa hoặc đình chỉ." });

        var lockout = _securityState.CheckLoginLockout(user.Id, now);
        if (lockout.IsLockedOut)
        {
            return StatusCode(423, new
            {
                error = $"Tài khoản tạm thời bị khóa đăng nhập do nhập sai nhiều lần. Vui lòng thử lại sau {lockout.RemainingMinutes} phút.",
                lockoutRemainingMinutes = lockout.RemainingMinutes
            });
        }

        var verify = _passwordHasher.VerifyPassword(req.Password, user.PasswordHash);
        if (!verify.IsValid)
        {
            var outcome = _securityState.RecordFailedLogin(user.Id, now);
            if (outcome.IsNowLockedOut)
            {
                return StatusCode(423, new
                {
                    error = $"Bạn đã nhập sai mật khẩu 5 lần liên tiếp. Tài khoản bị khóa đăng nhập trong {outcome.LockoutMinutes} phút.",
                    lockoutRemainingMinutes = outcome.LockoutMinutes
                });
            }

            return Unauthorized(new
            {
                error = "Tên đăng nhập/email hoặc mật khẩu không chính xác.",
                remainingAttempts = outcome.RemainingAttempts
            });
        }

        // Đăng nhập thành công -> reset bộ đếm sai và nâng cấp hash cũ (SHA-256 -> PBKDF2) nếu cần
        _securityState.ResetFailedLogins(user.Id);
        if (verify.NeedsRehash)
        {
            user.PasswordHash = _passwordHasher.HashPassword(req.Password);
            await _users.SaveChangesAsync(ct);
        }

        var issued = _jwtService.GenerateToken(user, req.RememberMe, now);
        var avatarUrl = string.IsNullOrWhiteSpace(user.AvatarUrl) ? _defaultAvatarUrl : user.AvatarUrl;

        var summary = new AuthUserSummary
        {
            UserId = user.Id,
            Username = user.Username,
            FullName = user.FullName,
            Email = user.Email,
            AvatarUrl = avatarUrl
        };

        return Ok(new LoginResponse
        {
            AccessToken = issued.Token,
            TokenType = "Bearer",
            ExpiresAt = issued.ExpiresAt,
            UserId = user.Id,
            Username = user.Username,
            FullName = user.FullName,
            Email = user.Email,
            AvatarUrl = avatarUrl,
            User = summary,
            Message = "Đăng nhập thành công."
        });
    }

    [Authorize]
    [HttpPost("logout")]
    public IActionResult Logout()
    {
        var jti = User.FindFirstValue("jti");
        var expStr = User.FindFirstValue("exp");

        if (string.IsNullOrWhiteSpace(jti))
            return Unauthorized(new { error = "Phiên đăng nhập không hợp lệ." });

        var expiresAt = long.TryParse(expStr, out long expUnix)
            ? DateTimeOffset.FromUnixTimeSeconds(expUnix)
            : _time.GetUtcNow().AddHours(2);

        _securityState.RevokeToken(jti, expiresAt);
        return Ok(new { message = "Đăng xuất thành công." });
    }

    [Authorize]
    [HttpPost("ping")]
    public IActionResult Ping()
    {
        if (!TryGetAuthenticatedUserId(out long userId))
            return Unauthorized(new { error = "Phiên đăng nhập không hợp lệ." });

        var jti = User.FindFirstValue("jti");
        var expStr = User.FindFirstValue("exp");
        var iatMsStr = User.FindFirstValue("iat_ms");
        var iatStr = User.FindFirstValue("iat");

        if (string.IsNullOrWhiteSpace(jti) || !long.TryParse(expStr, out long expUnix))
            return Unauthorized(new { error = "Phiên đăng nhập không hợp lệ." });

        var now = _time.GetUtcNow();
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(expUnix);
        if (now >= expiresAt)
            return Unauthorized(new { error = "Phiên đăng nhập đã hết hạn." });

        DateTimeOffset issuedAt;
        if (long.TryParse(iatMsStr, out long iatMs))
            issuedAt = DateTimeOffset.FromUnixTimeMilliseconds(iatMs);
        else if (long.TryParse(iatStr, out long iatUnix))
            issuedAt = DateTimeOffset.FromUnixTimeSeconds(iatUnix);
        else
            return Unauthorized(new { error = "Phiên đăng nhập không hợp lệ." });

        if (!_securityState.TouchSessionActivity(jti, userId, issuedAt, expiresAt, now))
            return Unauthorized(new { error = "Phiên đăng nhập đã bị thu hồi hoặc không còn hiệu lực." });

        return Ok(new
        {
            message = "Phiên đăng nhập đang hoạt động.",
            lastActivityAt = now
        });
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest req, CancellationToken ct = default)
    {
        if (!AuthValidation.IsValidEmail(req.Email))
            return BadRequest(new { error = "Vui lòng nhập email đúng định dạng." });

        string email = req.Email.Trim();
        var now = _time.GetUtcNow();

        var rateCheck = _securityState.CheckAndRecordResetOtpRequest(email, now);
        if (rateCheck.Status == ResetOtpRequestStatus.CooldownActive)
        {
            return StatusCode(429, new
            {
                error = $"Vui lòng đợi {rateCheck.RetryAfterSeconds} giây trước khi yêu cầu lại mã OTP.",
                retryAfterSeconds = rateCheck.RetryAfterSeconds
            });
        }

        if (rateCheck.Status == ResetOtpRequestStatus.HourlyLimitExceeded)
        {
            return StatusCode(429, new
            {
                error = "Bạn đã vượt quá giới hạn 5 lần yêu cầu OTP trong một giờ. Vui lòng thử lại sau.",
                retryAfterSeconds = rateCheck.RetryAfterSeconds
            });
        }

        var user = await _users.FindByEmailAsync(email, ct);
        if (user is not null && user.IsVerified && !_securityState.IsAccountSuspended(user.Id))
        {
            var otp = GenerateSixDigitOtp();
            try
            {
                await _emailSender.SendPasswordResetOtpAsync(
                    email,
                    user.Username,
                    otp,
                    InMemoryAuthSecurityStateStore.ResetOtpLifetime,
                    ct);
            }
            catch (EmailDeliveryException ex)
            {
                return StatusCode(503, new { error = ex.Message });
            }

            _securityState.StoreResetOtp(email, user.Id, otp, now);
        }

        // Thông báo chung, không tiết lộ email có tồn tại hay không
        return Ok(new
        {
            message = GenericForgotPasswordMessage,
            retryAfterSeconds = 60
        });
    }

    [HttpPost("verify-reset-otp")]
    public IActionResult VerifyResetOtp([FromBody] VerifyResetOtpRequest req)
    {
        if (!AuthValidation.IsValidEmail(req.Email) || string.IsNullOrWhiteSpace(req.Otp))
            return BadRequest(new { error = "Vui lòng nhập email và mã OTP 6 chữ số." });

        string otp = req.Otp.Trim();
        if (otp.Length != 6 || !otp.All(char.IsDigit))
            return BadRequest(new { error = "Mã OTP phải gồm đúng 6 chữ số." });

        var result = _securityState.VerifyResetOtp(req.Email.Trim(), otp, _time.GetUtcNow());
        return result.Status switch
        {
            ResetOtpVerifyStatus.Success => Ok(new
            {
                resetToken = result.ResetToken,
                expiresInMinutes = 10,
                message = "Xác thực OTP thành công. Bạn có 10 phút để đặt mật khẩu mới."
            }),
            ResetOtpVerifyStatus.Expired => BadRequest(new { error = "Mã OTP đã hết hạn sau 5 phút. Vui lòng yêu cầu mã mới." }),
            ResetOtpVerifyStatus.TooManyAttempts => BadRequest(new { error = "Bạn đã nhập sai 5 lần, mã OTP đã bị vô hiệu hóa. Vui lòng yêu cầu mã mới." }),
            ResetOtpVerifyStatus.WrongCode => BadRequest(new
            {
                error = $"Mã OTP không chính xác. Còn {result.RemainingAttempts} lần thử.",
                remainingAttempts = result.RemainingAttempts
            }),
            _ => BadRequest(new { error = "Mã OTP không hợp lệ hoặc đã được sử dụng." })
        };
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest req, CancellationToken ct = default)
    {
        var errors = new List<string>();
        if (!AuthValidation.IsValidEmail(req.Email))
            errors.Add("Email không hợp lệ.");

        if (!AuthValidation.IsValidPassword(req.NewPassword))
            errors.Add("Mật khẩu mới phải từ 8–64 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt (không chứa khoảng trắng).");

        if (req.NewPassword != req.ConfirmPassword)
            errors.Add("Xác nhận mật khẩu mới không khớp.");

        if (string.IsNullOrWhiteSpace(req.ResetToken) && string.IsNullOrWhiteSpace(req.Otp))
            errors.Add("Vui lòng cung cấp mã xác nhận đặt lại mật khẩu (resetToken hoặc OTP).");

        if (errors.Count > 0)
            return BadRequest(new { errors });

        string email = req.Email.Trim();
        var now = _time.GetUtcNow();
        long userId;

        if (!string.IsNullOrWhiteSpace(req.ResetToken))
        {
            if (!_securityState.TryValidateResetToken(email, req.ResetToken, now, out userId))
                return BadRequest(new { error = "Phiên đặt lại mật khẩu không hợp lệ hoặc đã hết hạn sau 10 phút." });
        }
        else
        {
            var otpCheck = _securityState.VerifyResetOtp(email, req.Otp!, now);
            if (otpCheck.Status != ResetOtpVerifyStatus.Success || string.IsNullOrWhiteSpace(otpCheck.ResetToken) ||
                !_securityState.TryValidateResetToken(email, otpCheck.ResetToken, now, out userId))
            {
                return otpCheck.Status switch
                {
                    ResetOtpVerifyStatus.Expired => BadRequest(new { error = "Mã OTP đã hết hạn sau 5 phút." }),
                    ResetOtpVerifyStatus.TooManyAttempts => BadRequest(new { error = "Nhập sai quá 5 lần, mã OTP đã bị vô hiệu hóa." }),
                    ResetOtpVerifyStatus.WrongCode => BadRequest(new
                    {
                        error = $"Mã OTP không chính xác. Còn {otpCheck.RemainingAttempts} lần thử.",
                        remainingAttempts = otpCheck.RemainingAttempts
                    }),
                    _ => BadRequest(new { error = "Mã OTP không hợp lệ hoặc đã được sử dụng." })
                };
            }
        }

        var user = await _users.FindByIdAsync(userId, ct);
        if (user is null || !user.IsVerified)
            return NotFound(new { error = "Tài khoản không tồn tại hoặc chưa được kích hoạt." });

        if (_passwordHasher.VerifyPassword(req.NewPassword, user.PasswordHash).IsValid)
            return BadRequest(new { error = "Mật khẩu mới không được trùng với mật khẩu hiện tại." });

        user.PasswordHash = _passwordHasher.HashPassword(req.NewPassword);
        await _users.SaveChangesAsync(ct);

        _securityState.ConsumeResetToken(email);
        _securityState.ResetFailedLogins(user.Id);
        _securityState.RevokeAllUserSessions(user.Id, now);

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            try
            {
                await _emailSender.SendPasswordChangedNotificationAsync(user.Email, user.Username, now, ct);
            }
            catch (EmailDeliveryException ex)
            {
                _logger.LogWarning(ex, "Đặt lại mật khẩu thành công cho {Username} nhưng gửi email thông báo thất bại.", user.Username);
            }
        }

        return Ok(new { message = "Đặt lại mật khẩu thành công. Tất cả phiên đăng nhập trước đó đã bị vô hiệu hóa." });
    }

    [Authorize]
    [HttpPut("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req, CancellationToken ct = default)
    {
        if (!TryGetAuthenticatedUserId(out long userId))
            return Unauthorized(new { error = "Phiên đăng nhập không hợp lệ." });

        var errors = new List<string>();
        if (string.IsNullOrEmpty(req.CurrentPassword))
            errors.Add("Vui lòng nhập mật khẩu hiện tại.");

        if (!AuthValidation.IsValidPassword(req.NewPassword))
            errors.Add("Mật khẩu mới phải từ 8–64 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt (không chứa khoảng trắng).");

        if (req.NewPassword != req.ConfirmPassword)
            errors.Add("Xác nhận mật khẩu mới không khớp.");

        if (errors.Count > 0)
            return BadRequest(new { errors });

        var user = await _users.FindByIdAsync(userId, ct);
        if (user is null)
            return NotFound(new { error = "Tài khoản không tồn tại." });

        if (!_passwordHasher.VerifyPassword(req.CurrentPassword, user.PasswordHash).IsValid)
            return BadRequest(new { error = "Mật khẩu hiện tại không chính xác." });

        if (_passwordHasher.VerifyPassword(req.NewPassword, user.PasswordHash).IsValid)
            return BadRequest(new { error = "Mật khẩu mới không được trùng với mật khẩu hiện tại." });

        var now = _time.GetUtcNow();
        user.PasswordHash = _passwordHasher.HashPassword(req.NewPassword);
        await _users.SaveChangesAsync(ct);

        _securityState.RevokeAllUserSessions(user.Id, now);

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            try
            {
                await _emailSender.SendPasswordChangedNotificationAsync(user.Email, user.Username, now, ct);
            }
            catch (EmailDeliveryException ex)
            {
                _logger.LogWarning(ex, "Đổi mật khẩu thành công cho {Username} nhưng gửi email thông báo thất bại.", user.Username);
            }
        }

        return Ok(new { message = "Đổi mật khẩu thành công. Vui lòng đăng nhập lại." });
    }

    private static string GenerateSixDigitOtp()
        => RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

    private bool TryGetAuthenticatedUserId(out long userId)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return long.TryParse(raw, out userId);
    }
}
