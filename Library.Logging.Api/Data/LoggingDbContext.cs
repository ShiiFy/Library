using Microsoft.EntityFrameworkCore;
using Library.Logging.Api.Models.DbModels;
namespace Library.Logging.Api.Data
{
    public class LoggingDbContext(DbContextOptions<LoggingDbContext> options) : DbContext(options)
    {
        public DbSet<LogEntry> Logs => Set<LogEntry>(); protected override void OnModelCreating(ModelBuilder b)
        {
            var e = b.Entity<LogEntry>();
            e.ToTable("logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Service).HasMaxLength(100);
            e.Property(x => x.Level).HasMaxLength(20);
            e.Property(x => x.Message).HasMaxLength(4000);
            e.Property(x => x.RequestId).HasMaxLength(200);
            e.HasIndex(x => new { x.Service, x.CreatedAtUtc });
            e.HasIndex(x => x.RequestId);
        }
    }
}
