namespace CoTuong.Api.Dtos;

public class UserProfileResponse
{
    public long UserId { get; set; }
    public string Username { get; set; } = "";
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? BirthDate { get; set; }
    public string? Gender { get; set; }
    public string AvatarUrl { get; set; } = "";
}

public class UpdateProfileRequest
{
    /// <summary>Không được phép thay đổi; chỉ khai báo để phát hiện và từ chối yêu cầu sửa trái phép.</summary>
    public string? Username { get; set; }

    /// <summary>Không được phép thay đổi; chỉ khai báo để phát hiện và từ chối yêu cầu sửa trái phép.</summary>
    public string? Email { get; set; }

    public string? FullName { get; set; }
    public string? Phone { get; set; }
    public string? BirthDate { get; set; }
    public string? Gender { get; set; }
    public string? AvatarUrl { get; set; }
}
