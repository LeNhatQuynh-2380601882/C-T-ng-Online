using System.Globalization;
using System.Text.RegularExpressions;

namespace CoTuong.Api.Services;

public static class AuthValidation
{
    public const string DefaultAvatarFallback = "/avatars/default-avatar.svg";

    private static readonly Regex UsernameRegex = new(@"^[A-Za-z0-9_]{6,30}$", RegexOptions.Compiled);
    private static readonly Regex PasswordRegex = new(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9\s])\S{8,64}$", RegexOptions.Compiled);
    private static readonly Regex EmailRegex = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
    private static readonly Regex PhoneRegex = new(@"^[0-9+\-\s()]{8,20}$", RegexOptions.Compiled);
    private static readonly HashSet<string> AllowedGenders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Nam", "Nữ", "Nu", "Khác", "Khac", "Male", "Female", "Other"
    };

    public static bool IsValidUsername(string? username)
        => !string.IsNullOrWhiteSpace(username) && UsernameRegex.IsMatch(username.Trim());

    public static bool IsValidPassword(string? password)
        => !string.IsNullOrEmpty(password) && PasswordRegex.IsMatch(password);

    public static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        var trimmed = email.Trim();
        return trimmed.Length <= 100 && EmailRegex.IsMatch(trimmed);
    }

    public static bool IsValidFullName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return false;
        var trimmed = fullName.Trim();
        return trimmed.Length is >= 1 and <= 100;
    }

    public static bool IsValidOptionalPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return true;
        var trimmed = phone.Trim();
        return trimmed.Length <= 20 && PhoneRegex.IsMatch(trimmed);
    }

    public static bool TryParseOptionalBirthDate(string? birthDate, DateOnly today, out DateOnly? parsed, out string? error)
    {
        parsed = null;
        error = null;
        if (string.IsNullOrWhiteSpace(birthDate)) return true;

        if (!DateOnly.TryParseExact(birthDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var bd))
        {
            error = "Ngày sinh phải đúng định dạng yyyy-MM-dd.";
            return false;
        }

        if (bd > today || bd < new DateOnly(1900, 1, 1))
        {
            error = "Ngày sinh không hợp lệ.";
            return false;
        }

        parsed = bd;
        return true;
    }

    public static bool IsValidOptionalGender(string? gender)
    {
        if (string.IsNullOrWhiteSpace(gender)) return true;
        var trimmed = gender.Trim();
        return trimmed.Length <= 10 && AllowedGenders.Contains(trimmed);
    }

    public static bool IsValidOptionalAvatarUrl(string? avatarUrl)
    {
        if (string.IsNullOrWhiteSpace(avatarUrl)) return true;
        var trimmed = avatarUrl.Trim();
        if (trimmed.Length > 500) return false;

        if (trimmed.StartsWith("/", StringComparison.Ordinal) && !trimmed.StartsWith("//", StringComparison.Ordinal))
            return true;

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
