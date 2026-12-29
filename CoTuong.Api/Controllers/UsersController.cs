using System.Security.Claims;
using CoTuong.Api.Dtos;
using CoTuong.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace CoTuong.Api.Controllers;

/// <summary>SPAC-30: API xem và cập nhật thông tin cá nhân & ảnh đại diện của người dùng đang đăng nhập.</summary>
[ApiController]
[Authorize]
[Route("api/users")]
public class UsersController : ControllerBase
{
    private readonly IAuthUserRepository _users;
    private readonly TimeProvider _time;
    private readonly string _defaultAvatarUrl;

    public UsersController(
        IAuthUserRepository users,
        IConfiguration configuration,
        TimeProvider? timeProvider = null)
    {
        _users = users;
        _time = timeProvider ?? TimeProvider.System;
        _defaultAvatarUrl = string.IsNullOrWhiteSpace(configuration["Auth:DefaultAvatarUrl"])
            ? AuthValidation.DefaultAvatarFallback
            : configuration["Auth:DefaultAvatarUrl"]!.Trim();
    }

    [HttpGet("me")]
    public async Task<IActionResult> GetMe(CancellationToken ct = default)
    {
        if (!TryGetAuthenticatedUserId(out long userId))
            return Unauthorized(new { error = "Phiên đăng nhập không hợp lệ." });

        var user = await _users.FindByIdAsync(userId, ct);
        if (user is null)
            return NotFound(new { error = "Không tìm thấy người dùng." });

        return Ok(MapProfile(user));
    }

    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe([FromBody] UpdateProfileRequest req, CancellationToken ct = default)
    {
        if (!TryGetAuthenticatedUserId(out long userId))
            return Unauthorized(new { error = "Phiên đăng nhập không hợp lệ." });

        var user = await _users.FindByIdAsync(userId, ct);
        if (user is null)
            return NotFound(new { error = "Không tìm thấy người dùng." });

        var errors = new List<string>();
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);

        if (req.Username is not null &&
            !string.Equals(req.Username.Trim(), user.Username, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Không được phép thay đổi tên đăng nhập.");
        }

        if (req.Email is not null &&
            !string.Equals(req.Email.Trim(), user.Email ?? "", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Không được phép thay đổi email.");
        }

        if (req.FullName is not null && !AuthValidation.IsValidFullName(req.FullName))
            errors.Add("Họ và tên phải từ 1–100 ký tự.");

        if (req.Phone is not null && !AuthValidation.IsValidOptionalPhone(req.Phone))
            errors.Add("Số điện thoại không hợp lệ.");

        DateOnly? parsedBirthDate = null;
        bool shouldUpdateBirthDate = req.BirthDate is not null;
        if (shouldUpdateBirthDate &&
            !AuthValidation.TryParseOptionalBirthDate(req.BirthDate, today, out parsedBirthDate, out var bdErr))
        {
            errors.Add(bdErr!);
        }

        if (req.Gender is not null && !AuthValidation.IsValidOptionalGender(req.Gender))
            errors.Add("Giới tính không hợp lệ (chấp nhận: Nam, Nữ, Khác).");

        if (req.AvatarUrl is not null && !AuthValidation.IsValidOptionalAvatarUrl(req.AvatarUrl))
            errors.Add("Đường dẫn ảnh đại diện không hợp lệ.");

        if (errors.Count > 0)
            return BadRequest(new { errors });

        // Chỉ cập nhật các trường được gửi lên (không làm mất dữ liệu các trường không gửi)
        if (req.FullName is not null)
            user.FullName = req.FullName.Trim();

        if (req.Phone is not null)
            user.Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim();

        if (shouldUpdateBirthDate)
            user.BirthDate = parsedBirthDate;

        if (req.Gender is not null)
            user.Gender = string.IsNullOrWhiteSpace(req.Gender) ? null : req.Gender.Trim();

        if (req.AvatarUrl is not null)
            user.AvatarUrl = string.IsNullOrWhiteSpace(req.AvatarUrl) ? _defaultAvatarUrl : req.AvatarUrl.Trim();

        await _users.SaveChangesAsync(ct);

        return Ok(MapProfile(user));
    }

    private UserProfileResponse MapProfile(CoTuong.Data.User user)
        => new()
        {
            UserId = user.Id,
            Username = user.Username,
            FullName = user.FullName,
            Email = user.Email,
            Phone = user.Phone,
            BirthDate = user.BirthDate?.ToString("yyyy-MM-dd"),
            Gender = user.Gender,
            AvatarUrl = string.IsNullOrWhiteSpace(user.AvatarUrl) ? _defaultAvatarUrl : user.AvatarUrl
        };

    private bool TryGetAuthenticatedUserId(out long userId)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return long.TryParse(raw, out userId);
    }
}
