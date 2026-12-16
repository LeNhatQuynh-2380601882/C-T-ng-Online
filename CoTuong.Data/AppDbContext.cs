using Microsoft.EntityFrameworkCore;

namespace CoTuong.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    // TODO: thêm DbSet khi có entity (CT-95)
}
