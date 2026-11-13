using Library.Payments.Api.Models.DbModels;
using Microsoft.EntityFrameworkCore;

namespace Library.Payments.Api.Data;

// Отображение платежей в собственную базу PostgreSQL.
public class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<Payment>();
        entity.ToTable("payments");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Amount).HasPrecision(18, 2);
        entity.Property(x => x.Status).HasMaxLength(40).IsRequired();
        entity.HasIndex(x => x.IdempotencyKey).IsUnique();
        entity.HasIndex(x => x.FineId).IsUnique().HasFilter("\"Status\" <> 'Rejected'");
        entity.HasIndex(x => x.ReaderId);
    }
}
