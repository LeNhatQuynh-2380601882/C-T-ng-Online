namespace CoTuong.Api.Dtos;

public class RegisterRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? BirthDate { get; set; }
    public string? Gender { get; set; }
    public string? AvatarUrl { get; set; }
    public bool AcceptTerms { get; set; }
}

public class RegisterResponse
{
    public long UserId { get; set; }
    public string Username { get; set; } = "";
    public bool IsVerified { get; set; }
    public string? OtpPreview { get; set; }
}

public class VerifyOtpRequest { public string Username { get; set; } = ""; public string Otp { get; set; } = ""; }
public class LoginRequest { public string Username { get; set; } = ""; public string Password { get; set; } = ""; }
public class ForgotPasswordRequest { public string Username { get; set; } = ""; }
public class ResetPasswordRequest { public string Username { get; set; } = ""; public string Otp { get; set; } = ""; public string NewPassword { get; set; } = ""; public string ConfirmPassword { get; set; } = ""; }
public class ChangePasswordRequest { public long UserId { get; set; } public string OldPassword { get; set; } = ""; public string NewPassword { get; set; } = ""; public string ConfirmPassword { get; set; } = ""; }
public class UpdateProfileRequest { public long UserId { get; set; } public string? FullName { get; set; } public string? Email { get; set; } public string? Phone { get; set; } public string? BirthDate { get; set; } public string? Gender { get; set; } public string? AvatarUrl { get; set; } }