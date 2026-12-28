using Microsoft.EntityFrameworkCore;

namespace CoTuong.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<RoomInvite> RoomInvites => Set<RoomInvite>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.HasKey(u => u.Id);
            e.Property(u => u.Username).HasMaxLength(30).IsRequired();
            e.HasIndex(u => u.Username).IsUnique();
            e.Property(u => u.PasswordHash).HasMaxLength(100).IsRequired();
             e.Property(u => u.FullName).HasMaxLength(100);
            e.Property(u => u.Email).HasMaxLength(100);
            e.Property(u => u.Phone).HasMaxLength(20);
            e.Property(u => u.Gender).HasMaxLength(10);
            e.Property(u => u.AvatarUrl).HasMaxLength(500);
            e.Property(u => u.IsVerified).HasDefaultValue(false);
            e.HasIndex(u => u.Email);
            e.Property(u => u.CreatedAt).HasColumnType("datetimeoffset").HasDefaultValueSql("SYSDATETIMEOFFSET()");
        });

        modelBuilder.Entity<Room>(e =>
        {
            e.ToTable("Rooms", t =>
            {
                t.HasCheckConstraint("CK_Rooms_Status", "[Status] IN ('WAITING','FULL','PLAYING','FINISHED','CLOSED')");
                t.HasCheckConstraint("CK_Rooms_HostGuest", "[GuestId] IS NULL OR [GuestId] <> [HostId]");
                t.HasCheckConstraint("CK_Rooms_ColorMode", "[ColorMode] IN ('RED','BLACK','RANDOM')");
            });
            e.HasKey(r => r.Id);
            e.Property(r => r.Name).HasMaxLength(50).IsRequired();
            e.Property(r => r.Code).HasMaxLength(8).IsRequired();
            e.HasIndex(r => r.Code).IsUnique();
            e.Property(r => r.PasswordHash).HasMaxLength(100).IsRequired(false);
            e.Property(r => r.ColorMode).HasMaxLength(10).IsRequired().HasDefaultValue("RANDOM");
            e.Property(r => r.Status).HasMaxLength(10).IsRequired().HasDefaultValue("WAITING");
            e.Property(r => r.HostReady).HasDefaultValue(false);
            e.Property(r => r.GuestReady).HasDefaultValue(false);
            e.Property(r => r.CreatedAt).HasColumnType("datetimeoffset").HasDefaultValueSql("SYSDATETIMEOFFSET()");
            e.Property(r => r.LastActivityAt).HasColumnType("datetimeoffset").HasDefaultValueSql("SYSDATETIMEOFFSET()");
            e.HasOne(r => r.Host).WithMany().HasForeignKey(r => r.HostId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.Guest).WithMany().HasForeignKey(r => r.GuestId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(r => r.Status);
        });

        modelBuilder.Entity<RoomInvite>(e =>
        {
            e.ToTable("RoomInvites", t =>
            {
                t.HasCheckConstraint("CK_Invites_Status", "[Status] IN ('PENDING','ACCEPTED','DECLINED','EXPIRED','CANCELLED')");
            });
            e.HasKey(i => i.Id);
            e.Property(i => i.Status).HasMaxLength(10).IsRequired().HasDefaultValue("PENDING");
            e.Property(i => i.CreatedAt).HasColumnType("datetimeoffset").HasDefaultValueSql("SYSDATETIMEOFFSET()");
            e.HasOne(i => i.Room).WithMany().HasForeignKey(i => i.RoomId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.Invitee).WithMany().HasForeignKey(i => i.InviteeId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(i => new { i.RoomId, i.InviteeId }).IsUnique();
            e.HasIndex(i => new { i.InviteeId, i.Status });
        });
    }
}