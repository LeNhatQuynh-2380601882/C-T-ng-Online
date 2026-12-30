using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace CoTuong.Api.Services;

/// <summary>Phát và cấu hình kiểm tra JWT (SPAC-44). Token chứa claim "sub" = userId, hết hạn sau 24 giờ.</summary>
public class JwtTokenService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private readonly string _issuer;
    private readonly string _audience;
    private readonly SymmetricSecurityKey _key;

    public JwtTokenService(IConfiguration configuration)
    {
        _issuer = configuration["Jwt:Issuer"] ?? "CoTuong";
        _audience = configuration["Jwt:Audience"] ?? "CoTuongClient";

        var secret = configuration["Jwt:Key"];
        UsesTemporaryKey = string.IsNullOrWhiteSpace(secret);

        // Chưa cấu hình thì sinh khóa ngẫu nhiên, không dùng khóa cố định nằm trong mã nguồn
        var bytes = UsesTemporaryKey ? RandomNumberGenerator.GetBytes(32) : Encoding.UTF8.GetBytes(secret!);
        if (bytes.Length < 32)
            throw new InvalidOperationException("Jwt:Key phải dài ít nhất 32 byte.");
        _key = new SymmetricSecurityKey(bytes);
    }

    public bool UsesTemporaryKey { get; }

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidateIssuer = true,
        ValidIssuer = _issuer,
        ValidateAudience = true,
        ValidAudience = _audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = _key,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(1)
    };

    public string CreateToken(long userId)
    {
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: new[] { new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()) },
            notBefore: now,
            expires: now.Add(Lifetime),
            signingCredentials: new SigningCredentials(_key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
