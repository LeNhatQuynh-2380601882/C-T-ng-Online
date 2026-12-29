namespace CoTuong.Api.Dtos;

public class RegisterRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? BirthDate { get; set; }   // "yyyy-MM-dd"
    public string? Gender { get; set; }
    public string? AvatarUrl { get; set; }
    public bool AcceptTerms { get; set; }
}

public class RegisterResponse
{
    public long UserId { get; set; }
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
    public bool IsVerified { get; set; }
    public string Message { get; set; } = "";
}

public class VerifyOtpRequest
{
    public string Username { get; set; } = "";
    public string Otp { get; set; } = "";
}

public class ResendOtpRequest
{
    public string? Username { get; set; }
    public string? Email { get; set; }
}

public class LoginRequest
{
    /// <summary>Tên đăng nhập hoặc email (hỗ trợ cả trường Username để tương thích ngược).</summary>
    public string? Identifier { get; set; }
    public string? Username { get; set; }
    public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
}

public class AuthUserSummary
{
    public long UserId { get; set; }
    public string Username { get; set; } = "";
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string AvatarUrl { get; set; } = "";
}

public class LoginResponse
{
    public string AccessToken { get; set; } = "";
    public string TokenType { get; set; } = "Bearer";
    public DateTimeOffset ExpiresAt { get; set; }
    public long UserId { get; set; }
    public string Username { get; set; } = "";
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string AvatarUrl { get; set; } = "";
    public AuthUserSummary User { get; set; } = new();
    public string Message { get; set; } = "";
}

public class ForgotPasswordRequest
{
    public string Email { get; set; } = "";
}

public class VerifyResetOtpRequest
{
    public string Email { get; set; } = "";
    public string Otp { get; set; } = "";
}

public class ResetPasswordRequest
{
    public string Email { get; set; } = "";
    public string? ResetToken { get; set; }
    public string? Otp { get; set; }
    public string NewPassword { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
}

public class ChangePasswordRequest
{
    public string CurrentPassword { get; set; } = "";
    public string NewPassword { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
}
