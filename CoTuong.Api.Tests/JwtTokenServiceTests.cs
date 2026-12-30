using System.IdentityModel.Tokens.Jwt;
using CoTuong.Api.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace CoTuong.Api.Tests;

public class JwtTokenServiceTests
{
    private static JwtTokenService Create() => new(new ConfigurationBuilder().Build());

    [Fact]
    public void CreateToken_PassesValidationAndKeepsSubClaim()
    {
        var jwt = Create();
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };

        var principal = handler.ValidateToken(jwt.CreateToken(42), jwt.ValidationParameters, out _);

        Assert.Equal("42", principal.FindFirst("sub")!.Value);
    }

    [Fact]
    public void CreateToken_SignedWithOtherKey_IsRejected()
    {
        var token = Create().CreateToken(42);

        Assert.ThrowsAny<Exception>(
            () => new JwtSecurityTokenHandler().ValidateToken(token, Create().ValidationParameters, out _));
    }
}
