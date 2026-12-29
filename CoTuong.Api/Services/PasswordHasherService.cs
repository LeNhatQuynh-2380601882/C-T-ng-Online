using System.Security.Cryptography;
using System.Text;

namespace CoTuong.Api.Services;

public record PasswordVerifyResult(bool IsValid, bool NeedsRehash);

/// <summary>
/// Cơ chế băm và xác minh mật khẩu thống nhất cho SPAC-15 và SPAC-28:
/// PBKDF2-SHA256 (chuẩn mới, vừa cột PasswordHash nvarchar(100)) + tương thích ngược SHA-256 cũ.
/// </summary>
public interface IPasswordHasher
{
    string HashPassword(string password);
    PasswordVerifyResult VerifyPassword(string password, string storedHash);
}

public class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Prefix = "PBKDF2";
    private const int Iterations = 100_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public string HashPassword(string password)
    {
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("Mật khẩu không được rỗng.", nameof(password));

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            KeySize);

        // Định dạng: PBKDF2$100000$<saltBase64>$<hashBase64> (83 ký tự <= nvarchar(100))
        return $"{Prefix}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public PasswordVerifyResult VerifyPassword(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(storedHash))
            return new PasswordVerifyResult(false, false);

        if (storedHash.StartsWith($"{Prefix}$", StringComparison.Ordinal))
        {
            var parts = storedHash.Split('$');
            if (parts.Length != 4 || !int.TryParse(parts[1], out int iterations) || iterations < 10_000)
                return new PasswordVerifyResult(false, false);

            try
            {
                var salt = Convert.FromBase64String(parts[2]);
                var expectedHash = Convert.FromBase64String(parts[3]);
                var actualHash = Rfc2898DeriveBytes.Pbkdf2(
                    password,
                    salt,
                    iterations,
                    HashAlgorithmName.SHA256,
                    expectedHash.Length);

                bool valid = CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
                return new PasswordVerifyResult(valid, valid && iterations < Iterations);
            }
            catch (FormatException)
            {
                return new PasswordVerifyResult(false, false);
            }
        }

        // Tương thích ngược với tài khoản cũ dùng SHA-256 hex (64 ký tự)
        if (storedHash.Length == 64)
        {
            var shaBytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            var hex = Convert.ToHexString(shaBytes);
            var actualBytes = Encoding.UTF8.GetBytes(hex.ToUpperInvariant());
            var expectedBytes = Encoding.UTF8.GetBytes(storedHash.ToUpperInvariant());

            bool valid = actualBytes.Length == expectedBytes.Length &&
                         CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
            return new PasswordVerifyResult(valid, valid);
        }

        return new PasswordVerifyResult(false, false);
    }
}
