using Library.Fines.Api.Models.DbModels;
using Microsoft.EntityFrameworkCore;

namespace Library.Fines.Api.Data
{
    public class FinesDbContext : DbContext
    {
        public FinesDbContext(DbContextOptions<FinesDbContext> options)
        : base(options)
        {
        }

        public DbSet<Fine> Fines => Set<Fine>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            var fine = modelBuilder.Entity<Fine>();

            fine.ToTable("fines");
            fine.HasKey(x => x.Id);

            fine.Property(x => x.Amount).HasPrecision(18, 2);

            fine.Property(x => x.Reason)
                .HasMaxLength(500)
                .IsRequired();

            fine.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            fine.HasIndex(x => x.ReaderId);

            fine.HasIndex(x => x.SettlementPaymentId).IsUnique();

            fine.HasIndex(x => x.LoanId)
                .IsUnique();
        }
    }
}
