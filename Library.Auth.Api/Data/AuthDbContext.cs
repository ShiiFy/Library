using Microsoft.EntityFrameworkCore;
using Library.Auth.Api.Models.DbModels;
namespace Library.Auth.Api.Data
{
    public class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options)
    {
        public DbSet<AuthUser> Users => Set<AuthUser>(); public DbSet<UserSession> Sessions => Set<UserSession>();
        protected override void OnModelCreating(ModelBuilder b)
        {
            var u = b.Entity<AuthUser>();
            u.ToTable("users");
            u.HasKey(x => x.Id);
            u.HasIndex(x => x.Email).IsUnique();
            u.Property(x => x.Email).HasMaxLength(254);
            u.Property(x => x.FullName).HasMaxLength(200);
            u.Property(x => x.Role).HasMaxLength(20);
            var s = b.Entity<UserSession>();
            s.ToTable("sessions");
            s.HasKey(x => x.Id);
            s.HasIndex(x => x.RefreshHash).IsUnique();
            s.Property(x => x.RefreshHash).HasMaxLength(64);
            s.Property(x => x.Device).HasMaxLength(200);
            s.HasOne<AuthUser>().WithMany().HasForeignKey(x => x.UserId);
            s.HasIndex(x => x.UserId);
        }
    }
}
