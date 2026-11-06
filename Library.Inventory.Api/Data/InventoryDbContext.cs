using Microsoft.EntityFrameworkCore;
using Library.Inventory.Api.Models.DbModels;
namespace Library.Inventory.Api.Data
{
    public class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
    {
        public DbSet<BookCopy> Items => Set<BookCopy>(); protected override void OnModelCreating(ModelBuilder builder)
        {
            var e = builder.Entity<BookCopy>();
            e.ToTable("copies");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.InventoryNumber).IsUnique();
            e.HasIndex(x => x.BookId);
            e.Property(x => x.InventoryNumber).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(20);
        }
    }
}


