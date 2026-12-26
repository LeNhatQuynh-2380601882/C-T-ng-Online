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
    public bool IsVerified { get; set; }
    public string? OtpPreview { get; set; }   // CHỈ dev, production gửi email
}

public class VerifyOtpRequest
{
    public string Username { get; set; } = "";
    public string Otp { get; set; } = "";
}

public class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}