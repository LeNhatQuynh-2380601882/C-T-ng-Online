using CoTuong.Data;
using Microsoft.EntityFrameworkCore;

namespace CoTuong.Api.Services;

/// <summary>Truy xuất dữ liệu bảng Users cho các chức năng tài khoản (SPAC-15, 16, 28, 30).</summary>
public interface IAuthUserRepository
{
    Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default);
    Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default);
    Task<User?> FindByIdAsync(long userId, CancellationToken ct = default);
    Task<User?> FindByUsernameAsync(string username, CancellationToken ct = default);
    Task<User?> FindByEmailAsync(string email, CancellationToken ct = default);
    Task<User?> FindByUsernameOrEmailAsync(string identifier, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);
    Task DeleteAsync(User user, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public class EfAuthUserRepository : IAuthUserRepository
{
    private readonly AppDbContext _db;

    public EfAuthUserRepository(AppDbContext db) => _db = db;

    public Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default)
    {
        var normalized = username.Trim().ToLower();
        return _db.Users.AnyAsync(u => u.Username.ToLower() == normalized, ct);
    }

    public Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default)
    {
        var normalized = email.Trim().ToLower();
        return _db.Users.AnyAsync(u => u.Email != null && u.Email.ToLower() == normalized, ct);
    }

    public Task<User?> FindByIdAsync(long userId, CancellationToken ct = default)
        => _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);

    public Task<User?> FindByUsernameAsync(string username, CancellationToken ct = default)
    {
        var normalized = username.Trim().ToLower();
        return _db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == normalized, ct);
    }

    public Task<User?> FindByEmailAsync(string email, CancellationToken ct = default)
    {
        var normalized = email.Trim().ToLower();
        return _db.Users.FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == normalized, ct);
    }

    public Task<User?> FindByUsernameOrEmailAsync(string identifier, CancellationToken ct = default)
    {
        var normalized = identifier.Trim().ToLower();
        return _db.Users.FirstOrDefaultAsync(
            u => u.Username.ToLower() == normalized ||
                 (u.Email != null && u.Email.ToLower() == normalized),
            ct);
    }

    public async Task AddAsync(User user, CancellationToken ct = default)
    {
        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(User user, CancellationToken ct = default)
    {
        _db.Users.Remove(user);
        await _db.SaveChangesAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
        => _db.SaveChangesAsync(ct);
}
