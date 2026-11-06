using Microsoft.EntityFrameworkCore;
using Library.Reviews.Api.Models.DbModels;
namespace Library.Reviews.Api.Data
{
    public class ReviewsDbContext(DbContextOptions<ReviewsDbContext> options) : DbContext(options)
    {
        public DbSet<Review> Items => Set<Review>(); protected override void OnModelCreating(ModelBuilder builder)
        {
            var e = builder.Entity<Review>();
            e.ToTable("reviews");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.BookId, x.ReaderId }).IsUnique();
            e.Property(x => x.Text).HasMaxLength(2000);
        }
    }
}


