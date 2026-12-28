using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using CoTuong.Api.Dtos;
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

    // OTP tạm in-memory: username -> (otp, createdAt, wrongCount)
    private static readonly ConcurrentDictionary<string, (string Otp, DateTimeOffset At, int Wrong)> Otps = new();

    public AuthController(AppDbContext db) => _db = db;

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

        if (req.Password != req.ConfirmPassword)
            errors.Add("Xac nhan mat khau khong khop");

        if (!req.AcceptTerms)
            errors.Add("Phai dong y dieu khoan su dung");

        if (!string.IsNullOrWhiteSpace(req.Email) && !EmailRegex.IsMatch(req.Email))
            errors.Add("Email khong hop le");

        if (errors.Count > 0)
            return BadRequest(new { errors });

        if (await _db.Users.AnyAsync(u => u.Username == req.Username))
            return Conflict(new { error = "Ten dang nhap da ton tai" });

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Username = req.Username,
            PasswordHash = Sha256(req.Password),
            FullName = req.FullName,
            Email = req.Email,
            Phone = req.Phone,
            Gender = req.Gender,
            AvatarUrl = req.AvatarUrl,
            IsVerified = false,
            CreatedAt = now
        };

        if (!string.IsNullOrWhiteSpace(req.BirthDate) &&
            DateOnly.TryParse(req.BirthDate, out var bd))
            user.BirthDate = bd;

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        // Sinh OTP 6 số, lưu 5 phút
        var otp = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        Otps[user.Username] = (otp, now, 0);
        // TODO production: gửi email qua SMTP. Dev: trả về + log.
        Console.WriteLine($"[OTP] {user.Username}: {otp}");

        return Ok(new RegisterResponse
        {
            UserId = user.Id,
            Username = user.Username,
            IsVerified = false,
            OtpPreview = otp   // chỉ dev để test
        });
    }

    [HttpPost("verify-otp")]
    public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpRequest req)
    {
        if (!Otps.TryGetValue(req.Username, out var entry))
            return BadRequest(new { error = "Chua dang ky hoac OTP het han" });

        if (entry.At < DateTimeOffset.UtcNow.AddMinutes(-5))
        {
            Otps.TryRemove(req.Username, out _);
            return BadRequest(new { error = "OTP het han sau 5 phut" });
        }

        if (entry.Wrong >= 5)
        {
            Otps.TryRemove(req.Username, out _);
            return BadRequest(new { error = "Nhap sai qua 5 lan, OTP bi huy" });
        }

        if (entry.Otp != req.Otp)
        {
            Otps[req.Username] = (entry.Otp, entry.At, entry.Wrong + 1);
            return BadRequest(new { error = $"OTP sai, con {5 - entry.Wrong - 1} lan" });
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
        if (user is null) return NotFound(new { error = "User khong ton tai" });

        user.IsVerified = true;
        Otps.TryRemove(req.Username, out _);
        await _db.SaveChangesAsync();

        return Ok(new { message = "Xac thuc thanh cong", username = user.Username });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            return BadRequest(new { error = "Nhap day du username va password" });

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
        if (user is null || Sha256(req.Password) != user.PasswordHash)
            return Unauthorized(new { error = "Sai tai khoan hoac mat khau" });

        if (!user.IsVerified)
            return StatusCode(403, new { error = "Tai khoan chua duoc kich hoat" });

        // TODO production: phát JWT. Dev: trả thông tin user.
        return Ok(new
        {
            userId = user.Id,
            username = user.Username,
            fullName = user.FullName,
            message = "Dang nhap thanh cong"
        });
    }

    private static string Sha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }
}