using Microsoft.EntityFrameworkCore;
using Library.Donations.Api.Models.DbModels;
namespace Library.Donations.Api.Data
{
    public class DonationsDbContext(DbContextOptions<DonationsDbContext> options) : DbContext(options)
    {
        public DbSet<Donation> Donations => Set<Donation>();
        public DbSet<BookDemand> Demands => Set<BookDemand>();
        protected override void OnModelCreating(ModelBuilder builder)
        {
            var d = builder.Entity<Donation>();
            d.ToTable("donations");
            d.HasKey(x => x.Id);
            d.Property(x => x.Title).HasMaxLength(300);
            d.Property(x => x.Author).HasMaxLength(200);
            d.Property(x => x.Isbn).HasMaxLength(13);
            d.Property(x => x.Condition).HasMaxLength(1000);
            d.Property(x => x.Status).HasMaxLength(20);
            d.Property(x => x.RejectionReason).HasMaxLength(1000);
            d.HasIndex(x => x.ReaderId);
            d.HasIndex(x => x.Status);
            d.HasOne<BookDemand>().WithMany().HasForeignKey(x => x.DemandId).OnDelete(DeleteBehavior.Restrict);
            var q = builder.Entity<BookDemand>();
            q.ToTable("book_demands");
            q.HasKey(x => x.Id);
            q.Property(x => x.Title).HasMaxLength(300);
            q.Property(x => x.Author).HasMaxLength(200);
            q.Property(x => x.Isbn).HasMaxLength(13);
            q.Property(x => x.Note).HasMaxLength(1000);
        }
    }
}
