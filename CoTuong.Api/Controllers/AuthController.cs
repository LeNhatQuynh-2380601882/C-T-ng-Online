using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using CoTuong.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace CoTuong.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private static readonly ConcurrentDictionary<string, (string Otp, DateTimeOffset At, int Wrong)> Otps = new();

    private readonly JwtTokenService _jwt;

    public AuthController(AppDbContext db, JwtTokenService jwt)
    {
        _db = db;
        _jwt = jwt;
    }

    private static readonly Regex UsernameRegex = new(@"^[A-Za-z0-9_]{6,30}$", RegexOptions.Compiled);
    private static readonly Regex PasswordRegex = new(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9]).{8,64}$", RegexOptions.Compiled);
    private static readonly Regex EmailRegex = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(req.Username) || !UsernameRegex.IsMatch(req.Username))
            errors.Add("Ten dang nhap 6-30 ky tu, khong khoang trang/ky tu dac biet ngoai _");
        if (string.IsNullOrWhiteSpace(req.Password) || !PasswordRegex.IsMatch(req.Password))
            errors.Add("Mat khau 8-64 ky tu, phai co hoa+thuong+so+ky tu dac biet");
        if (req.Password != req.ConfirmPassword) errors.Add("Xac nhan mat khau khong khop");
        if (!req.AcceptTerms) errors.Add("Phai dong y dieu khoan su dung");
        if (!string.IsNullOrWhiteSpace(req.Email) && !EmailRegex.IsMatch(req.Email)) errors.Add("Email khong hop le");
        if (errors.Count > 0) return BadRequest(new { errors });
        if (await _db.Users.AnyAsync(u => u.Username == req.Username)) return Conflict(new { error = "Ten dang nhap da ton tai" });
        if (!string.IsNullOrWhiteSpace(req.Email) && await _db.Users.AnyAsync(u => u.Email == req.Email)) return Conflict(new { error = "Email da ton tai" });

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Username = req.Username, PasswordHash = Sha256(req.Password),
            FullName = req.FullName, Email = req.Email, Phone = req.Phone,
            Gender = req.Gender, AvatarUrl = req.AvatarUrl, IsVerified = false, CreatedAt = now
        };
        if (!string.IsNullOrWhiteSpace(req.BirthDate) && DateOnly.TryParse(req.BirthDate, out var bd)) user.BirthDate = bd;
        _db.Users.Add(user); await _db.SaveChangesAsync();

        var otp = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        Otps[user.Username] = (otp, now, 0);
        Console.WriteLine($"[OTP] {user.Username}: {otp}");
        return Ok(new RegisterResponse { UserId = user.Id, Username = user.Username, IsVerified = false, OtpPreview = otp });
    }

    [HttpPost("verify-otp")]
    public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpRequest req)
    {
        if (!Otps.TryGetValue(req.Username, out var entry)) return BadRequest(new { error = "Chua dang ky hoac OTP het han" });
        if (entry.At < DateTimeOffset.UtcNow.AddMinutes(-5)) { Otps.TryRemove(req.Username, out _); return BadRequest(new { error = "OTP het han sau 5 phut" }); }
        if (entry.Wrong >= 5) { Otps.TryRemove(req.Username, out _); return BadRequest(new { error = "Nhap sai qua 5 lan" }); }
        if (entry.Otp != req.Otp) { Otps[req.Username] = (entry.Otp, entry.At, entry.Wrong + 1); return BadRequest(new { error = $"OTP sai, con {5 - entry.Wrong - 1} lan" }); }
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
        if (user is null) return NotFound(new { error = "User khong ton tai" });
        user.IsVerified = true; Otps.TryRemove(req.Username, out _); await _db.SaveChangesAsync();
        return Ok(new { message = "Xac thuc thanh cong", username = user.Username });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password)) return BadRequest(new { error = "Nhap day du" });
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
        if (user is null || Sha256(req.Password) != user.PasswordHash) return Unauthorized(new { error = "Sai tai khoan hoac mat khau" });
        if (!user.IsVerified) return StatusCode(403, new { error = "Tai khoan chua duoc kich hoat" });
        return Ok(new { userId = user.Id, username = user.Username, fullName = user.FullName, message = "Dang nhap thanh cong", accessToken = _jwt.CreateToken(user.Id) });
    }

    // SPAC-52: quên mật khẩu → gửi OTP
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest req)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
        if (user is null) return NotFound(new { error = "Tai khoan khong ton tai" });
        var otp = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        Otps[user.Username] = (otp, DateTimeOffset.UtcNow, 0);
        Console.WriteLine($"[OTP-RESET] {user.Username}: {otp}");
        return Ok(new { message = "Da gui OTP de dat lai mat khau", otpPreview = otp });
    }

    // SPAC-52: đổi mật khẩu (sau khi xác thực OTP)
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest req)
    {
        if (!Otps.TryGetValue(req.Username, out var entry)) return BadRequest(new { error = "OTP khong ton tai" });
        if (entry.At < DateTimeOffset.UtcNow.AddMinutes(-5)) { Otps.TryRemove(req.Username, out _); return BadRequest(new { error = "OTP het han" }); }
        if (entry.Otp != req.Otp) { Otps[req.Username] = (entry.Otp, entry.At, entry.Wrong + 1); return BadRequest(new { error = "OTP sai" }); }
        if (string.IsNullOrWhiteSpace(req.NewPassword) || !PasswordRegex.IsMatch(req.NewPassword)) return BadRequest(new { error = "Mat khau moi khong dat" });
        if (req.NewPassword != req.ConfirmPassword) return BadRequest(new { error = "Xac nhan khong khop" });
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
        if (user is null) return NotFound(new { error = "User khong ton tai" });
        user.PasswordHash = Sha256(req.NewPassword);
        Otps.TryRemove(req.Username, out _); await _db.SaveChangesAsync();
        return Ok(new { message = "Doi mat khau thanh cong" });
    }

    // SPAC-52: đổi mật khẩu khi đã đăng nhập
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == req.UserId);
        if (user is null) return NotFound(new { error = "User khong ton tai" });
        if (Sha256(req.OldPassword) != user.PasswordHash) return Unauthorized(new { error = "Mat khau cu khong dung" });
        if (string.IsNullOrWhiteSpace(req.NewPassword) || !PasswordRegex.IsMatch(req.NewPassword)) return BadRequest(new { error = "Mat khau moi khong dat" });
        if (req.NewPassword != req.ConfirmPassword) return BadRequest(new { error = "Xac nhan khong khop" });
        user.PasswordHash = Sha256(req.NewPassword); await _db.SaveChangesAsync();
        return Ok(new { message = "Doi mat khau thanh cong" });
    }

    // SPAC-52: đăng xuất (dev: no-op; production: thu hồi JWT)
    [HttpPost("logout")]
    public IActionResult Logout() => Ok(new { message = "Da dang xuat" });

    // SPAC-52: cập nhật hồ sơ
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest req)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == req.UserId);
        if (user is null) return NotFound(new { error = "User khong ton tai" });
        if (!string.IsNullOrWhiteSpace(req.Email) && !EmailRegex.IsMatch(req.Email)) return BadRequest(new { error = "Email khong hop le" });
        if (!string.IsNullOrWhiteSpace(req.Email) && await _db.Users.AnyAsync(u => u.Email == req.Email && u.Id != req.UserId)) return Conflict(new { error = "Email da duoc dung" });
        user.FullName = req.FullName ?? user.FullName;
        user.Email = req.Email ?? user.Email;
        user.Phone = req.Phone ?? user.Phone;
        user.Gender = req.Gender ?? user.Gender;
        user.AvatarUrl = req.AvatarUrl ?? user.AvatarUrl;
        if (!string.IsNullOrWhiteSpace(req.BirthDate) && DateOnly.TryParse(req.BirthDate, out var bd)) user.BirthDate = bd;
        await _db.SaveChangesAsync();
        return Ok(new { userId = user.Id, username = user.Username, fullName = user.FullName, email = user.Email, message = "Cap nhat ho so thanh cong" });
    }

    private static string Sha256(string input) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
}