using Microsoft.EntityFrameworkCore;
using Library.Catalog.Api.Models.DbModels;
namespace Library.Catalog.Api.Data
{
    public class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
    {
        public DbSet<Book> Items => Set<Book>(); protected override void OnModelCreating(ModelBuilder builder)
        {
            var e = builder.Entity<Book>();
            e.ToTable("books");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Isbn).IsUnique();
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Author).HasMaxLength(200);
            e.Property(x => x.Isbn).HasMaxLength(13);
            e.Property(x => x.Genre).HasMaxLength(80);
        }
    }
}


